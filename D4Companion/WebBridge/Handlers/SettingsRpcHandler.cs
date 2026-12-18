using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Messages;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Input;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class SettingsRpcHandler
    {
        private readonly ISettingsManager _settingsManager;
        private readonly ISystemPresetManager _systemPresetManager;
        private readonly Action<bool>? _setTopMostCallback;
        private readonly PerformanceMonitorService? _performanceMonitorService;

        private sealed record HotkeyBindingDef(
            string Id,
            string Label,
            Func<SettingsD4, KeyBindingConfig> Getter);

        private static readonly HotkeyBindingDef[] HotkeyDefs =
        [
            new("switchPreset", "切换构筑方案", s => s.KeyBindingConfigSwitchPreset),
            new("switchOverlay", "切换叠加层显示模式", s => s.KeyBindingConfigSwitchOverlay),
            new("toggleOverlay", "暂停 / 恢复游戏内识别", s => s.KeyBindingConfigToggleOverlay),
            new("takeScreenshot", "抓取一帧调试截图", s => s.KeyBindingConfigTakeScreenshot),
            new("toggleController", "切换手柄模式", s => s.KeyBindingConfigToggleController),
            new("toggleTuningPrismHints", "显示调谐棱镜提示", s => s.KeyBindingConfigToggleTuningPrismHints),
            new("lootGuide", "打开游戏内掉落攻略", s => s.KeyBindingConfigLootGuide),
            new("recordOcrFeedback", "一键采集 OCR 误识反馈", s => s.KeyBindingConfigRecordOcrFeedback),
            new("quickHud", "呼出游戏内快捷控制条", s => s.KeyBindingConfigQuickHud),
            new("debugLockScreencapture", "锁定调试截屏帧", s => s.KeyBindingConfigToggleDebugLockScreencapture)
        ];

        public SettingsRpcHandler(
            ISettingsManager settingsManager,
            ISystemPresetManager systemPresetManager,
            Action<bool>? setTopMostCallback = null,
            PerformanceMonitorService? performanceMonitorService = null)
        {
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _systemPresetManager = systemPresetManager ?? throw new ArgumentNullException(nameof(systemPresetManager));
            _setTopMostCallback = setTopMostCallback;
            _performanceMonitorService = performanceMonitorService;
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            dispatcher.RegisterSync("settings.getAll", _ => GetAll());
            dispatcher.RegisterSync("settings.update", UpdateSettings);
            dispatcher.RegisterSync("settings.setHotkeyRecording", SetHotkeyRecording);
            dispatcher.RegisterSync("settings.updateHotkey", UpdateHotkey);
            dispatcher.RegisterSync("settings.downloadSystemPreset", DownloadSystemPreset);
        }

        private object GetAll()
        {
            var s = _settingsManager.Settings;

            var hotkeys = HotkeyDefs.Select(def =>
            {
                var cfg = def.Getter(s);
                return new
                {
                    id = def.Id,
                    label = def.Label,
                    isEnabled = cfg.IsEnabled,
                    key = cfg.KeyGestureKey.ToString(),
                    modifiers = cfg.KeyGestureModifier.ToString(),
                    display = FormatHotkeyDisplay(cfg)
                };
            }).ToList();

            var systemPresets = _systemPresetManager.SystemPresets.Select(p => new
            {
                fileName = p.FileName,
                resolution = p.Resolution,
                config = p.Config,
                status = p.Status,
                tooltipWidth = p.TooltipWidth
            }).ToList();

            return new
            {
                general = new
                {
                    selectedAppLanguage = s.SelectedAppLanguage,
                    selectedAffixLanguage = s.SelectedAffixLanguage,
                    checkForUpdates = s.CheckForUpdates,
                    minimizeToTray = s.MinimizeToTray,
                    launchMinimized = s.LaunchMinimized,
                    isTopMost = s.IsTopMost,
                    controllerMode = s.ControllerMode,
                    isWorldEventRemindersEnabled = s.IsWorldEventRemindersEnabled
                },
                ocr = new
                {
                    ocrEngineType = s.OcrEngineType,
                    selectedSystemPreset = s.SelectedSystemPreset,
                    screenCaptureDelay = s.ScreenCaptureDelay,
                    overlayUpdateDelay = s.OverlayUpdateDelay,
                    thresholdMin = s.ThresholdMin,
                    thresholdMax = s.ThresholdMax,
                    tooltipWidth = s.TooltipWidth,
                    tooltipMaxHeight = s.TooltipMaxHeight,
                    minimalOcrMatchType = s.MinimalOcrMatchType,
                    ocrLowConfidenceThreshold = s.OcrLowConfidenceThreshold,
                    isAdaptiveCaptureEnabled = s.IsAdaptiveCaptureEnabled,
                    isFrameDeduplicationEnabled = s.IsFrameDeduplicationEnabled,
                    isDebugInfoEnabled = s.IsDebugInfoEnabled,
                    debugMode = s.DebugMode
                },
                overlay = new
                {
                    overlayFontSize = s.OverlayFontSize,
                    selectedOverlayMarkerMode = s.SelectedOverlayMarkerMode,
                    selectedSigilDisplayMode = s.SelectedSigilDisplayMode,
                    showCurrentItem = s.ShowCurrentItem,
                    dungeonTiers = s.DungeonTiers,
                    isAspectDetectionEnabled = s.IsAspectDetectionEnabled,
                    isUniqueDetectionEnabled = s.IsUniqueDetectionEnabled,
                    isRuneDetectionEnabled = s.IsRuneDetectionEnabled,
                    isTemperedAffixDetectionEnabled = s.IsTemperedAffixDetectionEnabled,
                    isSocketDetectionEnabled = s.IsSocketDetectionEnabled,
                    isTradeOverlayEnabled = s.IsTradeOverlayEnabled,
                    isJunkScreeningEnabled = s.IsJunkScreeningEnabled,
                    junkScreeningMinAffixMatches = s.JunkScreeningMinAffixMatches,
                    isItemPowerLimitEnabled = s.IsItemPowerLimitEnabled,
                    itemPowerLimit = s.ItemPowerLimit,
                    isMinimalAffixValueFilterEnabled = s.IsMinimalAffixValueFilterEnabled,
                    isCrossClassRadarEnabled = s.IsCrossClassRadarEnabled,
                    isEnchantLiveHintEnabled = s.IsEnchantLiveHintEnabled,
                    isMultiBuildModeEnabled = s.IsMultiBuildModeEnabled,
                    isPerformanceMonitorEnabled = s.IsPerformanceMonitorEnabled
                },
                hotkeys,
                systemPresets,
                availableAppLanguages = new[]
                {
                    new { value = "zh-CN", label = "简体中文 (zh-CN)" },
                    new { value = "en-US", label = "English (en-US)" }
                },
                availableAffixLanguages = new[]
                {
                    new { value = "zhCN", label = "简体中文 (zhCN)" },
                    new { value = "zhTW", label = "繁體中文 (zhTW)" },
                    new { value = "enUS", label = "English (enUS)" },
                    new { value = "koKR", label = "한국어 (koKR)" },
                    new { value = "jaJP", label = "日本語 (jaJP)" },
                    new { value = "deDE", label = "Deutsch (deDE)" },
                    new { value = "frFR", label = "Français (frFR)" },
                    new { value = "esES", label = "Español (esES)" },
                    new { value = "ruRU", label = "Русский (ruRU)" }
                },
                availableOcrEngines = new[]
                {
                    new { value = "Tesseract", label = "Tesseract (稳定标准引擎)" },
                    new { value = "RapidOcrV6", label = "RapidOCRLite PP-OCRv6 (中文高速引擎)" }
                }
            };
        }

        private object UpdateSettings(JsonElement? parameters)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } root)
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing settings object.");

            var patch = root.TryGetProperty("patch", out var nested) && nested.ValueKind == JsonValueKind.Object
                ? nested
                : root;

            var s = _settingsManager.Settings;
            string prevAffixLang = s.SelectedAffixLanguage;
            string prevSystemPreset = s.SelectedSystemPreset;
            bool prevTopMost = s.IsTopMost;
            int prevThMin = s.ThresholdMin;
            int prevThMax = s.ThresholdMax;
            bool prevShowCurrent = s.ShowCurrentItem;
            bool prevDungeonTiers = s.DungeonTiers;
            bool prevPerfMonitor = s.IsPerformanceMonitorEnabled;

            ApplyString(patch, "selectedAppLanguage", v => s.SelectedAppLanguage = v);
            ApplyString(patch, "selectedAffixLanguage", v => s.SelectedAffixLanguage = v);
            ApplyString(patch, "ocrEngineType", v => s.OcrEngineType = v);
            ApplyString(patch, "selectedSystemPreset", v => s.SelectedSystemPreset = v);
            ApplyString(patch, "selectedOverlayMarkerMode", v => s.SelectedOverlayMarkerMode = v);
            ApplyString(patch, "selectedSigilDisplayMode", v => s.SelectedSigilDisplayMode = v);

            ApplyBool(patch, "checkForUpdates", v => s.CheckForUpdates = v);
            ApplyBool(patch, "minimizeToTray", v => s.MinimizeToTray = v);
            ApplyBool(patch, "launchMinimized", v => s.LaunchMinimized = v);
            ApplyBool(patch, "isTopMost", v => s.IsTopMost = v);
            ApplyBool(patch, "controllerMode", v => s.ControllerMode = v);
            ApplyBool(patch, "isWorldEventRemindersEnabled", v => s.IsWorldEventRemindersEnabled = v);
            ApplyBool(patch, "isAdaptiveCaptureEnabled", v => s.IsAdaptiveCaptureEnabled = v);
            ApplyBool(patch, "isFrameDeduplicationEnabled", v => s.IsFrameDeduplicationEnabled = v);
            ApplyBool(patch, "isDebugInfoEnabled", v => s.IsDebugInfoEnabled = v);
            ApplyBool(patch, "debugMode", v => s.DebugMode = v);
            ApplyBool(patch, "showCurrentItem", v => s.ShowCurrentItem = v);
            ApplyBool(patch, "dungeonTiers", v => s.DungeonTiers = v);
            ApplyBool(patch, "isAspectDetectionEnabled", v => s.IsAspectDetectionEnabled = v);
            ApplyBool(patch, "isUniqueDetectionEnabled", v => s.IsUniqueDetectionEnabled = v);
            ApplyBool(patch, "isRuneDetectionEnabled", v => s.IsRuneDetectionEnabled = v);
            ApplyBool(patch, "isTemperedAffixDetectionEnabled", v => s.IsTemperedAffixDetectionEnabled = v);
            ApplyBool(patch, "isSocketDetectionEnabled", v => s.IsSocketDetectionEnabled = v);
            ApplyBool(patch, "isTradeOverlayEnabled", v => s.IsTradeOverlayEnabled = v);
            ApplyBool(patch, "isJunkScreeningEnabled", v => s.IsJunkScreeningEnabled = v);
            ApplyBool(patch, "isItemPowerLimitEnabled", v => s.IsItemPowerLimitEnabled = v);
            ApplyBool(patch, "isMinimalAffixValueFilterEnabled", v => s.IsMinimalAffixValueFilterEnabled = v);
            ApplyBool(patch, "isCrossClassRadarEnabled", v => s.IsCrossClassRadarEnabled = v);
            ApplyBool(patch, "isEnchantLiveHintEnabled", v => s.IsEnchantLiveHintEnabled = v);
            ApplyBool(patch, "isMultiBuildModeEnabled", v => s.IsMultiBuildModeEnabled = v);
            ApplyBool(patch, "isPerformanceMonitorEnabled", v => s.IsPerformanceMonitorEnabled = v);

            ApplyInt(patch, "screenCaptureDelay", v => s.ScreenCaptureDelay = Math.Clamp(v, 10, 2000));
            ApplyInt(patch, "overlayUpdateDelay", v => s.OverlayUpdateDelay = Math.Clamp(v, 1, 500));
            ApplyInt(patch, "thresholdMin", v => s.ThresholdMin = Math.Clamp(v, 0, 255));
            ApplyInt(patch, "thresholdMax", v => s.ThresholdMax = Math.Clamp(v, 0, 255));
            ApplyInt(patch, "tooltipWidth", v => s.TooltipWidth = Math.Clamp(v, 200, 1200));
            ApplyInt(patch, "tooltipMaxHeight", v => s.TooltipMaxHeight = Math.Clamp(v, 100, 900));
            ApplyInt(patch, "minimalOcrMatchType", v => s.MinimalOcrMatchType = Math.Clamp(v, 40, 100));
            ApplyInt(patch, "ocrLowConfidenceThreshold", v => s.OcrLowConfidenceThreshold = Math.Clamp(v, 40, 99));
            ApplyInt(patch, "overlayFontSize", v => s.OverlayFontSize = Math.Clamp(v, 11, 36));
            ApplyInt(patch, "junkScreeningMinAffixMatches", v => s.JunkScreeningMinAffixMatches = Math.Clamp(v, 1, 4));
            ApplyInt(patch, "itemPowerLimit", v => s.ItemPowerLimit = Math.Clamp(v, 100, 1000));

            _settingsManager.SaveSettings();

            if (!string.Equals(prevAffixLang, s.SelectedAffixLanguage, StringComparison.OrdinalIgnoreCase))
                WeakReferenceMessenger.Default.Send(new AffixLanguageChangedMessage());
            if (!string.Equals(prevSystemPreset, s.SelectedSystemPreset, StringComparison.OrdinalIgnoreCase))
                WeakReferenceMessenger.Default.Send(new SystemPresetChangedMessage());
            if (prevTopMost != s.IsTopMost)
            {
                _setTopMostCallback?.Invoke(s.IsTopMost);
                WeakReferenceMessenger.Default.Send(new TopMostStateChangedMessage());
            }
            if (prevThMin != s.ThresholdMin || prevThMax != s.ThresholdMax)
                WeakReferenceMessenger.Default.Send(new BrightnessThresholdChangedMessage());
            if (prevShowCurrent != s.ShowCurrentItem)
                WeakReferenceMessenger.Default.Send(new ToggleCurrentItemMessage());
            if (prevDungeonTiers != s.DungeonTiers)
                WeakReferenceMessenger.Default.Send(new DungeonTiersEnabledChangedMessage());
            if (prevPerfMonitor != s.IsPerformanceMonitorEnabled && _performanceMonitorService != null)
            {
                if (s.IsPerformanceMonitorEnabled) _performanceMonitorService.Start();
                else _performanceMonitorService.Stop();
            }

            return GetAll();
        }

        private static object SetHotkeyRecording(JsonElement? parameters)
        {
            bool paused = RpcParamReader.ReadBool(parameters, "paused") ?? false;
            WeakReferenceMessenger.Default.Send(new UpdateHotkeysRequestMessage(isPaused: paused));
            return new { paused };
        }

        private object UpdateHotkey(JsonElement? parameters)
        {
            string id = (RpcParamReader.ReadString(parameters, "id") ?? string.Empty).Trim();
            var def = HotkeyDefs.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未知快捷键标识「{id}」。");

            var cfg = def.Getter(_settingsManager.Settings);
            bool? isEnabled = RpcParamReader.ReadBool(parameters, "isEnabled");
            if (isEnabled.HasValue)
                cfg.IsEnabled = isEnabled.Value;

            string? keyStr = RpcParamReader.ReadString(parameters, "key");
            if (!string.IsNullOrWhiteSpace(keyStr))
            {
                if (!Enum.TryParse<Key>(keyStr.Trim(), ignoreCase: true, out var parsedKey) || parsedKey == Key.None)
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"无法识别的按键「{keyStr}」。");
                cfg.KeyGestureKey = parsedKey;
            }

            string? modStr = RpcParamReader.ReadString(parameters, "modifiers");
            if (modStr != null)
            {
                ModifierKeys mods = ModifierKeys.None;
                foreach (string token in modStr.Split([',', '+'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || token.Equals("Control", StringComparison.OrdinalIgnoreCase))
                        mods |= ModifierKeys.Control;
                    else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                        mods |= ModifierKeys.Alt;
                    else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                        mods |= ModifierKeys.Shift;
                    else if (token.Equals("Win", StringComparison.OrdinalIgnoreCase) || token.Equals("Windows", StringComparison.OrdinalIgnoreCase))
                        mods |= ModifierKeys.Windows;
                    else if (Enum.TryParse<ModifierKeys>(token, true, out var parsedMod))
                        mods |= parsedMod;
                }
                cfg.KeyGestureModifier = mods;
            }

            _settingsManager.SaveSettings();
            WeakReferenceMessenger.Default.Send(new UpdateHotkeysRequestMessage(isPaused: false));
            return GetAll();
        }

        private object DownloadSystemPreset(JsonElement? parameters)
        {
            string fileName = (RpcParamReader.ReadString(parameters, "fileName") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(fileName))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing system preset fileName.");

            _ = Task.Run(() => _systemPresetManager.DownloadSystemPreset(fileName));
            return new { started = true, fileName };
        }

        private static string FormatHotkeyDisplay(KeyBindingConfig cfg)
        {
            var parts = new List<string>();
            if (cfg.KeyGestureModifier.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
            if (cfg.KeyGestureModifier.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (cfg.KeyGestureModifier.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            if (cfg.KeyGestureModifier.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
            parts.Add(cfg.KeyGestureKey.ToString());
            return string.Join(" + ", parts);
        }

        private static void ApplyString(JsonElement obj, string prop, Action<string> setter)
        {
            if (obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String)
                setter(el.GetString() ?? string.Empty);
        }

        private static void ApplyBool(JsonElement obj, string prop, Action<bool> setter)
        {
            if (obj.TryGetProperty(prop, out var el) && (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False))
                setter(el.GetBoolean());
        }

        private static void ApplyInt(JsonElement obj, string prop, Action<int> setter)
        {
            if (obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int val))
                setter(val);
        }
    }
}
