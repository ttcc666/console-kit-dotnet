using Microsoft.AspNetCore.Routing;

namespace ConsoleKit.Tenancy;

internal static class TenantOperations
{
    internal static IReadOnlyDictionary<string, string[]> Rules => TenantOperationsRegistry.Rules;
    internal static IReadOnlySet<string> MemberOperations => TenantOperationsRegistry.MemberOperations;

    internal static void Discover(IEndpointRouteBuilder routes)
    {
        var rules = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var memberOperations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var endpoint in routes.DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>())
        {
            if (endpoint.Metadata.GetMetadata<Operation>() is not { } operation ||
                endpoint.Metadata.GetMetadata<PermissionResourceMetadata>() is not { } policy) continue;
            if (policy.Security == "tenant-permission") rules.Add(operation.Id, policy.Permissions);
            if (policy.Security == "tenant-member") memberOperations.Add(operation.Id);
        }
        TenantOperationsRegistry.Set(rules, memberOperations);
    }
}
