using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Messages;
using D4Companion.Services;
using D4Companion.ViewModels;
using D4Companion.ViewModels.Entities;
using MahApps.Metro.Controls;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace D4Companion.Views
{
    public partial class AffixView : UserControl
    {
        private EnchantPoolWindow? _enchantPoolWindow;
        private CharacterSnapshotWindow? _snapshotWindow;
        private FarmingTelemetryWindow? _telemetryWindow;
        private AffixPreset? _pendingSyncPreset;
        private readonly DispatcherTimer _syncWatchdog = new() { Interval = TimeSpan.FromSeconds(45) };

        public AffixView()
        {
            DataContext = App.Current.Services.GetRequiredService<AffixViewModel>();
            InitializeComponent();

            _syncWatchdog.Tick += (_, _) =>
            {
                _syncWatchdog.Stop();
                if (_pendingSyncPreset != null)
                {
                    _pendingSyncPreset = null;
                    SyncPresetButton.IsEnabled = true;
                    ShowSyncStatus(IsChineseUi() ? "同步超时，请检查网络后重试" : "Sync timed out; check network and retry", isError: true);
                }
            };

            WeakReferenceMessenger.Default.Register<D2CoreBuildsLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() => CompleteCommunityPresetSync("D2Core")));
            WeakReferenceMessenger.Default.Register<D4BuildsBuildsLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() => CompleteCommunityPresetSync("D4Builds")));
            WeakReferenceMessenger.Default.Register<MaxrollBuildsLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() => CompleteCommunityPresetSync("Maxroll")));
            WeakReferenceMessenger.Default.Register<MobalyticsBuildsLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() => CompleteCommunityPresetSync("Mobalytics")));
            WeakReferenceMessenger.Default.Register<InfinityBuildsBuildsLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() => CompleteCommunityPresetSync("InfinityBuilds")));

            Loaded += (_, _) => UpdatePresetSyncMeta();
        }

        private static bool IsChineseUi() =>
            TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh";

        private void PresetPickerSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdatePresetSyncMeta();
        }

        private void UpdatePresetSyncMeta()
        {
            if (PresetPicker?.SelectedItem is AffixPreset preset && preset.HasSyncSource)
            {
                SyncPresetButton.IsEnabled = _pendingSyncPreset == null;
                string timeText = preset.LastSyncedAt.HasValue
                    ? preset.LastSyncedAt.Value.ToLocalTime().ToString("MM-dd HH:mm")
                    : "--";
                string site = preset.SourceSite!;
                SyncPresetButton.ToolTip = IsChineseUi()
                    ? $"来源：{site}（{preset.SourceBuildId}）· 上次同步 {timeText} · 点击同步作者最新配装"
                    : $"Source: {site} ({preset.SourceBuildId}) · Last synced {timeText} · Click to sync latest";
                PresetSyncStatusText.Foreground = TryFindResource("UiMuted") as Brush ?? Brushes.Gray;
                PresetSyncStatusText.Text = IsChineseUi()
                    ? $"绑定源：{site} · 同步于 {timeText}"
                    : $"Linked: {site} · Synced {timeText}";
                PresetSyncStatusText.Visibility = Visibility.Visible;
            }
            else
            {
                SyncPresetButton.IsEnabled = false;
                SyncPresetButton.ToolTip = IsChineseUi()
                    ? "当前预设为本地手动创建；从配装大厅或 5 大社区站导入的预设支持一键同步作者最新"
                    : "Local preset; presets imported from Builds Hub or community sites support 1-click sync";
                if (_pendingSyncPreset == null)
                    PresetSyncStatusText.Visibility = Visibility.Collapsed;
            }
        }

        private void ShowSyncStatus(string text, bool isError = false, bool isSuccess = false)
        {
            PresetSyncStatusText.Text = text;
            PresetSyncStatusText.Foreground = isError
                ? (TryFindResource("UiError") as Brush ?? Brushes.IndianRed)
                : isSuccess
                    ? (TryFindResource("UiStatusSuccess") as Brush ?? Brushes.LightGreen)
                    : (TryFindResource("UiBronze") as Brush ?? Brushes.Goldenrod);
            PresetSyncStatusText.Visibility = Visibility.Visible;
        }

        private async void SyncSelectedPresetClick(object sender, RoutedEventArgs e)
        {
            if (PresetPicker?.SelectedItem is not AffixPreset preset || !preset.HasSyncSource || _pendingSyncPreset != null)
                return;

            var services = App.Current.Services;
            string site = preset.SourceSite!;
            string buildId = preset.SourceBuildId!;

            if (string.Equals(site, "Curated", StringComparison.OrdinalIgnoreCase))
            {
                SyncPresetButton.IsEnabled = false;
                ShowSyncStatus(IsChineseUi() ? "正在从云端同步精选配装..." : "Syncing curated build from cloud...");
                try
                {
                    var syncService = services.GetRequiredService<RemoteDataSyncService>();
                    await syncService.SyncNowAsync(IsChineseUi());

                    string dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
                    var entry = CuratedBuildsCatalog.Load(dataDir)
                        .FirstOrDefault(b => string.Equals(b.Id, buildId, StringComparison.OrdinalIgnoreCase));
                    if (entry != null)
                    {
                        var affixManager = services.GetRequiredService<IAffixManager>();
                        var settingsManager = services.GetRequiredService<ISettingsManager>();
                        var fresh = CuratedBuildsCatalog.BuildPreset(entry, affixManager, settingsManager, IsChineseUi());
                        fresh.Name = preset.Name;
                        fresh.PreserveProgressFrom(preset);
                        affixManager.AffixPresets.RemoveAll(p => p.Name.Equals(preset.Name));
                        affixManager.AddAffixPreset(fresh);
                        affixManager.SaveLootChecklistProgress();
                        ShowSyncStatus(IsChineseUi() ? $"已同步最新精选配装（{syncService.GetLocalCuratedVersion()}）" : $"Synced latest curated build ({syncService.GetLocalCuratedVersion()})", isSuccess: true);
                    }
                    else
                    {
                        ShowSyncStatus(IsChineseUi() ? "云端目录中未找到该精选 ID" : "Curated build ID not found in catalog", isError: true);
                    }
                }
                finally
                {
                    SyncPresetButton.IsEnabled = true;
                }
                return;
            }

            _pendingSyncPreset = preset;
            SyncPresetButton.IsEnabled = false;
            ShowSyncStatus(IsChineseUi() ? $"正在从 {site} 拉取作者最新配装..." : $"Fetching latest build from {site}...");
            _syncWatchdog.Stop();
            _syncWatchdog.Start();

            switch (site)
            {
                case "D2Core":
                    services.GetRequiredService<IBuildsManagerD2Core>().DownloadD2CoreBuild(buildId);
                    break;
                case "Maxroll":
                    services.GetRequiredService<IBuildsManagerMaxroll>().DownloadMaxrollBuild(buildId);
                    break;
                case "D4Builds":
                    services.GetRequiredService<IBuildsManagerD4Builds>().DownloadD4BuildsBuild(buildId);
                    break;
                case "Mobalytics":
                    services.GetRequiredService<IBuildsManagerMobalytics>().DownloadMobalyticsBuild(buildId);
                    break;
                case "InfinityBuilds":
                    services.GetRequiredService<IBuildsManagerInfinityBuilds>().DownloadInfinityBuildsBuild(buildId);
                    break;
                default:
                    _pendingSyncPreset = null;
                    _syncWatchdog.Stop();
                    SyncPresetButton.IsEnabled = true;
                    break;
            }
        }

        private void CompleteCommunityPresetSync(string site)
        {
            if (_pendingSyncPreset == null || !string.Equals(_pendingSyncPreset.SourceSite, site, StringComparison.OrdinalIgnoreCase))
                return;

            var target = _pendingSyncPreset;
            _pendingSyncPreset = null;
            _syncWatchdog.Stop();
            SyncPresetButton.IsEnabled = true;

            var services = App.Current.Services;
            string id = target.SourceBuildId ?? string.Empty;
            string variant = target.SourceVariantName ?? string.Empty;
            bool updated = false;

            switch (site)
            {
                case "D2Core":
                {
                    var mgr = services.GetRequiredService<IBuildsManagerD2Core>();
                    var b = mgr.D2CoreBuilds.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                    var v = b?.Data.Variants.FirstOrDefault(x => string.Equals(x.Name, variant, StringComparison.OrdinalIgnoreCase))
                        ?? b?.Data.Variants.FirstOrDefault();
                    if (b != null && v != null) { mgr.CreatePresetFromD2CoreBuild(b, v.Name, target.Name); updated = true; }
                    break;
                }
                case "Maxroll":
                {
                    var mgr = services.GetRequiredService<IBuildsManagerMaxroll>();
                    var b = mgr.MaxrollBuilds.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                    var v = b?.Data.Profiles.FirstOrDefault(x => string.Equals(x.Name, variant, StringComparison.OrdinalIgnoreCase))
                        ?? b?.Data.Profiles.FirstOrDefault();
                    if (b != null && v != null) { mgr.CreatePresetFromMaxrollBuild(b, v.Name, target.Name); updated = true; }
                    break;
                }
                case "D4Builds":
                {
                    var mgr = services.GetRequiredService<IBuildsManagerD4Builds>();
                    var b = mgr.D4BuildsBuilds.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                    var v = b?.Variants.FirstOrDefault(x => string.Equals(x.Name, variant, StringComparison.OrdinalIgnoreCase))
                        ?? b?.Variants.FirstOrDefault();
                    if (v != null) { mgr.CreatePresetFromD4BuildsBuild(v, v.Name, target.Name); updated = true; }
                    break;
                }
                case "Mobalytics":
                {
                    var mgr = services.GetRequiredService<IBuildsManagerMobalytics>();
                    var b = mgr.MobalyticsBuilds.FirstOrDefault(x =>
                        string.Equals(x.Url, id, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                    var v = b?.Variants.FirstOrDefault(x => string.Equals(x.Name, variant, StringComparison.OrdinalIgnoreCase))
                        ?? b?.Variants.FirstOrDefault();
                    if (v != null) { mgr.CreatePresetFromMobalyticsBuild(v, v.Name, target.Name); updated = true; }
                    break;
                }
                case "InfinityBuilds":
                {
                    var mgr = services.GetRequiredService<IBuildsManagerInfinityBuilds>();
                    var b = mgr.InfinityBuildsBuilds.FirstOrDefault(x =>
                        string.Equals(x.Url, id, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                    var v = b?.Variants.FirstOrDefault(x => string.Equals(x.Name, variant, StringComparison.OrdinalIgnoreCase))
                        ?? b?.Variants.FirstOrDefault();
                    if (v != null) { mgr.CreatePresetFromInfinityBuildsBuild(v, v.Name, target.Name); updated = true; }
                    break;
                }
            }

            if (updated)
                ShowSyncStatus(IsChineseUi() ? $"已从 {site} 同步最新配装（进度已保留）" : $"Synced latest from {site} (progress kept)", isSuccess: true);
            else
                ShowSyncStatus(IsChineseUi() ? $"未能从 {site} 解析到更新内容" : $"Could not parse update from {site}", isError: true);
        }

        private void OpenCharacterSnapshotClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotWindow == null || !_snapshotWindow.IsLoaded)
            {
                var snapshotService = App.Current.Services.GetRequiredService<CharacterSnapshotService>();
                var affixManager = App.Current.Services.GetRequiredService<IAffixManager>();
                var settingsManager = App.Current.Services.GetRequiredService<ISettingsManager>();
                _snapshotWindow = new CharacterSnapshotWindow(snapshotService, affixManager, settingsManager)
                {
                    Owner = Window.GetWindow(this)
                };
                _snapshotWindow.Closed += (_, _) => _snapshotWindow = null;
                _snapshotWindow.Show();
            }
            else
            {
                if (_snapshotWindow.WindowState == WindowState.Minimized)
                    _snapshotWindow.WindowState = WindowState.Normal;
                _snapshotWindow.Activate();
            }
        }

        private void OpenFarmingTelemetryClick(object sender, RoutedEventArgs e)
        {
            if (_telemetryWindow == null || !_telemetryWindow.IsLoaded)
            {
                var telemetry = App.Current.Services.GetRequiredService<FarmingTelemetryService>();
                var perf = App.Current.Services.GetRequiredService<PerformanceMonitorService>();
                var feedback = App.Current.Services.GetRequiredService<OcrFeedbackRecorder>();
                var settingsManager = App.Current.Services.GetRequiredService<ISettingsManager>();
                _telemetryWindow = new FarmingTelemetryWindow(telemetry, perf, feedback, settingsManager)
                {
                    Owner = Window.GetWindow(this)
                };
                _telemetryWindow.Closed += (_, _) => _telemetryWindow = null;
                _telemetryWindow.Show();
            }
            else
            {
                if (_telemetryWindow.WindowState == WindowState.Minimized)
                    _telemetryWindow.WindowState = WindowState.Normal;
                _telemetryWindow.Activate();
            }
        }

        private void OpenEnchantPoolClick(object sender, RoutedEventArgs e)
        {
            if (_enchantPoolWindow == null || !_enchantPoolWindow.IsLoaded)
            {
                var affixManager = App.Current.Services.GetRequiredService<IAffixManager>();
                _enchantPoolWindow = new EnchantPoolWindow(affixManager)
                {
                    Owner = Window.GetWindow(this)
                };
                _enchantPoolWindow.Closed += (_, _) => _enchantPoolWindow = null;
                _enchantPoolWindow.Show();
            }
            else
            {
                if (_enchantPoolWindow.WindowState == WindowState.Minimized)
                    _enchantPoolWindow.WindowState = WindowState.Normal;
                _enchantPoolWindow.Activate();
            }
        }

        private void UpdateWorkbenchSize(object sender, SizeChangedEventArgs e)
        {
            bool compact = e.NewSize.Height < 440;
            WorkbenchHeader.Height = compact ? 50 : 78;
            WorkbenchShortcuts.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            CompactClassDisclosure.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        }

        private void CanFindCatalog(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = TextBoxFilterAffix.IsVisible;
            e.Handled = true;
        }

        private void FindCatalog(object sender, ExecutedRoutedEventArgs e)
        {
            TextBoxFilterAffix.Focus();
            TextBoxFilterAffix.SelectAll();
            e.Handled = true;
        }

        private void ClassFilterKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space || Keyboard.FocusedElement is not ToggleButton button)
                return;

            Dispatcher.InvokeAsync(() =>
            {
                if (button.IsVisible && button.IsEnabled && Window.GetWindow(this)?.IsActive == true)
                    Keyboard.Focus(button);
            }, DispatcherPriority.Input);
        }

        private void CatalogKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && e.OriginalSource is ListBox or ListBoxItem
                && sender is ListBox { SelectedItem: { } item } && OpenTerm(item))
                e.Handled = true;
        }

        private void CatalogDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && sender is ListBox list
                && e.OriginalSource is DependencyObject source
                && ItemsControl.ContainerFromElement(list, source) is ListBoxItem item
                && source is not ButtonBase && source.TryFindParent<ButtonBase>() == null
                && OpenTerm(item.Content))
            {
                e.Handled = true;
            }
        }

        private bool OpenTerm(object term)
        {
            var model = (AffixViewModel)DataContext;
            var command = term switch
            {
                AffixInfoWanted => model.SetAffixCommand,
                AspectInfoWanted => model.SetAspectCommand,
                SigilInfoWanted => model.SetSigilCommand,
                UniqueInfoWanted => model.SetUniqueCommand,
                RuneInfoWanted => model.SetRuneCommand,
                _ => null
            };
            if (command?.CanExecute(term) != true)
                return false;

            command.Execute(term);
            return true;
        }
    }
}
