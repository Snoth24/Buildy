using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Domain.Constants;

namespace Buildy.Modules.Sites.Domain.Entities;

public sealed class Component : Entity<Guid>, ITenantOwned
{
    private Component()
    {
    }

    internal Component(
        Guid id,
        Guid tenantId,
        Guid sectionId,
        string type,
        int order,
        string? name,
        string propsJson,
        string stylesJson,
        bool isVisible,
        DateTimeOffset now)
        : base(id)
    {
        TenantId = tenantId;
        SectionId = sectionId;
        Type = type;
        Order = order;
        Name = name;
        PropsJson = propsJson;
        StylesJson = stylesJson;
        IsVisible = isVisible;
        CreatedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public Guid TenantId { get; private set; }
    public Guid SectionId { get; private set; }
    public string Type { get; private set; } = string.Empty;
    public int Order { get; private set; }
    public string? Name { get; private set; }
    public string PropsJson { get; private set; } = "{}";
    public string StylesJson { get; private set; } = "{}";
    public bool IsVisible { get; private set; } = true;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static Component Create(
        Guid tenantId,
        Guid sectionId,
        string type,
        int order,
        string? name = null,
        string? propsJson = null,
        string? stylesJson = null,
        bool isVisible = true,
        DateTimeOffset? now = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        var ts = now ?? DateTimeOffset.UtcNow;
        return new Component(
            Guid.NewGuid(),
            tenantId,
            sectionId,
            type.Trim().ToLowerInvariant(),
            order,
            name?.Trim(),
            string.IsNullOrWhiteSpace(propsJson) ? "{}" : propsJson,
            string.IsNullOrWhiteSpace(stylesJson) ? "{}" : stylesJson,
            isVisible,
            ts);
    }

    public void Update(string? name, string? propsJson, string? stylesJson, bool isVisible, int order, DateTimeOffset now)
    {
        Name = name?.Trim();
        PropsJson = string.IsNullOrWhiteSpace(propsJson) ? "{}" : propsJson;
        StylesJson = string.IsNullOrWhiteSpace(stylesJson) ? "{}" : stylesJson;
        IsVisible = isVisible;
        Order = order;
        UpdatedAtUtc = now;
    }
}
