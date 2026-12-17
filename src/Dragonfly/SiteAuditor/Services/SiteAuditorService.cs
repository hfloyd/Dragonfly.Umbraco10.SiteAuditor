namespace Dragonfly.SiteAuditor.Services;


using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

using Newtonsoft.Json;
using Serilog.Formatting.Compact.Reader;

using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors.ValueConverters;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Web;
using Umbraco.Cms.Web.Common;
using Umbraco.Extensions;

using Dragonfly.NetHelperServices;
using Dragonfly.NetModels;
using Dragonfly.SiteAuditor.Helpers;
using Dragonfly.SiteAuditor.Models;
using Dragonfly.UmbracoHelpers;


#pragma warning disable 0168
public class SiteAuditorService
{
	#region CTOR & DI

	private readonly ILogger<SiteAuditorService> _Logger;
	private readonly IConfiguration _AppSettingsConfig;

	private readonly IUmbracoContextAccessor _UmbracoContextAccessor;
	private readonly IUmbracoContext? _UmbracoContext;
	private readonly ServiceContext _Services;

	private readonly AuditorInfoService _AuditorInfoService;
	private readonly UmbracoHelper _UmbracoHelper;
	private readonly DragonflySiteAuditorConfig _ConfigOptions;

	private bool _HasUmbracoContext;


	public SiteAuditorService(
		ILogger<SiteAuditorService> logger
		, IConfiguration appSettingsConfig
		, IHttpContextAccessor contextAccessor
		, IUmbracoContextAccessor umbracoContextAccessor
		, ServiceContext serviceContext
		, AuditorInfoService auditorInfoService
		)
	{

		_Logger = logger;
		_AppSettingsConfig = appSettingsConfig;

		_Services = serviceContext;
		_AuditorInfoService = auditorInfoService;

		_UmbracoContextAccessor = umbracoContextAccessor;
		_HasUmbracoContext = _UmbracoContextAccessor.TryGetUmbracoContext(out _UmbracoContext);

		_UmbracoHelper = contextAccessor.HttpContext!.RequestServices.GetRequiredService<UmbracoHelper>();

		_ConfigOptions = GetAppDataConfig();
	}


	#endregion

	#region Private & Internal Variables

	private IEnumerable<AuditableContent> _AllAuditableContent = new List<AuditableContent>();

	private IEnumerable<AuditableContent> _AllPublishedAuditableContent = new List<AuditableContent>();

	private IEnumerable<AuditableMedia> _AllAuditableMedia = new List<AuditableMedia>();

	private IEnumerable<IContent> _AllContent = new List<IContent>();

	//private IEnumerable<IMedia> _AllMedia = new List<IMedia>();
	private List<IPublishedContent> _AllIPubMedia = new List<IPublishedContent>();

	/// <summary>
	/// Use .GetAllCompositions() to return this list
	/// </summary>
	private IEnumerable<IContentTypeComposition> _AllContentTypeComps = new List<IContentType>();

	private IEnumerable<AuditableDataType> _AllDataTypes = new List<AuditableDataType>();

	private IEnumerable<DataTypesWithElements>? _AllDataTypesWithElements;


	#endregion

	#region Config

	private DragonflySiteAuditorConfig GetAppDataConfig()
	{
		var options = DragonflySiteAuditorConfig.FromConfiguration(_AppSettingsConfig, out var sectionExists);

		if (!sectionExists)
		{
			_Logger.LogWarning($"AppSettings Configuration section '{DragonflySiteAuditorConfig.DragonflySiteAuditor}' does not exist. Default values will be used.");
		}

		return options;
	}

	public DragonflySiteAuditorConfig ConfigOptions()
	{
		return _ConfigOptions;
	}

	internal string DataPath()
	{
		//var config = Config.GetConfig();
		return _ConfigOptions.DataPath;

		//return "~/App_Data/DragonflySiteAuditor/";
	}

	internal string PluginPath()
	{
		return _ConfigOptions.PluginPath;

		//return "~/App_Plugins/Dragonfly.SiteAuditor/";
	}


	#endregion

	#region Public Properties

	/// <summary>
	/// Default string used for NodePathAsText
	/// ' » ' unless explicitly changed
	/// </summary>
	public string DefaultDelimiter
	{
		get { return _defaultDelimiter; }
		internal set { _defaultDelimiter = value; }
	}

	private string _defaultDelimiter = " » ";

	#endregion


	#region All Published Content (IPublishedContent)

	/// <summary>
	/// Gets all Content nodes as IPublishedContent
	/// </summary>
	/// <returns></returns>
	public IList<IPublishedContent> GetAllPublishedContent()
	{
		var nodesList = new List<IPublishedContent>();

		var topLevelNodes = _UmbracoHelper.ContentAtRoot().OrderBy(n => n.SortOrder);

		foreach (var thisNode in topLevelNodes)
		{
			nodesList.AddRange(LoopNodes(thisNode));
		}

		return nodesList;
	}

	private IList<IPublishedContent> LoopNodes(IPublishedContent ThisNode)
	{
		var nodesList = new List<IPublishedContent>();

		//Add current node, then loop for children
		try
		{
			nodesList.Add(ThisNode);

			if (ThisNode.Children().Any())
			{
				foreach (var childNode in ThisNode.Children().OrderBy(n => n.SortOrder))
				{
					nodesList.AddRange(LoopNodes(childNode));
				}
			}
		}
		catch (Exception e)
		{
			//skip
		}

		return nodesList;
	}

	#endregion

	#region Content

	public List<IContent> GetAllContent()
	{
		var nodesList = new List<IContent>();

		var topLevelContentNodes = _Services.ContentService!.GetRootContent().OrderBy(n => n.SortOrder);

		foreach (var thisNode in topLevelContentNodes)
		{
			nodesList.AddRange(LoopForContentNodes(thisNode));
		}

		_AllContent = nodesList;
		return nodesList;
	}

	internal List<IContent> LoopForContentNodes(IContent ThisNode)
	{
		var nodesList = new List<IContent>();

		//Add current node, then loop for children
		nodesList.Add(ThisNode);

		//figure out num of children
		long countChildren;
		var test = _Services.ContentService!.GetPagedChildren(ThisNode.Id, 0, 1, out countChildren);
		if (countChildren > 0)
		{
			long countTest;
			var allChildren =
				_Services.ContentService.GetPagedChildren(ThisNode.Id, 0, Convert.ToInt32(countChildren),
					out countTest);
			foreach (var childNode in allChildren.OrderBy(n => n.SortOrder))
			{
				nodesList.AddRange(LoopForContentNodes(childNode));
			}
		}

		return nodesList;
	}

	#endregion

	#region AuditableContent

	/// <summary>
	/// Gets all site nodes as AuditableContent models
	/// </summary>
	/// <param name="DocTypeAlias"></param>
	/// <returns></returns>
	public List<AuditableContent> GetContentNodes(bool PublishedOnly)
	{
		if (PublishedOnly)
		{
			if (_AllPublishedAuditableContent.Any())
			{
				return _AllPublishedAuditableContent.ToList();
			}
		}
		else
		{
			if (_AllAuditableContent.Any())
			{
				return _AllAuditableContent.ToList();
			}
		}

		var nodesList = new List<AuditableContent>();

		if (PublishedOnly)
		{
			var topLevelContentNodes = _UmbracoHelper.ContentAtRoot().OrderBy(n => n.SortOrder);

			foreach (var thisNode in topLevelContentNodes)
			{
				nodesList.AddRange(LoopForAuditableContentNodes(thisNode));
			}

			_AllPublishedAuditableContent = nodesList;
		}
		else
		{
			var topLevelContentNodes = _Services.ContentService!.GetRootContent().OrderBy(n => n.SortOrder);

			foreach (var thisNode in topLevelContentNodes)
			{
				nodesList.AddRange(LoopForAuditableContentNodes(thisNode));
			}

			_AllAuditableContent = nodesList;
		}

		return nodesList;
	}

	/// <summary>
	/// Gets all descendant nodes from provided Root Node Id as AuditableContent models
	/// </summary>
	/// <param name="RootNodeId">Integer Id of Root Node</param>
	/// <returns></returns>
	public List<AuditableContent> GetContentNodes(int RootNodeId, bool PublishedOnly)
	{
		var nodesList = new List<AuditableContent>();

		if (PublishedOnly)
		{
			var topLevelNodes = _UmbracoHelper.Content(RootNodeId.AsEnumerableOfOne()).OrderBy(n => n.SortOrder);

			foreach (var thisNode in topLevelNodes)
			{
				nodesList.AddRange(LoopForAuditableContentNodes(thisNode));
			}
		}
		else
		{
			var topLevelNodes = _Services.ContentService!.GetByIds(RootNodeId.AsEnumerableOfOne())
				.OrderBy(n => n.SortOrder);

			foreach (var thisNode in topLevelNodes)
			{
				nodesList.AddRange(LoopForAuditableContentNodes(thisNode));
			}
		}

		return nodesList;
	}

	/// <summary>
	/// Gets all descendant nodes from provided Root Node Id as AuditableContent models
	/// </summary>
	/// <param name="RootNodeUdi">Udi of Root Node</param>
	/// <returns></returns>
	public List<AuditableContent> GetContentNodes(Udi RootNodeUdi, bool PublishedOnly)
	{
		var nodesList = new List<AuditableContent>();

		if (PublishedOnly)
		{
			var topLevelNodes = _UmbracoHelper.Content(RootNodeUdi.AsEnumerableOfOne()).OrderBy(n => n.SortOrder);

			foreach (var thisNode in topLevelNodes)
			{
				nodesList.AddRange(LoopForAuditableContentNodes(thisNode));
			}
		}
		else
		{
			var topLevelNodes = _Services.ContentService!.GetByIds(RootNodeUdi.AsEnumerableOfOne())!.OrderBy(n => n.SortOrder);

			foreach (var thisNode in topLevelNodes)
			{
				nodesList.AddRange(LoopForAuditableContentNodes(thisNode));
			}
		}

		return nodesList;
	}

	public List<AuditableContent> GetContentNodes(string DocTypeAlias, bool PublishedOnly)
	{
		var nodesList = new List<AuditableContent>();

		if (PublishedOnly)
		{
			var allPublishedContent = GetAllPublishedContent();

			var filteredContent = allPublishedContent.Where(n => n.ContentType.Alias == DocTypeAlias);

			foreach (var content in filteredContent)
			{
				nodesList.Add(ConvertIPubContentToAuditableContent(content));
			}
		}
		else
		{
			IEnumerable<IContent> allContent;
			if (_AllContent.Any())
			{
				allContent = _AllContent.ToList();
			}
			else
			{
				allContent = GetAllContent().ToList();
			}

			var filteredContent = allContent.Where(n => n.ContentType.Alias == DocTypeAlias);

			foreach (var content in filteredContent)
			{
				nodesList.Add(ConvertIContentToAuditableContent(content));
			}

		}

		return nodesList;
	}


