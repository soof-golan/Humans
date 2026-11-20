using System.Globalization;
using System.Text.RegularExpressions;
using Humans.Base.Interfaces;

namespace Humans.Web.Middleware;

/// <summary>
/// The origins sections ask to embed (<see cref="ISectionFrameSources"/>), cleaned for use in a response header.
/// </summary>
public static partial class FrameOrigins
{
    /// <summary>Distinct <c>https://host[:port]</c> origins; empty when no section embeds anything.</summary>
    public static IReadOnlyList<string> Resolve(IServiceProvider services) =>
        services.GetServices<ISectionFrameSources>()
            .SelectMany(contributor => contributor.FrameSources(services))
            .Select(ToOrigin)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Geolocation stays off for Humans itself and is delegated only to embedded origins: an iframe's
    /// <c>allow="geolocation"</c> does nothing unless this header lists its origin.
    /// </summary>
    public static string PermissionsPolicy(IServiceProvider services) =>
        $"geolocation=({string.Join(' ', Resolve(services).Select(origin => $"\"{origin}\""))}), microphone=(), camera=(self)";

    /// <summary>
    /// Rebuilt from the parsed host and port rather than trimmed from the input, so no path, credentials, whitespace
    /// or separator from a stored address can reach a header. Null for anything that is not an https address.
    /// </summary>
    public static string? ToOrigin(string? address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
            || !HostName().IsMatch(uri.IdnHost))
        {
            return null;
        }

        return uri.IsDefaultPort
            ? $"https://{uri.IdnHost}"
            : string.Create(CultureInfo.InvariantCulture, $"https://{uri.IdnHost}:{uri.Port}");
    }

    [GeneratedRegex(@"\A[a-z0-9]([a-z0-9.-]*[a-z0-9])?\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex HostName();
}
