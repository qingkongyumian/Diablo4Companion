using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Localization;
using Hardcodet.Wpf.TaskbarNotification;
using MahApps.Metro.IconPacks;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace D4Companion.Views
{
    public partial class WorldEventDock : UserControl
    {
        private readonly ISettingsManager? _settingsManager;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
        private readonly HashSet<string> _notifiedCycles = new(StringComparer.Ordinal);
        private WorldEventOverlayWindow? _overlayWindow;
        private bool _remindersEnabled = true;

        public WorldEventDock()
        {
            InitializeComponent();

            if (DesignerProperties.GetIsInDesignMode(this))
                return;

            _settingsManager = App.Current.Services.GetRequiredService<ISettingsManager>();
            _remindersEnabled = _settingsManager.Settings.IsWorldEventRemindersEnabled;
            UpdateReminderIcon();

            _timer.Tick += (_, _) => RefreshCountdowns();
            Loaded += (_, _) =>
            {
                RefreshCountdowns();
                _timer.Start();
            };
            Unloaded += (_, _) =>
            {
                _timer.Stop();
                if (_overlayWindow is { IsLoaded: true })
                {
                    _overlayWindow.Close();
                }
            };
        }

        private void RefreshCountdowns()
        {
            var state = WorldEventSchedule.GetState(DateTimeOffset.UtcNow);
            bool isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh"
                || (_settingsManager?.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ?? false);

            HelltideCountdown.Text = state.Helltide.FormatCountdown();
            HelltideDot.Fill = (Brush)FindResource(state.Helltide.IsActive ? "UiCrimsonAccent" : "UiStatusWarning");
            HelltideCountdown.ToolTip = state.Helltide.GetDetail(isChinese);

            WorldBossName.Text = state.WorldBoss.GetDetail(isChinese);
            WorldBossCountdown.Text = state.WorldBoss.FormatCountdown();
            WorldBossDot.Fill = (Brush)FindResource(state.WorldBoss.IsSoon ? "UiStatusWarning" : "UiBronze");

            LegionCountdown.Text = state.Legion.FormatCountdown();
            LegionDot.Fill = (Brush)FindResource(state.Legion.IsSoon ? "UiStatusWarning" : "UiStatusInfo");

            if (_overlayWindow is { IsLoaded: true })
            {
                _overlayWindow.UpdateEvents(state, isChinese);
            }

            if (_settingsManager?.Settings.IsWorldEventRemindersEnabled == true)
            {
                MaybeNotify(state.WorldBoss, TranslationSource.Instance["rsWorldEventWorldBoss"], isChinese, TimeSpan.FromMinutes(5));
                MaybeNotify(state.Legion, TranslationSource.Instance["rsWorldEventLegion"], isChinese, TimeSpan.FromMinutes(3));
            }
        }

        private void MaybeNotify(WorldEventSnapshot snapshot, string title, bool isChinese, TimeSpan leadTime)
        {
            if (snapshot.Remaining > leadTime || snapshot.Remaining <= TimeSpan.Zero)
                return;

            if (!_notifiedCycles.Add(snapshot.CycleKey))
                return;

            if (Application.Current?.MainWindow is MainWindow main && main.FindName("NotifyIcon") is TaskbarIcon icon)
            {
                string detail = snapshot.GetDetail(isChinese);
                string message = string.Format(
                    TranslationSource.Instance["rsWorldEventSoonToast"],
                    title,
                    detail,
                    snapshot.FormatCountdown());
                icon.ShowBalloonTip(TranslationSource.Instance["rsWorldEventsTitle"], message, BalloonIcon.Info);
            }
        }

        private void ReminderToggleClick(object sender, RoutedEventArgs e)
        {
            if (_settingsManager == null)
                return;

            _remindersEnabled = !_remindersEnabled;
            _settingsManager.Settings.IsWorldEventRemindersEnabled = _remindersEnabled;
            _settingsManager.SaveSettings();
            UpdateReminderIcon();
        }

        private void UpdateReminderIcon()
        {
            ReminderIcon.Kind = _remindersEnabled ? PackIconMaterialKind.BellRingOutline : PackIconMaterialKind.BellOffOutline;
            ReminderIcon.Foreground = (Brush)FindResource(_remindersEnabled ? "UiBronze" : "UiMuted");
        }

        private void OpenMiniBarClick(object sender, RoutedEventArgs e)
        {
            if (_overlayWindow == null || !_overlayWindow.IsLoaded)
            {
                _overlayWindow = new WorldEventOverlayWindow();
                _overlayWindow.Closed += (_, _) => _overlayWindow = null;
                _overlayWindow.Show();
                RefreshCountdowns();
            }
            else
            {
                if (_overlayWindow.WindowState == WindowState.Minimized)
                    _overlayWindow.WindowState = WindowState.Normal;
                _overlayWindow.Activate();
            }
        }
    }
}
