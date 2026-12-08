using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.AI.Application.Contracts;
using Buildy.Modules.AI.Application.Services;
using Buildy.Modules.AI.Infrastructure;
using Buildy.Modules.AI.Infrastructure.Providers;
using Buildy.Modules.AI.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Modules.AI.Tests;

public sealed class AiSiteDraftTests
{
    [Fact]
    public async Task FakeProvider_ReturnsUsefulSpanishDraftWithAllowedSections()
    {
        var generator = new AiSiteDraftGenerator(new DeterministicFakeAiProvider());
        var request = new AiSiteDraftRequest(
            "La veterinaria se llama Patitas Feliz, brinda consultas y cuidado preventivo para mascotas.");

        var proposal = await generator.GenerateAsync(request, CancellationToken.None);

        Assert.Equal("Patitas Feliz", proposal.BusinessName);
        Assert.Equal("Veterinaria", proposal.BusinessType);
        Assert.Equal(3, proposal.Pages.Count);
        Assert.NotEmpty(proposal.Seo.Keywords!);
        Assert.All(
            proposal.Pages.SelectMany(page => page.Sections),
            section => Assert.Contains(section.Type, SectionTypes.All));
        Assert.Contains(
            proposal.Pages.SelectMany(page => page.Sections),
            section => section.Type == SectionTypes.Form);
    }

    [Fact]
    public async Task Generator_RejectsUnsupportedSectionTypes()
    {
        var generator = new AiSiteDraftGenerator(new StaticAiProvider(CreateProposal("unsupported")));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => generator.GenerateAsync(
                new AiSiteDraftRequest("A local service business offering personal consultations."),
                CancellationToken.None));

        Assert.Contains("unsupported section type", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Generator_RejectsOversizedProviderText()
    {
        var proposal = CreateProposal(SectionTypes.Hero) with
        {
            BusinessName = new string('x', 151)
        };
        var generator = new AiSiteDraftGenerator(new StaticAiProvider(proposal));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => generator.GenerateAsync(
                new AiSiteDraftRequest("A local service business offering personal consultations."),
                CancellationToken.None));

        Assert.Contains("maximum length", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Generator_RejectsUnsafeSectionLinks()
    {
        var proposal = CreateProposal(SectionTypes.Cta) with
        {
            Pages =
            [
                new AiPageProposal(
                    "home",
                    "Home",
                    [
                        new AiSectionProposal(
                            SectionTypes.Cta,
                            "Contact us",
                            null,
                            new Dictionary<string, string> { ["href"] = "javascript:alert(1)" })
                    ],
                    null)
            ]
        };
        var generator = new AiSiteDraftGenerator(new StaticAiProvider(proposal));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => generator.GenerateAsync(
                new AiSiteDraftRequest("A local service business offering personal consultations."),
                CancellationToken.None));

        Assert.Contains("safe relative path", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Service_DeniesGenerationWithoutCallingProviderOrAuditing()
    {
        var limits = new FakePlanLimitService(current: 5, maximum: 5);
        var audit = new FakeAuditLogger();
        var generator = new TrackingGenerator();
        var service = CreateService(generator, limits, audit);

        var result = await service.GenerateAsync(
            new AiSiteDraftRequest("A local service business offering personal consultations."),
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(5, result.Limit!.Current);
        Assert.Equal(5, result.Limit.Maximum);
        Assert.Equal(0, generator.Calls);
        Assert.Equal(0, limits.RegisteredUsage);
        Assert.Null(audit.Entry);
    }

    [Fact]
    public async Task Service_RegistersUsageAndAuditsOnlyNonSensitiveMetadataAfterGeneration()
    {
        const string description = "La veterinaria Patitas Feliz ofrece cuidado preventivo para mascotas.";
        var limits = new FakePlanLimitService(current: 1, maximum: 5);
        var audit = new FakeAuditLogger();
        var service = CreateService(
            new AiSiteDraftGenerator(new DeterministicFakeAiProvider()),
            limits,
            audit);

        var result = await service.GenerateAsync(
            new AiSiteDraftRequest(description),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(1, limits.RegisteredUsage);
        Assert.NotNull(audit.Entry);
        Assert.Equal(AuditActions.AiDraftGenerated, audit.Entry.Action);
        Assert.DoesNotContain(description, audit.Entry.Metadata!.Values);
        Assert.Equal("3", audit.Entry.Metadata["pageCount"]);
    }

    [Fact]
    public async Task GetUsage_ReturnsRemainingQuotaAndUtcResetTime()
    {
        var limits = new FakePlanLimitService(current: 2, maximum: 8);
        var service = CreateService(
            new TrackingGenerator(),
            limits,
            new FakeAuditLogger(),
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 5, 21, 38, 0, TimeSpan.FromHours(-5))));

        var usage = await service.GetUsageAsync(CancellationToken.None);

        Assert.Equal(2, usage.Current);
        Assert.Equal(8, usage.Maximum);
        Assert.Equal(6, usage.Remaining);
        Assert.Equal(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), usage.ResetsAt);
    }

    [Fact]
    public void Infrastructure_ResolvesConfiguredProviderImplementation()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Ai:Provider"] = "custom"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddAiProvider<CustomAiProvider>("custom");
        services.AddAiInfrastructure(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.IsType<CustomAiProvider>(provider.GetRequiredService<IAiProvider>());
    }

    [Fact]
    public void Infrastructure_FailsOnUnregisteredProviderKey()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Ai:Provider"] = "missing"
            })
            .Build();
        var services = new ServiceCollection();

