using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Microsoft.Win32;

namespace WattFlip
{
    /// <summary>User settings, stored as %APPDATA%\WattFlip\config.json.</summary>
    [DataContract]
    sealed class Config
    {
        public static readonly string Folder =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WattFlip");
        public static readonly string FilePath = Path.Combine(Folder, "config.json");

        [DataMember(Name = "hotkey", Order = 1)] public string Hotkey;
        [DataMember(Name = "eco_settings", Order = 2)] public Dictionary<string, int> EcoSettings;
        [DataMember(Name = "performance_apps", Order = 3)] public List<string> PerformanceApps;
        [DataMember(Name = "ignored_apps", Order = 4)] public List<string> IgnoredApps;
        [DataMember(Name = "game_folders", Order = 5)] public List<string> GameFolders;
        [DataMember(Name = "steam_games", Order = 6)] public bool SteamGames;
        [DataMember(Name = "steam_ignore_app_ids", Order = 7)] public List<int> SteamIgnoreAppIds;
        [DataMember(Name = "auto_return_seconds", Order = 8)] public int AutoReturnSeconds;
        [DataMember(Name = "check_seconds", Order = 9)] public int CheckSeconds;
        [DataMember(Name = "performance_plan", Order = 10)] public string PerformancePlan;

        public Guid Performance => Guid.Parse(PerformancePlan);

        public Config() => SetDefaults(default);

        [OnDeserializing]
        void SetDefaults(StreamingContext _)
        {
            int cap = DefaultCapMhz();
            Hotkey = "Ctrl+Alt+P";
            // PROCFREQMAX1 is the same cap for the P-cores of Intel hybrid CPUs; it does nothing on other CPUs.
            EcoSettings = new Dictionary<string, int> { ["PROCFREQMAX"] = cap, ["PROCFREQMAX1"] = cap, ["CPMINCORES"] = 10 };
            PerformanceApps = new List<string>();
            IgnoredApps = new List<string> { "LeagueClientUx.exe" };
            GameFolders = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed)
                .Select(d => Path.Combine(d.Name, "Games")).Where(Directory.Exists).ToList();
            SteamGames = true;
            SteamIgnoreAppIds = new List<int> { 431960 }; // Wallpaper Engine
            AutoReturnSeconds = 30;
            CheckSeconds = 3;
            PerformancePlan = PowerPlan.Balanced.ToString();
        }

        /// <summary>10% above the CPU's base clock, but at least 3 GHz (low-power CPUs have very low base clocks).</summary>
        static int DefaultCapMhz()
        {
            object mhz = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", 0);
            return Math.Max(3000, (int)Math.Round((mhz is int m ? m : 0) * 1.1 / 100) * 100);
        }

        static DataContractJsonSerializer Serializer() => new DataContractJsonSerializer(typeof(Config),
            new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });

        public static Config Load()
        {
            Config c;
            using (var s = new MemoryStream(Encoding.UTF8.GetBytes(File.ReadAllText(FilePath))))
                c = (Config)Serializer().ReadObject(s);
            if (c.Hotkey == null || c.EcoSettings == null || c.PerformanceApps == null || c.IgnoredApps == null ||
                c.GameFolders == null || c.SteamIgnoreAppIds == null)
                throw new FormatException("a setting is null");
            if (!Guid.TryParse(c.PerformancePlan, out _))
                throw new FormatException("performance_plan is not a power plan GUID");
            c.CheckSeconds = Math.Max(1, Math.Min(3600, c.CheckSeconds));
            return c;
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            string tmp = FilePath + ".tmp";
            using (var s = File.Create(tmp))
            using (var w = JsonReaderWriterFactory.CreateJsonWriter(s, new UTF8Encoding(false), true, true, "  "))
                Serializer().WriteObject(w, this);
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
            else File.Move(tmp, FilePath);
        }
    }

    static class Log
    {
        static readonly string FilePath = Path.Combine(Config.Folder, "WattFlip.log");

        public static void Write(string text)
        {
            try
            {
                Directory.CreateDirectory(Config.Folder);
                var f = new FileInfo(FilePath);
                if (f.Exists && f.Length > 300_000) f.Delete();
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
