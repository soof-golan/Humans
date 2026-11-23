using AwesomeAssertions;
using Humans.Testing;
using Humans.Web.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Humans.Web.Tests.Filters;

public class MagicLinkSignInAttributeTests
{
    [HumansFact]
    public void Refuses_magic_link_endpoints_when_pretix_signs_members_in()
    {
        var context = Run(pretixAuthority: "https://tickets.example");

        context.Result.Should().BeOfType<NotFoundResult>();
    }

    [HumansFact]
    public void Lets_magic_link_endpoints_through_without_pretix()
    {
        var context = Run(pretixAuthority: null);

        context.Result.Should().BeNull();
    }

    private static ResourceExecutingContext Run(string? pretixAuthority)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Authentication:Pretix:Authority", pretixAuthority)])
            .Build();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton<IConfiguration>(configuration)
                .BuildServiceProvider()
        };
        var context = new ResourceExecutingContext(
            new ActionContext(httpContext, new RouteData(), new ActionDescriptor()), [], []);

        new MagicLinkSignInAttribute().OnResourceExecuting(context);
        return context;
    }
}
