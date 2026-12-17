
using Umbraco.Extensions;

namespace Dragonfly.SiteAuditor;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;

using Umbraco.Cms.Api.Common.OpenApi;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;

using Dragonfly.SiteAuditor.Models;
using Dragonfly.SiteAuditor.Services;


internal class SiteAuditorApiConfig
{
	internal const string ProjectNamespace = "Dragonfly.SiteAuditor";
	internal const string ProjectDisplayName = "Dragonfly SiteAuditor";
	internal const string ProjectAlias = "DragonflySiteAuditor";
	internal const string ApiVersion = "1";
	internal const string BackofficeUIApiName = "dragonflysiteauditorui";
	internal const string ReportsBasePath = "/umbraco/backoffice/Dragonfly";

	internal static string RazorFilesPath(SiteAuditorService SiteAuditorService)
	{

		return "~/App_Plugins/Dragonfly.SiteAuditor/RazorViews/"; 
		//return SiteAuditorService.PluginPath().EnsureEndsWith("/") + "RazorViews/";
	}

	internal static StandardViewInfo GetStandardViewInfo()
	{
		var info = new StandardViewInfo();

		info.CurrentToolVersion = PackageInfo.Version;

		//TODO: Make configurable?
		info.ThumbnailWidth = 300;
		info.ThumbnailHeight = 300;

		info.SerilogDirectory = "/umbraco/Logs";
		return info;
	}
}


internal class SiteAuditorApiRouteAttribute : RouteAttribute
{
	public SiteAuditorApiRouteAttribute(string RoutePath)
		: base($"{SiteAuditorApiConfig.ReportsBasePath}/{RoutePath.TrimStart('/')}")
	{ }//"{SiteAuditorApiConfig.ProjectAlias}/api/v{SiteAuditorApiConfig.ApiVersion}/{RoutePath.TrimStart('/')}"
}

internal static class SiteAuditorOpenApiOperationIds
{
	// This is used to generate nice operation IDs in our OpenAPI json file
	// So that the generated TypeScript client has nice method names and not too verbose
	internal static void UseActionNames(OpenApiOptions options)
	{
		options.AddOperationTransformer((operation, context, cancellationToken) =>
		{
			if (context.Description.ActionDescriptor.RouteValues.TryGetValue("action", out var action) && action is not null)
			{
				operation.OperationId = action;
			}

			return Task.CompletedTask;
		});
	}
}

public class SiteAuditorApiComposer : IComposer
{
	public void Compose(IUmbracoBuilder builder)
	{
		// Related documentation:
		// https://docs.umbraco.com/umbraco-cms/tutorials/creating-a-backoffice-api
		// https://docs.umbraco.com/umbraco-cms/tutorials/creating-a-backoffice-api/versioning-your-api
		// https://docs.umbraco.com/umbraco-cms/tutorials/creating-a-backoffice-api/access-policies

		// Add in a new OpenAPI document solely for our own package that can be browsed via the backoffice OpenAPI UI
		// (/umbraco/openapi/DragonflySiteAuditor.json). The report actions check backoffice authentication themselves.
		builder.AddBackOfficeOpenApiDocument(SiteAuditorApiConfig.ProjectAlias, doc => doc
			.WithTitle($"{SiteAuditorApiConfig.ProjectDisplayName} API")
			.ConfigureOpenApiOptions(SiteAuditorOpenApiOperationIds.UseActionNames));
	}
}
