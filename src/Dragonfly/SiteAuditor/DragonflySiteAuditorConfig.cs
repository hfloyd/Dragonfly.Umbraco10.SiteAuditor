namespace Dragonfly.SiteAuditor
{
	using System.Collections.Generic;
	using Microsoft.Extensions.Configuration;


	//const long MaxLogFileSizeInBytes = 10485760; // 10 MB

	//  const long MaxLogFileSizeInBytes =	524288000; //500 MB
	public class DragonflySiteAuditorConfig
	{
		//As per https://docs.microsoft.com/en-us/aspnet/core/fundamentals/configuration/?view=aspnetcore-5.0#bind-hierarchical-configuration-data-using-the-options-pattern-1

		//AppSettings Config Section name
		public const string DragonflySiteAuditor = "DragonflySiteAuditor";

		#region Properties

		public string PluginPath { get; set; } = "~/App_Plugins/Dragonfly.SiteAuditor/";
		
		public string DataPath { get; set; } = "~/App_Data/DragonflySiteAuditor/";
		
		public long LimitProcessingLogsLargerThanBytes { get; set; }
		
		public long NeverProcessLogsLargerThanBytes { get; set; }
		
		public List<string> ExcludeLevelsToManageLargeLogs { get; set; } = new List<string>();

		#endregion

		/// <summary>
		/// Reads the DragonflySiteAuditor section from appsettings.
		/// Any setting that is missing (or zero) falls back to its default, so a partial section
		/// (e.g. only DataPath) does not leave the log size limits at 0.
		/// </summary>
		internal static DragonflySiteAuditorConfig FromConfiguration(IConfiguration AppSettings, out bool SectionExists)
		{
			var options = new DragonflySiteAuditorConfig();
			var defaults = new DragonflySiteAuditorConfig();
			defaults.SetDefaults();

			var section = AppSettings.GetSection(DragonflySiteAuditor);
			SectionExists = section.Exists();

			if (!SectionExists)
			{
				options.SetDefaults();
				return options;
			}

			section.Bind(options);

			if (options.LimitProcessingLogsLargerThanBytes <= 0)
			{
				options.LimitProcessingLogsLargerThanBytes = defaults.LimitProcessingLogsLargerThanBytes;
			}

			if (options.NeverProcessLogsLargerThanBytes <= 0)
			{
				options.NeverProcessLogsLargerThanBytes = defaults.NeverProcessLogsLargerThanBytes;
			}

			if (!section.GetSection(nameof(ExcludeLevelsToManageLargeLogs)).Exists())
			{
				options.ExcludeLevelsToManageLargeLogs = defaults.ExcludeLevelsToManageLargeLogs;
			}

			return options;
		}

		public void SetDefaults()
		{
			LimitProcessingLogsLargerThanBytes = 314572800; // 300 MB
			NeverProcessLogsLargerThanBytes = 1048576000; //1 GB
			ExcludeLevelsToManageLargeLogs= new List<string>
			{
				"Verbose",
				"Debug",
				"Information"
			};
		}
	}

}
