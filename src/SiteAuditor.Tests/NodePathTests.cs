using Dragonfly.SiteAuditor.Services;

namespace SiteAuditor.Tests;

public class NodePathTests
{
	private static readonly Guid RootKey = Guid.NewGuid();
	private static readonly Guid FolderKey = Guid.NewGuid();
	private static readonly Guid ImageKey = Guid.NewGuid();

	[Fact]
	public void NamesAreListedFromRootToSelf()
	{
		// The navigation service returns self first, then each ancestor up to the root
		var ancestorsOrSelfKeys = new[] { ImageKey, FolderKey, RootKey };
		var names = new Dictionary<Guid, string>
		{
			{ RootKey, "Images" },
			{ FolderKey, "Products" },
			{ ImageKey, "Widget.jpg" }
		};

		var path = AuditorInfoService.NodePathNames(ancestorsOrSelfKeys, key => names.GetValueOrDefault(key));

		Assert.Equal(new[] { "Images", "Products", "Widget.jpg" }, path);
	}

	[Fact]
	public void NodeNotFoundIsMarkedMissing()
	{
		var ancestorsOrSelfKeys = new[] { ImageKey, FolderKey };
		var names = new Dictionary<Guid, string> { { ImageKey, "Widget.jpg" } };

		var path = AuditorInfoService.NodePathNames(ancestorsOrSelfKeys, key => names.GetValueOrDefault(key));

		Assert.Equal(new[] { $"MISSING [{FolderKey}]", "Widget.jpg" }, path);
	}

	[Fact]
	public void NoKeysGivesEmptyPath()
	{
		var path = AuditorInfoService.NodePathNames(Array.Empty<Guid>(), _ => "unused");

		Assert.Empty(path);
	}
}
