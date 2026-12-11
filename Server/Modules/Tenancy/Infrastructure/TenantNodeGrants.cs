using System.Data.Common;
using System.Text.Json;
using ConsoleKit.Configuration;
using static ConsoleKit.Infrastructure.Persistence.Store;

using Choice = ConsoleKit.Tenancy.MenuChoiceDto;

namespace ConsoleKit.Tenancy;

internal static partial class TenantNodeGrants
{
    internal static bool CanDelegate(PublishedPage page) => TenantAccessContract.CanDelegateMenuPage(page.Scope, page.Policy);

    internal static MigrationSpec Migration()
    {
        var schema = MigrationRegistry.NewTable<TnRoleMenuNode>(37, "role-menu-node-grants");
        return schema with
        {
            Mode = "migrate-role-capabilities",
            Apply = store =>
            {
                schema.Apply(store);
                using var c = store.Open();
                using var tx = c.BeginTransaction();
                var db = Orm(c, tx);
                foreach (var group in db.Queryable<TnRole>().ToList().GroupBy(r => r.Tenant))
                {
                    var choices = Choices(c, tx, group.Key, resolvePackage: false);
                    foreach (var role in group)
                        ConvertLegacy(c, tx, role, choices);
                }
                tx.Commit();
            }
        };
    }

    internal static void ConvertLegacy(DbConnection c, DbTransaction tx, TnRole role, Dictionary<string, Choice> choices)
    {
        var old = JsonSerializer.Deserialize<string[]>(role.Grants)!;
        if (old.Length == 0 || old.All(g => g.StartsWith("api/") || g.StartsWith("view/"))) return;
        var (residual, selected) = MapLegacy(role.Tenant, old, choices);
        var db = Orm(c, tx);
        db.Deleteable<TnRoleMenuNode>().Where(n => n.Tenant == role.Tenant && n.Role == role.Id).ExecuteCommand();
        if (selected.Length > 0) db.Insertable(selected.Select(id => new TnRoleMenuNode { Tenant = role.Tenant, Role = role.Id, NodeId = id }).ToArray()).ExecuteCommand();
        role.Grants = JsonSerializer.Serialize(residual);
        db.Updateable(role).UpdateColumns(r => r.Grants).ExecuteCommand();
    }

    internal static (string[] Residual, string[] Selected) MapLegacy(string tenant, string[] old, Dictionary<string, Choice> choices)
    {
        if (old.Length == 0) return ([], []);
        if (TenantOperations.Rules.Count == 0) throw new InvalidOperationException("Tenant endpoint permissions must be registered before converting roles.");
        var granted = old.ToHashSet(StringComparer.Ordinal);
        bool Has(string requirement)
        {
            var parts = requirement.Split(':');
            return parts.Length == 2 && Access.GrantsModule(granted, parts[0], parts[1] == "write");
        }
        var residual = TenantOperations.Rules.SelectMany(rule => rule.Value.Where(Has)
            .Select(requirement => $"api/{rule.Key}/{requirement}")).ToHashSet(StringComparer.Ordinal);
        var selected = new HashSet<string>(StringComparer.Ordinal);
        var legacy = new Access(tenant, "", false, granted);
        foreach (var choice in choices.Values.OrderBy(n => n.Kind == "button"))
        {
            if (!choice.Enabled || choice.MenuRequirement is not null && !Has(choice.MenuRequirement) ||
                choice.Kind == "button" && !selected.Contains(choice.ParentId!) ||
                !PublishedPages.CanOpenTenant(legacy, choice.Component)) continue;
            if (choice.Operations.Length == 0 || !choice.Operations.All(op =>
                TenantOperations.MemberOperations.Contains(op) || TenantOperations.Rules.TryGetValue(op, out var rules) && rules.All(Has)))
            {
                if (choice.Kind == "menu" && PublishedPages.Tenant[choice.Component].Policy is not ("@member" or "inbox" or "announcements")) residual.Add("view/" + choice.Id);
                continue;
            }
            selected.Add(choice.Id);
            foreach (var op in choice.Operations)
                foreach (var requirement in TenantOperations.Rules.GetValueOrDefault(op) ?? []) residual.Remove($"api/{op}/{requirement}");
        }
        return (residual.Order(StringComparer.Ordinal).ToArray(), selected.ToArray());
    }

