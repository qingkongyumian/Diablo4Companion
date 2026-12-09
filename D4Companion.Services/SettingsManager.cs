using D4Companion.Entities;
using D4Companion.Interfaces;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace D4Companion.Services
{
    public class SettingsManager : ISettingsManager
    {
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        private SettingsD4 _settings = new SettingsD4();

        // Start of Constructors region

        #region Constructors

        public SettingsManager()
        {
            LoadSettings();
        }

        #endregion

        // Start of Events region

        #region Events

        #endregion

        // Start of Properties region

        #region Properties

        public SettingsD4 Settings { get => _settings; set => _settings = value; }

        #endregion

        // Start of Event handlers region

        #region Event handlers

        #endregion

        // Start of Methods region

        #region Methods

        public void LoadSettings()
        {
            string fileName = "Config/Settings.json";
            if (File.Exists(fileName))
            {
                using FileStream stream = File.OpenRead(fileName);
                _settings = JsonSerializer.Deserialize<SettingsD4>(stream) ?? new SettingsD4();
            }
            else
            {
                if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase))
                {
                    _settings.SelectedAppLanguage = "zh-CN";
                    _settings.SelectedAffixLanguage = "zhCN";
                }

                // Auto-match initial system preset resolution to primary physical monitor height
                try
                {
                    int physHeight = GetSystemMetrics(1); // SM_CYSCREEN
                    if (physHeight >= 2000)
                        _settings.SelectedSystemPreset = "2160p_HSF";
                    else if (physHeight >= 1350)
                        _settings.SelectedSystemPreset = "1440p_SMF";
                    else if (physHeight > 0)
                        _settings.SelectedSystemPreset = "1080p_SMF";
                }
                catch
                {
                    // Keep default 1440p_SMF if screen query fails
                }
            }

            SaveSettings();
        }

        public void SaveSettings()
        {
            string fileName = "Config/Settings.json";
            string path = Path.GetDirectoryName(fileName) ?? string.Empty;
            Directory.CreateDirectory(path);

            using FileStream stream = File.Create(fileName);
            var options = new JsonSerializerOptions { WriteIndented = true };
            JsonSerializer.Serialize(stream, _settings, options);
        }

        #endregion
    }
}