        var exception = Assert.Throws<InvalidOperationException>(
            () => services.AddAiInfrastructure(configuration));

        Assert.Contains("not registered", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static AiSiteDraftService CreateService(
        IAiSiteDraftGenerator generator,
        FakePlanLimitService limits,
        FakeAuditLogger audit,
        TimeProvider? timeProvider = null) =>
        new(generator, limits, audit, timeProvider ?? TimeProvider.System);

    private static AiSiteDraftProposal CreateProposal(string sectionType) =>
        new(
            "Test business",
            "Local services",
            [
                new AiPageProposal(
                    "home",
                    "Home",
                    [new AiSectionProposal(sectionType, "Welcome", "Contact us", null)],
                    null)
            ],
            new AiSeoProposal("Test business", "A test description.", ["services"]),
            new AiPaletteProposal("#112233", "#445566", "#778899", "#FFFFFF", "#1F2937"),
            null);

    private sealed class StaticAiProvider(AiSiteDraftProposal proposal) : IAiProvider
    {
        public Task<AiSiteDraftProposal> GenerateSiteDraftAsync(
            AiSiteDraftRequest request,
            CancellationToken ct) =>
            Task.FromResult(proposal);
    }

    private sealed class CustomAiProvider : IAiProvider
    {
        public Task<AiSiteDraftProposal> GenerateSiteDraftAsync(
            AiSiteDraftRequest request,
            CancellationToken ct) =>
            Task.FromResult(CreateProposal(SectionTypes.Hero));
    }

    private sealed class TrackingGenerator : IAiSiteDraftGenerator
    {
        public int Calls { get; private set; }

        public Task<AiSiteDraftProposal> GenerateAsync(AiSiteDraftRequest request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(CreateProposal(SectionTypes.Hero));
        }
    }

    private sealed class FakePlanLimitService(int current, int maximum) : IPlanLimitService
    {
        public int RegisteredUsage { get; private set; }

        public Task<PlanCheckResult> CheckAsync(
            PlanLimit limit,
            int requested = 1,
            CancellationToken ct = default)
        {
            var allowed = (long)current + requested <= maximum;
            return Task.FromResult(new PlanCheckResult(
                allowed,
                limit,
                current,
                maximum,
                allowed ? null : "Monthly AI generation limit reached."));
        }

        public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default)
        {
            RegisteredUsage += amount;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAuditLogger : IAuditLogger
    {
        public AuditEntry? Entry { get; private set; }

        public Task LogAsync(AuditEntry entry, CancellationToken ct)
        {
            Entry = entry;
            return Task.CompletedTask;
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
