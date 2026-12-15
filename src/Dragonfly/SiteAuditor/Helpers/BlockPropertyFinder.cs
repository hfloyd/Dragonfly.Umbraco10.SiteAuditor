namespace Dragonfly.SiteAuditor.Helpers;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

/// <summary>
/// One step on the way from a content node to a block property value
/// </summary>
/// <param name="PropertyAlias">Alias of the block editor property holding the next block</param>
/// <param name="ParentElementTypeKey">Element type of the block that owns the property (null when the property is on the content node itself, or the block is a Nested Content item)</param>
/// <param name="ParentElementTypeAlias">Element type alias of the Nested Content item that owns the property (null otherwise)</param>
public record BlockPathStep(string PropertyAlias, Guid? ParentElementTypeKey, string? ParentElementTypeAlias = null)
{
	/// <summary>
	/// True when the property is on the content node itself rather than on a block
	/// </summary>
	public bool IsNodeProperty => ParentElementTypeKey == null && ParentElementTypeAlias == null;
}

/// <summary>
/// A property value found inside a block
/// </summary>
/// <param name="Path">Block editor properties leading to the block, outermost first</param>
/// <param name="ElementTypeKey">Element type of the block holding the property (Guid.Empty for Nested Content items, which store the alias instead)</param>
/// <param name="ElementTypeAlias">Element type alias of the Nested Content item holding the property (null for blocks, which store the key instead)</param>
/// <param name="BlockKey">Key of the block holding the property</param>
/// <param name="IsSettings">True when the block is a settings block rather than a content block</param>
/// <param name="PropertyAlias">Property alias as stored in the block</param>
/// <param name="Culture">Culture of the value, or null when invariant</param>
/// <param name="Value">The stored value: strings as-is, anything else as JSON; null when empty</param>
public record BlockPropertyMatch(
	IReadOnlyList<BlockPathStep> Path,
	Guid ElementTypeKey,
	string? ElementTypeAlias,
	Guid BlockKey,
	bool IsSettings,
	string PropertyAlias,
	string? Culture,
	string? Value);

/// <summary>
/// Finds property values inside the stored JSON of block-based properties (Block List, Block Grid, blocks in Rich Text, and Nested Content),
/// including blocks nested inside other blocks
/// </summary>
public static class BlockPropertyFinder
{
	// Keys of a stored block item which are not property values (Umbraco 10-13 storage format)
	private static readonly HashSet<string> BlockItemSystemKeys = new(StringComparer.OrdinalIgnoreCase) { "contentTypeKey", "udi", "key" };

	// Keys of a stored Nested Content item which are not property values
	private const string NestedContentTypeAliasKey = "ncContentTypeAlias";
	private static readonly HashSet<string> NestedContentSystemKeys = new(StringComparer.OrdinalIgnoreCase) { NestedContentTypeAliasKey, "key", "name" };

	/// <summary>
	/// Finds values of the property <paramref name="TargetPropertyAlias"/> (case-insensitive) in all blocks within a stored property value
	/// </summary>
	/// <param name="RootPropertyAlias">Alias of the content node property the value comes from</param>
	/// <param name="StoredValue">The property's stored (source) value</param>
	/// <param name="TargetPropertyAlias">Alias of the block property to look for</param>
	public static IEnumerable<BlockPropertyMatch> Find(string RootPropertyAlias, object? StoredValue, string TargetPropertyAlias)
	{
		var matches = new List<BlockPropertyMatch>();
		var json = ParseJson(StoredValue);
		if (json != null)
		{
			var path = new List<BlockPathStep> { new BlockPathStep(RootPropertyAlias, null) };
			FindInValue(json, path, TargetPropertyAlias, matches);
		}

		return matches;
	}

	/// <summary>
	/// Describes where a block sits, e.g. "ContentBlocks » Section: GridRows » Grid Row: Col1"
	/// </summary>
	/// <param name="Path">Path from a <see cref="BlockPropertyMatch"/></param>
	/// <param name="GetElementTypeName">Looks up an element type's name by key (for blocks) or alias (for Nested Content items)</param>
	/// <param name="Separator">String to separate the steps</param>
	public static string FormatLocation(IEnumerable<BlockPathStep> Path, Func<Guid?, string?, string> GetElementTypeName, string Separator = " » ")
	{
		var parts = Path.Select(step => step.IsNodeProperty
			? step.PropertyAlias
			: $"{GetElementTypeName(step.ParentElementTypeKey, step.ParentElementTypeAlias)}: {step.PropertyAlias}");

		return string.Join(Separator, parts);
	}

	private static void FindInValue(JsonNode Value, List<BlockPathStep> Path, string TargetPropertyAlias, List<BlockPropertyMatch> Matches)
	{
		switch (Value)
		{
			case JsonArray array:
				FindInNestedContentItems(array, Path, TargetPropertyAlias, Matches);
				break;

			case JsonObject obj:
				// Rich Text values keep their blocks under "blocks"
				if (obj["contentData"] == null && obj["blocks"] is JsonObject rteBlocks)
				{
					obj = rteBlocks;
				}

				FindInBlockItems(obj["contentData"] as JsonArray, false, Path, TargetPropertyAlias, Matches);
				FindInBlockItems(obj["settingsData"] as JsonArray, true, Path, TargetPropertyAlias, Matches);
				break;
		}
	}

