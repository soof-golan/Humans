using System.Text.RegularExpressions;
using Humans.Base.Hosting;
using Humans.Web.Localization;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Humans.Web.Hosting;

/// <summary>
/// The rules a path mapping must keep, whoever wrote it (the shipped file, a stored edit, a hand-edited row).
/// </summary>
internal static partial class PathRules
{
    /// <summary>
    /// Never renamed and never a target: static roots, endpoints outside MVC, and the pages an admin needs to undo a
    /// bad map (sign-in and Settings itself).
    /// </summary>
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "css", "js", "img", "lib", "data", "_content", "_framework", "api", "health", "metrics", "hangfire",
        "Account", "Settings", "Home", "Admin", "dev", "demo",
    };

    /// <summary>
    /// Canonical segments that are one page set under two names, so they may share a deployment segment. The one
    /// alias upstream sanctions (memory/product/no-url-aliases.md).
    /// </summary>
    private static readonly string[][] SamePages = [["Barrios", "Camps"]];

    /// <summary>The problem with each entry that has one, by its canonical segment.</summary>
    public static Dictionary<string, string> Problems(
        IReadOnlyDictionary<string, string> paths, IReadOnlySet<string> routeSegments, IReadOnlySet<string> staticRoots)
    {
        var problems = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (canonical, target) in paths)
        {
            var problem =
                IsReserved(canonical, staticRoots) ? $"/{canonical} cannot be renamed."
                : !routeSegments.Contains(canonical) ? $"/{canonical} is not where any page lives."
                : !Segment().IsMatch(target) ? $"\"{target}\" must be 1 to 40 letters, digits or hyphens."
                : string.Equals(canonical, target, StringComparison.OrdinalIgnoreCase) ? null
                : IsReserved(target, staticRoots) ? $"/{target} is reserved."
                : routeSegments.Contains(target) ? $"/{target} is already the address of other pages."
                : paths.FirstOrDefault(other =>
                        string.Equals(other.Value, target, StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(other.Key, canonical, StringComparison.OrdinalIgnoreCase)
                        && !AreSamePages(other.Key, canonical)).Key is { } clash
                    ? $"/{target} cannot stand for both /{canonical} and /{clash}."
                    : null;

            if (problem is not null)
                problems[canonical] = $"/{canonical} → /{target}: {problem}";
        }

        return problems;
    }

    private static bool IsReserved(string segment, IReadOnlySet<string> staticRoots) =>
        Reserved.Contains(segment) || staticRoots.Contains(segment)
        || segment.StartsWith("signin-", StringComparison.OrdinalIgnoreCase)
        || segment.StartsWith("signout-", StringComparison.OrdinalIgnoreCase);

    private static bool AreSamePages(string one, string other) => SamePages.Any(set =>
        set.Contains(one, StringComparer.OrdinalIgnoreCase) && set.Contains(other, StringComparer.OrdinalIgnoreCase));

    [GeneratedRegex("^[A-Za-z0-9-]{1,40}$", RegexOptions.None, 100)]
    private static partial Regex Segment();
}