	public List<KeyValuePair<AuditableContent, NodePropertyDataTypeInfo>> GetContentNodesUsingElement(string DocTypeAlias, bool PublishedOnly)
	{
		//TODO: This doesn't work with Published Only - needs fixing

		_Logger.LogDebug($"~~DocTypeAlias: {DocTypeAlias}");
		//DataTypes using the Element
		var dataTypes = AllDataTypesUsingElement(DocTypeAlias).ToList();
		_Logger.LogDebug($"~~DocTypeAlias: {DocTypeAlias} - DataTypes Using: {dataTypes.Count()}");

		//Properties which might use the element type
		var possibleProperties = new List<KeyValuePair<IPropertyType, string>>();
		foreach (AuditableDataType auditableDataType in dataTypes)
		{
			possibleProperties.AddRange(auditableDataType.UsedOnProperties);
		}

		var finalContentList = new List<KeyValuePair<AuditableContent, NodePropertyDataTypeInfo>>();

		foreach (var property in possibleProperties)
		{
			//Content Nodes with properties which might use the element type
			var allContentWithProp = GetContentWithProperty(property.Key.Alias, PublishedOnly);

			//Nodes where the property IS using the Element
			if (PublishedOnly)
			{
				//USE IPublishedContent
				foreach (var content in allContentWithProp)
				{
					if (content.UmbPublishedNode != null)
					{
						_Logger.LogDebug($"1. Node #{content.UmbPublishedNode.Id} - {content.UmbPublishedNode.Name} for Element use: Property '{property.Key.Alias}'");

						var info = _AuditorInfoService.GetPropertyDataTypeInfo(property.Key.Alias, content.UmbPublishedNode);
						_Logger.LogDebug($"2. Node #{content.UmbPublishedNode.Id} - {content.UmbPublishedNode.Name} for Element use: Property '{property.Key.Alias}' - Info.DocType='{info.DocTypeAlias}'");

						if (info.PropertyData != null)
						{
							var valueString = info.PropertyData.ToString();
							_Logger.LogDebug($"3A. Node #{content.UmbPublishedNode.Id} - {content.UmbPublishedNode.Name} for Element use: Property '{property.Key.Alias}' - Value='{(valueString == null ? "NULL" : valueString)}'");

							var elementContentType = _Services.ContentTypeService!.Get(DocTypeAlias);
							_Logger.LogDebug($"4. Node #{content.UmbPublishedNode.Id} - {content.UmbPublishedNode.Name} for Element use: Property '{property.Key.Alias}' - elementContentType='{(elementContentType == null ? "NULL" : elementContentType.Alias)}'");

							if (elementContentType != null)
							{
								var elementGuid = elementContentType.Key;
								_Logger.LogInformation($"5. Node #{content.UmbPublishedNode.Id} - {content.UmbPublishedNode.Name} for Element use: Property '{property.Key.Alias}' - elementGuid='{elementGuid.ToString()}'");

								if (valueString != null && valueString.Contains(elementGuid.ToString()))
								{
									_Logger.LogInformation($"6A. Node #{content.UmbPublishedNode.Id} - {content.UmbPublishedNode.Name} for Element use: Property '{property.Key.Alias}' - Value Includes GUID!");

									var match = new KeyValuePair<AuditableContent, NodePropertyDataTypeInfo>(content, info);
									finalContentList.Add(match);
								}
								else
								{
									var elementAlias = elementContentType.Alias;
									_Logger.LogInformation($"6B. Node #{content.UmbPublishedNode.Id} - {content.UmbPublishedNode.Name} for Element use: Property '{property.Key.Alias}' - elementAlias='{(elementAlias == null ? "NULL" : elementAlias.ToString())}'");
									if (elementAlias != null && valueString != null)
									{
										if (valueString.Contains(elementAlias.ToString()))
										{
											_Logger.LogInformation($"7A. Node #{content.UmbPublishedNode.Id} - {content.UmbPublishedNode.Name} for Element use: Property '{property.Key.Alias}' - Value Includes Alias!");

											var match = new KeyValuePair<AuditableContent, NodePropertyDataTypeInfo>(content, info);
											finalContentList.Add(match);
										}
										else
										{
											_Logger.LogInformation($"7B. Node #{content.UmbPublishedNode.Id} - {content.UmbPublishedNode.Name} for Element use: Property '{property.Key.Alias}' - Value DOES NOT include Alias!");
										}
									}
								}
							}
						}
						else
						{
							_Logger.LogDebug($"3B. Node #{content.UmbPublishedNode.Id} - {content.UmbPublishedNode.Name} for Element use: Property '{property.Key.Alias}' - PropertyData IS NULL'");
						}
					}
				}
			}
			else
			{
				//USE IContent
				foreach (var content in allContentWithProp)
				{
					if (content.UmbContentNode != null)
					{
						_Logger.LogDebug(
							$"1. Node #{content.UmbContentNode.Id} - {content.UmbContentNode.Name} for Element use: Property '{property.Key.Alias}'");

						var info = _AuditorInfoService.GetPropertyDataTypeInfo(property.Key.Alias, content.UmbContentNode);
						_Logger.LogDebug($"2. Node #{content.UmbContentNode.Id} - {content.UmbContentNode.Name} for Element use: Property '{property.Key.Alias}' - Info.DocType='{info.DocTypeAlias}'");

						if (info.PropertyData != null)
						{
							var valueString = info.PropertyData.ToString();
							_Logger.LogDebug($"3A. Node #{content.UmbContentNode.Id} - {content.UmbContentNode.Name} for Element use: Property '{property.Key.Alias}' - Value='{(valueString == null ? "NULL" : valueString)}'");

							var elementContentType = _Services.ContentTypeService!.Get(DocTypeAlias);
							_Logger.LogDebug($"4. Node #{content.UmbContentNode.Id} - {content.UmbContentNode.Name} for Element use: Property '{property.Key.Alias}' - elementContentType='{(elementContentType == null ? "NULL" : elementContentType.Alias)}'");

							if (elementContentType != null)
							{
								var elementGuid = elementContentType.Key;
								_Logger.LogInformation($"5. Node #{content.UmbContentNode.Id} - {content.UmbContentNode.Name} for Element use: Property '{property.Key.Alias}' - elementGuid='{elementGuid.ToString()}'");

								if (valueString != null && valueString.Contains(elementGuid.ToString()))
								{
									_Logger.LogInformation($"6A. Node #{content.UmbContentNode.Id} - {content.UmbContentNode.Name} for Element use: Property '{property.Key.Alias}' - Value Includes GUID!");

									var match = new KeyValuePair<AuditableContent, NodePropertyDataTypeInfo>(content, info);
									finalContentList.Add(match);
								}
								else
								{
									var elementAlias = elementContentType.Alias;
									_Logger.LogInformation($"6B. Node #{content.UmbContentNode.Id} - {content.UmbContentNode.Name} for Element use: Property '{property.Key.Alias}' - elementAlias='{(elementAlias == null ? "NULL" : elementAlias.ToString())}'");
									if (elementAlias != null && valueString != null)
									{
										if (valueString.Contains(elementAlias.ToString()))
										{
											_Logger.LogInformation($"7A. Node #{content.UmbContentNode.Id} - {content.UmbContentNode.Name} for Element use: Property '{property.Key.Alias}' - Value Includes Alias!");

											var match = new KeyValuePair<AuditableContent, NodePropertyDataTypeInfo>(content, info);
											finalContentList.Add(match);
										}
										else
										{
											_Logger.LogInformation($"7B. Node #{content.UmbContentNode.Id} - {content.UmbContentNode.Name} for Element use: Property '{property.Key.Alias}' - Value DOES NOT include Alias!");
										}
									}
								}
							}
						}
						else
						{
							_Logger.LogDebug($"3B. Node #{content.UmbContentNode.Id} - {content.UmbContentNode.Name} for Element use: Property '{property.Key.Alias}' - PropertyData IS NULL'");
						}
					}
				}
			}
		}

		return finalContentList;

	}

	public List<AuditableContent> GetContentWithProperty(string PropertyAlias, bool PublishedOnly)
	{
		if (PublishedOnly)
		{
			var allContent = GetAllPublishedContent();
			var contentWithProp = allContent.Where(n => n.HasProperty(PropertyAlias)).ToList();
			return ConvertIPubContentToAuditableContent(contentWithProp);
		}
		else
		{

			var allContent = GetAllContent();
			var contentWithProp = allContent.Where(n => n.HasProperty(PropertyAlias)).ToList();
			return ConvertIContentToAuditableContent(contentWithProp);
		}
	}

	/// <summary>
	/// Finds values of a property stored inside blocks (Block List, Block Grid, Rich Text blocks, and blocks nested in those) on all content nodes
	/// </summary>
	/// <param name="PropertyAlias">Alias of the element type property to look for</param>
	/// <param name="PublishedOnly">If true, only published nodes are checked, using their published values; otherwise the current (draft) values are used</param>
	/// <param name="NodeId">If greater than 0, only this content node is checked</param>
	/// <param name="NodePropertyAlias">If not empty, only blocks within this property of the content node are checked</param>
	public List<AuditableBlockPropertyValue> GetBlockPropertyValues(string PropertyAlias, bool PublishedOnly, int NodeId = 0, string NodePropertyAlias = "")
	{
		var results = new List<AuditableBlockPropertyValue>();
		var elementTypes = new Dictionary<Guid, IContentType?>();

		IContentType? GetElementType(Guid Key)
		{
			if (!elementTypes.TryGetValue(Key, out var contentType))
			{
				contentType = _Services.ContentTypeService!.Get(Key);
				elementTypes[Key] = contentType;
			}

			return contentType;
		}

		IEnumerable<IContent> contentToCheck;
		if (NodeId > 0)
		{
			var node = _Services.ContentService!.GetById(NodeId);
			contentToCheck = node != null ? new List<IContent> { node } : new List<IContent>();
		}
		else
		{
			contentToCheck = _AllContent.Any() ? _AllContent : GetAllContent();
		}

		foreach (var content in contentToCheck.Where(n => !PublishedOnly || n.Published))
		{
			AuditableContent? auditableContent = null;

			var properties = NodePropertyAlias != ""
				? content.Properties.Where(p => string.Equals(p.Alias, NodePropertyAlias, StringComparison.OrdinalIgnoreCase))
				: content.Properties;

			foreach (var property in properties)
			{
				foreach (var propertyValue in property.Values)
				{
					var storedValue = PublishedOnly ? propertyValue.PublishedValue : propertyValue.EditedValue;

					foreach (var match in BlockPropertyFinder.Find(property.Alias, storedValue, PropertyAlias))
					{
						auditableContent ??= ConvertIContentToAuditableContent(content);
						var elementType = GetElementType(match.ElementTypeKey);

						results.Add(new AuditableBlockPropertyValue
						{
							Node = auditableContent,
							NodePropertyAlias = property.Alias,
							Location = BlockPropertyFinder.FormatLocation(match.Path, key => GetElementType(key)?.Name ?? key.ToString()),
							ElementTypeAlias = elementType?.Alias ?? match.ElementTypeKey.ToString(),
							ElementTypeName = elementType?.Name ?? "",
							BlockKey = match.BlockKey,
							IsSettings = match.IsSettings,
							Culture = match.Culture ?? propertyValue.Culture,
							Value = match.Value
						});
					}
				}
			}
		}

		return results;
	}

