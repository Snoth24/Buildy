using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.Infrastructure;
using Buildy.BuildingBlocks.Infrastructure.Persistence.Outbox;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Events;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Seo;
using Buildy.Modules.Sites.Application.UseCases.Domains;
using Buildy.Modules.Sites.Application.UseCases.Engagement;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Application.UseCases.PublicSite;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Events;
using Buildy.Modules.Sites.Infrastructure.Events;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Buildy.Modules.Sites.Infrastructure.Services;
using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Buildy.Modules.Sites.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSitesInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("buildydb");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var blobConnectionString = configuration.GetConnectionString("blobs");
        ArgumentException.ThrowIfNullOrWhiteSpace(blobConnectionString);

        services.AddBuildyPersistence(connectionString);
        services.AddSingleton(new BlobServiceClient(blobConnectionString));

        services.AddOptions<SitesOptions>()
            .Bind(configuration.GetSection(SitesOptions.SectionName));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<SitesOptions>>().Value);

        services.AddDbContext<SitesDbContext>(options =>
            options.UseSqlServer(
                connectionString,
                sql => sql
                    .MigrationsAssembly(typeof(SitesDbContext).Assembly.FullName)
                    .MigrationsHistoryTable("__EFMigrationsHistory", "sites")));

        services.AddScoped<IOutbox, EfOutbox<SitesDbContext>>();
        services.AddDomainEventHandler<SiteCreatedDomainEvent, SiteLifecycleDomainEventHandler>();
        services.AddDomainEventHandler<SitePublishedDomainEvent, SiteLifecycleDomainEventHandler>();
        services.AddDomainEventHandler<SiteUnpublishedDomainEvent, SiteLifecycleDomainEventHandler>();
        services.AddDomainEventHandler<SiteDuplicatedDomainEvent, SiteLifecycleDomainEventHandler>();
        services.AddDomainEventHandler<LeadCapturedDomainEvent, LeadCapturedDomainEventHandler>();
        services.AddIntegrationEventHandler<LeadCapturedNotificationRequested, LeadCapturedNotificationHandler>();
        services.AddScoped<OutboxProcessor<SitesDbContext>>();
        services.AddHostedService<OutboxBackgroundService<SitesDbContext>>();

        services.TryAddScoped<IPlanLimitService, UnlimitedPlanLimitFallback>();

        services.AddScoped<ISitesRepository, SitesRepository>();
        services.AddScoped<ISitesReadQueries, DapperSitesReadQueries>();
        services.TryAddSingleton<IDomainVerifier, DnsDomainVerifier>();
        services.AddScoped<ISitesBlobStorage, AzureSitesBlobStorage>();

        // CQRS Command Handlers
        services.AddScoped<ICommandHandler<CreateWebsiteCommand, Result<WebsiteDto>>, CreateWebsiteHandler>();
        services.AddScoped<ICommandHandler<UpdateWebsiteCommand, Result<WebsiteDto>>, UpdateWebsiteHandler>();
        services.AddScoped<ICommandHandler<DuplicateWebsiteCommand, Result<WebsiteDto>>, DuplicateWebsiteHandler>();
        services.AddScoped<ICommandHandler<CreateWebsiteFromAiProposalCommand, Result<WebsiteDto>>, CreateWebsiteFromAiProposalHandler>();
        services.AddScoped<ICommandHandler<DeleteWebsiteCommand, Result>, DeleteWebsiteHandler>();
        services.AddScoped<ICommandHandler<PublishWebsiteCommand, Result<WebsiteDto>>, PublishWebsiteHandler>();
        services.AddScoped<ICommandHandler<UnpublishWebsiteCommand, Result<WebsiteDto>>, UnpublishWebsiteHandler>();
        services.AddScoped<ICommandHandler<ConnectCustomDomainCommand, Result<DomainVerificationResultDto>>, ConnectCustomDomainHandler>();
        services.AddScoped<ICommandHandler<VerifyCustomDomainCommand, Result<DomainVerificationResultDto>>, VerifyCustomDomainHandler>();
        services.AddScoped<ICommandHandler<DisconnectCustomDomainCommand, Result>, DisconnectCustomDomainHandler>();
        services.AddScoped<ICommandHandler<CreatePageCommand, Result<PageDto>>, CreatePageHandler>();
        services.AddScoped<ICommandHandler<SavePageSectionsCommand, Result<PageDto>>, SavePageSectionsHandler>();
        services.AddScoped<ICommandHandler<UpdatePageCommand, Result<PageDto>>, UpdatePageHandler>();
        services.AddScoped<ICommandHandler<UploadMediaFileCommand, Result<MediaFileDto>>, UploadMediaFileHandler>();
        services.AddScoped<ICommandHandler<DeleteMediaFileCommand, Result>, DeleteMediaFileHandler>();
        services.AddScoped<ICommandHandler<CapturePublicLeadCommand, Result<LeadDto>>, CapturePublicLeadHandler>();
        services.AddScoped<ICommandHandler<UpdateWhatsAppConfigCommand, Result<WhatsAppConfigDto>>, UpdateWhatsAppConfigHandler>();

        // CQRS Query Handlers
        services.AddScoped<IQueryHandler<GetWebsitesQuery, Result<PaginatedResult<WebsiteListItemDto>>>, GetWebsitesHandler>();
        services.AddScoped<IQueryHandler<GetWebsiteByIdQuery, Result<WebsiteDto>>, GetWebsiteByIdHandler>();
        services.AddScoped<IQueryHandler<CheckSlugAvailabilityQuery, Result<SlugAvailabilityDto>>, CheckSlugAvailabilityHandler>();
        services.AddScoped<IQueryHandler<GetDashboardStatsQuery, Result<SitesDashboardStatsDto>>, GetDashboardStatsHandler>();
        services.AddScoped<IQueryHandler<GetTemplateCatalogQuery, Result<IReadOnlyList<TemplateDto>>>, GetTemplateCatalogHandler>();
        services.AddScoped<IQueryHandler<GetWebsitePagesQuery, Result<IReadOnlyList<PageDto>>>, GetWebsitePagesHandler>();
        services.AddScoped<IQueryHandler<GetPageByIdQuery, Result<PageDto>>, GetPageByIdHandler>();
        services.AddScoped<IQueryHandler<GetCanvasObjectUsageQuery, Result<CanvasObjectUsageDto>>, GetCanvasObjectUsageHandler>();
        services.AddScoped<IQueryHandler<GetSeoReportQuery, Result<SeoReportDto>>, GetSeoReportHandler>();
        services.AddScoped<IQueryHandler<GetPublicPageQuery, PublicPageResult>, GetPublicPageHandler>();
        services.AddScoped<IQueryHandler<GetPublicMediaQuery, PublicMediaResult?>, GetPublicMediaHandler>();
        services.AddScoped<IQueryHandler<GetMediaFilesQuery, Result<PaginatedResult<MediaFileDto>>>, GetMediaFilesHandler>();
        services.AddScoped<IQueryHandler<GetWebsiteFormsQuery, Result<IReadOnlyList<FormDto>>>, GetWebsiteFormsHandler>();
        services.AddScoped<IQueryHandler<GetLeadsQuery, Result<PaginatedResult<LeadDto>>>, GetLeadsHandler>();
        services.AddScoped<IQueryHandler<GetLeadByIdQuery, Result<LeadDto>>, GetLeadByIdHandler>();
        services.AddScoped<IQueryHandler<GetWhatsAppConfigQuery, Result<WhatsAppConfigDto>>, GetWhatsAppConfigHandler>();

        return services;
    }
}
