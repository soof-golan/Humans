using Microsoft.AspNetCore.Mvc.Razor;

namespace Humans.Web.Hosting;

/// <summary>
/// <c>Branding:Views</c> names a deployment whose own copy of a page replaces the stock one:
/// <c>Views/Branding/{name}/{Controller}/{View}.cshtml</c> (or <c>…/Shared/{View}.cshtml</c>) in the Shell is found
/// before the section's view. A deployment adds a file instead of editing one, so the stock page merges untouched.
/// </summary>
internal static class DeploymentViews
{
    private const string Key = "Branding:Views";

    internal static IServiceCollection AddDeploymentViews(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration[Key] is not { Length: > 0 } name)
            return services;
        if (!name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            throw new InvalidOperationException($"{Key} must be letters, digits and hyphens; got '{name}'.");

        return services.Configure<RazorViewEngineOptions>(options =>
            options.ViewLocationExpanders.Insert(0, new Expander(name)));
    }

    internal sealed class Expander(string name) : IViewLocationExpander
    {
        // The name is fixed for the process, so it adds nothing to the view cache key.
        public void PopulateValues(ViewLocationExpanderContext context)
        {
        }

        public IEnumerable<string> ExpandViewLocations(
            ViewLocationExpanderContext context, IEnumerable<string> viewLocations) =>
            [$"/Views/Branding/{name}/{{1}}/{{0}}.cshtml", $"/Views/Branding/{name}/Shared/{{0}}.cshtml", .. viewLocations];
    }
}