	internal List<AuditableContent> LoopForAuditableContentNodes(IContent ThisNode)
	{
		var nodesList = new List<AuditableContent>();

		//Add current node, then loop for children
		AuditableContent auditContent = ConvertIContentToAuditableContent(ThisNode);
		nodesList.Add(auditContent);

		//figure out num of children
		long countChildren;
		var test = _Services.ContentService!.GetPagedChildren(ThisNode.Id, 0, 1, out countChildren);
		if (countChildren > 0)
		{
			long countTest;
			var allChildren = _Services.ContentService.GetPagedChildren(ThisNode.Id, 0,
				Convert.ToInt32(countChildren), out countTest);
			foreach (var childNode in allChildren.OrderBy(n => n.SortOrder))
			{
				nodesList.AddRange(LoopForAuditableContentNodes(childNode));
			}
		}

		return nodesList;
	}

	internal List<AuditableContent> LoopForAuditableContentNodes(IPublishedContent ThisNode)
	{
		var nodesList = new List<AuditableContent>();

		//Add current node, then loop for children
		AuditableContent auditContent = ConvertIPubContentToAuditableContent(ThisNode);
		nodesList.Add(auditContent);

		var hasChildren = ThisNode.Children() != null;
		if (hasChildren)
		{
			var allChildren = ThisNode.Children()!.ToList();
			foreach (var childNode in allChildren.OrderBy(n => n.SortOrder))
			{
				nodesList.AddRange(LoopForAuditableContentNodes(childNode));
			}
		}

		return nodesList;
	}


	private AuditableContent ConvertIContentToAuditableContent(IContent ThisIContent)
	{
		var ac = new AuditableContent();

		ac.UmbContentNode = ThisIContent;
		ac.IsPublished = ac.UmbContentNode.Published;
		ac.NodeId = ThisIContent.Id;
		ac.GuidKey = ThisIContent.Key;
		ac.NodeUdi = ThisIContent.GetUdi().ToString();
		ac.NodeName = ThisIContent.Name ?? "";
		ac.NodeContentTypeAlias = ThisIContent.ContentType.Alias;
		ac.NodeParentId = ThisIContent.ParentId;
		ac.NodeLevel = ThisIContent.Level;
		ac.NodeSortOrder = ThisIContent.SortOrder;
		ac.NodeCreateDate = ThisIContent.CreateDate;
		ac.NodeUpdateDate = ThisIContent.UpdateDate;


		if (ThisIContent.TemplateId != null)
		{
			var template = GetTemplate((int)ThisIContent.TemplateId);
			ac.TemplateAlias = template != null ? template.Alias : "[MISSING]";
		}
		else
		{
			ac.TemplateAlias = "[NONE]";
		}

		if (ac.UmbContentNode.Published)
		{
			try
			{
				var iPub = _UmbracoHelper.Content(ThisIContent.Id);
				ac.UmbPublishedNode = iPub;
				//ac.RelativeNiceUrl = iPub.Url(mode: UrlMode.Relative);
				//ac.FullNiceUrl = iPub.Url(mode: UrlMode.Absolute);
			}
			catch (Exception e)
			{
				//Get preview - unpublished
				var iPub = _UmbracoContext!.Content!.GetById(true, ThisIContent.Id);
				ac.UmbPublishedNode = iPub;
			}

			if (ac.UmbPublishedNode != null && ac.UmbPublishedNode.ItemType == PublishedItemType.Element)
			{
				_Logger.LogError($"SiteAuditorService.ConvertIContentToAuditableContent: Invalid Item Type (Element) on Node #{ac.UmbContentNode.Id} - Document Type = {ac.UmbContentNode.ContentType.Name}");
			}
			else
			{
				try
				{
					ac.RelativeNiceUrl = ac.UmbPublishedNode != null
						? ac.UmbPublishedNode.Url(mode: UrlMode.Relative)
						: "UNPUBLISHED";
					ac.FullNiceUrl = ac.UmbPublishedNode != null
						? ac.UmbPublishedNode.Url(mode: UrlMode.Absolute)
						: "UNPUBLISHED";
				}
				catch (Exception e)
				{
					_Logger.LogWarning(e,
						$"SiteAuditorService.ConvertIContentToAuditableContent: Unable to set Urls on Node #{ac.UmbContentNode.Id}");
				}
			}
		}

		ac.NodePath = _AuditorInfoService.NodePath(ThisIContent);
		ac.CreateUser = _AuditorInfoService.GetUser(ThisIContent.CreatorId);
		ac.UpdateUser = _AuditorInfoService.GetUser(ThisIContent.WriterId);

		return ac;
	}

	private List<AuditableContent> ConvertIContentToAuditableContent(List<IContent> ContentList)
	{
		var nodesList = new List<AuditableContent>();
		foreach (var content in ContentList)
		{
			nodesList.Add(ConvertIContentToAuditableContent(content));
		}

		return nodesList;
	}

	private AuditableContent ConvertIPubContentToAuditableContent(IPublishedContent PubContentNode)
	{
		var content = _UmbracoHelper.Content(PubContentNode.Id);

		var ac = new AuditableContent();
		if (content != null)
		{
			ac.UmbContentNode = null;
			ac.NodePath = _AuditorInfoService.PublishedContentNodePath(content);
			ac.TemplateAlias = GetTemplateAlias(content);
			ac.FullNiceUrl = content.Url(mode: UrlMode.Absolute);
			ac.RelativeNiceUrl = content.Url(mode: UrlMode.Relative);
			ac.IsPublished = true;

			ac.NodeId = content.Id;
			ac.GuidKey = content.Key;
			ac.NodeUdi = content.ToUdi().ToString();
			ac.NodeName = content.Name ?? "";
			ac.NodeContentTypeAlias = content.ContentType.Alias;
			ac.NodeParentId = content.Parent()?.Id ?? 0;
			ac.NodeLevel = content.Level;
			ac.NodeSortOrder = content.SortOrder;
			ac.NodeCreateDate = content.CreateDate;
			ac.NodeUpdateDate = content.UpdateDate;
		}

		ac.UmbPublishedNode = PubContentNode;
		ac.CreateUser = _AuditorInfoService.GetUser(PubContentNode.CreatorId);
		ac.UpdateUser = _AuditorInfoService.GetUser(PubContentNode.WriterId);

		return ac;
	}

	private List<AuditableContent> ConvertIPubContentToAuditableContent(List<IPublishedContent> ContentList)
	{
		var nodesList = new List<AuditableContent>();
		foreach (var content in ContentList)
		{
			nodesList.Add(ConvertIPubContentToAuditableContent(content));
		}

		return nodesList;
	}

	#endregion

	#region Media

	public List<IPublishedContent> GetAllIPubMedia()
	{
		var nodesList = new List<IPublishedContent>();

		var topLevelNodes = _UmbracoHelper.MediaAtRoot().OrderBy(n => n.SortOrder);

		foreach (var thisNode in topLevelNodes)
		{
			nodesList.AddRange(LoopForIPubMediaNodes(thisNode));
		}

		_AllIPubMedia = nodesList;
		return nodesList;
	}

	internal List<IPublishedContent> LoopForIPubMediaNodes(IPublishedContent ThisNode)
	{
		var nodesList = new List<IPublishedContent>();

		//Add current node, then loop for children
		nodesList.Add(ThisNode);


		var hasChildren = ThisNode.Children() != null;
		if (hasChildren)
		{
			var allChildren = ThisNode.Children()!.ToList();
			foreach (var childNode in allChildren.OrderBy(n => n.SortOrder))
			{
				nodesList.AddRange(LoopForIPubMediaNodes(childNode));
			}
		}

		return nodesList;
	}

	//public List<IMedia> GetAllMedia()
	//{
	//	var nodesList = new List<IMedia>();

	//	var topLevelNodes = _services.MediaService!.GetRootMedia().OrderBy(n => n.SortOrder);

	//	foreach (var thisNode in topLevelNodes)
	//	{
	//		nodesList.AddRange(LoopForMediaNodes(thisNode));
	//	}

	//	_AllMedia = nodesList;
	//	return nodesList;
	//}

	//internal List<IMedia> LoopForMediaNodes(IMedia ThisNode)
	//{
	//	var nodesList = new List<IMedia>();

	//	//Add current node, then loop for children
	//	nodesList.Add(ThisNode);

	//	//figure out num of children
	//	long countChildren;
	//	var test = _services.MediaService!.GetPagedChildren(ThisNode.Id, 0, 1, out countChildren);
	//	if (countChildren > 0)
	//	{
	//		long countTest;
	//		var allChildren =
	//			_services.MediaService.GetPagedChildren(ThisNode.Id, 0, Convert.ToInt32(countChildren), out countTest);
	//		foreach (var childNode in allChildren.OrderBy(n => n.SortOrder))
	//		{
	//			nodesList.AddRange(LoopForMediaNodes(childNode));
	//		}
	//	}

	//	return nodesList;
	//}

	#endregion

	#region AuditableMedia

	/// <summary>
	/// Gets all site nodes as AuditableMedia models
	/// </summary>
	/// <returns></returns>
	public List<AuditableMedia> GetMediaNodes()
	{
		if (_AllAuditableMedia.Any())
		{
			return _AllAuditableMedia.ToList();
		}

		var nodesList = new List<AuditableMedia>();

		var topLevelNodes = _UmbracoHelper.MediaAtRoot().OrderBy(n => n.SortOrder);

		foreach (var thisNode in topLevelNodes)
		{
			nodesList.AddRange(LoopForAuditableMediaNodes(thisNode));
		}

		_AllAuditableMedia = nodesList;
		return nodesList;
	}

	public List<AuditableMedia> GetMediaNodes(string MediaTypeAlias)
	{
		var nodesList = new List<AuditableMedia>();

		IEnumerable<IPublishedContent> allMedia;
		if (_AllIPubMedia.Any())
		{
			allMedia = _AllIPubMedia.ToList();
		}
		else
		{
			allMedia = GetAllIPubMedia().ToList();
		}

		var filtered = allMedia.Where(n => n.ContentType.Alias == MediaTypeAlias);

		foreach (var item in filtered)
		{
			nodesList.Add(ConvertIPubMediaToAuditableMedia(item));
		}

		return nodesList;
	}

