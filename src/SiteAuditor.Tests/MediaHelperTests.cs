using Dragonfly.SiteAuditor.Services;

namespace SiteAuditor.Tests;

public class MediaHelperTests
{
	[Theory]
	[InlineData(1920, 1080, "16:9")]
	[InlineData(1080, 1920, "9:16")]
	[InlineData(800, 600, "4:3")]
	[InlineData(500, 500, "1:1")]
	[InlineData(1001, 7, "143:1")]
	[InlineData(0, 0, "NONE")]
	public void AspectRatio(int width, int height, string expected)
	{
		Assert.Equal(expected, SiteAuditorService.GetAspectRatio(width, height));
	}
}
