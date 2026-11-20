using System.Globalization;
using Humans.Base.Interfaces;
using Microsoft.Extensions.Localization;

namespace Humans.Web.Localization;

/// <summary>
/// Wraps the stock factory so every localized string (<c>IStringLocalizer&lt;T&gt;</c>, <c>IHtmlLocalizer</c>,
/// <c>IViewLocalizer</c>, DataAnnotations: all of them create their localizer here) passes through the deployment's
/// <see cref="Terminology"/>.
/// </summary>
internal sealed class TerminologyStringLocalizerFactory(IStringLocalizerFactory inner, Terminology terminology)
    : IStringLocalizerFactory
{
    public IStringLocalizer Create(Type resourceSource) =>
        new TerminologyStringLocalizer(inner.Create(resourceSource), resourceSource.Name, terminology);

    public IStringLocalizer Create(string baseName, string location) =>
        new TerminologyStringLocalizer(
            inner.Create(baseName, location), baseName[(baseName.LastIndexOf('.') + 1)..], terminology);
}

internal sealed class TerminologyStringLocalizer(IStringLocalizer inner, string resourceSet, Terminology terminology)
    : IStringLocalizer
{
    public LocalizedString this[string name] =>
        terminology.For(CultureInfo.CurrentUICulture) is { } terms ? Resolve(terms, inner[name]) : inner[name];

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            if (terminology.For(CultureInfo.CurrentUICulture) is not { } terms)
            {
                return inner[name, arguments];
            }

            // Replace in the unformatted resource, then format as the stock localizer does: the arguments (names,
            // titles people typed) are never rewritten, and the cache stays bounded by the resource set.
            var resolved = Resolve(terms, inner[name]);
            return new LocalizedString(
                name,
                string.Format(CultureInfo.CurrentCulture, resolved.Value, arguments),
                resolved.ResourceNotFound,
                resolved.SearchedLocation);
        }
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
    {
        var all = inner.GetAllStrings(includeParentCultures);
        return terminology.For(CultureInfo.CurrentUICulture) is { } terms ? all.Select(s => Resolve(terms, s)) : all;
    }

    private LocalizedString Resolve(CultureTerms terms, LocalizedString stock)
    {
        if (terms.Override(resourceSet, stock.Name) is { } text)
        {
            return new LocalizedString(stock.Name, text, resourceNotFound: false, stock.SearchedLocation);
        }

        // A missing key renders as its own name; rewriting that would hide the gap.
        if (stock.ResourceNotFound)
        {
            return stock;
        }

        var replaced = terms.Replace(stock.Value);
        return ReferenceEquals(replaced, stock.Value)
            ? stock
            : new LocalizedString(stock.Name, replaced, resourceNotFound: false, stock.SearchedLocation);
    }
}

internal static class TerminologyServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ITerminology"/>, and the decorating localizer factory only when a terminology loaded:
    /// unconfigured, the stock factory stays as <c>AddLocalization</c> registered it.
    /// </summary>
    /// <returns>A message to log when the configured name was ignored, else null.</returns>
    internal static string? AddTerminology(
        this IServiceCollection services, IConfiguration configuration, string contentRootPath)
    {
        var load = Terminology.Load(
            Path.Combine(contentRootPath, "Terminology"), configuration[Terminology.ConfigurationKey]);

        services.AddSingleton<ITerminology>(load.Terminology);
        if (!load.Terminology.IsEmpty)
        {
            services.AddSingleton<ResourceManagerStringLocalizerFactory>();
            services.AddSingleton<IStringLocalizerFactory>(sp => new TerminologyStringLocalizerFactory(
                sp.GetRequiredService<ResourceManagerStringLocalizerFactory>(), load.Terminology));
        }

        return load.Problem;
    }
}