	private AuditableMedia ConvertIPubMediaToAuditableMedia(IPublishedContent ThisIPubMedia)
	{
		var am = new AuditableMedia();

		//am.UmbMediaNode = _services.MediaService.GetById(ThisIPubMedia.Id);

		var iPub = ThisIPubMedia;
		am.UmbPublishedNode = ThisIPubMedia;

		if (iPub != null)
		{
			am.WidthPixels = ThisIPubMedia.Value<int>("umbracoWidth");
			am.HeightPixels = ThisIPubMedia.Value<int>("umbracoHeight");
			am.FileExtension = iPub.Value<string>("umbracoExtension");

			if (iPub.HasProperty("AltText"))
			{
				am.AltText = iPub.Value<string>("AltText");
			}
			else if (iPub.HasProperty("altText"))
			{
				am.AltText = iPub.Value<string>("altText");
			}

			am.SizeInBytes = ThisIPubMedia.Value<long>("umbracoBytes");
			if (am.SizeInBytes > 0)
			{
				am.SizeReadable = Dragonfly.NetHelpers.Strings.FileBytesToString(am.SizeInBytes);
			}

		}

		am.RelativeUrl = am.UmbPublishedNode != null
			? am.UmbPublishedNode.Url(mode: UrlMode.Relative)
			: "NONE";
		am.FullUrl = am.UmbPublishedNode != null
			? am.UmbPublishedNode.Url(mode: UrlMode.Absolute)
			: "NONE";

		if (am.UmbPublishedNode != null)
		{
			try
			{
				var uri = new Uri(am.UmbPublishedNode.Url(mode: UrlMode.Absolute));
				am.FileName = uri.Segments.Last();
			}
			catch (Exception e)
			{
				am.FileName = "NONE";
			}
		}
		else
		{
			am.FileName = "NONE";
		}

		am.NodePath = _AuditorInfoService.MediaNodePath(ThisIPubMedia);
		am.CreateUser = _AuditorInfoService.GetUser(ThisIPubMedia.CreatorId);
		am.UpdateUser = _AuditorInfoService.GetUser(ThisIPubMedia.WriterId);

		return am;
	}

	private List<AuditableMedia> ConvertIPubMediaToAuditableMedia(List<IPublishedContent> MediaList)
	{
		var nodesList = new List<AuditableMedia>();
		foreach (var media in MediaList)
		{
			nodesList.Add(ConvertIPubMediaToAuditableMedia(media));
		}

		return nodesList;
	}

	internal List<AuditableMedia> LoopForAuditableMediaNodes(IPublishedContent ThisNode)
	{
		var nodesList = new List<AuditableMedia>();

		//Add current node, then loop for children
		AuditableMedia auditContent = ConvertIPubMediaToAuditableMedia(ThisNode);
		nodesList.Add(auditContent);

		var hasChildren = ThisNode.Children() != null;
		if (hasChildren)
		{
			var allChildren = ThisNode.Children()!.ToList();
			foreach (var childNode in allChildren.OrderBy(n => n.SortOrder))
			{
				nodesList.AddRange(LoopForAuditableMediaNodes(childNode));
			}
		}

		return nodesList;
	}

	public List<AuditableMedia> GetMediaWithProperty(string PropertyAlias)
	{
		var allMedia = GetAllIPubMedia();
		var withProp = allMedia.Where(n => n.HasProperty(PropertyAlias)).ToList();

		return ConvertIPubMediaToAuditableMedia(withProp);
	}

	//internal List<AuditableMedia> LoopForAuditableMediaNodes(IMedia ThisNode)
	//{
	//	var nodesList = new List<AuditableMedia>();

	//	//Add current node, then loop for children
	//	AuditableMedia auditContent = ConvertIMediaToAuditableMedia(ThisNode);
	//	nodesList.Add(auditContent);

	//	//figure out num of children
	//	long countChildren;
	//	var test = _services.MediaService!.GetPagedChildren(ThisNode.Id, 0, 1, out countChildren);
	//	if (countChildren > 0)
	//	{
	//		long countTest;
	//		var allChildren = _services.MediaService.GetPagedChildren(ThisNode.Id, 0,
	//			Convert.ToInt32(countChildren), out countTest);
	//		foreach (var childNode in allChildren.OrderBy(n => n.SortOrder))
	//		{
	//			nodesList.AddRange(LoopForAuditableMediaNodes(childNode));
	//		}
	//	}

	//	return nodesList;
	//}

	//private AuditableMedia ConvertIMediaToAuditableMedia(IMedia ThisIMedia)
	//{
	//	var am = new AuditableMedia();

	//	//am.UmbMediaNode = ThisIMedia;

	//	var iPub = _umbracoHelper.Media(ThisIMedia.Id);
	//	am.UmbPublishedNode = iPub;

	//	if (iPub != null)
	//	{
	//		am.WidthPixels = ThisIMedia.GetValue<int>("umbracoWidth");
	//		am.HeightPixels = ThisIMedia.GetValue<int>("umbracoHeight");
	//		am.FileExtension = iPub.Value<string>("umbracoExtension");

	//		if (iPub.HasProperty("AltText"))
	//		{
	//			am.AltText = iPub.Value<string>("AltText");
	//		}
	//		else if (iPub.HasProperty("altText"))
	//		{
	//			am.AltText = iPub.Value<string>("altText");
	//		}

	//		am.SizeInBytes = ThisIMedia.GetValue<long>("umbracoBytes");
	//		if (am.SizeInBytes > 0)
	//		{
	//			am.SizeReadable = Dragonfly.NetHelpers.Strings.FileBytesToString(am.SizeInBytes);
	//		}

	//	}

	//	am.RelativeUrl = am.UmbPublishedNode != null
	//		? am.UmbPublishedNode.Url(mode: UrlMode.Relative)
	//		: "NONE";
	//	am.FullUrl = am.UmbPublishedNode != null
	//		? am.UmbPublishedNode.Url(mode: UrlMode.Absolute)
	//		: "NONE";

	//	am.NodePath = _auditorInfoService.NodePath(ThisIMedia);
	//	am.CreateUser = _auditorInfoService.GetUser(ThisIMedia.CreatorId);
	//	am.UpdateUser = _auditorInfoService.GetUser(ThisIMedia.WriterId);

	//	return am;
	//}

	//private List<AuditableMedia> ConvertIMediaToAuditableMedia(List<IMedia> MediaList)
	//{
	//	var nodesList = new List<AuditableMedia>();
	//	foreach (var media in MediaList)
	//	{
	//		nodesList.Add(ConvertIMediaToAuditableMedia(media));
	//	}

	//	return nodesList;
	//}



	#endregion

	#region DocTypes

	/// <summary>
	/// Get a ContentType model for a Doctype by its alias
	/// </summary>
	/// <param name="DocTypeAlias"></param>
	/// <returns></returns>
	public IContentType? GetContentTypeByAlias(string DocTypeAlias)
	{
		return _Services.ContentTypeService!.Get(DocTypeAlias);
	}

	/// <summary>
	/// Gets list of all DocTypes on site as IContentType models
	/// </summary>
	/// <returns></returns>
	public IEnumerable<IContentType> GetAllDocTypes()
	{
		var list = new List<IContentType>();

		var doctypes = _Services.ContentTypeService!.GetAll();

		foreach (var type in doctypes)
		{
			list.Add(type);
		}

		return list;
	}

	/// <summary>
	/// Gets list of all DocTypes on site as IContentType models (uses saved list, if available)
	/// </summary>
	/// <returns></returns>
	public IEnumerable<IContentTypeComposition> GetAllCompositions()
	{
		if (_AllContentTypeComps.Any())
		{
			return _AllContentTypeComps;
		}
		else
		{
			var doctypes = _Services.ContentTypeService!.GetAll();
			var comps = doctypes.SelectMany(n => n.ContentTypeComposition);

			_AllContentTypeComps = comps.DistinctBy(n => n.Id);

			return _AllContentTypeComps;
		}

	}

	/// <summary>
	/// Gets list of all DocTypes on site as AuditableDoctype models
	/// </summary>
	/// <returns></returns>
	public IEnumerable<AuditableDocType> GetAuditableDocTypes()
	{
		var list = new List<AuditableDocType>();

		var doctypes = _Services.ContentTypeService!.GetAll();

		foreach (var type in doctypes)
		{
			list.Add(ConvertIContentTypeToAuditableDocType(type));
		}

		return list;
	}

	public AuditableDocType GetAuditableDocType(IContentType ContentType)
	{
		return ConvertIContentTypeToAuditableDocType(ContentType);
	}

	public AuditableDocType? GetAuditableDocTypeByAlias(string ElementTypeAlias)
	{
		var ct = GetContentTypeByAlias(ElementTypeAlias);
		if (ct != null)
		{
			return ConvertIContentTypeToAuditableDocType(ct);
		}
		else
		{
			return null;
		}
	}

	private AuditableDocType ConvertIContentTypeToAuditableDocType(IContentType ContentType)
	{
		var adt = new AuditableDocType();
		adt.ContentType = ContentType;
		adt.Name = ContentType.Name != null ? ContentType.Name : "UNKNOWN";
		adt.Alias = ContentType.Alias;
		adt.GuidKey = ContentType.Key;
		adt.Id = ContentType.Id;
		adt.IsElement = ContentType.IsElement;

		if (ContentType.DefaultTemplate != null)
		{
			adt.DefaultTemplateName =
				ContentType.DefaultTemplate.Name != null ? ContentType.DefaultTemplate.Name : "[UNKNOWN]";
		}
		else
		{
			adt.DefaultTemplateName = "[NONE]";
		}

		var templates = new Dictionary<int, string>();
		if (ContentType.AllowedTemplates != null)
		{
			foreach (var template in ContentType.AllowedTemplates)
			{
				templates.Add(template.Id, template.Alias);
			}
		}

		adt.AllowedTemplates = templates;

		var hasComps = new Dictionary<int, string>();
		foreach (var comp in ContentType.ContentTypeComposition)
		{
			hasComps.Add(comp.Id, comp.Alias);
		}

		adt.CompositionsUsed = hasComps;

		var allCompsIds = GetAllCompositions().Select(n => n.Id);

		adt.IsComposition = allCompsIds.Contains(ContentType.Id);

		adt.HasContentNodes = _Services.ContentTypeService!.HasContentNodes(ContentType.Id);

		adt.FolderPaths = GetFolderContainerPath(ContentType);

		return adt;
	}

	private List<string> GetFolderContainerPath(IContentType ContentType)
	{
		var folders = new List<string>();
		var ids = ContentType.Path.Split(',');

		try
		{
			//The final one is the DataType, so exclude it
			foreach (var sId in ids.Take(ids.Length - 1))
			{
				if (sId != "-1")
				{
					var container = _Services.ContentTypeService!.GetContainer(Convert.ToInt32(sId));
					if (container != null && container.Name != null)
					{
						folders.Add(container.Name);
					}
				}
			}
		}
		catch (Exception e)
		{
			folders.Add("~ERROR~");
			var msg =
				$"Error in 'GetFolderContainerPath()' for ContentType {ContentType.Id} - '{ContentType.Name}'";
			_Logger.LogError(e, msg);
		}

		return folders;
	}


	#endregion

	#region MediaTypes

	public IList<IMediaType> GetAllMediaTypes()
	{
		var list = new List<IMediaType>();

		var types = _Services.MediaTypeService!.GetAll();

		foreach (var type in types)
		{
			list.Add(type);
		}

		return list;
	}

