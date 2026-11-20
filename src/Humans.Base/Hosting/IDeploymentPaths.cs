using Microsoft.AspNetCore.Http;

namespace Humans.Base.Hosting;

/// <summary>
/// The deployment's own first path segments (<c>/Kieze</c> for <c>/Barrios</c>), a map laid over the unchanged
/// routes: no route is added, the canonical address keeps working, and only the first segment is ever touched.
/// See <c>docs/features/global/deployment-terminology.md</c>.
/// </summary>
public interface IDeploymentPaths
{
    /// <summary>True when nothing is mapped: every other member is then a no-op.</summary>
    bool IsEmpty { get; }

    /// <summary>
    /// A site-local URL with its canonical first segment replaced by the deployment's, query and fragment kept.
    /// Anything else (another host, a relative URL, an unmapped segment) comes back as the same instance.
    /// </summary>
    string ToDeployment(string url, PathString pathBase = default);

    /// <summary>The path the routes know, when <paramref name="path"/> starts with a deployment segment.</summary>
    bool TryToCanonical(PathString path, out PathString canonical);

    /// <summary>
    /// Why entries of <paramref name="paths"/> (canonical segment to deployment segment) cannot be used, one message
    /// each; empty when all can. An entry with a problem is never applied, whatever stored it.
    /// </summary>
    IReadOnlyList<string> Problems(IReadOnlyDictionary<string, string> paths);
}
