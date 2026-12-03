using System.Security.Claims;
using Humans.Base.Configuration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc;
using Humans.Web.Filters;

namespace Humans.Web.Extensions;

/// <summary>
/// Sign-in through a pretix organizer's customer accounts (pretix acts as the OpenID Connect provider). Registered
/// only when <c>Authentication:Pretix:Authority</c> is set, so a deployment without pretix is unaffected.
/// </summary>
public static class PretixSignInExtensions
{
    /// <summary>The scheme name, which is also the provider name stored on the user's external login.</summary>
    public const string Scheme = "Pretix";

    private const string AuthorityKey = "Authentication:Pretix:Authority";
    private const string DisplayNameKey = "Authentication:Pretix:DisplayName";

    /// <summary>
    /// Email sign-in links are offered only without pretix: with it, the ticket shop account is the one way in.
    /// The login page reads this; <see cref="Filters.SignInLinksOffFilter"/> refuses the endpoints.
    /// </summary>
    public static bool IsSignInLinkEnabled(this IConfiguration configuration) =>
        string.IsNullOrEmpty(configuration[AuthorityKey]);

    /// <summary>
    /// The first word of the pretix account's name. It becomes a new member's public burner name, and the account
    /// often holds a legal name, so a surname never gets through. Null when blank or an email address.
    /// </summary>
    internal static string? PublicName(string? accountName) =>
        accountName?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is [var first, ..]
        && !first.Contains('@', StringComparison.Ordinal)
            ? first
            : null;

    /// <summary>
    /// Kiez Burn fork: chained after upstream's <see cref="SignInProviderExtensions.AddSignInProviders"/>, which
    /// lists every registered scheme on the login page, so pretix needs no view change of its own.
    /// </summary>
    internal static AuthenticationBuilder AddPretixSignIn(
        this AuthenticationBuilder authentication,
        IConfiguration configuration,
        ConfigurationRegistry configRegistry)
    {
        var authority = configuration.GetOptionalSetting(configRegistry, AuthorityKey, "Authentication");
        var displayName = configuration.GetOptionalSetting(configRegistry, DisplayNameKey, "Authentication");
        if (string.IsNullOrEmpty(authority))
            return authentication;

        authentication.Services.Configure<MvcOptions>(options =>
        {
            options.Filters.Add<SignInLinksOffFilter>();
            options.Filters.Add<PretixOnlySignInFilter>();
            options.Filters.Add(new PretixSignOutFilter(authority));
        });

        var clientId = configuration.GetRequiredSetting(
            configRegistry, "Authentication:Pretix:ClientId", "Authentication", isSensitive: true);
        var clientSecret = configuration.GetRequiredSetting(
            configRegistry, "Authentication:Pretix:ClientSecret", "Authentication", isSensitive: true);
        if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            throw new InvalidOperationException("Pretix sign-in needs Authentication:Pretix:ClientId and ClientSecret.");

        return authentication.AddOpenIdConnect(Scheme, string.IsNullOrEmpty(displayName) ? "pretix" : displayName, options =>
        {
            options.Authority = authority;
            options.ClientId = clientId;
            options.ClientSecret = clientSecret;
            options.ResponseType = "code";
            // pretix offers query and fragment only; the handler's default is form_post.
            options.ResponseMode = "query";
            options.CallbackPath = "/signin-pretix";
            options.Scope.Clear();
            options.Scope.Add("openid");
            options.Scope.Add("profile");
            options.Scope.Add("email");
            options.SaveTokens = false;
            options.GetClaimsFromUserInfoEndpoint = true;
            // AccountController reads these claim types whatever the provider.
            options.ClaimActions.MapUniqueJsonKey(ClaimTypes.NameIdentifier, "sub");
            options.ClaimActions.MapUniqueJsonKey(ClaimTypes.Email, "email");
            options.ClaimActions.MapCustomJson(ClaimTypes.Name, user =>
                user.TryGetProperty("name", out var name) ? PublicName(name.GetString()) : null);
            options.ClaimActions.MapUniqueJsonKey("email_verified", "email_verified", "boolean");
            options.Events = new OpenIdConnectEvents
            {
                OnRemoteFailure = context =>
                {
                    var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                        .CreateLogger("PretixSignIn");
                    var clientIp = context.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                    if (context.Failure is not OperationCanceledException)
                    {
                        logger.LogWarning(
                            context.Failure, "Pretix sign-in failed from {ClientIp}: {Error}",
                            clientIp, context.Failure?.Message);
                    }

                    context.Response.Redirect("/Account/Login?error=sign-in-failed");
                    context.HandleResponse();
                    return Task.CompletedTask;
                }
            };
        });
    }
}
