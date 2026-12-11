using System.Security.Claims;
using ConsoleKit.Hosting;
using static ConsoleKit.Hosting.RequestJson;

namespace ConsoleKit.Configuration;

internal static class ProfileLocaleEndpoints
{
    internal sealed record LocaleInput(string? Locale);

    internal static void Map(WebApplication app)
    {
        var preferences = app.MapGroup("/api/profile").RequireAuthorization();
        preferences.MapGet("/locale", (HttpContext request, ProfileLocaleService locales) =>
        {
            var account = request.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            return Results.Ok(locales.Get(account));
        }).WithMetadata(ConfigurationSpecs.GetProfileLocale);

        preferences.MapPut("/locale", (HttpContext request, LocaleInput input, ProfileLocaleService locales) =>
        {
            var account = request.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            return locales.TrySet(account, input.Locale)
                ? Results.Ok(new { locale = input.Locale })
                : Bad("不支持此语言。", "locale_unsupported");
        }).WithMetadata(ConfigurationSpecs.SetProfileLocale);
    }
}
