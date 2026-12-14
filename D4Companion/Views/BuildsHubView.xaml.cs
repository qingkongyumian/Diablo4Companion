using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Messages;
using D4Companion.Services;
using MahApps.Metro.IconPacks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace D4Companion.Views
{
    public partial class BuildsHubView : UserControl
    {
        private readonly IAffixManager? _affixManager;
        private readonly ISettingsManager? _settingsManager;
        private readonly IBuildsManagerD2Core? _buildsManagerD2Core;
        private readonly IBuildsManagerD4Builds? _buildsManagerD4Builds;
        private readonly IBuildsManagerInfinityBuilds? _buildsManagerInfinityBuilds;
        private readonly IBuildsManagerMaxroll? _buildsManagerMaxroll;
        private readonly IBuildsManagerMobalytics? _buildsManagerMobalytics;
        private readonly RemoteDataSyncService? _remoteDataSyncService;
        private readonly CharacterSnapshotService? _snapshotService;
        private bool _autoSyncTriggered;
        private bool _suppressPresetSync;

        private readonly List<CuratedBuildCardView> _allCards = new();
        private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(4) };

        private bool _isChinese;
        private bool _browserInitialized;
        private bool _browserInitializing;
        private string? _pendingUrl;
        private DetectedCommunityBuild? _detectedBuild;
        private DetectedCommunityBuild? _pendingDownload;
        private readonly DispatcherTimer _downloadWatchdog = new() { Interval = TimeSpan.FromSeconds(45) };

        public BuildsHubView()
        {
            InitializeComponent();

            if (DesignerProperties.GetIsInDesignMode(this))
                return;

            var services = App.Current.Services;
            _affixManager = services.GetRequiredService<IAffixManager>();
            _settingsManager = services.GetRequiredService<ISettingsManager>();
            _buildsManagerD2Core = services.GetRequiredService<IBuildsManagerD2Core>();
            _buildsManagerD4Builds = services.GetRequiredService<IBuildsManagerD4Builds>();
            _buildsManagerInfinityBuilds = services.GetRequiredService<IBuildsManagerInfinityBuilds>();
            _buildsManagerMaxroll = services.GetRequiredService<IBuildsManagerMaxroll>();
            _buildsManagerMobalytics = services.GetRequiredService<IBuildsManagerMobalytics>();
            _remoteDataSyncService = services.GetRequiredService<RemoteDataSyncService>();
            _snapshotService = services.GetService<CharacterSnapshotService>();

            _toastTimer.Tick += (_, _) =>
            {
                _toastTimer.Stop();
                ImportToast.Visibility = Visibility.Collapsed;
            };
            _downloadWatchdog.Tick += (_, _) =>
            {
                _downloadWatchdog.Stop();
                if (_pendingDownload != null)
                {
                    var timedOut = _pendingDownload;
                    _pendingDownload = null;
                    UpdateDetectedBanner(AddressBox?.Text);
                    DetectedStatusText.Foreground = (Brush)FindResource("UiError");
                    DetectedStatusText.Text = string.Format(
                        Text("rsBuildsHubDownloadTimeout"),
                        timedOut.SourceDisplayName(_isChinese),
                        timedOut.DisplayId);
                }
            };

            WeakReferenceMessenger.Default.Register<ApplicationLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() =>
            {
                LoadCuratedCatalog();
                RefreshImportedPresetsUi();
            }));
            WeakReferenceMessenger.Default.Register<AffixLanguageChangedMessage>(this, (_, _) => Dispatcher.Invoke(LoadCuratedCatalog));
            WeakReferenceMessenger.Default.Register<AffixPresetAddedMessage>(this, (_, _) => Dispatcher.InvokeAsync(RefreshImportedPresetsUi));
            WeakReferenceMessenger.Default.Register<AffixPresetRemovedMessage>(this, (_, _) => Dispatcher.InvokeAsync(RefreshImportedPresetsUi));
            WeakReferenceMessenger.Default.Register<AffixPresetChangedMessage>(this, (_, _) => Dispatcher.InvokeAsync(RefreshImportedPresetsUi));
            WeakReferenceMessenger.Default.Register<D2CoreBuildsLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() => OnCommunityBuildsLoaded(CommunityBuildSource.D2Core)));
            WeakReferenceMessenger.Default.Register<D4BuildsBuildsLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() => OnCommunityBuildsLoaded(CommunityBuildSource.D4Builds)));
            WeakReferenceMessenger.Default.Register<InfinityBuildsBuildsLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() => OnCommunityBuildsLoaded(CommunityBuildSource.InfinityBuilds)));
            WeakReferenceMessenger.Default.Register<MaxrollBuildsLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() => OnCommunityBuildsLoaded(CommunityBuildSource.Maxroll)));
            WeakReferenceMessenger.Default.Register<MobalyticsBuildsLoadedMessage>(this, (_, _) => Dispatcher.Invoke(() => OnCommunityBuildsLoaded(CommunityBuildSource.Mobalytics)));
            WeakReferenceMessenger.Default.Register<RemoteDataSyncedMessage>(this, (_, m) => Dispatcher.Invoke(() =>
            {
                LoadCuratedCatalog();
                UpdateDataVersionBadge();
                if (m.AnyFileUpdated) ShowToast(m.Message);
            }));

            Loaded += (_, _) =>
            {
                if (_allCards.Count == 0)
                    LoadCuratedCatalog();
                RefreshImportedPresetsUi();
                UpdateDataVersionBadge();
                if (!_autoSyncTriggered && _remoteDataSyncService != null)
                {
                    _autoSyncTriggered = true;
                    _ = Task.Run(() => _remoteDataSyncService.SyncNowAsync(_isChinese));
                }
            };
        }

        private static string Text(string key) => TranslationSource.Instance[key];

        private void LoadCuratedCatalog()
        {
            if (_affixManager == null)
                return;

            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh"
                || (_settingsManager?.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ?? false);

            string dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
            var entries = CuratedBuildsCatalog.Load(dataDir);
            var guide = LootGuideCatalog.Load(dataDir, _isChinese)
                .ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);

            _allCards.Clear();
            foreach (var entry in entries)
            {
                var uniqueRows = entry.CoreUniques.Select(id =>
                {
                    guide.TryGetValue($"Uniques:{id}", out var g);
                    string name = g?.DisplayName ?? _affixManager.GetUniqueName(id);
                    if (string.IsNullOrWhiteSpace(name)) name = id;
                    string boss = g?.Boss?.GetName(_isChinese) ?? Text("rsLootFarmingGeneralDrop");
                    return new CuratedItemLine(name, boss);
                }).ToList();

                var aspectRows = entry.CoreAspects.Select(a =>
                {
                    guide.TryGetValue($"Aspects:{a.Id}", out var g);
                    string name = g?.DisplayName ?? _affixManager.GetAspectName(a.Id);
                    if (string.IsNullOrWhiteSpace(name)) name = a.Id;
                    string slot = GetSlotName(a.Slot);
                    return new CuratedItemLine(name, string.IsNullOrWhiteSpace(slot) ? Text("rsLootChecklistCodex") : slot);
                }).ToList();

                var (className, iconPath, accentHex) = GetClassVisual(entry.ClassId);
                var (tierBg, tierBorder, tierFg) = GetTierVisual(entry.Tier);
                string sourceName = CommunityBuildUrlParser.GetPortal(entry.Source).GetName(_isChinese);
                string tagsJoined = string.Join(" · ", entry.PlaystyleTags.Select(LocalizePlaystyle));
                string meta = $"{className} · {tagsJoined} · {sourceName}";
                string classAndTags = $"{className} · {tagsJoined}";

                _allCards.Add(new CuratedBuildCardView(
                    entry,
                    entry.GetName(_isChinese),
                    entry.GetSummary(_isChinese),
                    entry.Tier,
                    meta,
                    classAndTags,
                    iconPath,
                    CreateFrozenBrush(accentHex),
                    CreateFrozenBrush(tierBg),
                    CreateFrozenBrush(tierBorder),
                    CreateFrozenBrush(tierFg),
                    uniqueRows,
                    aspectRows));
            }

            ApplyCuratedFilters();
            UpdateDetectedBanner(AddressBox?.Text);
        }

        private void ApplyCuratedFilters()
        {
            if (CuratedList == null)
                return;

            string query = (CuratedSearchBox?.Text ?? string.Empty).Trim();
            string selectedClass = ClassFilterPanel?.Children.OfType<RadioButton>()
                .FirstOrDefault(r => r.IsChecked == true)?.Tag as string ?? string.Empty;
            string selectedPlaystyle = new[] { PlaystyleAll, PlaystyleSpeed, PlaystylePush, PlaystyleBoss, PlaystyleLeveling }
                .FirstOrDefault(r => r?.IsChecked == true)?.Tag as string ?? string.Empty;

            var filtered = _allCards.Where(card =>
            {
                if (!string.IsNullOrEmpty(selectedClass) &&
                    !card.Entry.ClassId.Equals(selectedClass, StringComparison.OrdinalIgnoreCase))
                    return false;

                if (!string.IsNullOrEmpty(selectedPlaystyle) &&
                    !card.Entry.PlaystyleTags.Any(t => t.Equals(selectedPlaystyle, StringComparison.OrdinalIgnoreCase)))
                    return false;

                if (!string.IsNullOrEmpty(query))
                {
                    string haystack = string.Concat(
                        card.Title, " ", card.Summary, " ", card.MetaLine, " ",
                        string.Join(" ", card.Uniques.Select(u => u.Name + " " + u.Source)), " ",
                        string.Join(" ", card.Aspects.Select(a => a.Name)));
                    if (!haystack.Contains(query, StringComparison.OrdinalIgnoreCase))
                        return false;
                }

                return true;
            }).ToList();

            string? previousId = (CuratedList.SelectedItem as CuratedBuildCardView)?.Entry.Id;
            CuratedList.ItemsSource = filtered;
            CuratedList.SelectedItem = filtered.FirstOrDefault(c => c.Entry.Id == previousId) ?? filtered.FirstOrDefault();
            CuratedCountBadge.Text = string.Format(Text("rsBuildsHubCuratedCount"), filtered.Count);
        }

        private void CuratedFilterChanged(object sender, RoutedEventArgs e)
        {
            ApplyCuratedFilters();
        }

        private void CuratedSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (BuildDossier is { IsVisible: true } && e.AddedItems.Count > 0)
                UiMotion.FadeDetail(BuildDossier);
        }

        private void ImportCuratedBuildClick(object sender, RoutedEventArgs e)
        {
            if (_affixManager == null || _settingsManager == null ||
                CuratedList.SelectedItem is not CuratedBuildCardView card)
                return;

            var preset = CuratedBuildsCatalog.BuildPreset(card.Entry, _affixManager, _settingsManager, _isChinese);
            _affixManager.AddAffixPreset(preset);
            _affixManager.SaveLootChecklistProgress();
            ActivateAndSyncPreset(preset.Name);

            ShowToast(string.Format(Text("rsBuildsHubImportedToast"), preset.Name));
        }

        private void OpenCuratedInBrowserClick(object sender, RoutedEventArgs e)
        {
            if (CuratedList.SelectedItem is not CuratedBuildCardView card)
                return;

            SelectSitePortalRadio(card.Entry.Source);
            HubTabs.SelectedItem = BrowserTab;
            NavigateBrowser(card.Entry.BrowseUrl);
        }

        private async void HubTabsSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ReferenceEquals(sender, e.OriginalSource))
                return;

            if (HubTabs.SelectedItem == BrowserTab)
            {
                await EnsureBrowserInitializedAsync();
            }
        }

        private async Task EnsureBrowserInitializedAsync()
        {
            if (_browserInitialized || _browserInitializing)
                return;

            _browserInitializing = true;
            try
            {
                BuildBrowser.Visibility = Visibility.Visible;
                string startUrl = _pendingUrl ?? CommunityBuildUrlParser.GetPortal(CommunityBuildSource.D2Core).BrowseUrl;
                AddressBox.Text = startUrl;

                string userDataDir = Path.Combine(AppContext.BaseDirectory, "Config", "WebView2Cache");
                Directory.CreateDirectory(userDataDir);
                var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
                await BuildBrowser.EnsureCoreWebView2Async(env);

                BuildBrowser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                BuildBrowser.CoreWebView2.Settings.AreDevToolsEnabled = false;
                BuildBrowser.CoreWebView2.Settings.IsStatusBarEnabled = false;

                // Keep target="_blank" build cards inside the embedded browser!
                BuildBrowser.CoreWebView2.NewWindowRequested += (_, args) =>
                {
                    if (!string.IsNullOrWhiteSpace(args.Uri))
                    {
                        args.Handled = true;
                        BuildBrowser.CoreWebView2.Navigate(args.Uri);
                    }
                };

                BuildBrowser.CoreWebView2.SourceChanged += (_, _) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        string currentUrl = BuildBrowser.CoreWebView2.Source ?? string.Empty;
                        AddressBox.Text = currentUrl;
                        UpdateNavButtons();
                        UpdateDetectedBanner(currentUrl);
                    });
                };

                BuildBrowser.CoreWebView2.NavigationCompleted += (_, _) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        string currentUrl = BuildBrowser.CoreWebView2.Source ?? string.Empty;
                        AddressBox.Text = currentUrl;
                        UpdateNavButtons();
                        UpdateDetectedBanner(currentUrl);
                    });
                };

                _browserInitialized = true;
                BrowserPlaceholder.Visibility = Visibility.Collapsed;

                string targetUrl = _pendingUrl ?? startUrl;
                _pendingUrl = null;
                NavigateBrowser(targetUrl);
            }
            catch (Exception ex)
            {
                BrowserPlaceholder.Visibility = Visibility.Visible;
                BuildBrowser.Visibility = Visibility.Collapsed;
                BrowserPlaceholderText.Text = string.Format(Text("rsBuildsHubWebViewUnavailable"), ex.Message);
            }
            finally
            {
                _browserInitializing = false;
            }
        }

        private void NavigateBrowser(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return;

            string normalized = url.Trim();
            if (!normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                normalized = "https://" + normalized;
            }

            AddressBox.Text = normalized;
            UpdateDetectedBanner(normalized);

            if (_browserInitialized && BuildBrowser.CoreWebView2 != null)
            {
                try
                {
                    BuildBrowser.CoreWebView2.Navigate(normalized);
                }
                catch (ArgumentException)
                {
                    // Ignore malformed user-typed URL
                }
            }
            else
            {
                _pendingUrl = normalized;
                _ = EnsureBrowserInitializedAsync();
            }
        }

        private void SitePortalClick(object sender, RoutedEventArgs e)
        {
            CommunityBuildSource source = sender == SiteD4Builds ? CommunityBuildSource.D4Builds
                : sender == SiteMaxroll ? CommunityBuildSource.Maxroll
                : sender == SiteMobalytics ? CommunityBuildSource.Mobalytics
                : sender == SiteInfinityBuilds ? CommunityBuildSource.InfinityBuilds
                : CommunityBuildSource.D2Core;

            NavigateBrowser(CommunityBuildUrlParser.GetPortal(source).BrowseUrl);
        }

        private void SelectSitePortalRadio(CommunityBuildSource source)
        {
            SiteD2Core.IsChecked = source == CommunityBuildSource.D2Core || source == CommunityBuildSource.Unknown;
            SiteD4Builds.IsChecked = source == CommunityBuildSource.D4Builds;
            SiteMaxroll.IsChecked = source == CommunityBuildSource.Maxroll;
            SiteMobalytics.IsChecked = source == CommunityBuildSource.Mobalytics;
            SiteInfinityBuilds.IsChecked = source == CommunityBuildSource.InfinityBuilds;
        }

        private void BrowserBackClick(object sender, RoutedEventArgs e)
        {
            if (_browserInitialized && BuildBrowser.CanGoBack)
                BuildBrowser.GoBack();
        }

        private void BrowserForwardClick(object sender, RoutedEventArgs e)
        {
            if (_browserInitialized && BuildBrowser.CanGoForward)
                BuildBrowser.GoForward();
        }

        private void BrowserReloadClick(object sender, RoutedEventArgs e)
        {
            if (_browserInitialized)
                BuildBrowser.Reload();
        }

        private void BrowserOpenExternalClick(object sender, RoutedEventArgs e)
        {
            string url = AddressBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(url))
                url = CommunityBuildUrlParser.GetPortal(CommunityBuildSource.D2Core).BrowseUrl;

            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                 !uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
                return;

            try
            {
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("Could not open external browser: {0}", ex.Message);
            }
        }

        private void AddressBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                NavigateBrowser(AddressBox.Text);
                e.Handled = true;
            }
        }

        private void UpdateNavButtons()
        {
            NavBackBtn.IsEnabled = _browserInitialized && BuildBrowser.CanGoBack;
            NavForwardBtn.IsEnabled = _browserInitialized && BuildBrowser.CanGoForward;
        }

        private void UpdateDetectedBanner(string? url)
        {
            if (DetectedBuildBanner == null || AutoImportButton == null || DetectedStatusText == null)
                return;

            _detectedBuild = CommunityBuildUrlParser.TryDetect(url);
            if (_detectedBuild != null)
            {
                DetectedBuildBanner.BorderBrush = (Brush)FindResource("UiFocus");
                DetectedIcon.Kind = PackIconMaterialKind.CheckDecagram;
                DetectedIcon.Foreground = (Brush)FindResource("UiFocus");
                DetectedStatusText.Foreground = (Brush)FindResource("UiInk");
                DetectedStatusText.Text = string.Format(
                    Text("rsBuildsHubDetectedReady"),
                    _detectedBuild.SourceDisplayName(_isChinese),
                    _detectedBuild.DisplayId);
                AutoImportButton.IsEnabled = true;
            }
            else
            {
                DetectedBuildBanner.BorderBrush = (Brush)FindResource("UiBorder");
                DetectedIcon.Kind = PackIconMaterialKind.CompassOutline;
                DetectedIcon.Foreground = (Brush)FindResource("UiBronze");
                DetectedStatusText.Foreground = (Brush)FindResource("UiMuted");
                DetectedStatusText.Text = Text("rsBuildsHubDetectedHint");
                AutoImportButton.IsEnabled = false;
            }
        }

        private void AutoImportDetectedClick(object sender, RoutedEventArgs e)
        {
            if (_detectedBuild == null)
                return;

            var target = _detectedBuild;
            _pendingDownload = target;
            _downloadWatchdog.Stop();
            _downloadWatchdog.Start();
            AutoImportButton.IsEnabled = false;
            DetectedStatusText.Text = string.Format(
                Text("rsBuildsHubDownloading"),
                target.SourceDisplayName(_isChinese),
                target.DisplayId);

            Task.Run(() =>
            {
                switch (target.Source)
                {
                    case CommunityBuildSource.D2Core:
                        _buildsManagerD2Core?.DownloadD2CoreBuild(target.ImportTarget);
                        break;
                    case CommunityBuildSource.D4Builds:
                        _buildsManagerD4Builds?.DownloadD4BuildsBuild(target.ImportTarget);
                        break;
                    case CommunityBuildSource.InfinityBuilds:
                        _buildsManagerInfinityBuilds?.DownloadInfinityBuildsBuild(target.ImportTarget);
                        break;
                    case CommunityBuildSource.Maxroll:
                        _buildsManagerMaxroll?.DownloadMaxrollBuild(target.ImportTarget);
                        break;
                    case CommunityBuildSource.Mobalytics:
                        _buildsManagerMobalytics?.DownloadMobalyticsBuild(target.ImportTarget);
                        break;
                }
            });
        }

        private string _lastDownloadedPresetName = string.Empty;
        private Action? _defaultVariantAction;

        private void OnCommunityBuildsLoaded(CommunityBuildSource source)
        {
            if (_pendingDownload == null || _pendingDownload.Source != source)
                return;

            var completed = _pendingDownload;
            _pendingDownload = null;
            _downloadWatchdog.Stop();
            UpdateDetectedBanner(AddressBox?.Text);

            VariantsWrapPanel.Children.Clear();
            VariantImportedBar.Visibility = Visibility.Collapsed;
            _lastDownloadedPresetName = string.Empty;
            _defaultVariantAction = null;
            string buildTitle = completed.DisplayId;
            int count = 0;

            switch (source)
            {
                case CommunityBuildSource.D2Core:
                {
                    var build = _buildsManagerD2Core?.D2CoreBuilds
                        .FirstOrDefault(b => b.Id.Equals(completed.ImportTarget, StringComparison.OrdinalIgnoreCase));
                    if (build != null)
                    {
                        buildTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                        foreach (var variant in build.Data.Variants)
                        {
                            string presetName = $"{buildTitle} - {variant.Name}";
                            Action importAction = () =>
                            {
                                _buildsManagerD2Core!.CreatePresetFromD2CoreBuild(build, variant.Name, presetName);
                                ActivateAndSyncPreset(presetName);
                            };
                            _defaultVariantAction = importAction;
                            AddVariantButton(variant.Name, presetName, importAction);
                            count++;
                        }
                    }
                    break;
                }
                case CommunityBuildSource.D4Builds:
                {
                    var build = _buildsManagerD4Builds?.D4BuildsBuilds
                        .FirstOrDefault(b => b.Id.Equals(completed.ImportTarget, StringComparison.OrdinalIgnoreCase));
                    if (build != null)
                    {
                        buildTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                        foreach (var variant in build.Variants)
                        {
                            string presetName = $"{buildTitle} - {variant.Name}";
                            Action importAction = () =>
                            {
                                _buildsManagerD4Builds!.CreatePresetFromD4BuildsBuild(variant, variant.Name, presetName);
                                ActivateAndSyncPreset(presetName);
                            };
                            _defaultVariantAction ??= importAction;
                            AddVariantButton(variant.Name, presetName, importAction);
                            count++;
                        }
                    }
                    break;
                }
                case CommunityBuildSource.InfinityBuilds:
                {
                    var build = _buildsManagerInfinityBuilds?.InfinityBuildsBuilds
                        .FirstOrDefault(b => b.Url.Equals(completed.ImportTarget, StringComparison.OrdinalIgnoreCase))
                        ?? _buildsManagerInfinityBuilds?.InfinityBuildsBuilds.LastOrDefault();
                    if (build != null)
                    {
                        buildTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                        foreach (var variant in build.Variants)
                        {
                            string presetName = $"{buildTitle} - {variant.Name}";
                            Action importAction = () =>
                            {
                                _buildsManagerInfinityBuilds!.CreatePresetFromInfinityBuildsBuild(variant, variant.Name, presetName);
                                ActivateAndSyncPreset(presetName);
                            };
                            _defaultVariantAction ??= importAction;
                            AddVariantButton(variant.Name, presetName, importAction);
                            count++;
                        }
                    }
                    break;
                }
                case CommunityBuildSource.Maxroll:
                {
                    var build = _buildsManagerMaxroll?.MaxrollBuilds
                        .FirstOrDefault(b => b.Id.Equals(completed.ImportTarget, StringComparison.OrdinalIgnoreCase));
                    if (build != null)
                    {
                        buildTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                        foreach (var profile in build.Data.Profiles)
                        {
                            string presetName = $"{buildTitle} - {profile.Name}";
                            Action importAction = () =>
                            {
                                _buildsManagerMaxroll!.CreatePresetFromMaxrollBuild(build, profile.Name, presetName);
                                ActivateAndSyncPreset(presetName);
                            };
                            _defaultVariantAction ??= importAction;
                            AddVariantButton(profile.Name, presetName, importAction);
                            count++;
                        }
                    }
                    break;
                }
                case CommunityBuildSource.Mobalytics:
                {
                    var build = _buildsManagerMobalytics?.MobalyticsBuilds
                        .FirstOrDefault(b => b.Url.Equals(completed.ImportTarget, StringComparison.OrdinalIgnoreCase))
                        ?? _buildsManagerMobalytics?.MobalyticsBuilds.LastOrDefault();
                    if (build != null)
                    {
                        buildTitle = string.IsNullOrWhiteSpace(build.Name) ? completed.DisplayId : build.Name;
                        foreach (var variant in build.Variants)
                        {
                            string presetName = $"{buildTitle} - {variant.Name}";
                            Action importAction = () =>
                            {
                                _buildsManagerMobalytics!.CreatePresetFromMobalyticsBuild(variant, variant.Name, presetName);
                                ActivateAndSyncPreset(presetName);
                            };
                            _defaultVariantAction ??= importAction;
                            AddVariantButton(variant.Name, presetName, importAction);
                            count++;
                        }
                    }
                    break;
                }
            }

            if (count > 0)
            {
                VariantsDrawerTitle.Text = string.Format(Text("rsBuildsHubChooseVariant"), buildTitle, count);
                DownloadedVariantsDrawer.Visibility = Visibility.Visible;
            }
            else
            {
                ShowToast(string.Format(Text("rsBuildsHubDownloadFinishedHint"), buildTitle));
            }
        }

        private void AddVariantButton(string variantName, string presetName, Action onClick)
        {
            var btn = new Button
            {
                Content = variantName,
                Style = (Style)FindResource("UiButton"),
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(10, 4, 10, 4),
                MinHeight = 28
            };
            btn.Click += (_, _) =>
            {
                onClick();
                _lastDownloadedPresetName = presetName;
                btn.Content = $"✓ {variantName}";
                btn.BorderBrush = CreateFrozenBrush("#D9B166");
                btn.Foreground = CreateFrozenBrush("#FFCC33");
                VariantImportedText.Text = $"✓ 已导入并设为当前构筑「{presetName}」";
                VariantImportedBar.Visibility = Visibility.Visible;
                ShowToast(string.Format(Text("rsBuildsHubImportedToast"), presetName));
            };
            VariantsWrapPanel.Children.Add(btn);
        }

        private void ImportAllAndViewClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_lastDownloadedPresetName))
                _defaultVariantAction?.Invoke();

            if (Application.Current.MainWindow is MainWindow main)
                main.NavigateToBuildStudio();
        }

        private void CloseVariantsDrawerClick(object sender, RoutedEventArgs e)
        {
            DownloadedVariantsDrawer.Visibility = Visibility.Collapsed;
        }

        private void ActivateAndSyncPreset(string presetName)
        {
            if (_settingsManager != null && !string.IsNullOrWhiteSpace(presetName))
            {
                _settingsManager.Settings.SelectedAffixPreset = presetName;
                _settingsManager.SaveSettings();
                _snapshotService?.SetTargetPreset(presetName);
                WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
                {
                    PresetName = presetName
                }));
            }
            RefreshImportedPresetsUi();
        }

        private void RefreshImportedPresetsUi()
        {
            if (_affixManager == null || _settingsManager == null)
                return;

            var presets = _affixManager.AffixPresets.ToList();
            string activeName = _settingsManager.Settings.SelectedAffixPreset ?? string.Empty;

            _suppressPresetSync = true;
            try
            {
                if (ActivePresetCombo != null)
                {
                    ActivePresetCombo.ItemsSource = presets;
                    ActivePresetCombo.SelectedItem = presets.FirstOrDefault(p =>
                        string.Equals(p.Name, activeName, StringComparison.OrdinalIgnoreCase))
                        ?? presets.FirstOrDefault();
                }
            }
            finally
            {
                _suppressPresetSync = false;
            }

            if (ImportedPresetsTab != null)
                ImportedPresetsTab.Header = $"已导入方案 ({presets.Count})";

            if (ImportedPresetsList != null)
            {
                var rows = presets.Select(p =>
                {
                    bool isActive = string.Equals(p.Name, activeName, StringComparison.OrdinalIgnoreCase);
                    int boardCount = p.ParagonBoardsList.SelectMany(g => g).Count();
                    string sourceLabel = p.SourceSite switch
                    {
                        "D2Core" => "暗黑核",
                        "D4Builds" => "D4Builds",
                        "Maxroll" => "Maxroll",
                        "Mobalytics" => "Mobalytics",
                        "InfinityBuilds" => "Infinity",
                        "Curated" => "精选推荐",
                        _ => "本地预设"
                    };
                    string stats = $"{p.ItemAffixes.Count} 词缀 · {p.ItemAspects.Count} 威能 · {p.ItemUniques.Count} 暗金 · {boardCount} 巅峰盘";
                    return new ImportedPresetRow(
                        p,
                        p.Name,
                        isActive,
                        !isActive,
                        sourceLabel,
                        stats,
                        isActive ? CreateFrozenBrush("#D9B166") : CreateFrozenBrush("#3A3634"));
                }).ToList();

                ImportedPresetsList.ItemsSource = rows;
            }
        }

        private void ActivePresetSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressPresetSync || ActivePresetCombo?.SelectedItem is not AffixPreset preset)
                return;
            ActivateAndSyncPreset(preset.Name);
            ShowToast($"已切换当前构筑：{preset.Name}");
        }

        private void OpenActiveSnapshotClick(object sender, RoutedEventArgs e)
        {
            if (Application.Current.MainWindow is MainWindow main)
                main.NavigateToBuildStudio();
        }

        private void OpenWorkbenchClick(object sender, RoutedEventArgs e)
        {
            if (Application.Current.MainWindow is MainWindow main)
                main.NavigateToAffixWorkbench();
        }

        private void ActivatePresetRowClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: AffixPreset preset })
            {
                ActivateAndSyncPreset(preset.Name);
                ShowToast($"已启用构筑：{preset.Name}");
            }
        }

        private void ViewPresetSnapshotRowClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: AffixPreset preset })
                ActivateAndSyncPreset(preset.Name);
            OpenActiveSnapshotClick(sender, e);
        }

        private void OpenPresetWorkbenchRowClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: AffixPreset preset })
                ActivateAndSyncPreset(preset.Name);
            OpenWorkbenchClick(sender, e);
        }

        private void DeletePresetRowClick(object sender, RoutedEventArgs e)
        {
            if (_affixManager == null || _settingsManager == null || sender is not FrameworkElement { Tag: AffixPreset preset })
                return;

            bool wasActive = string.Equals(preset.Name, _settingsManager.Settings.SelectedAffixPreset, StringComparison.OrdinalIgnoreCase);
            _affixManager.RemoveAffixPreset(preset);
            if (wasActive)
            {
                var next = _affixManager.AffixPresets.FirstOrDefault();
                ActivateAndSyncPreset(next?.Name ?? string.Empty);
            }
            else
            {
                RefreshImportedPresetsUi();
            }
            ShowToast($"已删除构筑：{preset.Name}");
        }

        private sealed record ImportedPresetRow(
            AffixPreset Preset,
            string Name,
            bool IsActive,
            bool CanActivate,
            string SourceLabel,
            string StatsLine,
            Brush AccentBrush);

        private void UpdateDataVersionBadge()
        {
            if (DataVersionBadge == null || _remoteDataSyncService == null) return;
            string ver = _remoteDataSyncService.GetLocalCuratedVersion();
            DataVersionBadge.Text = _isChinese ? $"赛季数据 {ver}" : $"Data {ver}";
        }

        private async void SyncRemoteDataClick(object sender, RoutedEventArgs e)
        {
            if (_remoteDataSyncService == null) return;
            CloudSyncButton.IsEnabled = false;
            try
            {
                DataVersionBadge.Text = _isChinese ? "正在同步..." : "Syncing...";
                var result = await _remoteDataSyncService.SyncNowAsync(_isChinese);
                UpdateDataVersionBadge();
                if (result.AnyFileUpdated)
                    LoadCuratedCatalog();
                ShowToast(result.Message);
            }
            finally
            {
                CloudSyncButton.IsEnabled = true;
            }
        }

        private void ShowToast(string message)
        {
            ImportToastText.Text = message;
            ImportToast.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void CanFindBuilds(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = HubTabs.SelectedItem == CuratedTab && CuratedSearchBox.IsVisible;
            e.Handled = true;
        }

        private void FindBuilds(object sender, ExecutedRoutedEventArgs e)
        {
            CuratedSearchBox.Focus();
            CuratedSearchBox.SelectAll();
            e.Handled = true;
        }

        private string LocalizePlaystyle(string tag) => tag switch
        {
            "速刷" => Text("rsBuildsHubPlaystyleSpeed"),
            "冲层" => Text("rsBuildsHubPlaystylePush"),
            "刷首领" => Text("rsBuildsHubPlaystyleBoss"),
            "开荒" => Text("rsBuildsHubPlaystyleLeveling"),
            _ => tag
        };

        private static string GetSlotName(string slot) => slot switch
        {
            ItemTypeConstants.Helm => Text("rsCapHelm"),
            ItemTypeConstants.Chest => Text("rsCapChest"),
            ItemTypeConstants.Gloves => Text("rsCapGloves"),
            ItemTypeConstants.Pants => Text("rsCapPants"),
            ItemTypeConstants.Boots => Text("rsCapBoots"),
            ItemTypeConstants.Amulet => Text("rsCapAmulet"),
            ItemTypeConstants.Ring => Text("rsCapRing"),
            ItemTypeConstants.Weapon => Text("rsCapWeapon"),
            ItemTypeConstants.Ranged => Text("rsCapRanged"),
            ItemTypeConstants.Offhand => Text("rsCapOffhand"),
            _ => slot
        };

        private static (string Name, string IconPath, string AccentHex) GetClassVisual(string classId) => classId switch
        {
            "barb" => (Text("rsCapBarbarian"), "/Images/class_icon_barb.png", "#D45542"),
            "druid" => (Text("rsCapDruid"), "/Images/class_icon_druid.png", "#7FB356"),
            "necro" => (Text("rsCapNecromancer"), "/Images/class_icon_necro.png", "#6BB8C9"),
            "rogue" => (Text("rsCapRogue"), "/Images/class_icon_rogue.png", "#B070D6"),
            "spiritborn" => (Text("rsCapSpiritborn"), "/Images/class_icon_spiritborn.png", "#4BC495"),
            "paladin" => (Text("rsCapPaladin"), "/Images/class_icon_paladin.png", "#E8C460"),
            "warlock" => (Text("rsCapWarlock"), "/Images/class_icon_warlock.png", "#D4558A"),
            _ => (Text("rsCapSorcerer"), "/Images/class_icon_sorc.png", "#5C9BE6")
        };

        private static (string Bg, string Border, string Fg) GetTierVisual(string tier) => tier.ToUpperInvariant() switch
        {
            "S+" => ("#3D1013", "#D9B166", "#FFE09E"),
            "S" => ("#2B2214", "#C29B57", "#F0D496"),
            _ => ("#1E242E", "#5B6E8C", "#B8CBE6")
        };

        private static SolidColorBrush CreateFrozenBrush(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        private sealed record CuratedItemLine(string Name, string Source);

        private sealed record CuratedBuildCardView(
            CuratedBuildEntry Entry,
            string Title,
            string Summary,
            string Tier,
            string MetaLine,
            string ClassAndTags,
            string ClassIconPath,
            Brush ClassAccentBrush,
            Brush TierBackground,
            Brush TierBorder,
            Brush TierForeground,
            IReadOnlyList<CuratedItemLine> Uniques,
            IReadOnlyList<CuratedItemLine> Aspects);
    }
}