	#endregion

	#region AuditableProperties

	public AuditablePropertiesForDocType AllProperties()
	{
		var allProps = new AuditablePropertiesForDocType();
		allProps.PropsForDoctype = "[All]";
		List<AuditableProperty> propertiesList = new List<AuditableProperty>();

		var allDocTypes = _Services.ContentTypeService!.GetAll();

		foreach (var docType in allDocTypes)
		{
			//var ct = _services.ContentTypeService.Get(docTypeAlias);

			foreach (var prop in docType.PropertyTypes)
			{
				//test for the same property already in list
				if (propertiesList.Exists(i =>
						i.UmbPropertyType != null
						&& i.UmbPropertyType?.Alias == prop.Alias
						& i.UmbPropertyType?.Name == prop.Name
						& i.UmbPropertyType?.DataTypeId == prop.DataTypeId))
				{
					//Add current DocType to existing property
					var info = new PropertyDoctypeInfo(docType);

					propertiesList.Find(i =>
							i.UmbPropertyType?.Alias == prop.Alias
						)
						?.AllDocTypes.Add(info);
				}
				else
				{
					//Add new property
					AuditableProperty auditProp = PropertyTypeToAuditableProperty(prop);

					var info = new PropertyDoctypeInfo(docType);

					auditProp.AllDocTypes.Add(info);
					propertiesList.Add(auditProp);
				}
			}
		}

		allProps.AllProperties = propertiesList;
		return allProps;
	}

	public AuditablePropertiesForDocType AllPropertiesForDocType(string DocTypeAlias)
	{
		var allProps = new AuditablePropertiesForDocType();
		allProps.PropsForDoctype = DocTypeAlias;
		List<AuditableProperty> propertiesList = new List<AuditableProperty>();

		var ct = _Services.ContentTypeService!.Get(DocTypeAlias);
		var propsDone = new List<int>();

		//First, compositions
		if (ct != null)
		{
			foreach (var comp in ct.ContentTypeComposition)
			{
				foreach (var group in comp.CompositionPropertyGroups)
				{
					if (group.PropertyTypes != null)
						foreach (var prop in group.PropertyTypes)
						{
							AuditableProperty auditProp = PropertyTypeToAuditableProperty(prop);

							auditProp.InComposition = comp.Name ?? "";
							auditProp.GroupName = group.Name ?? "";

							propertiesList.Add(auditProp);
							propsDone.Add(prop.Id);
						}
				}
			}

			//Next, non-comp properties
			foreach (var group in ct.CompositionPropertyGroups)
			{
				if (group.PropertyTypes != null)
					foreach (var prop in group.PropertyTypes)
					{
						//check if already added...
						if (!propsDone.Contains(prop.Id))
						{
							AuditableProperty auditProp = PropertyTypeToAuditableProperty(prop);
							auditProp.GroupName = group.Name ?? "";
							auditProp.InComposition = "~NONE";
							propertiesList.Add(auditProp);
						}
					}
			}
		}

		allProps.AllProperties = propertiesList;
		return allProps;
	}

	public IList<AuditableProperty> AllPropertiesForDataType(AuditableDataType DataType)
	{
		var matchingProps= new List<AuditableProperty>();

		var allProps = AllProperties();

		foreach (var prop in allProps.AllProperties)
		{
			if (prop.UmbPropertyType != null && prop.UmbPropertyType.DataTypeId == DataType.Id)
			{
				matchingProps.Add((AuditableProperty)prop);
			}
		}

		return matchingProps.ToList();
	}


	/// <summary>
	/// Meta data about a Property for Auditing purposes.
	/// </summary>
	/// <param name="UmbPropertyType"></param>
	private AuditableProperty PropertyTypeToAuditableProperty(IPropertyType UmbPropertyType)
	{
		var ap = new AuditableProperty();
		ap.UmbPropertyType = UmbPropertyType;

		ap.DataType = _AuditorInfoService.GetDataType(UmbPropertyType);
		ap.DataTypeElementTypes = ap.DataType != null ? GetAllDataTypeElementsList(ap.DataType) : new List<string>();
		ap.DataTypeConfigType = ap.DataType != null && ap.DataType.ConfigurationObject != null
			? ap.DataType.ConfigurationObject.GetType()
			: null;
		try
		{
			var configDict = (Dictionary<string, object>)ap.DataType.ConfigurationData;
			ap.DataTypeConfigDictionary = configDict;
		}
		catch (Exception e)
		{
			//ignore
			ap.DataTypeConfigDictionary = new Dictionary<string, object>();
		}

		//var  docTypes = AuditHelper.GetDocTypesForProperty(UmbPropertyType.Alias);
		// this.DocTypes = new List<string>();

		//if (ap.DataType.EditorAlias.Contains("NestedContent"))
		//{
		//	ap.IsNestedContent = true;
		//	var config = (NestedContentConfiguration)ap.DataType.Configuration;
		//	//var contentJson = ["contentTypes"];

		//	//var types = JsonConvert
		//	//    .DeserializeObject<IEnumerable<NestedContentContentTypesConfigItem>>(contentJson);
		//	ap.NestedContentDocTypesConfig = config.ContentTypes;
		//}

		return ap;
	}

	/// <summary>
	/// Get a list of all DocTypes which contain a property of a specified Alias
	/// </summary>
	/// <param name="PropertyAlias"></param>
	/// <returns></returns>
	public List<PropertyDoctypeInfo> GetDocTypesForProperty(string PropertyAlias)
	{
		var docTypesList = new List<PropertyDoctypeInfo>();

		var allDocTypes = _Services.ContentTypeService!.GetAll();

		foreach (var docType in allDocTypes)
		{
			var matchingProps = docType.CompositionPropertyTypes.Where(n => n.Alias == PropertyAlias).ToList();
			if (matchingProps.Any())
			{
				foreach (var prop in matchingProps)
				{
					var x = new PropertyDoctypeInfo(docType);

					var matchingGroups = docType.PropertyGroups.Where(n => n.PropertyTypes.Contains(prop.Alias))
						.ToList();
					if (matchingGroups != null && matchingGroups.Any())
					{
						x.GroupName = matchingGroups.First().Name!;
					}

					docTypesList.Add(x);
				}
			}
		}

		return docTypesList;
	}

	private Dictionary<IPropertyType, string> PropsWithDocTypes()
	{
		var properties = new Dictionary<IPropertyType, string>();
		var docTypes = _Services.ContentTypeService!.GetAll();
		foreach (var doc in docTypes)
		{
			foreach (var prop in doc.PropertyTypes)
			{
				properties.Add(prop, doc.Alias);
			}
		}

		return properties;
	}

	#endregion

	#region AuditableDataTypes

	public IList<AuditableDataType> AllDataTypes()
	{

		if (_AllDataTypes.Any())
		{
			return _AllDataTypes.ToList();
		}

		var list = new List<AuditableDataType>();
		var datatypes = GetAllDataTypeEntities();

		var properties = PropsWithDocTypes();

		foreach (var dt in datatypes)
		{
			var adt = new AuditableDataType();
			adt.Name = dt.Name ?? "";
			adt.EditorAlias = dt.EditorAlias;
			adt.GuidKey = dt.Key;
			adt.Id = dt.Id;
			adt.FolderPath = GetFolderContainerPath(dt);
			adt.UsesElementsDirectly = GetDirectDataTypeElements(dt);
			adt.UsesElementsAll = GetAllDataTypeElementsList(dt);

			//adt.ConfigurationJson = dt.Configuration!=null? JsonSerializer.Serialize(dt.Configuration): "";
			adt.ConfigurationJson = SerializeDataTypeConfiguration(dt);

			var matchingProps = properties.Where(p => p.Key.DataTypeId == dt.Id);
			adt.UsedOnProperties = matchingProps;

			list.Add(adt);
		}

		//cache
		_AllDataTypes = list;

		return list;
	}

	// Umbraco's data type service is async-only for listing; the reports are built synchronously.
	private IEnumerable<IDataType> GetAllDataTypeEntities()
	{
		return _Services.DataTypeService.GetAllAsync().GetAwaiter().GetResult();
	}

	private IEnumerable<DataTypesWithElements> GetAllDataTypesWithElements()
	{
		if (_AllDataTypesWithElements != null)
		{
			return _AllDataTypesWithElements;
		}

		var list = new List<DataTypesWithElements>();
		var datatypes = GetAllDataTypeEntities();

		foreach (var dt in datatypes)
		{
			var directTypes = GetDirectElementsForDataType(dt);
			foreach (var type in directTypes)
			{
				var x = new DataTypesWithElements();
				x.DataTypeName = dt.Name;
				x.DataTypeId = dt.Id;
				x.ElementTypeAlias = type;

				list.Add(x);
			}
		}

		//cache
		_AllDataTypesWithElements = list;

		return list;

	}

	public IEnumerable<AuditableDataType> AllDataTypesUsingElement(string ElementTypeAlias)
	{
		var allDatatypes = AllDataTypes();
		return allDatatypes.Where(n => n.UsesElementsAll.Contains(ElementTypeAlias));
	}

	public IEnumerable<AuditableDataType> AllDataTypesUsingElementDirectly(string ElementTypeAlias)
	{
		var allDatatypes = AllDataTypes();
		return allDatatypes.Where(n => n.UsesElementsDirectly.Contains(ElementTypeAlias));
	}

	public AuditableDataType? GetAuditableDataType(int DataTypeId)
	{
		var allDatatypes = AllDataTypes();
		var matches = allDatatypes.Where(n => n.Id == DataTypeId);
		if (matches.Any())
		{
			return matches.First();
		}

		return null;
	}
	private IEnumerable<string> GetAllDataTypeElementsList(IDataType dt)
	{
		var allElementsList = new List<string>();

		var allTypes = GetAllDataTypesWithElements().ToList();

		var directTypes = allTypes.Where(n => n.DataTypeId == dt.Id).Select(n => n.ElementTypeAlias).ToList();
		allElementsList.AddRange(directTypes);

		//Recursive testing - build up a list of all possible related elements
		foreach (var elementTypeAlias in directTypes)
		{
			allElementsList.AddRange(LoopElements(elementTypeAlias, allTypes, new HashSet<string>()));
		}

		return allElementsList.Distinct();
	}

	private IEnumerable<string> GetDirectDataTypeElements(IDataType dt)
	{
		var allElementsList = new List<string>();

		var allTypes = GetAllDataTypesWithElements().ToList();

		var directTypes = allTypes.Where(n => n.DataTypeId == dt.Id).Select(n => n.ElementTypeAlias).ToList();
		allElementsList.AddRange(directTypes);

		return allElementsList.Distinct();
	}

