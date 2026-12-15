namespace Dragonfly.SiteAuditor.Models
{
	using System;

	/// <summary>
	/// A property value stored inside a block (Block List, Block Grid or Rich Text block) on a content node
	/// </summary>
	public class AuditableBlockPropertyValue
	{
		/// <summary>
		/// The content node the block is on
		/// </summary>
		public AuditableContent Node { get; set; } = new AuditableContent();

		/// <summary>
		/// Alias of the block-based property on the content node which holds the block (directly or nested)
		/// </summary>
		public string NodePropertyAlias { get; set; } = "";

		/// <summary>
		/// Where the block sits on the node, e.g. "ContentBlocks » Section: GridRows » Grid Row: Col1"
		/// </summary>
		public string Location { get; set; } = "";

		public string ElementTypeAlias { get; set; } = "";
		public string ElementTypeName { get; set; } = "";
		public Guid BlockKey { get; set; }

		/// <summary>
		/// True when the value is in a block's settings rather than its content
		/// </summary>
		public bool IsSettings { get; set; }

		public string? Culture { get; set; }
		public string? Value { get; set; }

		public bool HasValue => !string.IsNullOrWhiteSpace(Value);
	}
}
