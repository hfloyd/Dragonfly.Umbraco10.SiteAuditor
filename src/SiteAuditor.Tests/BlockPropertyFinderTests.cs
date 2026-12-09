using Dragonfly.SiteAuditor.Helpers;

namespace SiteAuditor.Tests;

public class BlockPropertyFinderTests
{
	private const string HeroTypeKey = "11111111-1111-1111-1111-111111111111";
	private const string ButtonTypeKey = "22222222-2222-2222-2222-222222222222";
	private const string SettingsTypeKey = "33333333-3333-3333-3333-333333333333";

	[Fact]
	public void FindsValuesInBlockListItems()
	{
		var json = $$"""
		{
		  "layout": { "Umbraco.BlockList": [ { "contentKey": "aaaaaaaa-0000-0000-0000-000000000001" }, { "contentKey": "aaaaaaaa-0000-0000-0000-000000000002" } ] },
		  "contentData": [
		    { "contentTypeKey": "{{HeroTypeKey}}", "key": "aaaaaaaa-0000-0000-0000-000000000001", "values": [ { "alias": "blockName", "culture": null, "segment": null, "value": "First" } ] },
		    { "contentTypeKey": "{{HeroTypeKey}}", "key": "aaaaaaaa-0000-0000-0000-000000000002", "values": [ { "alias": "blockName", "culture": null, "segment": null, "value": "Second" } ] }
		  ],
		  "settingsData": [],
		  "expose": []
		}
		""";

		var matches = BlockPropertyFinder.Find("contentBlocks", json, "BlockName").ToList();

		Assert.Equal(new[] { "First", "Second" }, matches.Select(m => m.Value));
		Assert.All(matches, m =>
		{
			Assert.Equal(Guid.Parse(HeroTypeKey), m.ElementTypeKey);
			Assert.Equal("blockName", m.PropertyAlias);
			Assert.False(m.IsSettings);
			Assert.Equal(new[] { "contentBlocks" }, m.Path.Select(s => s.PropertyAlias));
		});
		Assert.Equal(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002"), matches[1].BlockKey);
	}

	[Fact]
	public void FindsValuesInNestedBlocks()
	{
		var buttonsJson = $$"""
		{ "layout": {}, "contentData": [ { "contentTypeKey": "{{ButtonTypeKey}}", "key": "bbbbbbbb-0000-0000-0000-000000000001", "values": [ { "alias": "blockName", "value": "Nested" } ] } ], "settingsData": [] }
		""";
		var json = $$"""
		{
		  "layout": {},
		  "contentData": [
		    { "contentTypeKey": "{{HeroTypeKey}}", "key": "aaaaaaaa-0000-0000-0000-000000000001", "values": [ { "alias": "buttons", "value": {{buttonsJson}} } ] }
		  ],
		  "settingsData": []
		}
		""";

		var match = Assert.Single(BlockPropertyFinder.Find("contentBlocks", json, "blockName"));

		Assert.Equal("Nested", match.Value);
		Assert.Equal(Guid.Parse(ButtonTypeKey), match.ElementTypeKey);
		Assert.Equal(new[] { "contentBlocks", "buttons" }, match.Path.Select(s => s.PropertyAlias));
		Assert.Equal(new Guid?[] { null, Guid.Parse(HeroTypeKey) }, match.Path.Select(s => s.ParentElementTypeKey));
	}

	[Fact]
	public void FindsValuesInNestedBlocksStoredAsJsonStrings()
	{
		var buttonsJson = $$"""{ "contentData": [ { "contentTypeKey": "{{ButtonTypeKey}}", "key": "bbbbbbbb-0000-0000-0000-000000000001", "values": [ { "alias": "blockName", "value": "Nested" } ] } ] }""";
		var json = $$"""
		{ "contentData": [ { "contentTypeKey": "{{HeroTypeKey}}", "key": "aaaaaaaa-0000-0000-0000-000000000001", "values": [ { "alias": "buttons", "value": {{System.Text.Json.JsonSerializer.Serialize(buttonsJson)}} } ] } ] }
		""";

		var match = Assert.Single(BlockPropertyFinder.Find("contentBlocks", json, "blockName"));

		Assert.Equal("Nested", match.Value);
	}

	[Fact]
	public void FindsValuesInRichTextBlocks()
	{
		var json = $$"""
		{ "markup": "<p>Hi</p>", "blocks": { "layout": {}, "contentData": [ { "contentTypeKey": "{{HeroTypeKey}}", "key": "aaaaaaaa-0000-0000-0000-000000000001", "values": [ { "alias": "blockName", "value": "In RTE" } ] } ], "settingsData": [] } }
		""";

		var match = Assert.Single(BlockPropertyFinder.Find("bodyText", json, "blockName"));

		Assert.Equal("In RTE", match.Value);
	}

	[Fact]
	public void FindsValuesInSettingsData()
	{
		var json = $$"""
		{ "contentData": [], "settingsData": [ { "contentTypeKey": "{{SettingsTypeKey}}", "key": "cccccccc-0000-0000-0000-000000000001", "values": [ { "alias": "blockName", "value": "Setting" } ] } ] }
		""";

		var match = Assert.Single(BlockPropertyFinder.Find("contentBlocks", json, "blockName"));

		Assert.True(match.IsSettings);
		Assert.Equal(Guid.Parse(SettingsTypeKey), match.ElementTypeKey);
	}

	[Fact]
	public void FindsValuesInBlocksStoredInTheOlderFormat()
	{
		// Before Umbraco 14, block property values were stored as properties of each item, keyed by alias
		var json = $$"""
		{ "layout": { "Umbraco.BlockList": [ { "contentUdi": "umb://element/aaaaaaaa000000000000000000000001" } ] },
		  "contentData": [ { "contentTypeKey": "{{HeroTypeKey}}", "udi": "umb://element/aaaaaaaa000000000000000000000001", "blockName": "Old style" } ],
		  "settingsData": [] }
		""";

		var match = Assert.Single(BlockPropertyFinder.Find("contentBlocks", json, "blockName"));

		Assert.Equal("Old style", match.Value);
		Assert.Equal(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001"), match.BlockKey);
	}

	[Fact]
	public void NonStringValuesAreReturnedAsJson()
	{
		var json = $$"""
		{ "contentData": [ { "contentTypeKey": "{{HeroTypeKey}}", "key": "aaaaaaaa-0000-0000-0000-000000000001", "values": [ { "alias": "count", "value": 5 }, { "alias": "empty", "value": null } ] } ] }
		""";

		Assert.Equal("5", Assert.Single(BlockPropertyFinder.Find("contentBlocks", json, "count")).Value);
		Assert.Null(Assert.Single(BlockPropertyFinder.Find("contentBlocks", json, "empty")).Value);
	}

	[Fact]
	public void LocationNamesEachBlockOnThePath()
	{
		var sectionKey = Guid.Parse(HeroTypeKey);
		var rowKey = Guid.Parse(ButtonTypeKey);
		var names = new Dictionary<Guid, string> { { sectionKey, "Section" }, { rowKey, "Grid Row" } };
		var path = new[] { new BlockPathStep("ContentBlocks", null), new BlockPathStep("GridRows", sectionKey), new BlockPathStep("Col1", rowKey) };

		var location = BlockPropertyFinder.FormatLocation(path, key => names[key]);

		Assert.Equal("ContentBlocks » Section: GridRows » Grid Row: Col1", location);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("plain text")]
	[InlineData("<p>Not JSON</p>")]
	[InlineData("[1,2,3]")]
	[InlineData("{ \"name\": \"no blocks here\" }")]
	public void ValuesWithoutBlocksGiveNoMatches(string? value)
	{
		Assert.Empty(BlockPropertyFinder.Find("anything", value, "blockName"));
	}
}
