using System.Data.Common;
using ConsoleKit.Tenancy;

namespace ConsoleKit.Configuration;

/// <summary>描述菜单目录、路由节点或按钮操作及其权限、排序与启用状态。</summary>
public record MenuNodeContract(
    string Id,
    string Kind,
    string Label,
    string? ParentId,
    string? RouteKey,
    string? Permission,
    int Order,
    bool Visible,
    string? Icon = null,
    string? LabelKey = null,
    string? RoutePath = null,
    bool Enabled = true,
    int Version = 1,
    Dictionary<string, string>? Labels = null)
{
    public string? ComponentKey => RouteKey;
    public string? ActionKey => Kind == "button" ? Permission : null;
    public string[]? RoleIds { get; init; }

    public static bool LabelsEqual(IReadOnlyDictionary<string, string>? left, IReadOnlyDictionary<string, string>? right)
    {
        if (ReferenceEquals(left, right)) return true;
        var a = left is { Count: > 0 } ? left : null;
        var b = right is { Count: > 0 } ? right : null;
        if (a is null || b is null) return a is null && b is null;
        if (a.Count != b.Count) return false;
        foreach (var (key, value) in a)
            if (!b.TryGetValue(key, out var other) || !string.Equals(value, other, StringComparison.Ordinal))
                return false;
        return true;
    }
}

internal sealed record TenantMenuBindingContract(string TemplateId, string LocalId);

internal interface IMenuContract
{
    void InitializeTenant(DbConnection c, DbTransaction tx, string tenant);
    MenuNodeContract[] StoredNodes(DbConnection c, DbTransaction? tx, string scope);
    MenuNodeContract[] PublishedAndDraftTemplateNodes(DbConnection c, DbTransaction? tx);
    TenantMenuBindingContract[] TenantBindings(DbConnection c, DbTransaction? tx, string tenant);
    IReadOnlyDictionary<string, string> RouteLabels(DbConnection c, string tenant);
    HashSet<string> VisibleRouteKeys(DbConnection c, DbTransaction? tx, Access access);
    void BumpNodeVersions(DbConnection c, DbTransaction tx, string tenant, IReadOnlySet<string> nodeIds);
}

// 向外部模块暴露菜单模板与可见性只读/初始化契约，避免跨模块直接耦合 Configuration 内部实现。
internal static class MenuContract
{
    private static IMenuContract? _current;

    private static IMenuContract Current => _current ?? throw new InvalidOperationException("MenuContract has not been registered.");

    internal static void Register(IMenuContract contract) => _current = contract;

    internal static void InitializeTenant(DbConnection c, DbTransaction tx, string tenant)
        => Current.InitializeTenant(c, tx, tenant);

    internal static MenuNodeContract[] StoredNodes(DbConnection c, DbTransaction? tx, string scope)
        => Current.StoredNodes(c, tx, scope);

    internal static MenuNodeContract[] PublishedAndDraftTemplateNodes(DbConnection c, DbTransaction? tx)
        => Current.PublishedAndDraftTemplateNodes(c, tx);

    internal static TenantMenuBindingContract[] TenantBindings(DbConnection c, DbTransaction? tx, string tenant)
        => Current.TenantBindings(c, tx, tenant);

    internal static IReadOnlyDictionary<string, string> RouteLabels(DbConnection c, string tenant)
        => Current.RouteLabels(c, tenant);

    internal static HashSet<string> VisibleRouteKeys(DbConnection c, DbTransaction? tx, Access access)
        => Current.VisibleRouteKeys(c, tx, access);

    internal static void BumpNodeVersions(DbConnection c, DbTransaction tx, string tenant, IReadOnlySet<string> nodeIds)
        => Current.BumpNodeVersions(c, tx, tenant, nodeIds);
}
