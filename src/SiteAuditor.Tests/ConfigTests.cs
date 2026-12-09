using Dragonfly.SiteAuditor;
using Microsoft.Extensions.Configuration;

namespace SiteAuditor.Tests;

public class ConfigTests
{
	private const long DefaultLimit = 314572800;
	private const long DefaultNever = 1048576000;

	private static IConfiguration Settings(params (string Key, string Value)[] values)
	{
		return new ConfigurationBuilder()
			.AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
			.Build();
	}

	[Fact]
	public void MissingSection_UsesDefaults()
	{
		var config = DragonflySiteAuditorConfig.FromConfiguration(Settings(), out var exists);

		Assert.False(exists);
		Assert.Equal(DefaultLimit, config.LimitProcessingLogsLargerThanBytes);
		Assert.Equal(DefaultNever, config.NeverProcessLogsLargerThanBytes);
		Assert.Equal(new[] { "Verbose", "Debug", "Information" }, config.ExcludeLevelsToManageLargeLogs);
		Assert.Equal("~/App_Data/DragonflySiteAuditor/", config.DataPath);
	}

	[Fact]
	public void FullSection_IsReadFromAppSettings()
	{
		var config = DragonflySiteAuditorConfig.FromConfiguration(Settings(
			("DragonflySiteAuditor:LimitProcessingLogsLargerThanBytes", "1000"),
			("DragonflySiteAuditor:NeverProcessLogsLargerThanBytes", "2000"),
			("DragonflySiteAuditor:ExcludeLevelsToManageLargeLogs:0", "Verbose"),
			("DragonflySiteAuditor:DataPath", "~/App_Data/Custom/")
		), out var exists);

		Assert.True(exists);
		Assert.Equal(1000, config.LimitProcessingLogsLargerThanBytes);
		Assert.Equal(2000, config.NeverProcessLogsLargerThanBytes);
		Assert.Equal(new[] { "Verbose" }, config.ExcludeLevelsToManageLargeLogs);
		Assert.Equal("~/App_Data/Custom/", config.DataPath);
	}

	[Fact]
	public void PartialSection_KeepsDefaultsForMissingSettings()
	{
		// Regression: a section with only DataPath used to leave both size limits at 0,
		// which made every log file "too large to process".
		var config = DragonflySiteAuditorConfig.FromConfiguration(Settings(
			("DragonflySiteAuditor:DataPath", "~/App_Data/Custom/")
		), out var exists);

		Assert.True(exists);
		Assert.Equal("~/App_Data/Custom/", config.DataPath);
		Assert.Equal(DefaultLimit, config.LimitProcessingLogsLargerThanBytes);
		Assert.Equal(DefaultNever, config.NeverProcessLogsLargerThanBytes);
		Assert.Equal(new[] { "Verbose", "Debug", "Information" }, config.ExcludeLevelsToManageLargeLogs);
	}

	[Fact]
	public void ExplicitExcludeList_ReplacesDefaults()
	{
		var config = DragonflySiteAuditorConfig.FromConfiguration(Settings(
			("DragonflySiteAuditor:DataPath", "~/App_Data/Custom/"),
			("DragonflySiteAuditor:ExcludeLevelsToManageLargeLogs:0", "Debug")
		), out _);

		Assert.Equal(new[] { "Debug" }, config.ExcludeLevelsToManageLargeLogs);
	}

	[Fact]
	public void ExampleAppSettings_MatchesDefaults()
	{
		// src/example_appSettings.json is what the docs tell people to copy.
		var path = Path.Combine(RepoPaths.SrcDirectory, "example_appSettings.json");
		var settings = new ConfigurationBuilder().AddJsonFile(path).Build();

		var config = DragonflySiteAuditorConfig.FromConfiguration(settings, out var exists);

		Assert.True(exists);
		Assert.Equal(DefaultLimit, config.LimitProcessingLogsLargerThanBytes);
		Assert.Equal(DefaultNever, config.NeverProcessLogsLargerThanBytes);
		Assert.Equal(new[] { "Verbose", "Debug", "Information" }, config.ExcludeLevelsToManageLargeLogs);
	}
}
