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
/// <param name="ParentElementTypeKey">Element type of the block that owns the property (null when the property is on the content node itself)</param>
public record BlockPathStep(string PropertyAlias, Guid? ParentElementTypeKey);

/// <summary>
/// A property value found inside a block
/// </summary>
/// <param name="Path">Block editor properties leading to the block, outermost first</param>
/// <param name="ElementTypeKey">Element type of the block holding the property</param>
/// <param name="BlockKey">Key of the block holding the property</param>
/// <param name="IsSettings">True when the block is a settings block rather than a content block</param>
/// <param name="PropertyAlias">Property alias as stored in the block</param>
/// <param name="Culture">Culture of the value, or null when invariant</param>
/// <param name="Value">The stored value: strings as-is, anything else as JSON; null when empty</param>
public record BlockPropertyMatch(
	IReadOnlyList<BlockPathStep> Path,
	Guid ElementTypeKey,
	Guid BlockKey,
	bool IsSettings,
	string PropertyAlias,
	string? Culture,
	string? Value);

/// <summary>
/// Finds property values inside the stored JSON of block-based properties (Block List, Block Grid, and blocks in Rich Text),
/// including blocks nested inside other blocks
/// </summary>
public static class BlockPropertyFinder
{
	// Keys of a stored block item which are not property values (older storage format)
	private static readonly HashSet<string> BlockItemSystemKeys = new(StringComparer.OrdinalIgnoreCase) { "contentTypeKey", "udi", "key" };

	/// <summary>
	/// Finds values of the property <paramref name="TargetPropertyAlias"/> (case-insensitive) in all blocks within a stored property value
	/// </summary>
	/// <param name="RootPropertyAlias">Alias of the content node property the value comes from</param>
	/// <param name="StoredValue">The property's stored (source) value</param>
	/// <param name="TargetPropertyAlias">Alias of the block property to look for</param>
	public static IEnumerable<BlockPropertyMatch> Find(string RootPropertyAlias, object? StoredValue, string TargetPropertyAlias)
	{
		var matches = new List<BlockPropertyMatch>();
		var json = ParseJsonObject(StoredValue);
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
	/// <param name="GetElementTypeName">Looks up an element type's name by key</param>
	/// <param name="Separator">String to separate the steps</param>
	public static string FormatLocation(IEnumerable<BlockPathStep> Path, Func<Guid, string> GetElementTypeName, string Separator = " » ")
	{
		var parts = Path.Select(step => step.ParentElementTypeKey == null
			? step.PropertyAlias
			: $"{GetElementTypeName(step.ParentElementTypeKey.Value)}: {step.PropertyAlias}");

		return string.Join(Separator, parts);
	}

	private static void FindInValue(JsonObject Value, List<BlockPathStep> Path, string TargetPropertyAlias, List<BlockPropertyMatch> Matches)
	{
		// Rich Text values keep their blocks under "blocks"
		if (Value["contentData"] == null && Value["blocks"] is JsonObject rteBlocks)
		{
			Value = rteBlocks;
		}

		FindInBlockItems(Value["contentData"] as JsonArray, false, Path, TargetPropertyAlias, Matches);
		FindInBlockItems(Value["settingsData"] as JsonArray, true, Path, TargetPropertyAlias, Matches);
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

			foreach (var (alias, culture, value) in PropertyValues(item))
			{
				if (string.Equals(alias, TargetPropertyAlias, StringComparison.OrdinalIgnoreCase))
				{
					Matches.Add(new BlockPropertyMatch(Path.ToList(), elementTypeKey, blockKey, IsSettings, alias, culture, ValueAsString(value)));
				}

				var nested = ParseJsonObject(value);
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
	/// Property values of a stored block item, in either storage format:
	/// a "values" array of { alias, culture, value } (Umbraco 14+), or one item property per alias (older)
	/// </summary>
	private static IEnumerable<(string Alias, string? Culture, JsonNode? Value)> PropertyValues(JsonObject Item)
	{
		if (Item["values"] is JsonArray values)
		{
			foreach (var v in values.OfType<JsonObject>())
			{
				var alias = v["alias"]?.GetValueKind() == JsonValueKind.String ? v["alias"]!.GetValue<string>() : null;
				if (alias != null)
				{
					var culture = v["culture"]?.GetValueKind() == JsonValueKind.String ? v["culture"]!.GetValue<string>() : null;
					yield return (alias, culture, v["value"]);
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

	private static string? ValueAsString(JsonNode? Value)
	{
		if (Value == null)
		{
			return null;
		}

		return Value.GetValueKind() == JsonValueKind.String ? Value.GetValue<string>() : Value.ToJsonString();
	}

	/// <summary>
	/// Returns the value as a JSON object when it is one, or is a string containing one
	/// </summary>
	private static JsonObject? ParseJsonObject(object? Value)
	{
		switch (Value)
		{
			case JsonObject obj:
				return obj;
			case JsonValue jsonValue when jsonValue.GetValueKind() == JsonValueKind.String:
				return ParseJsonObject(jsonValue.GetValue<string>());
			case string text:
				var trimmed = text.TrimStart();
				if (!trimmed.StartsWith("{"))
				{
					return null;
				}
				try
				{
					return JsonNode.Parse(trimmed) as JsonObject;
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
		return Value?.GetValueKind() == JsonValueKind.String && Guid.TryParse(Value.GetValue<string>(), out var guid)
			? guid
			: null;
	}

	/// <summary>
	/// Reads the Guid from an element UDI such as "umb://element/aaaaaaaa000000000000000000000001"
	/// </summary>
	private static Guid? ParseUdiGuid(JsonNode? Value)
	{
		if (Value?.GetValueKind() != JsonValueKind.String)
		{
			return null;
		}

		var udi = Value.GetValue<string>();
		var lastSlash = udi.LastIndexOf('/');
		return lastSlash >= 0 && Guid.TryParse(udi.Substring(lastSlash + 1), out var guid) ? guid : null;
	}
}
