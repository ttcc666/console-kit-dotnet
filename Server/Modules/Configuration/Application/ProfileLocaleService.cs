namespace ConsoleKit.Configuration;

internal sealed record ProfileLocale(string Locale, LocaleChoice[] Locales);

internal interface IProfileLocaleRepository
{
    string? Get(string account);
    void Save(string account, string locale);
}

internal sealed class ProfileLocaleService(IProfileLocaleRepository repository)
{
    internal ProfileLocale Get(string account)
        => new(repository.Get(account) ?? LocaleCatalog.DefaultLocale, LocaleCatalog.Locales);

    internal bool TrySet(string account, string? locale)
    {
        if (!LocaleCatalog.Contains(locale)) return false;
        repository.Save(account, locale!);
        return true;
    }
}
