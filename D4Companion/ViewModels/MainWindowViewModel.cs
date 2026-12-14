using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Messages;
using D4Companion.Views;
using MahApps.Metro.Controls.Dialogs;
using Microsoft.Extensions.Logging;
using NHotkey;
using NHotkey.Wpf;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Input;

namespace D4Companion.ViewModels
{
    public class MainWindowViewModel : ObservableObject
    {
        private readonly ILogger _logger;
        private readonly IAffixManager _affixManager;
        private readonly IDialogCoordinator _dialogCoordinator;
        private readonly IBuildsManagerD4Builds _buildsManagerD4Builds;
        private readonly IOverlayHandler _overlayHandler;
        private readonly IReleaseManager _releaseManager;
        private readonly IScreenCaptureHandler _screenCaptureHandler;
        private readonly IScreenProcessHandler _screenProcessHandler;
        private readonly ISettingsManager _settingsManager;
        private LootGuideWindow? _lootGuideWindow;

        private string _windowTitle = $"Diablo IV Companion v{Assembly.GetExecutingAssembly().GetName().Version}";

        // Start of Constructors region

        #region Constructors

        public MainWindowViewModel(ILogger<MainWindowViewModel> logger, IDialogCoordinator dialogCoordinator,
            IOverlayHandler overlayHandler, IScreenCaptureHandler screenCaptureHandler, IScreenProcessHandler screenProcessHandler, 
            ISettingsManager settingsManager, IReleaseManager releaseManager, IBuildsManagerD4Builds buildsManagerD4Builds,
            IAffixManager affixManager)
        {
            // Init services
            _affixManager = affixManager;
            _buildsManagerD4Builds = buildsManagerD4Builds;
            _dialogCoordinator = dialogCoordinator;
            _logger = logger;
            _overlayHandler = overlayHandler;
            _releaseManager = releaseManager;
            _screenCaptureHandler = screenCaptureHandler;
            _screenProcessHandler = screenProcessHandler;
            _settingsManager = settingsManager;

            // Init messages
            WeakReferenceMessenger.Default.Register<ReleaseInfoUpdatedMessage>(this, HandleReleaseInfoUpdatedMessage);
            WeakReferenceMessenger.Default.Register<TopMostStateChangedMessage>(this, HandleTopMostStateChangedMessage);
            WeakReferenceMessenger.Default.Register<UpdateHotkeysRequestMessage>(this, HandleUpdateHotkeysRequestMessage);

            // Init view commands
            ApplicationLoadedCommand = new RelayCommand(ApplicationLoadedExecute);
            LaunchGitHubCommand = new RelayCommand(LaunchGitHubExecute);
            LaunchGitHubWikiCommand = new RelayCommand(LaunchGitHubWikiExecute);
            LaunchKofiCommand = new RelayCommand(LaunchKofiExecute);
            OpenLootGuideCommand = new RelayCommand(OpenLootGuide);
            OpenLootChecklistCommand = new RelayCommand(() => ShowLootWindow().ShowChecklist());
            OpenQuickHudCommand = new RelayCommand(() => ToggleQuickHud());
            NotifyIconDoubleClickCommand = new RelayCommand(NotifyIconDoubleClickExecute);
            NotifyIconOpenCommand = new RelayCommand(NotifyIconOpenExecute);
            NotifyIconExitCommand = new RelayCommand(NotifyIconExitExecute);
            WindowClosingCommand = new RelayCommand(WindowClosingExecute);
            WindowStateChangedCommand = new RelayCommand(WindowStateChangedExecute);

            // Init Key bindings
            HotkeyManager.HotkeyAlreadyRegistered += HotkeyManager_HotkeyAlreadyRegistered;
            InitKeyBindings();
        }

        #endregion

        // Start of Events region

        #region Events

        #endregion

        // Start of Properties region

        #region Properties

        public ICommand ApplicationLoadedCommand { get; }
        public ICommand LaunchGitHubCommand { get; }
        public ICommand LaunchGitHubWikiCommand { get; }
        public ICommand LaunchKofiCommand { get; }
        public ICommand OpenLootGuideCommand { get; }
        public ICommand OpenLootChecklistCommand { get; }
        public ICommand OpenQuickHudCommand { get; }
        public ICommand NotifyIconDoubleClickCommand { get; }
        public ICommand NotifyIconOpenCommand { get; }
        public ICommand NotifyIconExitCommand { get; }
        public ICommand WindowClosingCommand { get; }
        public ICommand WindowStateChangedCommand { get; }