    internal static Dictionary<string, Choice> Choices(DbConnection c, DbTransaction? tx, string tenant, bool resolvePackage = true)
    {
        var tree = MenuContract.StoredNodes(c, tx, tenant).ToDictionary(n => n.Id, StringComparer.Ordinal);
        var pkg = resolvePackage ? TenantPackageRepository.ResolveAccess(c, tx, tenant) : null;
        var choices = new Dictionary<string, Choice>(StringComparer.Ordinal);
        foreach (var node in tree.Values.Where(n => n.Kind is "menu" or "button"))
        {
            var parent = node.ParentId is null ? null : tree.GetValueOrDefault(node.ParentId);
            var menu = node.Kind == "button" ? parent : node;
            if (menu?.Kind != "menu" || menu.ComponentKey is null ||
                !PublishedPages.Tenant.TryGetValue(menu.ComponentKey, out var page) ||
                !CanDelegate(page)) continue;
            if (pkg is not null && (!pkg.AllowsNode(menu.Id, menu.Kind, menu.ComponentKey, null) ||
                !pkg.AllowsNode(node.Id, node.Kind, menu.ComponentKey, node.Kind == "button" ? node.Permission : null))) continue;
            var operations = page.ReadOperations;
            if (node.Kind == "button")
            {
                var action = page.Actions.SingleOrDefault(a => a.Key == node.Permission);
                if (action is null) continue;
                operations = action.OperationIds;
                if (operations.Any(id => !TenantOperations.Rules.ContainsKey(id))) continue;
            }
            var enabled = node.Enabled;
            var ancestors = new HashSet<string> { node.Id };
            for (var id = node.ParentId; id is not null;)
            {
                if (!ancestors.Add(id) || !tree.TryGetValue(id, out var ancestor)) { enabled = false; break; }
                enabled &= ancestor.Enabled;
                id = ancestor.ParentId;
            }
            choices.Add(node.Id, new(
                node.Id,
                node.Kind == "button" ? menu.Label + " / " + node.Label : node.Label,
                node.Kind,
                node.ParentId,
                page.Key,
                operations,
                enabled,
                menu.Permission,
                node.LabelKey,
                node.Labels,
                node.Kind == "button" ? menu.Label : null,
                node.Kind == "button" ? menu.LabelKey : null,
                node.Kind == "button" ? menu.Labels : null));
        }
        return choices;
    }

    internal static KeyLabelDto[] Roles(DbConnection c, DbTransaction? tx, string tenant)
        => Orm(c, tx).Queryable<TnRole>().Where(r => r.Tenant == tenant).OrderBy(r => r.Name)
            .ToList().Select(r => new KeyLabelDto(r.Id, r.Name)).ToArray();

    internal static ILookup<string, string> RoleAssignments(DbConnection c, DbTransaction? tx, string tenant)
        => Orm(c, tx).Queryable<TnRoleMenuNode>().Where(n => n.Tenant == tenant).ToList().ToLookup(n => n.NodeId, n => n.Role);

    internal static string[] RoleIds(DbConnection c, DbTransaction? tx, string tenant, string nodeId)
        => Orm(c, tx).Queryable<TnRoleMenuNode>().Where(n => n.Tenant == tenant && n.NodeId == nodeId)
            .OrderBy(n => n.Role).Select(n => n.Role).ToList().ToArray();

    internal static void DeleteRoleMenuNode(DbConnection c, DbTransaction tx, string tenant, string nodeId)
        => Orm(c, tx).Deleteable<TnRoleMenuNode>().Where(a => a.Tenant == tenant && a.NodeId == nodeId).ExecuteCommand();

}
