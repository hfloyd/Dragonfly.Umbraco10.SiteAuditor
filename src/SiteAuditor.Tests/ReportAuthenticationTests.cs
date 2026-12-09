using System.Security.Claims;
using Dragonfly.SiteAuditor;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace SiteAuditor.Tests;

/// <summary>
/// The reports open as plain GET requests in a new tab, so they must recognise the signed-in user
/// from the report cookie alone, with no backoffice bearer token on the request.
/// </summary>
public class ReportAuthenticationTests
{
	private const string ReportUrlPath = "/umbraco/backoffice/Dragonfly/SiteAuditor/GetAllContentAsHtmlTable";
	private const string TokenUrlPath = "/umbraco/management/api/v1/security/back-office/token";

	// Each request gets its own DI scope, as in a running site: authentication handlers are scoped to a request.
	private static IServiceProvider Services()
	{
		var services = new ServiceCollection();
		services.AddLogging();
		services.AddDataProtection().UseEphemeralDataProtectionProvider();
		services.AddAuthentication().AddReportCookie();
		return services.BuildServiceProvider();
	}

	private static async Task<string> SignInAndGetSetCookieHeader(IServiceProvider services, string userName)
	{
		var tokenRequest = new DefaultHttpContext { RequestServices = services.CreateScope().ServiceProvider };
		tokenRequest.Request.Path = TokenUrlPath;

		var principal = new ClaimsPrincipal(new ClaimsIdentity(
			new[] { new Claim(ClaimTypes.Name, userName) },
			ReportAuthentication.Scheme));

		await tokenRequest.SignInAsync(ReportAuthentication.Scheme, principal);

		return tokenRequest.Response.Headers.SetCookie.ToString();
	}

	private static Task<ClaimsIdentity> GetUserForReportRequest(IServiceProvider services, string? cookieHeader)
	{
		var reportRequest = new DefaultHttpContext { RequestServices = services.CreateScope().ServiceProvider };
		reportRequest.Request.Path = ReportUrlPath;
		if (cookieHeader != null)
		{
			reportRequest.Request.Headers.Cookie = cookieHeader;
		}

		var accessor = new BackofficeUserAccessor(new HttpContextAccessor { HttpContext = reportRequest });
		return accessor.GetBackofficeUserAsync();
	}

	[Fact]
	public async Task ReportRequest_WithReportCookie_IsSignedIn()
	{
		var services = Services();
		var setCookie = await SignInAndGetSetCookieHeader(services, "heather");
		var cookie = setCookie.Split(';')[0];

		var user = await GetUserForReportRequest(services, cookie);

		Assert.True(user.IsAuthenticated);
		Assert.Equal("heather", user.Name);
	}

	[Fact]
	public async Task ReportRequest_WithoutReportCookie_IsNotSignedIn()
	{
		var user = await GetUserForReportRequest(Services(), "UMB_UCONTEXT=expired");

		Assert.False(user.IsAuthenticated);
	}

	[Fact]
	public async Task ReportCookie_IsOnlySentToReportUrls()
	{
		var setCookie = await SignInAndGetSetCookieHeader(Services(), "heather");

		Assert.StartsWith(ReportAuthentication.CookieName + "=", setCookie);
		Assert.Contains("path=/umbraco/backoffice/Dragonfly;", setCookie, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
	}
}
