using Microsoft.AspNetCore.Mvc.Razor;
using Umbraco.Cms.Api.Common.OpenApi;
using Umbraco.Cms.Api.Management.OpenApi;

#pragma warning disable 1591

namespace Dragonfly.SiteAuditor;

using Dragonfly.NetHelperServices;
using Dragonfly.SiteAuditor.Services;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;

public class SetupComposer : IComposer
{
	public void Compose(IUmbracoBuilder umbBuilder)
	{
		umbBuilder.Services.AddMvcCore().AddRazorViewEngine();
		umbBuilder.Services.AddControllersWithViews();
		umbBuilder.Services.AddRazorPages();

		umbBuilder.Services.AddSingleton<IViewRenderService, Dragonfly.NetHelperServices.ViewRenderService>();
		umbBuilder.Services.AddSingleton<Dragonfly.NetHelperServices.FileHelperService>();

		umbBuilder.Services.AddScoped<Dragonfly.SiteAuditor.Services.SiteAuditorService>();
		umbBuilder.Services.AddScoped<Dragonfly.SiteAuditor.Services.AuditorInfoService>();
		umbBuilder.Services.AddScoped<SiteAuditorApiContentService>();

		// Related documentation:
		// https://docs.umbraco.com/umbraco-cms/tutorials/creating-a-backoffice-api
		// https://docs.umbraco.com/umbraco-cms/tutorials/creating-a-backoffice-api/versioning-your-api
		// https://docs.umbraco.com/umbraco-cms/tutorials/creating-a-backoffice-api/access-policies

		// Add in a new OpenAPI document solely for our own package that can be browsed via the backoffice OpenAPI UI
		// Along with having a generated OpenAPI JSON file (/umbraco/openapi/dragonflysiteauditorui.json)
		// that we can use to auto generate a TypeScript client.
		// WithBackOfficeAuthentication enables Umbraco authentication for the document.
		umbBuilder.AddBackOfficeOpenApiDocument(SiteAuditorApiConfig.BackofficeUIApiName, doc => doc
			.WithTitle("Dragonfly SiteAuditor Backoffice API")
			.WithBackOfficeAuthentication()
			.ConfigureOpenApiOptions(SiteAuditorOpenApiOperationIds.UseActionNames));

		umbBuilder.Services.Configure<RazorViewEngineOptions>(options =>
		{
			options.ViewLocationFormats.Add("~/App_Plugins/Dragonfly.SiteAuditor/RazorViews/{0}.cshtml");
			options.ViewLocationFormats.Add("/App_Plugins/Dragonfly.SiteAuditor/RazorViews/{0}.cshtml");
			options.ViewLocationFormats.Add("App_Plugins/Dragonfly.SiteAuditor/RazorViews/{0}.cshtml");
		});

	}

}


