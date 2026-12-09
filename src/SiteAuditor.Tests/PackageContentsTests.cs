using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;

namespace SiteAuditor.Tests;

/// <summary>
/// Checks the .nupkg that consumers actually install. Building this test project builds and packs the
/// package project (GeneratePackageOnBuild), so the newest .nupkg in Dragonfly/bin/{Configuration}/ is
/// the one from this build. See "NuGet Package File Deployment" in src/CLAUDE.md for why each rule matters.
/// </summary>
public class PackageContentsTests
{
	private const string PackageId = "Dragonfly.Umbraco10.SiteAuditor";
	private const string WwwrootPrefix = "content/wwwroot/App_Plugins/Dragonfly.SiteAuditor/";

	private static readonly Lazy<string> PackagePath = new(FindPackage);

	private static string FindPackage()
	{
#if DEBUG
		const string configuration = "Debug";
#else
		const string configuration = "Release";
#endif
		var binDir = Path.Combine(RepoPaths.PackageProjectDirectory, "bin", configuration);
		var package = Directory.Exists(binDir)
			? new DirectoryInfo(binDir).GetFiles($"{PackageId}.*.nupkg")
				.Where(f => !f.Name.EndsWith(".symbols.nupkg", StringComparison.OrdinalIgnoreCase))
				.OrderByDescending(f => f.LastWriteTimeUtc)
				.FirstOrDefault()
			: null;

		return package?.FullName
			?? throw new InvalidOperationException($"No {PackageId} .nupkg found in {binDir}. Build the solution first.");
	}

	private static List<string> Entries()
	{
		using var zip = ZipFile.OpenRead(PackagePath.Value);
		return zip.Entries.Select(e => e.FullName).ToList();
	}

	private static string ReadEntry(string name)
	{
		using var zip = ZipFile.OpenRead(PackagePath.Value);
		var entry = zip.GetEntry(name) ?? throw new InvalidOperationException($"{name} not in package");
		using var reader = new StreamReader(entry.Open());
		return reader.ReadToEnd();
	}

	[Fact]
	public void HasBuildTransitiveTargets()
	{
		// This targets file is what copies the front-end files into a consumer's project.
		Assert.Contains($"buildTransitive/{PackageId}.targets", Entries());
	}

	[Fact]
	public void HasAssembly()
	{
		Assert.Contains("lib/net10.0/Dragonfly.UmbracoSiteAuditor.dll", Entries());
	}

	[Theory]
	[InlineData("umbraco-package.json")]
	[InlineData("dragonfly-umbraco-siteauditor.js")]
	[InlineData("Dragonfly-SiteAuditor-128.png")]
	[InlineData("Dragonfly-SiteAuditor-128.ico")]
	public void HasFrontEndFileUnderContentWwwroot(string file)
	{
		Assert.Contains(WwwrootPrefix + file, Entries());
	}

	[Fact]
	public void FrontEndFilesAreNotStaticWebAssets()
	{
		// staticwebassets/ is only served in Development, so files there would be missing on live sites.
		Assert.DoesNotContain(Entries(), e => e.StartsWith("staticwebassets/", StringComparison.OrdinalIgnoreCase)
			&& e.Contains("Dragonfly.SiteAuditor", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void EveryScriptInUmbracoPackageJsonIsPackaged()
	{
		using var json = JsonDocument.Parse(ReadEntry(WwwrootPrefix + "umbraco-package.json"));
		var entries = Entries();

		var scripts = json.RootElement.GetProperty("extensions").EnumerateArray()
			.Where(e => e.TryGetProperty("js", out _))
			.Select(e => e.GetProperty("js").GetString()!)
			.ToList();

		Assert.NotEmpty(scripts);
		foreach (var js in scripts)
		{
			// "/App_Plugins/Dragonfly.SiteAuditor/x.js" -> "content/wwwroot/App_Plugins/Dragonfly.SiteAuditor/x.js"
			Assert.Contains("content/wwwroot" + js, entries);
		}
	}

	[Fact]
	public void EveryChunkImportedByTheBundleIsPackaged()
	{
		// Vite emits hashed chunks (e.g. entrypoint-D2Fke-Xb.js). A stale wwwroot can reference a chunk
		// that no longer exists, which breaks the dashboard without any build error.
		var entries = Entries();
		var scripts = entries.Where(e => e.StartsWith(WwwrootPrefix) && e.EndsWith(".js")).ToList();
		var importPattern = new System.Text.RegularExpressions.Regex(@"[""'](\./[^""']+\.js)[""']");

		foreach (var script in scripts)
		{
			foreach (System.Text.RegularExpressions.Match match in importPattern.Matches(ReadEntry(script)))
			{
				var target = WwwrootPrefix + match.Groups[1].Value.Substring(2);
				Assert.True(entries.Contains(target), $"{script} imports {match.Groups[1].Value}, which is not in the package.");
			}
		}
	}

	[Fact]
	public void VersionMatchesExpected_WhenSetByReleaseWorkflow()
	{
		// release.yml sets EXPECTED_PACKAGE_VERSION to the git tag. Locally this test only checks the id.
		var nuspec = XDocument.Parse(ReadEntry($"{PackageId}.nuspec"));
		var ns = nuspec.Root!.Name.Namespace;
		var metadata = nuspec.Root.Element(ns + "metadata")!;

		Assert.Equal(PackageId, metadata.Element(ns + "id")!.Value);

		var expected = Environment.GetEnvironmentVariable("EXPECTED_PACKAGE_VERSION");
		if (!string.IsNullOrEmpty(expected))
		{
			Assert.Equal(expected, metadata.Element(ns + "version")!.Value);
		}
	}

	[Fact]
	public void RazorViewsAreCompiledIntoTheAssembly()
	{
		// The views live in App_Plugins/ and must be compiled into the DLL (AddRazorSupportForMvc);
		// they are not shipped as .cshtml files. Each compiled view records its path as a UTF-8 string in a
		// [RazorCompiledItem] attribute, so the packaged DLL must contain that path for every .cshtml file.
		byte[] dll;
		using (var zip = ZipFile.OpenRead(PackagePath.Value))
		using (var stream = zip.GetEntry("lib/net10.0/Dragonfly.UmbracoSiteAuditor.dll")!.Open())
		using (var buffer = new MemoryStream())
		{
			stream.CopyTo(buffer);
			dll = buffer.ToArray();
		}

		var viewsRoot = Path.Combine(RepoPaths.PackageProjectDirectory, "App_Plugins", "Dragonfly.SiteAuditor", "RazorViews");
		var viewFiles = Directory.GetFiles(viewsRoot, "*.cshtml", SearchOption.AllDirectories);

		Assert.NotEmpty(viewFiles);
		foreach (var file in viewFiles)
		{
			var relative = Path.GetRelativePath(viewsRoot, file).Replace('\\', '/');
			var expected = "/App_Plugins/Dragonfly.SiteAuditor/RazorViews/" + relative;
			Assert.True(dll.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(expected)) >= 0,
				$"{expected} is not compiled into the packaged assembly.");
		}
	}
}