        public bool IsTopMost
        {
            get => _settingsManager.Settings.IsTopMost;
        }

        public string WindowTitle
        {
            get => _windowTitle;
            set
            {
                _windowTitle = value;
                OnPropertyChanged(nameof(WindowTitle));
            }
        }

        #endregion

        // Start of Event handlers region

        #region Event handlers

        private void ApplicationLoadedExecute()
        {
            _logger.LogInformation(WindowTitle);

            // Eagerly activate built-in silent performance monitor, OCR feedback recorder (Ctrl+Shift+F8), and farming telemetry
            var perf = App.Current.Services.GetService(typeof(D4Companion.Services.PerformanceMonitorService)) as D4Companion.Services.PerformanceMonitorService;
            if (perf != null && _settingsManager.Settings.IsPerformanceMonitorEnabled)
                perf.Start();
            _ = App.Current.Services.GetService(typeof(D4Companion.Services.OcrFeedbackRecorder));
            _ = App.Current.Services.GetService(typeof(D4Companion.Services.FarmingTelemetryService));

            if (_settingsManager.Settings.LaunchMinimized && !_releaseManager.UpdateAvailable)
            {
                Application.Current.MainWindow.WindowState = WindowState.Minimized;
            }

            WeakReferenceMessenger.Default.Send(new ApplicationLoadedMessage());
        }

        private void HandleReleaseInfoUpdatedMessage(object recipient, ReleaseInfoUpdatedMessage message)
        {
            var current = Assembly.GetExecutingAssembly().GetName().Version;
            var releases = new List<Release>();
            releases.AddRange(_releaseManager.Releases);
            // Remove all older releases.
            releases.RemoveAll(r => Version.Parse(r.Version[1..]) < current);

            var release = releases.FirstOrDefault();
            if (release != null)
            {
                var latest = Version.Parse(release.Version[1..]);

                if (latest > current)
                {
                    _releaseManager.UpdateAvailable = true;
                    WindowTitle = $"Diablo IV Companion v{Assembly.GetExecutingAssembly().GetName().Version} ({release.Version} available)";
                    WeakReferenceMessenger.Default.Send(new InfoOccurredMessage(new InfoOccurredMessageParams
                    {
                        Message = $"New version available: {release.Version}"
                    }));

                    // Open update dialog
                    if (File.Exists("D4Companion.Updater.exe"))
                    {
                        // Restore GUI when hidden.
                        Application.Current?.Dispatcher?.Invoke(() =>
                        {
                            if (Application.Current.MainWindow.Visibility == Visibility.Collapsed)
                            {
                                Application.Current.MainWindow.Show();
                                Application.Current.MainWindow.WindowState = WindowState.Normal;
                                Application.Current.MainWindow.Topmost = true;
                            }
                        });

                        _dialogCoordinator.ShowMessageAsync(this, $"Update", $"New version available, do you want to download {release.Version}?", MessageDialogStyle.AffirmativeAndNegative).ContinueWith(t =>
                        {
                            if (t.Result == MessageDialogResult.Affirmative)
                            {
                                string url = release.Assets.FirstOrDefault(a => a.ContentType.Equals("application/x-zip-compressed"))?.BrowserDownloadUrl ?? string.Empty;
                                if (!string.IsNullOrWhiteSpace(url))
                                {
                                    _logger.LogInformation($"Starting D4Companion.Updater.exe. Launch arguments: --url \"{url}\"");
                                    Process.Start("D4Companion.Updater.exe", $"--url \"{url}\"");

                                    Application.Current?.Dispatcher?.Invoke(() =>
                                    {
                                        _logger.LogInformation("Closing D4Companion.exe");
                                        Application.Current.Shutdown();
                                    });
                                }
                            }
                            else
                            {
                                _logger.LogInformation($"Update process canceled by user.");
                            }
                        });
                    }
                    else
                    {
                        _logger.LogWarning("Cannot update application, D4Companion.Updater.exe not available.");
                    }
                }
            }
            else
            {
                _logger.LogInformation("No new version available.");
            }
        }

        private void HandleTopMostStateChangedMessage(object recipient, TopMostStateChangedMessage message)
        {
            OnPropertyChanged(nameof(IsTopMost));
        }

        private void HandleUpdateHotkeysRequestMessage(object recipient, UpdateHotkeysRequestMessage message)
        {
            InitKeyBindings(message.IsPaused);
        }

