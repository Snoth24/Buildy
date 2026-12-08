using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Billing.Domain.Plans;

public sealed class BillingPlan : Entity<Guid>
{
    private BillingPlan()
    {
    }

    public BillingPlan(
        Guid id,
        string code,
        string name,
        long monthlyPriceMinorUnits,
        string currency,
        int websites,
        int pagesPerWebsite,
        int storageMb,
        int customDomains,
        int aiGenerationsPerMonth,
        int leadsPerMonth,
        int? objectsPerWebsite = null)
        : base(id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        if (monthlyPriceMinorUnits < 0 ||
            websites < 0 ||
            pagesPerWebsite < 0 ||
            storageMb < 0 ||
            customDomains < 0 ||
            aiGenerationsPerMonth < 0 ||
            leadsPerMonth < 0 ||
            objectsPerWebsite < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(monthlyPriceMinorUnits));
        }

        Code = code.Trim().ToLowerInvariant();
        Name = name.Trim();
        MonthlyPriceMinorUnits = monthlyPriceMinorUnits;
        Currency = currency.Trim().ToUpperInvariant();
        Websites = websites;
        PagesPerWebsite = pagesPerWebsite;
        StorageMb = storageMb;
        CustomDomains = customDomains;
        AiGenerationsPerMonth = aiGenerationsPerMonth;
        LeadsPerMonth = leadsPerMonth;
        ObjectsPerWebsite = objectsPerWebsite;
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public long MonthlyPriceMinorUnits { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    public int Websites { get; private set; }

    public int PagesPerWebsite { get; private set; }

    public int StorageMb { get; private set; }

    public int CustomDomains { get; private set; }

    public int AiGenerationsPerMonth { get; private set; }

    public int LeadsPerMonth { get; private set; }

    /// <summary>
    /// Canvas objects (Stencils) per website, across all its pages. Null: not configured for the plan,
    /// so not limited. Values come from the plan catalog (BuiltInPlans and its migration), never from clients.
    /// </summary>
    public int? ObjectsPerWebsite { get; private set; }

}