	private IEnumerable<string> LoopElements(string ElementAlias, List<DataTypesWithElements> AllTypes,
		HashSet<string> VisitedElements)
	{
		var elementsList = new List<string>();

		// Check if the element has been visited
		if (VisitedElements.Contains(ElementAlias))
		{
			return elementsList;
		}

		// Mark the element as visited
		VisitedElements.Add(ElementAlias);

		// Process the element
		var docType = _Services.ContentTypeService.Get(ElementAlias);
		if (docType != null)
		{
			var properties = docType.CompositionPropertyTypes;

			foreach (var property in properties)
			{
				//var dt = _services.DataTypeService.GetDataType();
				var dtElements = AllTypes.Where(n => n.DataTypeId == property.DataTypeId)
					.Select(n => n.ElementTypeAlias)
					.ToList();
				elementsList.AddRange(dtElements);

				foreach (var element in dtElements)
				{
					elementsList.AddRange(LoopElements(element, AllTypes, VisitedElements));
				}
			}
		}

		return elementsList;
	}


	private List<string> UmbracoStandardPropEditors()
	{
		return new List<string>()
		{
			{ "Umbraco.BlockList" },
			{ "Umbraco.CheckBoxList" },
			{ "Umbraco.ColorPicker" },
			{ "Umbraco.Decimal" },
			{ "Umbraco.ColorPicker.EyeDropper" },
			{ "Umbraco.ContentPicker" },
			{ "Umbraco.DateTime" },
			{ "Umbraco.DropDown.Flexible" },
			{ "Umbraco.Grid" },
			{ "Umbraco.ImageCropper" },
			{ "Umbraco.Integer" },
			{ "Umbraco.Label" },
			{ "Umbraco.ListView" },
			{ "Umbraco.MarkdownEditor" },
			{ "Umbraco.MediaPicker" },
			{ "Umbraco.MediaPicker3" },
			{ "Umbraco.MemberPicker" },
			{ "Umbraco.MultiNodeTreePicker" },
			{ "Umbraco.MultipleTextstring" },
			{ "Umbraco.MultiUrlPicker" },
			{ "Umbraco.NestedContent" },
			{ "Umbraco.RadioButtonList" },
			{ "Umbraco.Tags" },
			{ "Umbraco.TextArea" },
			{ "Umbraco.TextBox" },
			{ "Umbraco.TinyMCE" },
			{ "Umbraco.TrueFalse" },
			{ "Umbraco.UploadField" },
			{ "UmbracoForms.FormPicker" },
			{ "UmbracoForms.ThemePicker" }
		};

	}

	private List<string> PackagePropEditorsWithoutDocTypeConfig()
	{
		return new List<string>()
		{
			{ "Umbraco.Community.Contentment.CodeEditor" },
			{ "Umbraco.Community.Contentment.DataList" },
			{ "Umbraco.Community.Contentment.TemplatedLabel" },
			{ "Umbraco.Community.Contentment.RenderMacro" },
			{ "Umbraco.Community.Contentment.EditorNotes" },
			{ "Dragonfly.Theming.ThemePicker" },
			{ "Dragonfly.Theming.CssOverridePicker" },
			{ "our.iconic" },
			{ "Dawoe.OEmbedPickerPropertyEditor" },
			{ "Vokseverk.KeyValueEditor" }

		};
	}

	private List<string> ConfigKeysRepresentingDocType()
	{
		return new List<string>()
		{
			{ "doctype" },
			{ "doctypes" },
			{ "contenttype" },
			{ "contenttypes" },
			{ "element" },
			{ "elements" },
			{ "elementtype" },
			{ "elementtypes" }
		};
	}


	/// <summary>
	/// System.Text.Json is used because some package editors store their configuration
	/// as JsonObject, which Newtonsoft.Json cannot serialize (self-referencing 'Parent').
	/// </summary>
	private static string SerializeDataTypeConfiguration(IDataType dt)
	{
		return dt.ConfigurationObject != null
			? System.Text.Json.JsonSerializer.Serialize(dt.ConfigurationObject)
			: "";
	}

	private IEnumerable<string> GetDirectElementsForDataType(IDataType dt)
	{
		var functionName = "GetDirectElementsForDataType()";
		var elementTypesList = new List<string>();

		if (dt.ConfigurationObject is null)
		{
			return elementTypesList;
		}

		try
		{
			string configJson = SerializeDataTypeConfiguration(dt);
			List<string> keyStrGuids = new List<string>();
			List<Guid> keyGuids = new List<Guid>();

			//Known PropertyEditors with Config Models representing DocTypes
			switch (dt.EditorAlias)
			{
				//Legacy built-in - [Obsolete("The grid is obsolete, will be removed in V13")]
				case "Umbraco.Grid":
					//Would need to read the global grideditors.config and recognize doctypealiases
					//- "IGridConfig config" passed-in via DI (ex: https://github.com/umbraco/Umbraco-CMS/blob/93415a9957f5a0f4dd057de56f0cd9520ac9313e/src/Umbraco.Infrastructure/PropertyEditors/ValueConverters/GridValueConverter.cs#L21)

					//	{"Items":{"styles":[], "config":[], "columns":12, "templates":[{"name":"Full", "sections":[{"grid":12}]}], "layouts":[{"name":"2 Columns", "areas":[{"grid":6, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":6, "allowAll":false, "allowed":["LinkList", "macro"]}]}, {"name":"3 Columns", "areas":[{"grid":4, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":4, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":4, "allowAll":false, "allowed":["LinkList", "macro"]}]}, {"name":"4 Columns", "areas":[{"grid":3, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":3, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":3, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":3, "allowAll":false, "allowed":["LinkList", "macro"]}]}, {"name":"6 Columns", "areas":[{"grid":2, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":2, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":2, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":2, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":2, "allowAll":false, "allowed":["LinkList", "macro"]}, {"grid":2, "allowAll":false, "allowed":["LinkList", "macro"]}]}]}, "Rte":{"toolbar":[], "stylesheets":["umbraco-rte"], "dimensions":{"height":500}, "maxImageSize":500}, "MediaParentId":null, "IgnoreUserStartNodes":false}
					//var gridConfig =(Umbraco.Cms.Core.PropertyEditors.NestedContentConfiguration)dt.Configuration; JsonSerializer.Deserialize<UmbracoGridConfig>(configJson);
					//if (gridConfig != null)
					//{
					//	var areas = gridConfig.Items.Layouts.SelectMany(l => l.Areas);
					//	var x = areas.Select(a=> a.Allowed.)
					//}
					break;

				//Legacy built-in [Obsolete("Nested content is obsolete, will be removed in V17")]
				//case "Umbraco.NestedContent":
				//	var nestedContentConfig =
				//		(Umbraco.Cms.Core.PropertyEditors.NestedContentConfiguration)dt
				//			.Configuration; //JsonSerializer.Deserialize<NestedContentConfig>(configJson);
				//	if (nestedContentConfig != null && nestedContentConfig.ContentTypes != null)
				//	{
				//		var types = nestedContentConfig.ContentTypes.ToList();
				//		elementTypesList.AddRange(types.Select(c => c.Alias));
				//	}

				//	break;

				//Built-in (v. 10+)
				case "Umbraco.BlockList":
					var blockListConfig =
						(Umbraco.Cms.Core.PropertyEditors.BlockListConfiguration)dt
							.ConfigurationObject; //JsonSerializer.Deserialize<UmbracoBlockListConfig>(configJson);
					if (blockListConfig != null)
					{
						keyGuids.AddRange(blockListConfig.Blocks.Select(b => b.ContentElementTypeKey));
						var settingsKeys = blockListConfig.Blocks.Where(b => b.SettingsElementTypeKey != null)
							.Select(b => b.SettingsElementTypeKey).ToList();

						if (settingsKeys.Any())
						{
							foreach (var guid in settingsKeys)
							{
								keyGuids.Add(guid.Value);
							}
						}
					}

					break;

				//Built-in (v. 13+)
				case "Umbraco.BlockGrid":
					var blockGridConfig = (Umbraco.Cms.Core.PropertyEditors.BlockGridConfiguration)dt.ConfigurationObject;//JsonSerializer.Deserialize<UmbracoBlockListConfig>(configJson);
					if (blockGridConfig != null)
					{
						keyGuids.AddRange(blockGridConfig.Blocks.Select(b => b.ContentElementTypeKey));
						var settingsKeys = blockGridConfig.Blocks.Where(b => b.SettingsElementTypeKey != null)
							.Select(b => b.SettingsElementTypeKey).ToList();

						if (settingsKeys.Any())
						{
							foreach (var guid in settingsKeys)
							{
								keyGuids.Add(guid.Value);
							}
						}
					}
					//_Logger.LogWarning(
					//	$"SiteAuditorService.{functionName}: Unknown Editor '{dt.EditorAlias}' with Config Model {dt.Configuration.ToString()} - needs processing?");

					break;

				//Packages
				case "SimpleTreeMenu":
					JsonObject? stmConfig = JsonObject.Parse(configJson)!.AsObject();
					if (stmConfig != null)
					{
						if (stmConfig["doctype"] != null)
						{
							var docType = stmConfig["doctype"].GetValue<string>();
							elementTypesList.Add(docType);
						}
					}
					/*public partial class SimpleTreeMenuConfig
						{
							[JsonPropertyName("doctype")]
							public string Doctype { get; set; }

							[JsonPropertyName("nameTemplate")]
							public string NameTemplate { get; set; }

							[JsonPropertyName("levels")]
							public long Levels { get; set; }
						}*/
					//{"doctype":"ElementNavItem", "nameTemplate":"{{$index + 1}}. {{DisplayTitle ? DisplayTitle : Link[0][\"name\"] ? Link[0][\"name\"]: \"NONE\"}}", "levels":3}
					
					break;

				default: //Unknown PropertyEditors, look for clues

					if (dt.ConfigurationObject is Dictionary<string, object>)
					{
						//If there is a dictionary of config keys, look for doc type-related keys

						var configDict = dt.ConfigurationData;

						//Check for likely key names
						var keyFound = false;
						foreach (var keyName in ConfigKeysRepresentingDocType())
						{
							if (configDict.ContainsKey(keyName))
							{
								keyFound = true;
								var configVal = configDict[keyName];

								var guidVals = new List<Guid>();

								if (configVal is IEnumerable<string>)
								{
									elementTypesList.AddRange((IEnumerable<string>)configVal);
								}
								else if (configVal is string)
								{
									elementTypesList.Add((string)configVal);
								}
								else if (configVal is IEnumerable<Guid>)
								{
									guidVals.AddRange((IEnumerable<Guid>)configVal);
								}
								else if (configVal is Guid)
								{
									guidVals.Add((Guid)configVal);
								}
								else
								{
									_Logger.LogWarning(
										$"SiteAuditorService.{functionName}: Unknown Editor '{dt.EditorAlias}' includes config key '{keyName}' of unprocessed type {configVal.GetType().ToString()}");
								}

								//Lookup any GUIDs
								if (guidVals.Any())
								{
									foreach (var guid in guidVals)
									{
										var contentType = _Services.ContentTypeService.Get(guid);
										if (contentType != null)
										{
											elementTypesList.Add(contentType.Alias);
										}
									}
								}
							}
						}

						if (!keyFound)
						{
							//If not a standard prop editor... or known prop editor
							if (!UmbracoStandardPropEditors().Contains(dt.EditorAlias) &&
								!PackagePropEditorsWithoutDocTypeConfig().Contains(dt.EditorAlias))
							{
								_Logger.LogWarning(
									$"SiteAuditorService.{functionName}: Unknown Editor '{dt.EditorAlias}' includes unprocessed config keys {string.Join(", ", configDict.Keys)}");
							}
						}
					}
					else if (!UmbracoStandardPropEditors().Contains(dt.EditorAlias) &&
							 !PackagePropEditorsWithoutDocTypeConfig().Contains(dt.EditorAlias))
					{
						//If not a standard prop editor... or known editor

						_Logger.LogWarning(
							$"SiteAuditorService.{functionName}: Unknown Editor '{dt.EditorAlias}' with Config Model {dt.ConfigurationObject.ToString()} - needs processing?");
					}

					break;
			}

			//Process any located GUIDs into content types
			if (keyStrGuids.Any())
			{
				foreach (var sGuid in keyStrGuids)
				{
					var guid = Guid.Parse(sGuid);
					keyGuids.Add(guid);
				}
			}

			if (keyGuids.Any())
			{
				foreach (var guid in keyGuids)
				{
					var contentType = _Services.ContentTypeService.Get(guid);
					if (contentType != null)
					{
						elementTypesList.Add(contentType.Alias);
					}
				}
			}

		}
		catch (Exception e)
		{
			_Logger.LogError(e,
				$"SiteAuditorService.{functionName}: Error on '{dt.EditorAlias}' with config: {dt.ConfigurationObject}");
		}

		return elementTypesList.Distinct();
	}

