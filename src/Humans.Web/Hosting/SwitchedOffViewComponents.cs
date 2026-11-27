using Humans.Base.Interfaces;
using Microsoft.AspNetCore.Mvc.ViewComponents;

namespace Humans.Web.Hosting;

/// <summary>
/// Renders nothing for a view component whose section, or section part, is switched off for the request
/// (<see cref="ISectionSwitches"/>), wherever a view invokes it: Users' email grid renders Google's
/// <c>&lt;vc:workspace-identity&gt;</c> by tag, which no contribution filter sees.
/// </summary>
internal sealed class SwitchedOffViewComponents(IViewComponentInvokerFactory inner) : IViewComponentInvokerFactory
{
    public IViewComponentInvoker CreateInstance(ViewComponentContext context) =>
        context.ViewContext.HttpContext.SwitchedOffSections().IsSwitchedOff(
            SectionSwitchboard.SwitchNameOf(context.ViewComponentDescriptor.TypeInfo.AsType()))
            ? RendersNothing.Instance
            : inner.CreateInstance(context);

    private sealed class RendersNothing : IViewComponentInvoker
    {
        public static readonly RendersNothing Instance = new();

        public Task InvokeAsync(ViewComponentContext context) => Task.CompletedTask;
    }

    /// <summary>Wraps MVC's own factory, whose type is internal to MVC; call after <c>AddControllersWithViews</c>.</summary>
    public static void Register(IServiceCollection services)
    {
        var mvc = services.Last(service => service.ServiceType == typeof(IViewComponentInvokerFactory));
        services.Remove(mvc);
        services.Add(ServiceDescriptor.Describe(
            typeof(IViewComponentInvokerFactory),
            provider => new SwitchedOffViewComponents(
                (IViewComponentInvokerFactory)ActivatorUtilities.CreateInstance(provider, mvc.ImplementationType!)),
            mvc.Lifetime));
    }
}
