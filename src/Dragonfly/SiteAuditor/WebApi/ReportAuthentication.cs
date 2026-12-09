namespace Dragonfly.SiteAuditor;

using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenIddict.Server;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Security;
using Umbraco.Extensions;

using UmbConstants = Umbraco.Cms.Core.Constants;

/// <summary>
/// The cookie that tells the SiteAuditor reports who is signed in to the backoffice.
/// The backoffice authenticates its own API calls with bearer tokens, which a report opened in a new tab
/// does not send. So whenever Umbraco issues or refreshes a backoffice token, the same user is signed in to
/// this cookie, and it is cleared when the backoffice token is revoked (on log out).
/// The cookie is only sent to the report URLs.
/// </summary>
public static class ReportAuthentication
{
    public const string Scheme = "DragonflySiteAuditorReports";
    public const string CookieName = "DragonflySiteAuditorReports";

    /// <summary>
    /// Registers the report cookie authentication scheme.
    /// </summary>
    public static AuthenticationBuilder AddReportCookie(this AuthenticationBuilder authenticationBuilder)
        => authenticationBuilder.AddCookie(Scheme, options =>
        {
            options.Cookie.Name = CookieName;
            options.Cookie.Path = SiteAuditorApiConfig.ReportsBasePath;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.SlidingExpiration = true;
        });
}

/// <summary>
/// Keeps the report cookie in step with the backoffice sign-in, using the token events of Umbraco's OpenIddict server.
/// </summary>
public class ReportAuthenticationTokenEventsHandler :
    IOpenIddictServerHandler<OpenIddictServerEvents.GenerateTokenContext>,
    IOpenIddictServerHandler<OpenIddictServerEvents.ApplyRevocationResponseContext>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly TimeSpan _timeOut;
    private readonly string[] _claimTypes;

    public ReportAuthenticationTokenEventsHandler(
        IHttpContextAccessor httpContextAccessor,
        IOptions<GlobalSettings> globalSettings,
        IOptions<BackOfficeIdentityOptions> backOfficeIdentityOptions)
    {
        _httpContextAccessor = httpContextAccessor;
        _timeOut = globalSettings.Value.TimeOut;

        // The claims copied from the backoffice user into the report cookie
        _claimTypes =
        [
            backOfficeIdentityOptions.Value.ClaimsIdentity.UserIdClaimType,
            backOfficeIdentityOptions.Value.ClaimsIdentity.UserNameClaimType
        ];
    }

    // A backoffice access token was created or refreshed
    public async ValueTask HandleAsync(OpenIddictServerEvents.GenerateTokenContext context)
    {
        if (context.Principal?.Identity?.AuthenticationType != UmbConstants.Security.BackOfficeAuthenticationType)
        {
            return;
        }

        var principal = new ClaimsPrincipal(
            new ClaimsIdentity(
                context.Principal.Claims.Where(claim => _claimTypes.Contains(claim.Type)),
                ReportAuthentication.Scheme));

        await _httpContextAccessor
            .GetRequiredHttpContext()
            .SignInAsync(ReportAuthentication.Scheme, principal, GetAuthenticationProperties());
    }

    // A backoffice token was revoked
    public async ValueTask HandleAsync(OpenIddictServerEvents.ApplyRevocationResponseContext context)
        => await _httpContextAccessor
            .GetRequiredHttpContext()
            .SignOutAsync(ReportAuthentication.Scheme, GetAuthenticationProperties());

    private AuthenticationProperties GetAuthenticationProperties()
        => new()
        {
            IsPersistent = true,
            IssuedUtc = DateTimeOffset.UtcNow,
            ExpiresUtc = DateTimeOffset.UtcNow.Add(_timeOut)
        };
}

public class ReportAuthenticationComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.AddAuthentication().AddReportCookie();

        builder.Services.AddSingleton<ReportAuthenticationTokenEventsHandler>();

        builder.Services.Configure<OpenIddictServerOptions>(options =>
        {
            options.Handlers.Add(
                OpenIddictServerHandlerDescriptor
                    .CreateBuilder<OpenIddictServerEvents.GenerateTokenContext>()
                    .UseSingletonHandler<ReportAuthenticationTokenEventsHandler>()
                    .Build());

            options.Handlers.Add(
                OpenIddictServerHandlerDescriptor
                    .CreateBuilder<OpenIddictServerEvents.ApplyRevocationResponseContext>()
                    .UseSingletonHandler<ReportAuthenticationTokenEventsHandler>()
                    .Build());
        });
    }
}