	private List<string> GetFolderContainerPath(IDataType DataType)
	{
		var folders = new List<string>();
		var ids = DataType.Path.Split(',');

		try
		{
			//The final one is the DataType, so exclude it
			foreach (var sId in ids.Take(ids.Length - 1))
			{
				if (sId != "-1")
				{
					var container = _Services.EntityService.Get(Convert.ToInt32(sId));
					folders.Add(container.Name);
				}
			}
		}
		catch (Exception e)
		{
			folders.Add("~ERROR~");
			var msg = $"Error in 'GetFolderContainerPath()' for DataType {DataType.Id} - '{DataType.Name}'";
			_Logger.LogError(e, msg);
		}

		return folders;
	}



	#endregion

	#region Special Queries

	public GroupingCollection<AuditableContent> TemplatesUsedOnContent()
	{
		var allContent = GetContentNodes(false);
		var allContentTemplates =
			new GroupingCollection<AuditableContent>(allContent); //allContent.Select(n => n.TemplateAlias);
		allContentTemplates.GroupItems(n => n.TemplateAlias);
		return allContentTemplates; //.GroupBy(n => n);
	}

	public List<ITemplate> TemplatesNotUsedOnContent()
	{
		var allTemplates = GetAllTemplates();
		//var allTemplateAliases = _services.FileService.GetTemplates().Select(n => n.Alias).ToList();

		var allContent = GetContentNodes(false);

		var contentTemplatesInUse = allContent.Select(n => n.TemplateAlias).Distinct().ToList();

		var templatesWithoutContent = allTemplates.Where(t => !contentTemplatesInUse.Contains(t.Alias)).ToList();

		return templatesWithoutContent.OrderBy(n => n.Alias).ToList();

	}

	#endregion

	#region AuditableTemplates

	public IEnumerable<AuditableTemplate> GetAuditableTemplates()
	{
		var list = new List<AuditableTemplate>();
		var templates = GetAllTemplates();

		var content = GetContentNodes(false).ToList();
		var docTypes = GetAllDocTypes().ToList();

		foreach (var temp in templates)
		{
			var at = new AuditableTemplate();
			at.Name = temp.Name;
			at.Alias = temp.Alias;
			at.GuidKey = temp.Key;
			at.Id = temp.Id;
			at.Udi = temp.GetUdi();
			at.FolderPath = GetFolderContainerPath(temp);
			at.IsMaster = temp.IsMasterTemplate;
			at.HasMaster = temp.MasterTemplateAlias ?? "";
			at.CodeLength = temp.Content != null ? temp.Content.Length : 0;
			at.CreateDate = temp.CreateDate;
			at.UpdateDate = temp.UpdateDate;
			at.OriginalPath = temp.OriginalPath;
			//at.XXX = temp.;
			//at.XXX = temp.UpdateDate;
			//at.ConfigurationJson = JsonConvert.SerializeObject(temp.Configuration);

			var matchingContent = content.Where(p => p.TemplateAlias == temp.Alias);
			at.UsedOnContent = matchingContent.Count();

			var doctypesAllowed = docTypes.Where(n => n.IsAllowedTemplate(temp.Id));
			if (doctypesAllowed.Any())
			{
				at.IsAllowedOn = doctypesAllowed;
			}
			else
			{
				at.IsAllowedOn = new List<IContentType>();
			}

			var doctypeDefault = docTypes.Where(n => n.DefaultTemplate != null && n.DefaultTemplate.Id == temp.Id);
			if (doctypeDefault.Any())
			{
				at.DefaultTemplateFor = doctypeDefault;
			}
			else
			{
				at.DefaultTemplateFor = new List<IContentType>();
			}

			list.Add(at);
		}

		return list;
	}

	private List<string> GetFolderContainerPath(ITemplate Template)
	{
		var folders = new List<string>();
		var ids = Template.Path.Split(',');

		try
		{
			//The final one is the current item, so exclude it
			foreach (var sId in ids.Take(ids.Length - 1))
			{
				if (sId != "-1")
				{
					var container = GetTemplate(Convert.ToInt32(sId));
					folders.Add(container.Name);
				}
			}
		}
		catch (Exception e)
		{
			folders.Add("~ERROR~");
			var msg = $"Error in 'GetFolderContainerPath()' for Template {Template.Id} - '{Template.Name}'";
			_Logger.LogError(e, msg);
		}

		return folders;
	}

	private string GetTemplateAlias(IContent Content)
	{
		string templateAlias = "NONE";
		if (Content.TemplateId != null)
		{
			var template = GetTemplate((int)Content.TemplateId);
			templateAlias = template.Alias;
		}

		return templateAlias;
	}

	private string GetTemplateAlias(IPublishedContent Content)
	{
		string templateAlias = "NONE";
		if (Content.TemplateId != null)
		{
			var template = GetTemplate((int)Content.TemplateId);
			templateAlias = template.Alias;
		}

		return templateAlias;
	}

	// Umbraco's template service is async-only; the reports are built synchronously.
	private ITemplate? GetTemplate(int TemplateId)
	{
		return _Services.TemplateService.GetAsync(TemplateId).GetAwaiter().GetResult();
	}

	private IEnumerable<ITemplate> GetAllTemplates()
	{
		return _Services.TemplateService.GetAllAsync().GetAwaiter().GetResult();
	}

	#endregion

	#region Serilog Items

	internal IList<SerilogItem> GetLogsBetweenDates(string DirectoryPath, DateTime StartDate, DateTime EndDate, out StatusMessage Status)
	{
		var functionName = "SiteAuditorService.GetLogsBetweenDates";
		var logEntries = new List<SerilogItem>();

		Status = new StatusMessage(true);
		Status.RunningFunctionName = functionName;
		Status.Message = $"Reading logs from '{DirectoryPath}' between {StartDate} and {EndDate}";

		//Get all the files in the directory
		var allFiles = Directory.GetFiles(DirectoryPath, "*.json");
		Status.DetailedMessages.Add($"Found {allFiles.Length} log files.");

		//Determine the filename and the date for each file
		var dictLogFiles = new Dictionary<string, DateTime?>(); //Filename, filedate
		foreach (var file in allFiles)
		{
			var fileName = file.Split(Path.DirectorySeparatorChar).Last();
			var fileDate = ExtractDateFromSerilogFilename(fileName);
			dictLogFiles.Add(fileName, fileDate);
		}

		dictLogFiles = dictLogFiles.OrderByDescending(f => f.Value).ToDictionary(n => n.Key, n => n.Value);

		Status.DetailedMessages.Add($"All Log files in '{DirectoryPath}' (Qty: {dictLogFiles.Count()}): {string.Join(" || ", dictLogFiles.Select(n => n.Key + "=" + n.Value))}");
		_Logger.LogDebug("{FunctionName}: All Log files in '{DirectoryPath}' (Qty: {Quantity}): {DictionaryData}",
		functionName,
		DirectoryPath,
		dictLogFiles.Count(),
		string.Join(" || ", dictLogFiles.Select(n => n.Key + "=" + n.Value))
		);


		//Always process latest file (since the filedate might be older than startDate)
		var latestFile = dictLogFiles.FirstOrDefault();

		var latestFileName = latestFile.Key;
		var latestFileDate = latestFile.Value;
		var latestFilePath = $"{DirectoryPath}/{latestFileName}";

		Status.DetailedMessages.Add($"Processing latest file from directory '{latestFileName}'");
		_Logger.LogDebug("{FunctionName}: Processing latest file from directory '{FileName}'"
			, functionName
			, latestFileName
			);

		//Apply the same size limits as the remaining files
		var latestFileSize = new FileInfo(latestFilePath).Length;
		if (latestFileSize > _ConfigOptions.NeverProcessLogsLargerThanBytes)
		{
			Status.DetailedMessages.Add(
				$"File is too large: '{latestFileName}' ({latestFileSize} bytes), skipping...");
			Status.Code = "SomeFilesSkipped";
			_Logger.LogWarning(
				"{FunctionName}: File '{FileName}' is too large ({FileSize} bytes), skipping...",
				functionName,
				latestFileName,
				latestFileSize
			);
		}
		else if (latestFileSize > _ConfigOptions.LimitProcessingLogsLargerThanBytes)
		{
			var excludeLevels = _ConfigOptions.ExcludeLevelsToManageLargeLogs;
			Status.ObjectName = "SomeFilesLimited";
			Status.RelatedObject = excludeLevels;
			Status.DetailedMessages.Add($"File is large, limited processing of file '{latestFileName}'");
			logEntries.AddRange(ReadLogFileToModel(latestFilePath, latestFileName, latestFileDate, StartDate, EndDate, excludeLevels));
		}
		else
		{
			logEntries.AddRange(ReadLogFileToModel(latestFilePath, latestFileName, latestFileDate, StartDate, EndDate));
		}

		//Loop all remaining files, and if the filedate is in range, process the file data
		try
		{
			foreach (var fileDict in dictLogFiles.Skip(1))
			{
				var fileName = fileDict.Key;
				var fileDate = fileDict.Value;

				//Test file date against start and end dates before parsing
				if (fileDate >= StartDate && fileDate <= EndDate)
				{
					var filePath = $"{DirectoryPath}/{fileName}";

					//Check the file size
					var fileInfo = new FileInfo(filePath);
					long fileSizeInBytes = fileInfo.Length;

					Status.DetailedMessages.Add($"File '{fileName}' - Size: {fileSizeInBytes} bytes");
					_Logger.LogDebug("{FunctionName}: File '{FileName}' - Size: {FileSize} bytes"
						, functionName
						, fileName
						, fileSizeInBytes
					);


					//Skip if the file is way too large
					if (fileSizeInBytes > _ConfigOptions.NeverProcessLogsLargerThanBytes)
					{
						Status.DetailedMessages.Add(
							$"File is too large: '{fileName}' ({fileSizeInBytes} bytes), skipping...");
						Status.Code = "SomeFilesSkipped";
						_Logger.LogWarning(
							"{FunctionName}: File '{FileName}' is too large ({FileSize} bytes), skipping...",
							functionName,
							fileName,
							fileSizeInBytes
						);
					}
					else if (fileSizeInBytes > _ConfigOptions.LimitProcessingLogsLargerThanBytes)
					{
						var excludeLevels = _ConfigOptions.ExcludeLevelsToManageLargeLogs;
						Status.ObjectName = "SomeFilesLimited";
						Status.RelatedObject = excludeLevels;
						Status.DetailedMessages.Add($"File is large, limited processing of file '{fileName}'");
						_Logger.LogDebug("{FunctionName}: Processing file '{FileName}'"
							, functionName
							, fileName
						);

						var processedLogs = ReadLogFileToModel(filePath, fileName, fileDate, StartDate, EndDate, excludeLevels);
						Status.DetailedMessages.Add($"File '{fileName}' returned {processedLogs} log entries.");
						_Logger.LogDebug("{FunctionName}: Processing file '{FileName}'returned {Quantity} log entries."
							, functionName
							, fileName
							, processedLogs
						);

						logEntries.AddRange(processedLogs);
					}
					else
					{
						Status.DetailedMessages.Add($"Processing file '{fileName}'");
						_Logger.LogDebug("{FunctionName}: Processing file '{FileName}'"
							, functionName
							, fileName
						);

						var processedLogs = ReadLogFileToModel(filePath, fileName, fileDate, StartDate, EndDate);
						Status.DetailedMessages.Add($"File '{fileName}' returned {processedLogs} log entries.");
						_Logger.LogDebug("{FunctionName}: Processing file '{FileName}'returned {Quantity} log entries."
							, functionName
							, fileName
							, processedLogs
						);

						logEntries.AddRange(processedLogs);
					}
				}
			}
		}
		catch (OutOfMemoryException e)
		{
			_Logger.LogError(e, "{FunctionName}: Out of memory while reading log files, returning partial results", functionName);
			Status.Code = "SomeFilesSkipped";
			Status.DetailedMessages.Add("Out of memory while reading log files. Results are incomplete.");
		}

		return logEntries;
	}

