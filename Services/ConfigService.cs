using System;
using System.IO;
using System.Text.Json;

namespace WheelerPhotoParlour.Services
{
    public static class ConfigService
    {
        private static readonly string SettingsFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WheelerPhotoParlour");

        private static readonly string SettingsFilePath = Path.Combine(SettingsFolder, "settings.json");

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        public static AppConfig Config { get; private set; } = CreateDefault();

        private static AppConfig CreateDefault()
        {
            return new AppConfig
            {
                FirstRun = true,
                SourcePath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "Rockstar Games",
                    "Red Dead Redemption 2",
                    "Profiles")
            };
        }

        public static void Load()
        {
            if (!File.Exists(SettingsFilePath)) return;

            try
            {
                var json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (loaded != null)
                {
                    Config = loaded;
                }
            }
            catch
            {
            }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsFolder);
                var json = JsonSerializer.Serialize(Config, JsonOptions);
                File.WriteAllText(SettingsFilePath, json);
            }
            catch
            {
            }
        }
    }

    public class AppConfig
    {
        public bool FirstRun { get; set; } = true;
        public string SourcePath { get; set; } = "";
        public string Language { get; set; } = "zh";
    }
}
