namespace Dragonfly.SiteAuditor;

using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;


public interface IBackofficeUserAccessor
{
    Task<ClaimsIdentity> GetBackofficeUserAsync();
}

public class BackofficeUserAccessor(IHttpContextAccessor httpContextAccessor) : IBackofficeUserAccessor
{
    /// <summary>
    /// Returns the backoffice user signed in to the current request, or an unauthenticated identity.
    /// This is the one place the reports decide who is signed in. The reports open as plain GET requests
    /// in a new tab, which carry no backoffice bearer token, so the user is read from the report cookie
    /// (see <see cref="ReportAuthentication"/>).
    /// </summary>
    public async Task<ClaimsIdentity> GetBackofficeUserAsync()
    {
        var httpContext = httpContextAccessor.HttpContext;

        if (httpContext == null)
            return new ClaimsIdentity();

        var result = await httpContext.AuthenticateAsync(ReportAuthentication.Scheme);

        return result.Principal?.Identity as ClaimsIdentity ?? new ClaimsIdentity();
    }
}

public class BackofficeUserAccessorComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.AddTransient<IBackofficeUserAccessor, BackofficeUserAccessor>();
    }
}