	private IList<SerilogItem> ReadLogFileToModel(string FilePath, string FileName, DateTime? FileDate,
		DateTime StartDate, DateTime EndDate, List<string>? ExcludeLevels = null)
	{
		var logEntries = new List<SerilogItem>();
		using (var stream = System.IO.File.Open(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
		using (TextReader textReader = new StreamReader(stream))
		{
			using var reader = new LogEventReader(textReader);
			while (reader.TryRead(out var logEvent))
			{
				//var logEntry = SerilogItem.FromJson(line);
				var logEntry = new SerilogItem(logEvent);
				if (logEntry.Timestamp >= StartDate && logEntry.Timestamp <= EndDate)
				{
					if (ExcludeLevels != null)
					{
						if (!ExcludeLevels.Contains(logEntry.Log4NetLevel))
						{
							logEntry.FileName = FileName;
							logEntry.FileDate = FileDate;
							logEntries.Add(logEntry);
						}
					}
					else
					{
						logEntry.FileName = FileName;
						logEntry.FileDate = FileDate;
						logEntries.Add(logEntry);
					}
				}
			}
			reader.Dispose();
		}



		//Only sort if the qty is reasonable
		//if (logEntries.Count < 100000)
		//{
		//	return logEntries.OrderByDescending(n => n.Timestamp).ToList();
		//}
		//else
		//{
		return logEntries;
		//}
	}

	private static DateTime? ExtractDateFromSerilogFilename(string Filename)
	{
		//Regex of date
		var match = Regex.Match(Filename, @"\.(\d+)\.json$");
		if (match.Success)
		{
			var dateDigits = match.Groups[1].Value;

			var date = DateTime.ParseExact(dateDigits, "yyyyMMdd", CultureInfo.InvariantCulture);

			return date;
		}
		else
		{
			//Regex of date with _counter
			match = Regex.Match(Filename, @"\.(\d+)_(\d+)\.json$");

			if (match.Success)
			{
				var dateDigits = match.Groups[1].Value;

				var date = DateTime.ParseExact(dateDigits, "yyyyMMdd", CultureInfo.InvariantCulture);

				return date.AddMinutes(int.Parse(match.Groups[2].Value));
			}
			else
			{
				return null;
			}
		}
	}

	#endregion

	#region Helpers

	public List<IPublishedContent> GetMediaListFromPropValue(string Editor, IReadOnlyCollection<IPropertyValue> PropertyValues, out string ErrorMessage)
	{
		var multiMedia = new List<IPublishedContent>();
		ErrorMessage = "";

		if (PropertyValues != null && !PropertyValues.Any())
		{
			return multiMedia;
		}

		foreach (var propertyValue in PropertyValues)
		{
			var propValue = propertyValue.PublishedValue;
			if (propValue == null || propValue.ToString() == "[]")
			{
				return multiMedia;
			}

			//Values, figure out what type
			var propValueType = propValue.GetType();
			if (propValueType == typeof(IPublishedContent))
			{
				try
				{
					var media = (IPublishedContent)propValue;
					if (media != null)
					{
						multiMedia.Add(media);
					}
					else
					{
						//No matching media
						ErrorMessage = $"Unable to convert IPublishedContent '{propValue.ToString()}' to Media";
					}
				}
				catch (Exception e)
				{
					ErrorMessage = $"{@e.Message} on '{propValue.ToString()}' data format (1)";
				}
			}
			else if (propValueType == typeof(string))
			{
				var stringData = propValue.ToString();
				stringData = stringData ?? "";

				if (stringData.StartsWith("[{") && Editor == "Umbraco.MediaPicker3")
				{
					try
					{
						var mediaWCrops = JsonConvert.DeserializeObject<IEnumerable<RawMediaWithCrops>>(stringData).ToList();
						foreach (var item in mediaWCrops)
						{
							var media = _UmbracoHelper.Media(item.GetMediaKey());
							if (media != null)
							{
								multiMedia.Add(media);
							}
							else
							{
								//No matching media
								ErrorMessage = $"Unable to find a Media with Key '{item.MediaKey}'";
							}
						}
					}
					catch (Exception e)
					{
						//Error
						ErrorMessage = $"{e.Message} - Unable to convert '{stringData}' data to MediaWithCrops for Umbraco.MediaPicker3";
					}
				}
				else if (stringData.StartsWith("["))
				{
					var listOfStrings = JsonConvert.DeserializeObject<IEnumerable<string>>(stringData);
					foreach (var s in listOfStrings)
					{
						if (s.StartsWith("umb://"))
						{
							//UDI value
							var media = _UmbracoHelper.Media(s);
							if (media != null)
							{
								multiMedia.Add(media);
							}
							else
							{
								//No matching media
								ErrorMessage = $"Unable to find a Media with UDI '{s}'";
							}
						}
						else
						{
							//Not sure what this is...
							ErrorMessage = $"Need to process '{s}' data format (2)";
						}
					}
				}
				else if (stringData.StartsWith("umb://"))
				{
					try //UDI
					{
						var media = _UmbracoHelper.Media(stringData);
						if (media != null)
						{
							multiMedia.Add(media);
						}
						else
						{
							//No matching media
							ErrorMessage = $"Unable to find a Media with UDI '{stringData}'";
						}
					}
					catch (Exception e)
					{
						//Error
						ErrorMessage = $"{e.Message} - Unable to convert '{stringData}' data to Media item";
					}
				}
				else
				{
					//Not sure what data format this is
					ErrorMessage = $"Need to process '{stringData}' data format (3)";
				}
			}
			else
			{
				//Other Type
				ErrorMessage = $"Need to process values of type {propValueType} like '{propValue.ToString()}'";
			}
		}

		return multiMedia;
	}



	public IList<string> GetImageSrcFromPropValue(string Editor, IReadOnlyCollection<IPropertyValue> PropertyValues, out string ErrorMessage)
	{
		var imgSrcs = new List<string>();
		ErrorMessage = "";

		if (PropertyValues != null && !PropertyValues.Any())
		{
			return imgSrcs;
		}

		foreach (var propertyValue in PropertyValues)
		{
			var propValue = propertyValue.PublishedValue;
			if (propValue == null || propValue.ToString() == "[]" || propValue.ToString() == "{}")
			{
				return imgSrcs;
			}

			//Values, figure out what type
			var propValueType = propValue.GetType();
			if (propValueType == typeof(string))
			{
				var stringData = propValue.ToString();
				stringData = stringData ?? "";

				if (stringData.StartsWith("{") && Editor == "Umbraco.ImageCropper")
				{
					try
					{
						var imgCropper = JsonConvert.DeserializeObject<ImageCropperValue>(stringData);
						if (imgCropper != null)
						{
							if (imgCropper.Src != null)
							{
								imgSrcs.Add(imgCropper.Src);
							}
							else
							{
								//No matching media
								ErrorMessage = $"No Image Source provided";
							}
						}
					}
					catch (Exception e)
					{
						//Error
						ErrorMessage =
							$"{e.Message} - Unable to convert '{stringData}' data to ImageCropperValue for Umbraco.ImageCropper";
					}
				}
			}
		}

		return imgSrcs;
	}

	public string? GetOrientation(int Width, int Height)
	{
		// Handle edge cases for width and height
		if (Width == 0 && Height == 0)
		{
			return "NONE";
		}

		if (Width == 0 || Height == 0)
		{
			return "UNKNOWN";
		}

		if (Width > Height)
		{
			return "LANDSCAPE";
		}
		else if (Height > Width)
		{
			return "PORTRAIT";
		}
		else
		{
			return "SQUARE";
		}
	}

	public static string GetAspectRatio(int Width, int Height)
	{
		// Handle edge cases for width and height
		if (Width == 0 && Height == 0)
		{
			return "NONE";
		}

		int gcd = GCD(Width, Height);
		if (gcd == 0)
		{
			// Handle case where gcd is 0, which means width or height is 0
			// Return a default value to avoid division by zero
			return "UNKNOWN";
		}

		int aspectWidth = Width / gcd;
		int aspectHeight = Height / gcd;
		return $"{aspectWidth}:{aspectHeight}";
	}

	private static int GCD(int a, int b)
	{
		while (b != 0)
		{
			int temp = b;
			b = a % b;
			a = temp;
		}
		return a;
	}

	#endregion



}

public class DataTypesWithElements
{
	public string? DataTypeName { get; set; }
	public int DataTypeId { get; set; }

	public string ElementTypeAlias { get; set; }
}
