using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Domain.Constants;

namespace Buildy.Modules.Sites.Domain.Entities;

public sealed class Section : Entity<Guid>, ITenantOwned
{
    private readonly List<Component> _components = [];

    private Section()
    {
    }

    internal Section(
        Guid id,
        Guid tenantId,
        Guid pageId,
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
        PageId = pageId;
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
    public Guid PageId { get; private set; }
    public string Type { get; private set; } = SectionTypes.Text;
    public int Order { get; private set; }
    public string? Name { get; private set; }
    public string PropsJson { get; private set; } = "{}";
    public string StylesJson { get; private set; } = "{}";
    public bool IsVisible { get; private set; } = true;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyCollection<Component> Components => _components.AsReadOnly();

    public static Section Create(
        Guid tenantId,
        Guid pageId,
        string type,
        int order,
        string? name = null,
        string? propsJson = null,
        string? stylesJson = null,
        bool isVisible = true,
        DateTimeOffset? now = null)
    {
        if (!SectionTypes.IsValid(type))
        {
            throw new ArgumentException($"Unsupported section type: '{type}'.", nameof(type));
        }

        var ts = now ?? DateTimeOffset.UtcNow;
        return new Section(
            Guid.NewGuid(),
            tenantId,
            pageId,
            type.Trim().ToLowerInvariant(),
            order,
            name?.Trim(),
            string.IsNullOrWhiteSpace(propsJson) ? "{}" : propsJson,
            string.IsNullOrWhiteSpace(stylesJson) ? "{}" : stylesJson,
            isVisible,
            ts);
    }

    public Component AddComponent(
        string type,
        string? name = null,
        string? propsJson = null,
        string? stylesJson = null,
        bool isVisible = true,
        DateTimeOffset? now = null)
    {
        var component = Component.Create(
            TenantId,
            Id,
            type,
            _components.Count,
            name,
            propsJson,
            stylesJson,
            isVisible,
            now);
        _components.Add(component);
        return component;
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

    internal Section CloneFor(Guid targetPageId, DateTimeOffset now)
    {
        var copy = new Section(
            Guid.NewGuid(),
            TenantId,
            targetPageId,
            Type,
            Order,
            Name,
            PropsJson,
            StylesJson,
            IsVisible,
            now);

        foreach (var comp in _components.OrderBy(c => c.Order))
        {
            copy.AddComponent(comp.Type, comp.Name, comp.PropsJson, comp.StylesJson, comp.IsVisible, now);
        }

        return copy;
    }
}
