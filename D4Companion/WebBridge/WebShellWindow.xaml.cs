using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Messages;
using D4Companion.Services;
using D4Companion.WebBridge.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace D4Companion.WebBridge
{
    public partial class WebShellWindow : Window, IWebShellWindowController
    {
        private const int WmGetMinMaxInfo = 0x0024;
        private const int WmNcLButtonDown = 0x00A1;
        private const int HtCaption = 0x0002;
        private const uint MonitorDefaultToNearest = 0x00000002;
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwcpRound = 2;

        private readonly ILogger<WebShellWindow> _logger;
        private readonly ISettingsManager _settingsManager;
        private readonly IAffixManager _affixManager;
        private readonly IBuildsManagerD2Core _buildsManagerD2Core;
        private readonly IBuildsManagerD4Builds _buildsManagerD4Builds;
        private readonly IBuildsManagerInfinityBuilds _buildsManagerInfinityBuilds;
        private readonly IBuildsManagerMaxroll _buildsManagerMaxroll;
        private readonly IBuildsManagerMobalytics _buildsManagerMobalytics;
        private readonly RemoteDataSyncService _remoteDataSyncService;
        private readonly CharacterSnapshotService _snapshotService;
        private readonly FarmingTelemetryService _farmingService;
        private readonly PerformanceMonitorService _performanceService;
        private readonly ItemComparisonService _comparisonService;
        private readonly BossPartyTrackerService _bossPartyService;
        private readonly IReleaseManager _releaseManager;
        private readonly AppRuntimeHost _runtimeHost;
        private readonly TelemetryRpcHandler _telemetryHandler;
        private readonly ToolsRpcHandler _toolsHandler;
        private readonly AdvisorRpcHandler _advisorHandler;
        private readonly WebRpcDispatcher _dispatcher;
        private readonly AppStartupOptions _startupOptions;
        private readonly Uri? _devUri;

        private readonly BuildsHubRpcHandler _buildsHub;
        private readonly CancellationTokenSource _communityRefreshLifetime = new();
        private readonly DispatcherTimer _communityRefreshTimer = new(DispatcherPriority.Background);
        private CommunityBrowserWindow? _communityBrowserWindow;
        private WebEventPublisher? _eventPublisher;
        private HwndSource? _hwndSource;
        private bool _isClosing;
        private bool _initialized;

        public string StartRoute => _startupOptions.StartRoute;
        public string WebViewVersion { get; private set; } = "Unknown";

        public WebShellWindow(IServiceProvider services, AppStartupOptions startupOptions)
        {
            ArgumentNullException.ThrowIfNull(services);
            _startupOptions = startupOptions ?? throw new ArgumentNullException(nameof(startupOptions));

            _logger = services.GetRequiredService<ILogger<WebShellWindow>>();
            _settingsManager = services.GetRequiredService<ISettingsManager>();
            _affixManager = services.GetRequiredService<IAffixManager>();
            _buildsManagerD2Core = services.GetRequiredService<IBuildsManagerD2Core>();
            _buildsManagerD4Builds = services.GetRequiredService<IBuildsManagerD4Builds>();
            _buildsManagerInfinityBuilds = services.GetRequiredService<IBuildsManagerInfinityBuilds>();
            _buildsManagerMaxroll = services.GetRequiredService<IBuildsManagerMaxroll>();
            _buildsManagerMobalytics = services.GetRequiredService<IBuildsManagerMobalytics>();
            _remoteDataSyncService = services.GetRequiredService<RemoteDataSyncService>();
            _snapshotService = services.GetRequiredService<CharacterSnapshotService>();
            _farmingService = services.GetRequiredService<FarmingTelemetryService>();
            _performanceService = services.GetRequiredService<PerformanceMonitorService>();
            _comparisonService = services.GetRequiredService<ItemComparisonService>();
            _bossPartyService = services.GetRequiredService<BossPartyTrackerService>();
            _releaseManager = services.GetRequiredService<IReleaseManager>();
            _runtimeHost = services.GetRequiredService<AppRuntimeHost>();
            _dispatcher = services.GetRequiredService<WebRpcDispatcher>();

            var seasonGuideService = services.GetRequiredService<SeasonGuideService>();
            var systemPresetManager = services.GetRequiredService<ISystemPresetManager>();
            var feedbackRecorder = services.GetRequiredService<OcrFeedbackRecorder>();
            var tradeItemManager = services.GetRequiredService<ITradeItemManager>();
            var runewordAnalyzer = services.GetRequiredService<RunewordCraftAnalyzer>();

            if (!string.IsNullOrWhiteSpace(_startupOptions.DevServerUrl) &&
                Uri.TryCreate(_startupOptions.DevServerUrl, UriKind.Absolute, out var parsedDev))
            {
                _devUri = parsedDev;
            }

            InitializeComponent();
            WindowIconHelper.Attach(this);
            Topmost = _settingsManager.Settings.IsTopMost;

            new AppRpcHandler(_settingsManager, _affixManager, this, releaseManager: _releaseManager).RegisterAll(_dispatcher);
            new PresetsRpcHandler(_affixManager, _settingsManager, _snapshotService,
                _runtimeHost.EnablePickupCapture, _buildsManagerD2Core).RegisterAll(_dispatcher);
            _buildsHub = new BuildsHubRpcHandler(
                _affixManager,
                _settingsManager,
                _snapshotService,
                _buildsManagerD2Core,
                _buildsManagerD4Builds,
                _buildsManagerInfinityBuilds,
                _buildsManagerMaxroll,
                _buildsManagerMobalytics,
                _remoteDataSyncService,
                OpenCommunityBrowserWindow,
                prepareBrowser: () => Dispatcher.InvokeAsync(() =>
                {
                    if (!_isClosing && _communityBrowserWindow == null)
                        _ = CommunityBrowser().PrepareAsync();
                }, System.Windows.Threading.DispatcherPriority.Background),
                importPage: target => Dispatcher.InvokeAsync(() => CommunityBrowser().ImportAsync(target)).Task.Unwrap(),
                refreshPage: (target, accept) => CommunityBrowser().ImportAsync(target, candidate =>
                    Dispatcher.Invoke(() => !_isClosing && accept(candidate)), background: true),
                publishRefresh: PublishCommunityRefresh,
                enablePickupCapture: _runtimeHost.EnablePickupCapture
            );
            _buildsHub.RegisterAll(_dispatcher);
            new BuildsRpcHandler(_affixManager, _settingsManager, _buildsManagerD2Core, _snapshotService, _buildsHub).RegisterAll(_dispatcher);
            new AffixesRpcHandler(_affixManager, _settingsManager).RegisterAll(_dispatcher);
            new SeasonGuideRpcHandler(seasonGuideService, _affixManager, _settingsManager, _snapshotService).RegisterAll(_dispatcher);
            new SettingsRpcHandler(
                _settingsManager,
                systemPresetManager,
                isTopMost => Dispatcher.InvokeAsync(() =>
                {
                    if (_isClosing) return;
                    Topmost = isTopMost;
                    _eventPublisher?.Publish("window.stateChanged", GetState());
                }),
                _performanceService).RegisterAll(_dispatcher);
            new OverlayRpcHandler(_runtimeHost).RegisterAll(_dispatcher);

            _telemetryHandler = new TelemetryRpcHandler(_farmingService, _performanceService, feedbackRecorder, _settingsManager);
            _telemetryHandler.RegisterAll(_dispatcher);

            new TradeRpcHandler(tradeItemManager, _affixManager, _settingsManager).RegisterAll(_dispatcher);

            _toolsHandler = new ToolsRpcHandler(_comparisonService, _bossPartyService, runewordAnalyzer, _affixManager, _settingsManager);
            _toolsHandler.RegisterAll(_dispatcher);

            _advisorHandler = new AdvisorRpcHandler(
                _snapshotService,
                _affixManager,
                _settingsManager,
                (ev, payload) => _eventPublisher?.Publish(ev, payload),
                text => Dispatcher.Invoke(() => Clipboard.SetText(text)));
            _advisorHandler.RegisterAll(_dispatcher);
            new SnapshotRpcHandler(_snapshotService, _affixManager, _settingsManager, _advisorHandler.ForgetProfile).RegisterAll(_dispatcher);

            _snapshotService.SnapshotChanged += OnSnapshotChanged;
            _snapshotService.CaptureStateChanged += OnCaptureStateChanged;
            _farmingService.Updated += OnFarmingTelemetryUpdated;
            _performanceService.Updated += OnPerformanceTelemetryUpdated;
            _comparisonService.ComparisonUpdated += OnComparisonUpdated;
            _bossPartyService.StateChanged += OnBossPartyStateChanged;
            _runtimeHost.OverlayStateChanged += OnOverlayStateChanged;
            WeakReferenceMessenger.Default.Register<D2CoreBuildsLoadedMessage>(this, OnD2CoreBuildsLoaded);
            WeakReferenceMessenger.Default.Register<D4BuildsBuildsLoadedMessage>(this, (_, _) => PublishHubBuildsLoaded("D4Builds"));
            WeakReferenceMessenger.Default.Register<InfinityBuildsBuildsLoadedMessage>(this, (_, _) => PublishHubBuildsLoaded("InfinityBuilds"));
            WeakReferenceMessenger.Default.Register<MaxrollBuildsLoadedMessage>(this, (_, _) => PublishHubBuildsLoaded("Maxroll"));
            WeakReferenceMessenger.Default.Register<MobalyticsBuildsLoadedMessage>(this, (_, _) => PublishHubBuildsLoaded("Mobalytics"));
            WeakReferenceMessenger.Default.Register<TopMostStateChangedMessage>(this, (_, _) => Dispatcher.InvokeAsync(() =>
            {
                if (_isClosing) return;
                Topmost = _settingsManager.Settings.IsTopMost;
                _eventPublisher?.Publish("window.stateChanged", GetState());
            }));
            WeakReferenceMessenger.Default.Register<ReleaseInfoUpdatedMessage>(this, (_, _) =>
            {
                var info = AppRpcHandler.BuildUpdateInfo(_releaseManager);
                if (info != null)
                    _eventPublisher?.Publish("app.updateAvailable", info);
            });

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            StateChanged += OnWindowStateChanged;
            Closing += OnWindowClosing;
        }

        public WindowStateDto GetState()
        {
            return new WindowStateDto(
                WindowState == WindowState.Maximized,
                Topmost,
                (int)Math.Round(ActualWidth > 0 ? ActualWidth : Width),
                (int)Math.Round(ActualHeight > 0 ? ActualHeight : Height));
        }

        public WindowStateDto Minimize()
        {
            WindowState = WindowState.Minimized;
            return GetState();
        }

        public WindowStateDto ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
            return GetState();
        }

        public void CloseWindow()
        {
            Close();
        }

        public void StartDrag()
        {
            if (WindowState == WindowState.Maximized)
                return;

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            ReleaseCapture();
            SendMessage(hwnd, WmNcLButtonDown, new IntPtr(HtCaption), IntPtr.Zero);
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            _hwndSource = HwndSource.FromHwnd(hwnd);
            _hwndSource?.AddHook(WndProc);

            try
            {
                int preference = DwmwcpRound;
                DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref preference, sizeof(int));
            }
            catch
            {
                // Ignore on Windows 10 builds without DWM corner preference support
            }
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_initialized)
                return;
            _initialized = true;

            _runtimeHost.Start(registerHotkeyMessageFallbacks: true);
            await InitializeWebViewAsync();
            if (!_isClosing && ShellWebView.CoreWebView2 != null)
            {
                _communityRefreshTimer.Interval = TimeSpan.FromMinutes(2);
                _communityRefreshTimer.Tick += OnCommunityRefreshTick;
                _communityRefreshTimer.Start();
            }

            if (!_isClosing &&
                _settingsManager.Settings.LaunchMinimized &&
                _devUri == null &&
                string.Equals(StartRoute, "/", StringComparison.Ordinal))
            {
                WindowState = WindowState.Minimized;
            }
        }

        private async Task InitializeWebViewAsync()
        {
            try
            {
                string browserVersion;
                try
                {
                    browserVersion = CoreWebView2Environment.GetAvailableBrowserVersionString();
                }
                catch (Exception ex)
                {
                    browserVersion = string.Empty;
                    _logger.LogError(ex, "[WebShell] Failed to probe WebView2 Runtime availability.");
                }

                if (string.IsNullOrWhiteSpace(browserVersion))
                {
                    _logger.LogError("[WebShell] WebView2 Runtime is not installed.");
                    MessageBox.Show(
                        "未检测到 Microsoft Edge WebView2 Runtime。\n请安装 Evergreen WebView2 Runtime，或使用 --legacy-wpf 参数启动旧版界面。",
                        "Diablo IV Companion",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                WebViewVersion = browserVersion;
                Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "FF0B0B0E");
                ShellWebView.DefaultBackgroundColor = Color.FromArgb(255, 11, 11, 14);

                var env = await WebView2EnvironmentHelper.GetSharedEnvironmentAsync();
                await ShellWebView.EnsureCoreWebView2Async(env);

                var core = ShellWebView.CoreWebView2;
                if (core == null)
                {
                    _logger.LogError("[WebShell] CoreWebView2 remained null after EnsureCoreWebView2Async.");
                    return;
                }

                string appBase = AppContext.BaseDirectory;
                string webUiDir = Path.Combine(appBase, "WebUI");
                string cacheDir = Path.Combine(appBase, "Config", "Cache");
                string imagesDir = Path.Combine(appBase, "Images");

                Directory.CreateDirectory(webUiDir);
                Directory.CreateDirectory(cacheDir);
                Directory.CreateDirectory(imagesDir);

                core.SetVirtualHostNameToFolderMapping(
                    "app.d4c.local",
                    webUiDir,
                    CoreWebView2HostResourceAccessKind.Allow);
                core.SetVirtualHostNameToFolderMapping(
                    "assets.d4c.local",
                    cacheDir,
                    CoreWebView2HostResourceAccessKind.Allow);
                core.SetVirtualHostNameToFolderMapping(
                    "static.d4c.local",
                    imagesDir,
                    CoreWebView2HostResourceAccessKind.Allow);

                bool enableDevTools = _devUri != null
                    || _settingsManager.Settings.DebugMode
                    || _settingsManager.Settings.DevMode;

                core.Settings.IsWebMessageEnabled = true;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreDevToolsEnabled = enableDevTools;
                core.Settings.AreDefaultContextMenusEnabled = enableDevTools;
                core.Settings.AreBrowserAcceleratorKeysEnabled = enableDevTools;
                core.Settings.IsNonClientRegionSupportEnabled = true;

                _eventPublisher?.Dispose();
                _eventPublisher = new WebEventPublisher(
                    json =>
                    {
                        if (_isClosing || ShellWebView.CoreWebView2 == null)
                            return;
                        ShellWebView.CoreWebView2.PostWebMessageAsJson(json);
                    },
                    Dispatcher);

                core.NavigationStarting += OnCoreNavigationStarting;
                core.NavigationCompleted += OnCoreNavigationCompleted;
                core.NewWindowRequested += OnCoreNewWindowRequested;
                core.WebMessageReceived += OnCoreWebMessageReceived;

                _logger.LogInformation(
                    "[WebShell] Virtual hosts mapped: app.d4c.local -> {WebUiDir}, assets.d4c.local -> {CacheDir}, static.d4c.local -> {ImagesDir}, WebView2={Version}",
                    webUiDir,
                    cacheDir,
                    imagesDir,
                    WebViewVersion);

                string routeFragment = StartRoute.StartsWith('/') ? StartRoute : $"/{StartRoute}";
                if (_devUri != null)
                {
                    string target = $"{_devUri.AbsoluteUri.TrimEnd('/')}/#{routeFragment}";
                    _logger.LogInformation("[WebShell] Navigating to Vite HMR DevServer: {Url}", target);
                    core.Navigate(target);
                }
                else if (File.Exists(Path.Combine(webUiDir, "index.html")))
                {
                    string target = $"https://app.d4c.local/index.html#{routeFragment}";
                    _logger.LogInformation("[WebShell] Navigating to virtual host: {Url}", target);
                    core.Navigate(target);
                }
                else
                {
                    _logger.LogWarning("[WebShell] WebUI/index.html not found at {WebUiDir}; loading fallback notice.", webUiDir);
                    core.NavigateToString(BuildMissingWebUiHtml(webUiDir));
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[WebShell] Failed to initialize WebView2 host.");
            }
        }

        private void OnCoreNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs args)
        {
            if (sender is not CoreWebView2 core)
                return;

            bool allowNonClient = IsTrustedShellUri(args.Uri);
            core.Settings.IsNonClientRegionSupportEnabled = allowNonClient;
        }

        private void OnCoreNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            string uri = (sender as CoreWebView2)?.Source ?? string.Empty;
            if (args.IsSuccess)
            {
                _logger.LogInformation("[WebShell] NavigationCompleted: {Uri}", uri);
            }
            else
            {
                _logger.LogWarning("[WebShell] NavigationCompleted failed ({Status}): {Uri}", args.WebErrorStatus, uri);
            }
        }

        private void OnCoreNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs args)
        {
            args.Handled = true;
            if (Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri) &&
                (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                 uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[WebShell] Failed to open external URL: {Url}", uri.AbsoluteUri);
                }
            }
        }

        private async void OnCoreWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            if (_isClosing)
                return;

            try
            {
                string rawJson = args.WebMessageAsJson;
                string responseJson = await _dispatcher.DispatchJsonAsync(rawJson).ConfigureAwait(false);

                await Dispatcher.InvokeAsync(() =>
                {
                    if (_isClosing || ShellWebView.CoreWebView2 == null)
                        return;
                    ShellWebView.CoreWebView2.PostWebMessageAsJson(responseJson);
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[WebShell] Error processing WebMessageReceived.");
            }
        }

        private bool IsTrustedShellUri(string? rawUri)
        {
            if (string.IsNullOrWhiteSpace(rawUri))
                return false;

            if (rawUri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                return true;

            if (!Uri.TryCreate(rawUri, UriKind.Absolute, out var uri))
                return false;

            if (uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                uri.Host.Equals("app.d4c.local", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (_devUri != null &&
                uri.Scheme.Equals(_devUri.Scheme, StringComparison.OrdinalIgnoreCase) &&
                uri.Host.Equals(_devUri.Host, StringComparison.OrdinalIgnoreCase) &&
                uri.Port == _devUri.Port)
            {
                return true;
            }

            return false;
        }

        private void OnWindowStateChanged(object? sender, EventArgs e)
        {
            ShellFrameBorder.BorderThickness = WindowState == WindowState.Maximized
                ? new Thickness(0)
                : new Thickness(1);

            _eventPublisher?.Publish("window.stateChanged", GetState());

            if (WindowState == WindowState.Minimized && _settingsManager.Settings.MinimizeToTray)
            {
                Visibility = Visibility.Collapsed;
            }
        }

        private void OnSnapshotChanged(object? sender, EquippedItemSnapshot? item)
        {
            _eventPublisher?.Publish("snapshot.slotUpdated", new
            {
                slotKey = item?.SlotKey ?? string.Empty,
                capturedCount = _snapshotService.Snapshot.Slots.Count,
                timestampUtc = DateTime.UtcNow.ToString("O")
            });
        }

        private void OnCaptureStateChanged(object? sender, bool isCapturing)
        {
            _eventPublisher?.Publish("snapshot.captureStateChanged", new
            {
                isCapturing
            });
        }

        private async void OnCommunityRefreshTick(object? sender, EventArgs e)
        {
            _communityRefreshTimer.Stop();
            try
            {
                await _buildsHub.RefreshImportedBuildsAsync(_communityRefreshLifetime.Token);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Scheduled community build refresh failed.");
            }
            finally
            {
                if (!_isClosing)
                {
                    _communityRefreshTimer.Interval = TimeSpan.FromHours(6);
                    _communityRefreshTimer.Start();
                }
            }
        }

        private void PublishCommunityRefresh(string source, bool updated)
        {
            if (updated)
                _eventPublisher?.Publish("builds.loaded", new
                {
                    count = _buildsManagerD2Core.D2CoreBuilds.Count,
                    timestampUtc = DateTime.UtcNow.ToString("O")
                });
            PublishHubBuildsLoadedCore(source);
        }

        private void OnD2CoreBuildsLoaded(object recipient, D2CoreBuildsLoadedMessage message)
        {
            if (_buildsHub.IsRefreshing) return;
            _eventPublisher?.Publish("builds.loaded", new
            {
                count = _buildsManagerD2Core.D2CoreBuilds.Count,
                timestampUtc = DateTime.UtcNow.ToString("O")
            });
            PublishHubBuildsLoaded("D2Core");
        }

        private void PublishHubBuildsLoaded(string source)
        {
            if (!_buildsHub.IsRefreshing) PublishHubBuildsLoadedCore(source);
        }

        private void PublishHubBuildsLoadedCore(string source)
        {
            _eventPublisher?.Publish("hub.buildsLoaded", new
            {
                source,
                timestampUtc = DateTime.UtcNow.ToString("O")
            });
        }

        private void OnFarmingTelemetryUpdated(object? sender, FarmingTelemetrySnapshot e)
        {
            _eventPublisher?.PublishThrottled("telemetry.updated", _telemetryHandler.BuildSnapshotPayload(), TimeSpan.FromMilliseconds(200));
        }

        private void OnPerformanceTelemetryUpdated(object? sender, PerformanceSummary e)
        {
            _eventPublisher?.PublishThrottled("telemetry.updated", _telemetryHandler.BuildSnapshotPayload(), TimeSpan.FromMilliseconds(200));
        }

        private void OnComparisonUpdated(object? sender, EventArgs e)
        {
            _eventPublisher?.PublishThrottled("tools.compareUpdated", _toolsHandler.GetCompareState(), TimeSpan.FromMilliseconds(150));
        }

        private void OnBossPartyStateChanged(object? sender, EventArgs e)
        {
            _eventPublisher?.PublishThrottled("tools.bossPartyUpdated", _toolsHandler.GetBossPartyState(), TimeSpan.FromMilliseconds(150));
        }

        private void OnOverlayStateChanged(object? sender, OverlayRuntimeStateDto state)
        {
            _eventPublisher?.PublishThrottled(
                "overlay.stateChanged",
                OverlayRpcHandler.MapState(state),
                TimeSpan.FromMilliseconds(100));
        }

        private CommunityBrowserWindow CommunityBrowser()
        {
            if (_communityBrowserWindow != null) return _communityBrowserWindow;
            var browser = new CommunityBrowserWindow(
                _logger, _settingsManager, _buildsManagerD2Core, _buildsManagerD4Builds,
                _buildsManagerInfinityBuilds, _buildsManagerMaxroll, _buildsManagerMobalytics) { Owner = this };
            browser.ImportFromBrowser = async target =>
            {
                if (_isClosing) return;
                await _buildsHub.PullFromSourceAsync(target, accept =>
                    browser.ImportAsync(target, candidate => Dispatcher.Invoke(() => !_isClosing && accept(candidate))));
                if (_isClosing) return;
                string presetName = _buildsHub.ImportAndStartAll(target);
                browser.Hide();
                Activate();
                _eventPublisher?.Publish("builds.started", new { presetName });
            };
            _communityBrowserWindow = browser;
            return browser;
        }

        private void OpenCommunityBrowserWindow(string? url)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (!_isClosing) CommunityBrowser().NavigateOrFocus(url);
            });
        }

        private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            _isClosing = true;
            _communityRefreshTimer.Stop();
            _communityRefreshTimer.Tick -= OnCommunityRefreshTick;
            _communityRefreshLifetime.Cancel();
            _communityRefreshLifetime.Dispose();
            _snapshotService.SnapshotChanged -= OnSnapshotChanged;
            _snapshotService.CaptureStateChanged -= OnCaptureStateChanged;
            _farmingService.Updated -= OnFarmingTelemetryUpdated;
            _performanceService.Updated -= OnPerformanceTelemetryUpdated;
            _comparisonService.ComparisonUpdated -= OnComparisonUpdated;
            _bossPartyService.StateChanged -= OnBossPartyStateChanged;
            _runtimeHost.OverlayStateChanged -= OnOverlayStateChanged;
            WeakReferenceMessenger.Default.UnregisterAll(this);
            _communityBrowserWindow?.ForceClose();
            _communityBrowserWindow = null;
            _advisorHandler.Dispose();

            _runtimeHost.Shutdown();

            _eventPublisher?.Dispose();
            _eventPublisher = null;

            if (ShellWebView.CoreWebView2 != null)
            {
                ShellWebView.CoreWebView2.NavigationStarting -= OnCoreNavigationStarting;
                ShellWebView.CoreWebView2.NavigationCompleted -= OnCoreNavigationCompleted;
                ShellWebView.CoreWebView2.NewWindowRequested -= OnCoreNewWindowRequested;
                ShellWebView.CoreWebView2.WebMessageReceived -= OnCoreWebMessageReceived;
            }

            _hwndSource?.RemoveHook(WndProc);
            _hwndSource = null;
            NotifyIcon.Dispose();
        }

        private void NotifyIcon_OnTrayMouseDoubleClick(object sender, RoutedEventArgs e) => RestoreFromTray();

        private void TrayOpen_OnClick(object sender, RoutedEventArgs e) => RestoreFromTray();

        private void TrayGallery_OnClick(object sender, RoutedEventArgs e)
        {
            RestoreFromTray();
            if (ShellWebView.CoreWebView2 != null)
            {
                if (_devUri != null)
                    ShellWebView.CoreWebView2.Navigate($"{_devUri.AbsoluteUri.TrimEnd('/')}/#/__gallery");
                else
                    ShellWebView.CoreWebView2.Navigate("https://app.d4c.local/index.html#/__gallery");
            }
        }

        private void TrayExit_OnClick(object sender, RoutedEventArgs e)
        {
            Application.Current.Shutdown();
        }

        private void RestoreFromTray()
        {
            Show();
            Visibility = Visibility.Visible;
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
        }

        private static string BuildMissingWebUiHtml(string webUiDir)
        {
            string escapedDir = System.Net.WebUtility.HtmlEncode(webUiDir);
            return $@"<!doctype html>
<html lang=""zh-CN"">
<head>
<meta charset=""utf-8"" />
<style>
  body {{ margin:0; background:#0B0B0E; color:#F2ECE1; font-family:'Segoe UI','Microsoft YaHei UI',sans-serif; display:flex; align-items:center; justify-content:center; height:100vh; }}
  .card {{ max-width:540px; background:#121216; border:1px solid #27262E; border-radius:8px; padding:24px; }}
  h1 {{ margin:0 0 8px; font-size:16px; color:#FFCC4D; }}
  p {{ margin:0 0 8px; font-size:13px; color:#B8B1A6; line-height:1.6; }}
  code {{ background:#18181D; padding:2px 6px; border-radius:4px; color:#F2ECE1; }}
</style>
</head>
<body>
  <div class=""card"">
    <h1>WebUI 静态资源尚未生成</h1>
    <p>未在 <code>{escapedDir}</code> 找到 <code>index.html</code>。</p>
    <p>请先在 <code>web-ui/</code> 运行 <code>npm run build:desktop</code>，或设置环境变量 <code>D4C_WEB_DEV_URL=http://localhost:5173</code>。</p>
  </div>
</body>
</html>";
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmGetMinMaxInfo)
            {
                WmGetMinMaxInfoHandler(hwnd, lParam);
                handled = true;
            }
            return IntPtr.Zero;
        }

        private static void WmGetMinMaxInfoHandler(IntPtr hwnd, IntPtr lParam)
        {
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            IntPtr monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor != IntPtr.Zero)
            {
                var monitorInfo = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(monitor, ref monitorInfo))
                {
                    RECT rcWorkArea = monitorInfo.rcWork;
                    RECT rcMonitorArea = monitorInfo.rcMonitor;
                    mmi.ptMaxPosition.x = Math.Abs(rcWorkArea.left - rcMonitorArea.left);
                    mmi.ptMaxPosition.y = Math.Abs(rcWorkArea.top - rcMonitorArea.top);
                    mmi.ptMaxSize.x = Math.Abs(rcWorkArea.right - rcWorkArea.left);
                    mmi.ptMaxSize.y = Math.Abs(rcWorkArea.bottom - rcWorkArea.top);
                }
            }
            Marshal.StructureToPtr(mmi, lParam, true);
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }
    }
}