/// <summary>
/// The path map in effect: the terminology's <c>paths</c> that pass <see cref="PathRules"/> against the app's real
/// routes. Rebuilt when the terminology changes; an entry with a problem is logged and left out.
/// </summary>
internal sealed class DeploymentPaths(
    Terminology terminology,
    EndpointDataSource endpoints,
    IWebHostEnvironment environment,
    ILogger<DeploymentPaths> logger) : IDeploymentPaths
{
    private static readonly IReadOnlyDictionary<string, string> None =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private volatile Table? _table;

    public bool IsEmpty => terminology.Paths.Count == 0 || Current.Outbound.Count == 0;

    public string ToDeployment(string url, PathString pathBase = default)
    {
        if (IsEmpty || url.Length < 2 || url[0] != '/' || url[1] == '/' || url[1] == '\\')
            return url;

        // The first segment sits after the path base, when the URL carries one.
        var start = 1;
        if (pathBase.HasValue
            && url.StartsWith(pathBase.Value, StringComparison.OrdinalIgnoreCase)
            && url.Length > pathBase.Value.Length && url[pathBase.Value.Length] == '/')
        {
            start = pathBase.Value.Length + 1;
        }

        var end = url.AsSpan(start).IndexOfAny('/', '?', '#');
        var segment = end < 0 ? url[start..] : url.Substring(start, end);
        return Current.Outbound.TryGetValue(segment, out var target)
            ? string.Concat(url.AsSpan(0, start), target, url.AsSpan(start + segment.Length))
            : url;
    }

    public bool TryToCanonical(PathString path, out PathString canonical)
    {
        canonical = path;
        if (IsEmpty || path.Value is not { Length: > 1 } value)
            return false;

        var end = value.AsSpan(1).IndexOf('/');
        var segment = end < 0 ? value[1..] : value.Substring(1, end);
        if (!Current.Inbound.TryGetValue(segment, out var known))
            return false;

        canonical = new PathString(string.Concat("/", known, value.AsSpan(1 + segment.Length)));
        return true;
    }

    public IReadOnlyList<string> Problems(IReadOnlyDictionary<string, string> paths) =>
        [.. PathRules.Problems(paths, RouteSegments(), StaticRoots()).Values.Order(StringComparer.Ordinal)];

    private Table Current
    {
        get
        {
            var source = terminology.Paths;
            var table = _table;
            if (table is not null && ReferenceEquals(table.Source, source))
                return table;

            // Before the endpoints are mapped there is nothing to check a mapping against; do not keep that answer.
            var routes = RouteSegments();
            if (routes.Count == 0)
                return new Table(source, None, None);

            var problems = PathRules.Problems(source, routes, StaticRoots());
            foreach (var problem in problems.Values)
                logger.LogWarning("Terminology path ignored: {Problem}", problem);

            var outbound = source
                .Where(p => !problems.ContainsKey(p.Key) && !string.Equals(p.Key, p.Value, StringComparison.OrdinalIgnoreCase))
                .ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
            // Two names for one page set share a segment; either canonical one routes to the same pages.
            var inbound = outbound
                .GroupBy(p => p.Value, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Select(p => p.Key).Order(StringComparer.Ordinal).First(), StringComparer.OrdinalIgnoreCase);

            _table = table = new Table(source, outbound, inbound);
            return table;
        }
    }

    private HashSet<string> RouteSegments()
    {
        var segments = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pattern in endpoints.Endpoints.OfType<RouteEndpoint>().Select(e => e.RoutePattern))
        {
            if (pattern.PathSegments.Count == 0 || pattern.PathSegments[0] is not { IsSimple: true } first)
                continue;

            var segment = first.Parts[0] switch
            {
                RoutePatternLiteralPart literal => literal.Content,
                // A conventional route keeps {controller} as a parameter and names it in RequiredValues.
                RoutePatternParameterPart parameter
                    when pattern.RequiredValues.TryGetValue(parameter.Name, out var required) => required as string,
                _ => null,
            };
            if (!string.IsNullOrEmpty(segment))
                segments.Add(segment);
        }

        return segments;
    }

    private HashSet<string> StaticRoots() =>
        environment.WebRootFileProvider.GetDirectoryContents("")
            .Select(entry => entry.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private sealed record Table(
        IReadOnlyDictionary<string, string> Source,
        IReadOnlyDictionary<string, string> Outbound,
        IReadOnlyDictionary<string, string> Inbound);
}

/// <summary>
/// Sends every generated URL (<c>Url.Action</c>, the <c>asp-*</c> tag helpers, <c>RedirectToAction</c>) out with the
/// deployment's first segment. The routes it generates from are untouched.
/// </summary>
internal sealed class DeploymentPathLinkGenerator(LinkGenerator inner, IDeploymentPaths paths) : LinkGenerator
{
    public override string? GetPathByAddress<TAddress>(
        HttpContext httpContext, TAddress address, RouteValueDictionary values,
        RouteValueDictionary? ambientValues = null, PathString? pathBase = null,
        FragmentString fragment = default, LinkOptions? options = null) =>
        Path(
            inner.GetPathByAddress(httpContext, address, values, ambientValues, pathBase, fragment, options),
            pathBase ?? httpContext.Request.PathBase);