        private void HotkeyManager_HotkeyAlreadyRegistered(object? sender, HotkeyAlreadyRegisteredEventArgs hotkeyAlreadyRegisteredEventArgs)
        {
            _logger.LogWarning($"The hotkey {hotkeyAlreadyRegisteredEventArgs.Name} is already registered by another application.");
            WeakReferenceMessenger.Default.Send(new WarningOccurredMessage(new WarningOccurredMessageParams
            {
                Message = $"The hotkey \"{hotkeyAlreadyRegisteredEventArgs.Name}\" is already registered by another application."
            }));
        }

        private void LaunchGitHubExecute()
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://github.com/josdemmers/Diablo4Companion") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, MethodBase.GetCurrentMethod()?.Name);
            }
        }

        private void LaunchGitHubWikiExecute()
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://github.com/josdemmers/Diablo4Companion/wiki") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, MethodBase.GetCurrentMethod()?.Name);
            }
        }

        private void LaunchKofiExecute()
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://ko-fi.com/josdemmers") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, MethodBase.GetCurrentMethod()?.Name);
            }
        }

        private void NotifyIconDoubleClickExecute()
        {
            Application.Current?.Dispatcher?.Invoke(() =>
            {
                Application.Current.MainWindow.Show();
                Application.Current.MainWindow.WindowState = WindowState.Normal;
                Application.Current.MainWindow.Topmost = true;
            });
        }

        private void NotifyIconOpenExecute()
        {
            Application.Current?.Dispatcher?.Invoke(() =>
            {
                Application.Current.MainWindow.Show();
                Application.Current.MainWindow.WindowState = WindowState.Normal;
                Application.Current.MainWindow.Topmost = true;
            });
        }

        private void NotifyIconExitExecute()
        {
            Application.Current?.Dispatcher?.Invoke(() =>
            {
                Application.Current.Shutdown();
            });
        }

        private void SwitchPresetKeyBindingExecute(object? sender, HotkeyEventArgs hotkeyEventArgs)
        {
            hotkeyEventArgs.Handled = true;
            WeakReferenceMessenger.Default.Send(new SwitchPresetKeyBindingMessage());
        }

        private void SwitchOverlayKeyBindingExecute(object? sender, HotkeyEventArgs hotkeyEventArgs)
        {
            hotkeyEventArgs.Handled = true;
            WeakReferenceMessenger.Default.Send(new SwitchOverlayKeyBindingMessage());
        }

        private void TakeScreenshotKeyBindingExecute(object? sender, HotkeyEventArgs hotkeyEventArgs)
        {
            hotkeyEventArgs.Handled = true;
            WeakReferenceMessenger.Default.Send(new TakeScreenshotRequestedMessage());
        }

        private InGameQuickPanelWindow? _quickHudWindow;

        private void RecordOcrFeedbackKeyBindingExecute(object? sender, HotkeyEventArgs hotkeyEventArgs)
        {
            hotkeyEventArgs.Handled = true;
            var recorder = App.Current.Services.GetService(typeof(D4Companion.Services.OcrFeedbackRecorder)) as D4Companion.Services.OcrFeedbackRecorder;
            recorder?.RecordCurrentSample(userNote: "Hotkey Ctrl+Shift+F8", sendOverlayNotification: true);
        }

        private void ToggleQuickHudKeyBindingExecute(object? sender, HotkeyEventArgs hotkeyEventArgs)
        {
            hotkeyEventArgs.Handled = true;
            ToggleQuickHud();
        }

        public void ToggleQuickHud(D4Companion.Entities.AffixPreset? target = null)
        {
            Application.Current?.Dispatcher?.Invoke(() =>
            {
                if (_quickHudWindow == null || !_quickHudWindow.IsLoaded)
                {
                    var snapshot = (D4Companion.Services.CharacterSnapshotService)App.Current.Services.GetService(typeof(D4Companion.Services.CharacterSnapshotService))!;
                    var feedback = (D4Companion.Services.OcrFeedbackRecorder)App.Current.Services.GetService(typeof(D4Companion.Services.OcrFeedbackRecorder))!;
                    var telemetry = (D4Companion.Services.FarmingTelemetryService)App.Current.Services.GetService(typeof(D4Companion.Services.FarmingTelemetryService))!;
                    _quickHudWindow = new InGameQuickPanelWindow(_affixManager, _settingsManager, snapshot, feedback, telemetry);
                    _quickHudWindow.Closed += (_, _) => _quickHudWindow = null;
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
            });
        }

        private void ToggleControllerKeyBindingExecute(object? sender, HotkeyEventArgs hotkeyEventArgs)
        {
            hotkeyEventArgs.Handled = true;
            WeakReferenceMessenger.Default.Send(new ToggleControllerKeyBindingMessage());
        }

        private void ToggleTuningPrismHintsKeyBindingExecute(object? sender, HotkeyEventArgs hotkeyEventArgs)
        {
            hotkeyEventArgs.Handled = true;
            WeakReferenceMessenger.Default.Send(new ToggleTuningPrismHintsKeyBindingMessage());
        }

        private void ToggleOverlayKeyBindingExecute(object? sender, HotkeyEventArgs hotkeyEventArgs)
        {
            hotkeyEventArgs.Handled = true;
            WeakReferenceMessenger.Default.Send(new ToggleOverlayKeyBindingMessage());
        }

        private void ToggleDebugLockScreencaptureKeyBindingExecute(object? sender, HotkeyEventArgs hotkeyEventArgs)
        {
            hotkeyEventArgs.Handled = true;
            WeakReferenceMessenger.Default.Send(new ToggleDebugLockScreencaptureKeyBindingMessage());
        }

        private void WindowClosingExecute()
        {
            try
            {
                (App.Current.Services.GetService(typeof(D4Companion.Services.FarmingTelemetryService)) as D4Companion.Services.FarmingTelemetryService)?.FinishAndSaveSession();
            }
            catch
            {
                // Ignore transient file errors on shutdown
            }

            if (_lootGuideWindow != null)
            {
                _lootGuideWindow.Closing -= HideLootWindow;
                _lootGuideWindow.Close();
            }
            _quickHudWindow?.Close();
            HotkeyManager.HotkeyAlreadyRegistered -= HotkeyManager_HotkeyAlreadyRegistered;
            WeakReferenceMessenger.Default.Send(new ThumbnailCloseRequestMessage());
        }

        private void OpenLootGuide() => ShowLootWindow().ShowGuide();

        private LootGuideWindow ShowLootWindow()
        {
            if (_lootGuideWindow == null)
            {
                var window = new LootGuideWindow(_settingsManager, _affixManager);
                window.Closing += HideLootWindow;
                window.Closed += (_, _) => _lootGuideWindow = null;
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

        private void ToggleLootGuide(object? sender, HotkeyEventArgs args)
        {
            args.Handled = true;
            if (_lootGuideWindow != null && _lootGuideWindow.IsActive)
                _lootGuideWindow.Close();
            else
                OpenLootGuide();
        }

        private void WindowStateChangedExecute()
        {
            if (!_settingsManager.Settings.MinimizeToTray) return;

            Application.Current?.Dispatcher?.Invoke(() =>
            {
                switch(Application.Current.MainWindow.WindowState)
                {
                    case WindowState.Minimized:
                        {
                            if (_releaseManager.UpdateAvailable)
                            {
                                Application.Current.MainWindow.WindowState = WindowState.Normal;
                            }
                            else
                            {
                                Application.Current.MainWindow.Visibility = Visibility.Collapsed;
                            }
                            break;
                        }
                }
            });
        }

        #endregion

        // Start of Methods region

        #region Methods

        private void InitKeyBindings(bool isPaused = false)
        {
            var settings = _settingsManager.Settings;
            UpdateHotkey(settings.KeyBindingConfigSwitchPreset, SwitchPresetKeyBindingExecute);
            UpdateHotkey(settings.KeyBindingConfigSwitchOverlay, SwitchOverlayKeyBindingExecute);
            UpdateHotkey(settings.KeyBindingConfigTakeScreenshot, TakeScreenshotKeyBindingExecute);
            UpdateHotkey(settings.KeyBindingConfigToggleController, ToggleControllerKeyBindingExecute);
            UpdateHotkey(settings.KeyBindingConfigToggleTuningPrismHints, ToggleTuningPrismHintsKeyBindingExecute);
            UpdateHotkey(settings.KeyBindingConfigToggleOverlay, ToggleOverlayKeyBindingExecute);
            UpdateHotkey(settings.KeyBindingConfigToggleDebugLockScreencapture, ToggleDebugLockScreencaptureKeyBindingExecute);
            UpdateHotkey(settings.KeyBindingConfigLootGuide, ToggleLootGuide);
            UpdateHotkey(settings.KeyBindingConfigRecordOcrFeedback, RecordOcrFeedbackKeyBindingExecute);
            UpdateHotkey(settings.KeyBindingConfigQuickHud, ToggleQuickHudKeyBindingExecute);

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

        #endregion
    }
}
