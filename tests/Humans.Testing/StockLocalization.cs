using Humans.Base.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Humans.Testing;

/// <summary>
/// The resx texts as a stock deployment shows them. A text may name a concept instead of spelling it
/// (<c>{term:guide-entry}</c>, see <see cref="NamedTerms"/>); the Shell's localizer factory gives it the word, and a
/// bare <c>ResourceManagerStringLocalizerFactory</c> does not, so its <c>string.Format</c> throws on the token. A
/// section test that reads such a text uses this in its place.
/// </summary>
public static class StockLocalization
{
    public static IStringLocalizerFactory Factory() => new StockFactory(
        new ResourceManagerStringLocalizerFactory(Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance));

    public static IStringLocalizer<T> For<T>() => new StringLocalizer<T>(Factory());

    /// <summary>After <c>AddLocalization()</c>: every localizer the host hands out resolves named terms to stock.</summary>
    public static IServiceCollection AddStockNamedTerms(this IServiceCollection services)
    {
        services.AddSingleton<ResourceManagerStringLocalizerFactory>();
        return services.AddSingleton<IStringLocalizerFactory>(
            provider => new StockFactory(provider.GetRequiredService<ResourceManagerStringLocalizerFactory>()));
    }

    private sealed class StockFactory(IStringLocalizerFactory inner) : IStringLocalizerFactory
    {
        public IStringLocalizer Create(Type resourceSource) => new StockLocalizer(inner.Create(resourceSource));

        public IStringLocalizer Create(string baseName, string location) => new StockLocalizer(inner.Create(baseName, location));
    }

    private sealed class StockLocalizer(IStringLocalizer inner) : IStringLocalizer
    {
        public LocalizedString this[string name] => Resolve(inner[name]);

        public LocalizedString this[string name, params object[] arguments]
        {
            get
            {
                var text = Resolve(inner[name]);
                return new LocalizedString(
                    name, string.Format(System.Globalization.CultureInfo.CurrentCulture, text.Value, arguments),
                    text.ResourceNotFound, text.SearchedLocation);
            }
        }

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) =>
            inner.GetAllStrings(includeParentCultures).Select(Resolve);

        private static LocalizedString Resolve(LocalizedString text) =>
            NamedTerms.HasToken(text.Value)
                ? new LocalizedString(text.Name, NamedTerms.Resolve(text.Value), text.ResourceNotFound, text.SearchedLocation)
                : text;
    }
}
