using System.Text.Json;
using ConsoleKit.Tenancy;

namespace ConsoleKit.Hosting;

internal sealed record PublishedAction(string Key, string Label, string[] OperationIds);
internal sealed record PublishedPage(string Key, string Scope, string Label, string Policy,
    string Icon, bool OwnHeading, PublishedAction[] Actions, string[] ReadOperations, bool LegacyAdditional, string? Feature);

internal static class PublishedPages
{
    private sealed record Manifest(string Version, PublishedPage[] Pages);
    private static readonly Manifest Catalog = ReadCatalog();
    public static string Version => Catalog.Version;
    private static bool deliveryEnabled = true;
    public static IReadOnlyDictionary<string, PublishedPage> Tenant => ByScope("tenant");
    public static IReadOnlyDictionary<string, PublishedPage> Platform => ByScope("platform");

    private static Manifest ReadCatalog()
    {
        using var stream = typeof(PublishedPages).Assembly.GetManifestResourceStream("ConsoleKit.PublishedPages.json")
            ?? throw new InvalidOperationException("Missing embedded console page catalog.");
        return JsonSerializer.Deserialize<Manifest>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Invalid console page catalog.");
    }

    private static Dictionary<string, PublishedPage> ByScope(string scope) =>
        Catalog.Pages.Where(p => p.Scope == scope && IsEnabled(p)).ToDictionary(p => p.Key, StringComparer.Ordinal);

    private static bool IsEnabled(PublishedPage page) => page.Feature switch
    {
        "delivery" => deliveryEnabled,
        _ => true
    };

    internal static void VerifyDeployment(WebApplication app)
    {
        deliveryEnabled = app.Configuration.RequireValue<bool>("Delivery:Enabled");
        var operations = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .Select(endpoint => endpoint.Metadata.GetMetadata<Operation>()?.Id).ToHashSet();
        foreach (var page in Catalog.Pages.Where(IsEnabled))
            foreach (var id in page.ReadOperations.Concat(page.Actions.SelectMany(action => action.OperationIds)))
                if (!operations.Contains(id))
                    throw new InvalidDataException($"Unknown operation {id} on {page.Scope}/{page.Key}.");

        var root = app.Environment.WebRootPath;
        if (app.Environment.IsDevelopment() || !File.Exists(Path.Combine(root, "index.html"))) return;
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "console-pages.json")));
        if (manifest.RootElement.GetProperty("version").GetString() != Version)
            throw new InvalidDataException("Published console page catalog differs from the server build.");
    }

    public static PublishedPage? Get(string scope, string key) =>
        (scope == SharedScopes.Platform ? Platform : Tenant).GetValueOrDefault(key);

    public static bool CanOpenTenant(Access access, string key) =>
        Tenant.TryGetValue(key, out var page) && page.Policy switch
        {
            "@member" => true,
            "@owner" => access.Owner,
            "@assignment" => access.Owner,
            _ => page.Policy.Split('|').Any(resource => access.Can(resource))
        };

    public static bool CanOpenPlatform(string key, bool admin, bool docs) =>
        Platform.TryGetValue(key, out var page) && page.Policy switch
        {
            "@admin" => admin,
            "@docs" => docs,
            "@signed-in" or "@flags" => true,
            _ => false
        };
}
