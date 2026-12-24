using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Messages;
using D4Companion.Services;
using D4Companion.Views;
using Microsoft.Extensions.Logging;
using NHotkey;
using NHotkey.Wpf;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace D4Companion.Helpers
{
    public sealed record OverlayRuntimeStateDto(
        bool IsEnabled,
        bool IsScreencaptureLocked,
        string OverlayMarkerMode,
        bool IsQuickHudOpen,
        bool IsParagonOverlayOpen,
        bool IsLootGuideOpen);

    /// <summary>
    /// Owns background recognition lifecycle, global hotkeys, and native in-game helper windows
    /// for both the WebView2 shell and the legacy WPF fallback window.
    /// </summary>
    public sealed class AppRuntimeHost : IDisposable
    {
        private readonly ILogger<AppRuntimeHost> _logger;
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly IOverlayHandler _overlayHandler;
        private readonly IScreenCaptureHandler _screenCaptureHandler;
        private readonly IScreenProcessHandler _screenProcessHandler;
        private readonly IOcrHandler _ocrHandler;
        private readonly IReleaseManager _releaseManager;
        private readonly PerformanceMonitorService _performanceService;
        private readonly OcrFeedbackRecorder _feedbackRecorder;
        private readonly FarmingTelemetryService _farmingService;
        private readonly CharacterSnapshotService _snapshotService;
        private readonly ItemComparisonService _comparisonService;
        private readonly BossPartyTrackerService _bossPartyService;
        private readonly ParagonGuideService _paragonGuideService;
        private readonly RunewordCraftAnalyzer _runewordAnalyzer;

        private InGameQuickPanelWindow? _quickHudWindow;
        private LootGuideWindow? _lootGuideWindow;
        private ParagonOverlayWindow? _paragonOverlayWindow;
        private BossPartyTrackerWindow? _partyTrackerWindow;
        private ItemComparisonWindow? _comparisonWindow;
        private RunewordCraftWindow? _runewordCraftWindow;

        private bool _started;
        private bool _disposed;
        private bool _registerHotkeyMessageFallbacks;

        public event EventHandler<OverlayRuntimeStateDto>? OverlayStateChanged;

        public AppRuntimeHost(
            ILogger<AppRuntimeHost> logger,
            IAffixManager affixManager,
            ISettingsManager settingsManager,
            IOverlayHandler overlayHandler,
            IScreenCaptureHandler screenCaptureHandler,
            IScreenProcessHandler screenProcessHandler,
            IOcrHandler ocrHandler,
            IReleaseManager releaseManager,
            PerformanceMonitorService performanceService,
            OcrFeedbackRecorder feedbackRecorder,
            FarmingTelemetryService farmingService,
            CharacterSnapshotService snapshotService,
            ItemComparisonService comparisonService,
            BossPartyTrackerService bossPartyService,
            ParagonGuideService paragonGuideService,
            RunewordCraftAnalyzer runewordAnalyzer)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _overlayHandler = overlayHandler ?? throw new ArgumentNullException(nameof(overlayHandler));
            _screenCaptureHandler = screenCaptureHandler ?? throw new ArgumentNullException(nameof(screenCaptureHandler));
            _screenProcessHandler = screenProcessHandler ?? throw new ArgumentNullException(nameof(screenProcessHandler));
            _ocrHandler = ocrHandler ?? throw new ArgumentNullException(nameof(ocrHandler));
            _releaseManager = releaseManager ?? throw new ArgumentNullException(nameof(releaseManager));
            _performanceService = performanceService ?? throw new ArgumentNullException(nameof(performanceService));
            _feedbackRecorder = feedbackRecorder ?? throw new ArgumentNullException(nameof(feedbackRecorder));
            _farmingService = farmingService ?? throw new ArgumentNullException(nameof(farmingService));
            _snapshotService = snapshotService ?? throw new ArgumentNullException(nameof(snapshotService));
            _comparisonService = comparisonService ?? throw new ArgumentNullException(nameof(comparisonService));
            _bossPartyService = bossPartyService ?? throw new ArgumentNullException(nameof(bossPartyService));
            _paragonGuideService = paragonGuideService ?? throw new ArgumentNullException(nameof(paragonGuideService));
            _runewordAnalyzer = runewordAnalyzer ?? throw new ArgumentNullException(nameof(runewordAnalyzer));
        }

        public void Start(bool registerHotkeyMessageFallbacks = true)
        {
            if (_started || _disposed)
                return;

            _started = true;
            _registerHotkeyMessageFallbacks = registerHotkeyMessageFallbacks;

            // Touch core handlers so their message registrations are active before ApplicationLoadedMessage.
            _ = _overlayHandler;
            _ = _screenCaptureHandler;
            _ = _screenProcessHandler;
            _ = _ocrHandler;
            _ = _releaseManager;

            if (_settingsManager.Settings.IsPerformanceMonitorEnabled)
                _performanceService.Start();

            HotkeyManager.HotkeyAlreadyRegistered += HotkeyManager_HotkeyAlreadyRegistered;
            WeakReferenceMessenger.Default.Register<UpdateHotkeysRequestMessage>(this, (_, m) => InitKeyBindings(m.IsPaused));
            WeakReferenceMessenger.Default.Register<ToggleOverlayMessage>(this, (_, _) => NotifyOverlayStateChanged());
            WeakReferenceMessenger.Default.Register<ToggleOverlayFromGUIMessage>(this, (_, _) => NotifyOverlayStateChanged());

            if (_registerHotkeyMessageFallbacks)
            {
                WeakReferenceMessenger.Default.Register<ToggleOverlayKeyBindingMessage>(this, (_, _) => ToggleOverlay());
                WeakReferenceMessenger.Default.Register<SwitchPresetKeyBindingMessage>(this, (_, _) => CycleActivePreset());
                WeakReferenceMessenger.Default.Register<SwitchOverlayKeyBindingMessage>(this, (_, _) =>
                {
                    _settingsManager.Settings.IsParagonModeActive = !_settingsManager.Settings.IsParagonModeActive;
                    _settingsManager.SaveSettings();
                    NotifyOverlayStateChanged();
                });
                WeakReferenceMessenger.Default.Register<ToggleControllerKeyBindingMessage>(this, (_, _) =>
                {
                    _settingsManager.Settings.ControllerMode = !_settingsManager.Settings.ControllerMode;
                    _settingsManager.SaveSettings();
                });
                WeakReferenceMessenger.Default.Register<ToggleTuningPrismHintsKeyBindingMessage>(this, (_, _) =>
                {
                    _settingsManager.Settings.IsTuningPrismHintsEnabled = !_settingsManager.Settings.IsTuningPrismHintsEnabled;
                    _settingsManager.SaveSettings();
                });
            }

            InitKeyBindings(isPaused: false);
            WeakReferenceMessenger.Default.Send(new ApplicationLoadedMessage());
            var settings = _settingsManager.Settings;
            if (settings.RestorePickupCapture && !settings.IsPickupFilterPaused &&
                _affixManager.AffixPresets.Any(preset => preset.Name == settings.SelectedAffixPreset))
                EnablePickupCapture();

            _logger.LogInformation(
                "[RuntimeHost] Started (HotkeyFallbacks={Fallbacks}, CaptureEnabled={Enabled})",
                _registerHotkeyMessageFallbacks,
                _screenCaptureHandler.IsEnabled);
        }

        public OverlayRuntimeStateDto GetOverlayRuntimeState()
        {
            return new OverlayRuntimeStateDto(
                _screenCaptureHandler.IsEnabled,
                _screenCaptureHandler.IsScreencaptureLocked,
                _settingsManager.Settings.SelectedOverlayMarkerMode,
                _quickHudWindow is { IsVisible: true },
                _paragonOverlayWindow is { IsVisible: true },
                _lootGuideWindow is { IsVisible: true });
        }

        internal void EnablePickupCapture()
        {
            if (!_settingsManager.Settings.RestorePickupCapture)
            {
                _settingsManager.Settings.RestorePickupCapture = true;
                _settingsManager.SaveSettings();
            }
            if (!_screenCaptureHandler.IsEnabled) ToggleOverlay();
        }

        public OverlayRuntimeStateDto ToggleOverlay()
        {
            bool next = !_screenCaptureHandler.IsEnabled;
            if (!next && _settingsManager.Settings.RestorePickupCapture)
            {
                _settingsManager.Settings.RestorePickupCapture = false;
                _settingsManager.SaveSettings();
            }
            WeakReferenceMessenger.Default.Send(new ToggleOverlayFromGUIMessage(new ToggleOverlayFromGUIMessageParams
            {
                IsEnabled = next
            }));
            return GetOverlayRuntimeState();
        }

        public OcrFeedbackCaptureResult RecordOcrFeedback(string note = "WebUI")
        {
            return _feedbackRecorder.RecordCurrentSample(userNote: note, sendOverlayNotification: true);
        }

        public void ToggleQuickHud(AffixPreset? target = null)
        {
            RunOnUiThread(() =>
            {
                if (_quickHudWindow == null || !_quickHudWindow.IsLoaded)
                {
                    _quickHudWindow = new InGameQuickPanelWindow(_affixManager, _settingsManager, _snapshotService, _feedbackRecorder, _farmingService);
                    _quickHudWindow.Closed += (_, _) =>
                    {
                        _quickHudWindow = null;
                        NotifyOverlayStateChanged();
                    };
                    _quickHudWindow.Show();
                    _quickHudWindow.Activate();
                }
                else if (_quickHudWindow.IsVisible && target == null)
                {
                    _quickHudWindow.Hide();
                }
                else
                {
                    _quickHudWindow.RefreshState();
                    _quickHudWindow.Show();
                    _quickHudWindow.Activate();
                }

                if (target != null)
                    _quickHudWindow.ShowAdvisor(target);

                NotifyOverlayStateChanged();
            });
        }

        public void OpenLootGuide()
        {
            RunOnUiThread(() =>
            {
                ShowLootWindow().ShowGuide();
                NotifyOverlayStateChanged();
            });
        }

        public void OpenLootChecklist()
        {
            RunOnUiThread(() =>
            {
                ShowLootWindow().ShowChecklist();
                NotifyOverlayStateChanged();
            });
        }

        public void ToggleLootGuide()
        {
            RunOnUiThread(() =>
            {
                if (_lootGuideWindow != null && _lootGuideWindow.IsActive)
                    _lootGuideWindow.Close();
                else
                    ShowLootWindow().ShowGuide();
                NotifyOverlayStateChanged();
            });
        }

        public void OpenParagonOverlay()
        {
            RunOnUiThread(() =>
            {
                if (_paragonOverlayWindow == null || !_paragonOverlayWindow.IsLoaded)
                {
                    _paragonOverlayWindow = new ParagonOverlayWindow(_paragonGuideService);
                    _paragonOverlayWindow.Closed += (_, _) =>
                    {
                        _paragonOverlayWindow = null;
                        NotifyOverlayStateChanged();
                    };
                }
                if (!_paragonOverlayWindow.IsVisible)
                    _paragonOverlayWindow.Show();
                _paragonOverlayWindow.Activate();
                NotifyOverlayStateChanged();
            });
        }

        public void OpenBossPartyTracker()
        {
            RunOnUiThread(() =>
            {
                if (_partyTrackerWindow == null || !_partyTrackerWindow.IsLoaded)
                {
                    _partyTrackerWindow = new BossPartyTrackerWindow(_bossPartyService);
                    _partyTrackerWindow.Closed += (_, _) => _partyTrackerWindow = null;
                }
                if (!_partyTrackerWindow.IsVisible)
                    _partyTrackerWindow.Show();
                _partyTrackerWindow.Activate();
            });
        }

        public void OpenItemComparison()
        {
            RunOnUiThread(() =>
            {
                if (_comparisonWindow == null || !_comparisonWindow.IsLoaded)
                {
                    _comparisonWindow = new ItemComparisonWindow(_comparisonService, _affixManager, _settingsManager);
                    if (Application.Current?.MainWindow is { IsVisible: true } owner)
                        _comparisonWindow.Owner = owner;
                    _comparisonWindow.Closed += (_, _) => _comparisonWindow = null;
                    _comparisonWindow.Show();
                }
                else
                {
                    if (_comparisonWindow.WindowState == WindowState.Minimized)
                        _comparisonWindow.WindowState = WindowState.Normal;
                    _comparisonWindow.Activate();
                }
            });
        }

        public void OpenRunewordCraft()
        {
            RunOnUiThread(() =>
            {
                if (_runewordCraftWindow == null || !_runewordCraftWindow.IsLoaded)
                {
                    _runewordCraftWindow = new RunewordCraftWindow(_runewordAnalyzer, _affixManager, _settingsManager);
                    if (Application.Current?.MainWindow is { IsVisible: true } owner)
                        _runewordCraftWindow.Owner = owner;
                    _runewordCraftWindow.Closed += (_, _) => _runewordCraftWindow = null;
                    _runewordCraftWindow.Show();
                }
                else
                {
                    if (_runewordCraftWindow.WindowState == WindowState.Minimized)
                        _runewordCraftWindow.WindowState = WindowState.Normal;
                    _runewordCraftWindow.Activate();
                }
            });
        }

        public void Shutdown()
        {
            if (_disposed)
                return;
            _disposed = true;

            try
            {
                _farmingService.FinishAndSaveSession();
            }
            catch
            {
                // Best-effort flush on shutdown
            }

            if (_lootGuideWindow != null)
            {
                _lootGuideWindow.Closing -= HideLootWindow;
                _lootGuideWindow.Close();
                _lootGuideWindow = null;
            }
            _quickHudWindow?.Close();
            _quickHudWindow = null;
            _paragonOverlayWindow?.Close();
            _paragonOverlayWindow = null;
            _partyTrackerWindow?.Close();
            _partyTrackerWindow = null;
            _comparisonWindow?.Close();
            _comparisonWindow = null;
            _runewordCraftWindow?.Close();
            _runewordCraftWindow = null;

            HotkeyManager.HotkeyAlreadyRegistered -= HotkeyManager_HotkeyAlreadyRegistered;
            WeakReferenceMessenger.Default.UnregisterAll(this);
            WeakReferenceMessenger.Default.Send(new ThumbnailCloseRequestMessage());
        }

        public void Dispose() => Shutdown();

        private void CycleActivePreset()
        {
            var presets = _affixManager.AffixPresets;
            if (presets == null || presets.Count == 0)
                return;

            string current = _settingsManager.Settings.SelectedAffixPreset ?? string.Empty;
            int idx = presets.FindIndex(p => string.Equals(p.Name, current, StringComparison.OrdinalIgnoreCase));
            int nextIdx = idx >= 0 ? (idx + 1) % presets.Count : 0;
            var next = presets[nextIdx];

            _settingsManager.Settings.SelectedAffixPreset = next.Name;
            _settingsManager.SaveSettings();

            WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
            {
                PresetName = next.Name
            }));
            NotifyOverlayStateChanged();
        }

        private LootGuideWindow ShowLootWindow()
        {
            if (_lootGuideWindow == null)
            {
                var window = new LootGuideWindow(_settingsManager, _affixManager);
                window.Closing += HideLootWindow;
                window.Closed += (_, _) =>
                {
                    _lootGuideWindow = null;
                    NotifyOverlayStateChanged();
                };
                _lootGuideWindow = window;
            }

            if (!_lootGuideWindow.IsVisible)
                _lootGuideWindow.Show();
            _lootGuideWindow.WindowState = WindowState.Normal;
            _lootGuideWindow.Activate();
            return _lootGuideWindow;
        }

        private static void HideLootWindow(object? sender, CancelEventArgs args)
        {
            if (sender is LootGuideWindow window)
            {
                args.Cancel = true;
                window.Hide();
            }
        }

        private void NotifyOverlayStateChanged()
        {
            OverlayStateChanged?.Invoke(this, GetOverlayRuntimeState());
        }

        private void InitKeyBindings(bool isPaused)
        {
            var settings = _settingsManager.Settings;
            UpdateHotkey(settings.KeyBindingConfigSwitchPreset, (_, e) =>
            {
                e.Handled = true;
                WeakReferenceMessenger.Default.Send(new SwitchPresetKeyBindingMessage());
            });
            UpdateHotkey(settings.KeyBindingConfigSwitchOverlay, (_, e) =>
            {
                e.Handled = true;
                WeakReferenceMessenger.Default.Send(new SwitchOverlayKeyBindingMessage());
            });
            UpdateHotkey(settings.KeyBindingConfigTakeScreenshot, (_, e) =>
            {
                e.Handled = true;
                WeakReferenceMessenger.Default.Send(new TakeScreenshotRequestedMessage());
            });
            UpdateHotkey(settings.KeyBindingConfigToggleController, (_, e) =>
            {
                e.Handled = true;
                WeakReferenceMessenger.Default.Send(new ToggleControllerKeyBindingMessage());
            });
            UpdateHotkey(settings.KeyBindingConfigToggleTuningPrismHints, (_, e) =>
            {
                e.Handled = true;
                WeakReferenceMessenger.Default.Send(new ToggleTuningPrismHintsKeyBindingMessage());
            });
            UpdateHotkey(settings.KeyBindingConfigToggleOverlay, (_, e) =>
            {
                e.Handled = true;
                WeakReferenceMessenger.Default.Send(new ToggleOverlayKeyBindingMessage());
            });
            UpdateHotkey(settings.KeyBindingConfigToggleDebugLockScreencapture, (_, e) =>
            {
                e.Handled = true;
                WeakReferenceMessenger.Default.Send(new ToggleDebugLockScreencaptureKeyBindingMessage());
            });
            UpdateHotkey(settings.KeyBindingConfigLootGuide, (_, e) =>
            {
                e.Handled = true;
                ToggleLootGuide();
            });
            UpdateHotkey(settings.KeyBindingConfigRecordOcrFeedback, (_, e) =>
            {
                e.Handled = true;
                _feedbackRecorder.RecordCurrentSample(userNote: "Hotkey Ctrl+Shift+F8", sendOverlayNotification: true);
            });
            UpdateHotkey(settings.KeyBindingConfigQuickHud, (_, e) =>
            {
                e.Handled = true;
                ToggleQuickHud();
            });

            void UpdateHotkey(KeyBindingConfig config, EventHandler<HotkeyEventArgs> execute)
            {
                try
                {
                    if (isPaused || !config.IsEnabled)
                    {
                        HotkeyManager.Current.Remove(config.Name);
                        return;
                    }

                    var gesture = new KeyGesture(config.KeyGestureKey, config.KeyGestureModifier);
                    HotkeyManager.Current.AddOrReplace(config.Name, gesture, execute);
                }
                catch (HotkeyAlreadyRegisteredException exception)
                {
                    _logger.LogError(exception, "Unable to register hotkey {Name}", config.Name);
                    WeakReferenceMessenger.Default.Send(new ErrorOccurredMessage(new ErrorOccurredMessageParams
                    {
                        Message = string.Format(TranslationSource.Instance["rsHotkeyRegistrationFailed"], config.ToString)
                    }));
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Unable to update hotkey {Name}", config.Name);
                }
            }
        }

        private void HotkeyManager_HotkeyAlreadyRegistered(object? sender, HotkeyAlreadyRegisteredEventArgs e)
        {
            _logger.LogWarning("The hotkey {Name} is already registered by another application.", e.Name);
            WeakReferenceMessenger.Default.Send(new WarningOccurredMessage(new WarningOccurredMessageParams
            {
                Message = $"The hotkey \"{e.Name}\" is already registered by another application."
            }));
        }

        private static void RunOnUiThread(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
                action();
            else
                dispatcher.Invoke(action);
        }
    }
}
