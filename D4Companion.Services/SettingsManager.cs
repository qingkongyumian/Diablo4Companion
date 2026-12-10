using D4Companion.Entities;
using D4Companion.Interfaces;
using System;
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

        private readonly object _fileSync = new();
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
                try
                {
                    using FileStream stream = File.OpenRead(fileName);
                    _settings = JsonSerializer.Deserialize<SettingsD4>(stream) ?? new SettingsD4();
                }
                catch
                {
                    // Recover gracefully if Settings.json was truncated on an unexpected crash
                    _settings = new SettingsD4();
                }

                // Auto-heal mismatched 4K geometry (e.g. 2160p_HSF stuck with 1440p TooltipMaxHeight=200 or TooltipWidth=500)
                SyncGeometryFromSelectedPresetIfMismatched();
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

                SyncGeometryFromSelectedPresetIfMismatched(force: true);
            }

            SaveSettings();
        }

        private void SyncGeometryFromSelectedPresetIfMismatched(bool force = false)
        {
            if (string.IsNullOrWhiteSpace(_settings.SelectedSystemPreset))
                return;

            string presetCfg = Path.Combine(AppContext.BaseDirectory, "Images", _settings.SelectedSystemPreset, "config.json");
            if (!File.Exists(presetCfg))
                presetCfg = Path.Combine("Images", _settings.SelectedSystemPreset, "config.json");
            if (!File.Exists(presetCfg))
                return;

            try
            {
                var defaults = JsonSerializer.Deserialize<SystemPresetDefaults>(
                    File.ReadAllText(presetCfg),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (defaults == null) return;

                bool looks4KMismatched = _settings.SelectedSystemPreset.StartsWith("2160p", StringComparison.OrdinalIgnoreCase) &&
                    (_settings.TooltipMaxHeight < 300 || _settings.TooltipWidth < 650);

                if (force || looks4KMismatched)
                {
                    if (defaults.TooltipWidth > 0) _settings.TooltipWidth = defaults.TooltipWidth;
                    if (defaults.TooltipHeightType > 0) _settings.TooltipMaxHeight = defaults.TooltipHeightType;
                    if (defaults.AffixAreaHeightOffsetTop > 0) _settings.AffixAreaHeightOffsetTop = defaults.AffixAreaHeightOffsetTop;
                    if (defaults.AffixAreaHeightOffsetBottom > 0) _settings.AffixAreaHeightOffsetBottom = defaults.AffixAreaHeightOffsetBottom;
                    if (defaults.AspectAreaHeightOffsetTop > 0) _settings.AspectAreaHeightOffsetTop = defaults.AspectAreaHeightOffsetTop;
                    if (defaults.ThresholdMin > 0) _settings.ThresholdMin = defaults.ThresholdMin;
                }
            }
            catch
            {
                // Keep existing values if config.json cannot be parsed
            }
        }

        public void SaveSettings()
        {
            string fileName = "Config/Settings.json";
            string path = Path.GetDirectoryName(fileName) ?? string.Empty;
            if (!string.IsNullOrEmpty(path))
            {
                Directory.CreateDirectory(path);
            }

            lock (_fileSync)
            {
                var options = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(_settings, options);
                string tmpFile = $"{fileName}.{Guid.NewGuid():N}.tmp";
                File.WriteAllText(tmpFile, json);
                File.Move(tmpFile, fileName, overwrite: true);
            }
        }

        #endregion
    }
}
