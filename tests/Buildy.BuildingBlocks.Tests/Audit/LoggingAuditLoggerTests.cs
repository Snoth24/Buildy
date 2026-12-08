using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Audit;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Buildy.BuildingBlocks.Tests.Audit;

public sealed class LoggingAuditLoggerTests
{
    [Fact]
    public async Task Logs_tenant_and_safe_metadata_without_sensitive_values()
    {
        var tenantId = Guid.NewGuid();
        var logger = new CapturingLogger<LoggingAuditLogger>();
        var auditLogger = new LoggingAuditLogger(logger, new TestTenantContext(tenantId));

        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.PlanChanged,
                "Subscription",
                Guid.NewGuid().ToString(),
                new Dictionary<string, string>
                {
                    ["previousPlan"] = "free",
                    ["newPlan"] = "pro",
                    ["email"] = "person@example.test",
                    ["password"] = "SensitivePassword!123"
                }),
            CancellationToken.None);

        var message = Assert.Single(logger.Messages);
        Assert.Contains(tenantId.ToString(), message, StringComparison.Ordinal);
        Assert.Contains("previousPlan=free", message, StringComparison.Ordinal);
        Assert.Contains("newPlan=pro", message, StringComparison.Ordinal);
        Assert.DoesNotContain("person@example.test", message, StringComparison.Ordinal);
        Assert.DoesNotContain("SensitivePassword", message, StringComparison.Ordinal);
    }

    private sealed class TestTenantContext(Guid tenantId) : ITenantContext
    {
        public Guid TenantId { get; } = tenantId;

        public bool IsResolved => true;
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
