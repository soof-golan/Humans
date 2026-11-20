using System.Globalization;
using Humans.Base.Interfaces;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;

namespace Humans.Web.Localization;

/// <summary>
/// Wraps the stock factory so every plain localized string (<c>IStringLocalizer&lt;T&gt;</c>, DataAnnotations) passes
/// through the deployment's <see cref="Terminology"/>. Its words are spliced in as written: Razor encodes the result.
/// </summary>
internal sealed class TerminologyStringLocalizerFactory(IStringLocalizerFactory inner, Terminology terminology)
    : IStringLocalizerFactory
{
    public IStringLocalizer Create(Type resourceSource) =>
        new TerminologyStringLocalizer(inner.Create(resourceSource), resourceSource.Name, terminology, html: false);

    public IStringLocalizer Create(string baseName, string location) =>
        new TerminologyStringLocalizer(
            inner.Create(baseName, location), baseName[(baseName.LastIndexOf('.') + 1)..], terminology, html: false);
}

/// <summary>
/// <c>IHtmlLocalizer</c> and <c>IViewLocalizer</c> emit the resource text as trusted HTML, and the terminology's words
/// are not trusted HTML. This factory hands them a localizer over the stock one (never over the decorated one, so no
/// string passes the terminology twice) that splices every word in HTML-encoded.
/// </summary>
internal sealed class TerminologyHtmlLocalizerFactory(IStringLocalizerFactory stock, Terminology terminology)
    : IHtmlLocalizerFactory
{
    public IHtmlLocalizer Create(Type resourceSource) => new HtmlLocalizer(
        new TerminologyStringLocalizer(stock.Create(resourceSource), resourceSource.Name, terminology, html: true));

    public IHtmlLocalizer Create(string baseName, string location) => new HtmlLocalizer(
        new TerminologyStringLocalizer(
            stock.Create(baseName, location), baseName[(baseName.LastIndexOf('.') + 1)..], terminology, html: true));
}

internal sealed class TerminologyStringLocalizer(
    IStringLocalizer inner, string resourceSet, Terminology terminology, bool html) : IStringLocalizer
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
        // The *Emails classes read their HTML bodies through the plain localizer, and some fragments (a greeting, an
        // intro line) carry no markup to give that away. The key says so: "<Section>_Email_<Name>_<Part>".
        var asHtml = html || (stock.Name.Contains("_Email_", StringComparison.Ordinal)
            && !stock.Name.Contains("_Subject", StringComparison.Ordinal));

        if (terms.Override(resourceSet, stock.Name, stock.Value, asHtml) is { } text)
        {
            return new LocalizedString(stock.Name, text, resourceNotFound: false, stock.SearchedLocation);
        }

        // A missing key renders as its own name; rewriting that would hide the gap.
        if (stock.ResourceNotFound)
        {
            return stock;
        }

        var replaced = terms.Replace(stock.Value, asHtml);
        return ReferenceEquals(replaced, stock.Value)
            ? stock
            : new LocalizedString(stock.Name, replaced, resourceNotFound: false, stock.SearchedLocation);
    }
}

internal static class TerminologyServiceCollectionExtensions
{
    /// <summary>
    /// Registers the terminology and the decorating localizer factories. The decorators are always there, because
    /// edits can arrive at runtime; with no words in effect each lookup costs one empty check before the stock
    /// localizer.
    /// </summary>
    /// <returns>A message to log when the configured name was ignored, else null.</returns>
    internal static string? AddTerminology(
        this IServiceCollection services, IConfiguration configuration, string contentRootPath)
    {
        var load = Terminology.Load(
            Path.Combine(contentRootPath, "Terminology"), configuration[Terminology.ConfigurationKey]);

        services.AddSingleton<ResourceManagerStringLocalizerFactory>();
        services.AddSingleton(sp => new Terminology(
            load.Words, sp.GetRequiredService<ResourceManagerStringLocalizerFactory>()));
        services.AddSingleton<ITerminology>(sp => sp.GetRequiredService<Terminology>());
        services.AddSingleton<ITerminologyEdits>(sp => sp.GetRequiredService<Terminology>());
        services.AddSingleton<IStringLocalizerFactory>(sp => new TerminologyStringLocalizerFactory(
            sp.GetRequiredService<ResourceManagerStringLocalizerFactory>(), sp.GetRequiredService<Terminology>()));
        // Ahead of AddViewLocalization, whose TryAdd then leaves this one in place.
        services.AddSingleton<IHtmlLocalizerFactory>(sp => new TerminologyHtmlLocalizerFactory(
            sp.GetRequiredService<ResourceManagerStringLocalizerFactory>(), sp.GetRequiredService<Terminology>()));

        return load.Problem;
    }
}
