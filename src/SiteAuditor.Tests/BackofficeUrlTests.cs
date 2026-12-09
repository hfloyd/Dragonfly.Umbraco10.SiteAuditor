using Dragonfly.SiteAuditor.Helpers;

namespace SiteAuditor.Tests;

/// <summary>
/// Pins the Umbraco 17 backoffice URL formats. Releases 17.4.0 and 17.5.0 were both fixes to these URLs,
/// so any change here should be deliberate and checked against a real backoffice.
/// </summary>
public class BackofficeUrlTests
{
	private static readonly Guid Key = Guid.Parse("3f2b8c1e-6a4d-4e2f-9b1a-0c5d7e8f9a10");

	[Theory]
	[InlineData(Helper.EntityType.DataType, "/umbraco/section/settings/workspace/data-type/edit/")]
	[InlineData(Helper.EntityType.DocType, "/umbraco/section/settings/workspace/document-type/edit/")]
	[InlineData(Helper.EntityType.MediaType, "/umbraco/section/settings/workspace/media-type/edit/")]
	[InlineData(Helper.EntityType.MemberType, "/umbraco/section/settings/workspace/member-type/edit/")]
	[InlineData(Helper.EntityType.Template, "/umbraco/section/settings/workspace/template/edit/")]
	[InlineData(Helper.EntityType.ContentNode, "/umbraco/section/content/workspace/document/edit/")]
	[InlineData(Helper.EntityType.MediaNode, "/umbraco/section/media/workspace/media/edit/")]
	public void EntityUrl_UsesV17WorkspacePath(Helper.EntityType type, string expectedPrefix)
	{
		var url = Helper.GetBackofficeEntityUrl(type, Key);

		Assert.Equal(expectedPrefix + Key.ToString(), url);
	}

	[Fact]
	public void EntityUrl_CoversEveryEntityType()
	{
		// If a new EntityType is added without a URL, it silently falls back to "/umbraco".
		foreach (var type in Enum.GetValues<Helper.EntityType>())
		{
			var url = Helper.GetBackofficeEntityUrl(type, Key);
			Assert.True(url != "/umbraco", $"EntityType.{type} has no backoffice URL.");
		}
	}

	[Theory]
	[InlineData(Helper.FileEntityType.PartialView, "/umbraco/section/settings/workspace/partial-view/edit/")]
	[InlineData(Helper.FileEntityType.Stylesheet, "/umbraco/section/settings/workspace/stylesheet/edit/")]
	[InlineData(Helper.FileEntityType.Script, "/umbraco/section/settings/workspace/script/edit/")]
	public void FileEditUrl_UsesV17WorkspacePath(Helper.FileEntityType type, string expectedPrefix)
	{
		var url = Helper.GetBackofficeFileEditUrl(type, "site.css");

		// Only the workspace path is pinned here. How Umbraco expects the file name itself to be
		// encoded (folders, dots) is better checked end-to-end against a running backoffice.
		Assert.StartsWith(expectedPrefix, url);
	}
}