    public override string? GetPathByAddress<TAddress>(
        TAddress address, RouteValueDictionary values, PathString pathBase = default,
        FragmentString fragment = default, LinkOptions? options = null) =>
        Path(inner.GetPathByAddress(address, values, pathBase, fragment, options), pathBase);

    public override string? GetUriByAddress<TAddress>(
        HttpContext httpContext, TAddress address, RouteValueDictionary values,
        RouteValueDictionary? ambientValues = null, string? scheme = null, HostString? host = null,
        PathString? pathBase = null, FragmentString fragment = default, LinkOptions? options = null) =>
        Uri(
            inner.GetUriByAddress(httpContext, address, values, ambientValues, scheme, host, pathBase, fragment, options),
            pathBase ?? httpContext.Request.PathBase);

    public override string? GetUriByAddress<TAddress>(
        TAddress address, RouteValueDictionary values, string scheme, HostString host, PathString pathBase = default,
        FragmentString fragment = default, LinkOptions? options = null) =>
        Uri(inner.GetUriByAddress(address, values, scheme, host, pathBase, fragment, options), pathBase);

    private string? Path(string? path, PathString pathBase) =>
        path is null || paths.IsEmpty ? path : paths.ToDeployment(path, pathBase);

    private string? Uri(string? uri, PathString pathBase)
    {
        if (uri is null || paths.IsEmpty)
            return uri;

        var authority = uri.IndexOf("://", StringComparison.Ordinal);
        var path = authority < 0 ? -1 : uri.IndexOf('/', authority + 3);
        return path < 0 ? uri : string.Concat(uri.AsSpan(0, path), paths.ToDeployment(uri[path..], pathBase));
    }
}

/// <summary>
/// Ahead of routing: a request for a deployment segment is rewritten to the canonical one the routes know. A GET
/// for the canonical segment is redirected to the deployment one, so the address bar shows the deployment's word;
/// posts and other methods to it are served as they are.
/// </summary>
internal sealed class DeploymentPathMiddleware(RequestDelegate next, IDeploymentPaths paths)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (paths.IsEmpty)
            return next(context);

        var request = context.Request;
        if (paths.TryToCanonical(request.Path, out var canonical))
        {
            request.Path = canonical;
        }
        else if ((HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
                 && request.Path.Value is { } path
                 && paths.ToDeployment(path) is var mapped
                 && !ReferenceEquals(mapped, path))
        {
            // Temporary: the map is editable, so a browser must not remember the answer.
            context.Response.Redirect(request.PathBase + new PathString(mapped) + request.QueryString);
            return Task.CompletedTask;
        }

        return next(context);
    }
}

internal static class DeploymentPathExtensions
{
    /// <summary>
    /// Registers the path map and wraps the routing's <see cref="LinkGenerator"/> with it. After
    /// <c>AddTerminology</c>; the host's routing services must already be registered.
    /// </summary>
    internal static IServiceCollection AddDeploymentPaths(this IServiceCollection services)
    {
        services.AddSingleton<DeploymentPaths>();
        services.AddSingleton<IDeploymentPaths>(sp => sp.GetRequiredService<DeploymentPaths>());

        var stock = services.Last(d => d.ServiceType == typeof(LinkGenerator) && !d.IsKeyedService);
        services.Remove(stock);
        services.AddKeyedSingleton(typeof(LinkGenerator), nameof(DeploymentPathLinkGenerator), stock.ImplementationType!);
        services.AddSingleton<LinkGenerator>(sp => new DeploymentPathLinkGenerator(
            sp.GetRequiredKeyedService<LinkGenerator>(nameof(DeploymentPathLinkGenerator)),
            sp.GetRequiredService<IDeploymentPaths>()));

        return services;
    }
}
