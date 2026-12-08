namespace Buildy.Modules.Billing.Domain.Plans;

public static class BuiltInPlans
{
    public static readonly Guid FreeId = Guid.Parse("a0b7b177-2df6-45f1-b752-7c42497e9f01");
    public static readonly Guid ProId = Guid.Parse("a0b7b177-2df6-45f1-b752-7c42497e9f02");
    public static readonly Guid BusinessId = Guid.Parse("a0b7b177-2df6-45f1-b752-7c42497e9f03");

    /// <remarks>
    /// ObjectsPerWebsite: 400 on Free (product reference). Pro and Business have no value yet; until
    /// product decides one they are not limited (docs/sites/canvas.md).
    /// </remarks>
    public static IReadOnlyCollection<BillingPlan> All { get; } =
    [
        new BillingPlan(FreeId, "free", "Free", 0, "PEN", 1, 5, 500, 0, 5, 100, objectsPerWebsite: 400),
        new BillingPlan(ProId, "pro", "Pro", 4_900, "PEN", 5, 25, 5_000, 1, 100, 1_000),
        new BillingPlan(BusinessId, "business", "Business", 14_900, "PEN", 25, 100, 25_000, 10, 500, 10_000)
    ];
}