	private static void FindInBlockItems(JsonArray? Items, bool IsSettings, List<BlockPathStep> Path, string TargetPropertyAlias, List<BlockPropertyMatch> Matches)
	{
		if (Items == null)
		{
			return;
		}

		foreach (var item in Items.OfType<JsonObject>())
		{
			var elementTypeKey = ParseGuid(item["contentTypeKey"]) ?? Guid.Empty;
			var blockKey = ParseGuid(item["key"]) ?? ParseUdiGuid(item["udi"]) ?? Guid.Empty;

			foreach (var (alias, culture, value) in BlockPropertyValues(item))
			{
				if (string.Equals(alias, TargetPropertyAlias, StringComparison.OrdinalIgnoreCase))
				{
					Matches.Add(new BlockPropertyMatch(Path.ToList(), elementTypeKey, null, blockKey, IsSettings, alias, culture, ValueAsString(value)));
				}

				var nested = ParseJson(value);
				if (nested != null)
				{
					Path.Add(new BlockPathStep(alias, elementTypeKey));
					FindInValue(nested, Path, TargetPropertyAlias, Matches);
					Path.RemoveAt(Path.Count - 1);
				}
			}
		}
	}

	/// <summary>
	/// Nested Content (Umbraco 10-13) stores an array of items, each with its element type alias in "ncContentTypeAlias"
	/// and one item property per property alias
	/// </summary>
	private static void FindInNestedContentItems(JsonArray Items, List<BlockPathStep> Path, string TargetPropertyAlias, List<BlockPropertyMatch> Matches)
	{
		foreach (var item in Items.OfType<JsonObject>())
		{
			var elementTypeAlias = AsString(item[NestedContentTypeAliasKey]);
			if (elementTypeAlias == null)
			{
				// Not a Nested Content item
				continue;
			}

			var itemKey = ParseGuid(item["key"]) ?? Guid.Empty;

			foreach (var kvp in item.Where(p => !NestedContentSystemKeys.Contains(p.Key)))
			{
				if (string.Equals(kvp.Key, TargetPropertyAlias, StringComparison.OrdinalIgnoreCase))
				{
					Matches.Add(new BlockPropertyMatch(Path.ToList(), Guid.Empty, elementTypeAlias, itemKey, false, kvp.Key, null, ValueAsString(kvp.Value)));
				}

				var nested = ParseJson(kvp.Value);
				if (nested != null)
				{
					Path.Add(new BlockPathStep(kvp.Key, null, elementTypeAlias));
					FindInValue(nested, Path, TargetPropertyAlias, Matches);
					Path.RemoveAt(Path.Count - 1);
				}
			}
		}
	}

	/// <summary>
	/// Property values of a stored block item, in either storage format:
	/// a "values" array of { alias, culture, value } (Umbraco 14+), or one item property per alias (Umbraco 10-13)
	/// </summary>
	private static IEnumerable<(string Alias, string? Culture, JsonNode? Value)> BlockPropertyValues(JsonObject Item)
	{
		if (Item["values"] is JsonArray values)
		{
			foreach (var v in values.OfType<JsonObject>())
			{
				var alias = AsString(v["alias"]);
				if (alias != null)
				{
					yield return (alias, AsString(v["culture"]), v["value"]);
				}
			}
		}
		else
		{
			foreach (var kvp in Item.Where(p => !BlockItemSystemKeys.Contains(p.Key)))
			{
				yield return (kvp.Key, null, kvp.Value);
			}
		}
	}

	/// <summary>
	/// Returns the node's value when it is a JSON string, otherwise null
	/// </summary>
	private static string? AsString(JsonNode? Node)
	{
		return Node is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text) ? text : null;
	}

	private static string? ValueAsString(JsonNode? Value)
	{
		if (Value == null)
		{
			return null;
		}

		return AsString(Value) ?? Value.ToJsonString();
	}

	/// <summary>
	/// Returns the value as a JSON object or array when it is one, or is a string containing one
	/// </summary>
	private static JsonNode? ParseJson(object? Value)
	{
		switch (Value)
		{
			case JsonObject obj:
				return obj;
			case JsonArray array:
				return array;
			case JsonValue jsonValue:
				var inner = AsString(jsonValue);
				return inner != null ? ParseJson(inner) : null;
			case string text:
				var trimmed = text.TrimStart();
				if (!trimmed.StartsWith("{") && !trimmed.StartsWith("["))
				{
					return null;
				}
				try
				{
					return JsonNode.Parse(trimmed);
				}
				catch (JsonException)
				{
					return null;
				}
			default:
				return null;
		}
	}

	private static Guid? ParseGuid(JsonNode? Value)
	{
		var text = AsString(Value);
		return text != null && Guid.TryParse(text, out var guid) ? guid : null;
	}

	/// <summary>
	/// Reads the Guid from an element UDI such as "umb://element/aaaaaaaa000000000000000000000001"
	/// </summary>
	private static Guid? ParseUdiGuid(JsonNode? Value)
	{
		var udi = AsString(Value);
		if (udi == null)
		{
			return null;
		}

		var lastSlash = udi.LastIndexOf('/');
		return lastSlash >= 0 && Guid.TryParse(udi.Substring(lastSlash + 1), out var guid) ? guid : null;
	}
}
