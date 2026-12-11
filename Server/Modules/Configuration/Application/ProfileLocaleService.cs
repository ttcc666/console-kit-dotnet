namespace ConsoleKit.Configuration;

internal sealed record ProfileLocale(string Locale, LocaleChoice[] Locales, bool IsExplicit);

internal interface IProfileLocaleRepository
{
    string? Get(string account);
    void Save(string account, string locale);
}

internal sealed class ProfileLocaleService(IProfileLocaleRepository repository)
{
    internal ProfileLocale Get(string account)
    {
        var saved = repository.Get(account);
        return new(saved ?? LocaleCatalog.DefaultLocale, LocaleCatalog.Locales, saved is not null);
    }

    internal bool TrySet(string account, string? locale)
    {
        if (!LocaleCatalog.Contains(locale)) return false;
        repository.Save(account, locale!);
        return true;
    }
}
