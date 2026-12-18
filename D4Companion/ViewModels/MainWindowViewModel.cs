using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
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
        private readonly AppRuntimeHost _runtimeHost;

        private string _windowTitle = $"Diablo IV Companion v{Assembly.GetExecutingAssembly().GetName().Version}";

        // Start of Constructors region

        #region Constructors

        public MainWindowViewModel(ILogger<MainWindowViewModel> logger, IDialogCoordinator dialogCoordinator,
            IOverlayHandler overlayHandler, IScreenCaptureHandler screenCaptureHandler, IScreenProcessHandler screenProcessHandler, 
            ISettingsManager settingsManager, IReleaseManager releaseManager, IBuildsManagerD4Builds buildsManagerD4Builds,
            IAffixManager affixManager, AppRuntimeHost runtimeHost)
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
            _runtimeHost = runtimeHost;

            // Init messages
            WeakReferenceMessenger.Default.Register<ReleaseInfoUpdatedMessage>(this, HandleReleaseInfoUpdatedMessage);
            WeakReferenceMessenger.Default.Register<TopMostStateChangedMessage>(this, HandleTopMostStateChangedMessage);

            // Init view commands
            ApplicationLoadedCommand = new RelayCommand(ApplicationLoadedExecute);
            LaunchGitHubCommand = new RelayCommand(LaunchGitHubExecute);
            LaunchGitHubWikiCommand = new RelayCommand(LaunchGitHubWikiExecute);
            LaunchKofiCommand = new RelayCommand(LaunchKofiExecute);
            OpenLootGuideCommand = new RelayCommand(_runtimeHost.OpenLootGuide);
            OpenLootChecklistCommand = new RelayCommand(_runtimeHost.OpenLootChecklist);
            OpenQuickHudCommand = new RelayCommand(() => _runtimeHost.ToggleQuickHud());
            NotifyIconDoubleClickCommand = new RelayCommand(NotifyIconDoubleClickExecute);
            NotifyIconOpenCommand = new RelayCommand(NotifyIconOpenExecute);
            NotifyIconExitCommand = new RelayCommand(NotifyIconExitExecute);
            WindowClosingCommand = new RelayCommand(WindowClosingExecute);
            WindowStateChangedCommand = new RelayCommand(WindowStateChangedExecute);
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

            if (_settingsManager.Settings.LaunchMinimized && !_releaseManager.UpdateAvailable)
            {
                Application.Current.MainWindow.WindowState = WindowState.Minimized;
            }

            _runtimeHost.Start(registerHotkeyMessageFallbacks: false);
        }

        private void HandleReleaseInfoUpdatedMessage(object recipient, ReleaseInfoUpdatedMessage message)
        {
            var current = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0, 0);
            var release = _releaseManager.GetLatestRelease(current);
            if (release != null)
            {
                _releaseManager.UpdateAvailable = true;
                WindowTitle = $"Diablo IV Companion v{current} ({release.Version} available)";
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
                            string url = release.Assets.FirstOrDefault(a =>
                                a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                                a.ContentType.Contains("zip", StringComparison.OrdinalIgnoreCase))?.BrowserDownloadUrl ?? string.Empty;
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
            else
            {
                _logger.LogInformation("No new version available.");
            }
        }

        private void HandleTopMostStateChangedMessage(object recipient, TopMostStateChangedMessage message)
        {
            OnPropertyChanged(nameof(IsTopMost));
        }

        private void LaunchGitHubExecute()
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://github.com/qingkongyumian/Diablo4Companion") { UseShellExecute = true });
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

        public void ToggleQuickHud(AffixPreset? target = null) => _runtimeHost.ToggleQuickHud(target);

        private void WindowClosingExecute()
        {
            _runtimeHost.Shutdown();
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

        #endregion
    }
}
