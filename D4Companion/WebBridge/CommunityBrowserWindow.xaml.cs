using D4Companion.Helpers;
using D4Companion.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace D4Companion.WebBridge
{
    public partial class CommunityBrowserWindow : Window
    {
        private readonly ILogger _logger;
        private readonly ISettingsManager _settingsManager;
        private readonly IBuildsManagerD2Core _buildsManagerD2Core;
        private readonly IBuildsManagerD4Builds _buildsManagerD4Builds;
        private readonly IBuildsManagerInfinityBuilds _buildsManagerInfinityBuilds;
        private readonly IBuildsManagerMaxroll _buildsManagerMaxroll;
        private readonly IBuildsManagerMobalytics _buildsManagerMobalytics;

        private bool _awaitingDocument;
        private bool _navigationFailed;
        private ulong _navigationId;
        private bool _initialized;
        private Task? _initializing;
        private bool _warmingBrowser;
        private bool _allowClose;
        private string? _pendingUrl;
        private DetectedCommunityBuild? _detected;

        public CommunityBrowserWindow(
            ILogger logger,
            ISettingsManager settingsManager,
            IBuildsManagerD2Core buildsManagerD2Core,
            IBuildsManagerD4Builds buildsManagerD4Builds,
            IBuildsManagerInfinityBuilds buildsManagerInfinityBuilds,
            IBuildsManagerMaxroll buildsManagerMaxroll,
            IBuildsManagerMobalytics buildsManagerMobalytics)
        {
            _settingsManager = settingsManager;
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _buildsManagerD2Core = buildsManagerD2Core ?? throw new ArgumentNullException(nameof(buildsManagerD2Core));
            _buildsManagerD4Builds = buildsManagerD4Builds ?? throw new ArgumentNullException(nameof(buildsManagerD4Builds));
            _buildsManagerInfinityBuilds = buildsManagerInfinityBuilds ?? throw new ArgumentNullException(nameof(buildsManagerInfinityBuilds));
            _buildsManagerMaxroll = buildsManagerMaxroll ?? throw new ArgumentNullException(nameof(buildsManagerMaxroll));
            _buildsManagerMobalytics = buildsManagerMobalytics ?? throw new ArgumentNullException(nameof(buildsManagerMobalytics));

            InitializeComponent();
            Closing += OnWindowClosing;
        }

        public async void NavigateOrFocus(string? url = null)
        {
            string target = string.IsNullOrWhiteSpace(url)
                ? CommunityBuildUrlParser.GetPortal(CommunityBuildSource.D2Core).BrowseUrl
                : NormalizeUrl(url);

            if (_warmingBrowser)
            {
                _warmingBrowser = false;
                RestoreBrowserPosition();
            }
            ShowActivated = true;
            Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();

            if (!_initialized)
            {
                await EnsureBrowserAsync(target);
                return;
            }
            if (_initialized && BrowserView.CoreWebView2 != null)
            {
                try
                {
                    BrowserView.CoreWebView2.Navigate(target);
                }
                catch (Exception ex)
                {
                    _navigationFailed = true;
                    _logger.LogWarning(ex, "[CommunityBrowser] Navigate failed: {Url}", target);
                }
            }
            else
            {
                _pendingUrl = target;
            }
        }

        public void ForceClose()
        {
            _allowClose = true;
            Close();
        }

        internal Task PrepareAsync() => EnsureBrowserAsync(null);

        private bool IsUserBrowsing => IsVisible && !_warmingBrowser;

        private Task EnsureBrowserAsync(string? initialUrl)
        {
            if (_initialized) return Task.CompletedTask;
            if (initialUrl != null)
                _pendingUrl = initialUrl;
            if (_initializing is not { IsCompleted: false })
                _initializing = InitializeBrowserAsync();
            return _initializing;
        }

        private async Task InitializeBrowserAsync()
        {
            try
            {
                if (!IsVisible)
                {
                    // WebView2 initialization waits for the WPF visual to load.
                    _warmingBrowser = true;
                    ShowActivated = false;
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = SystemParameters.VirtualScreenLeft - Width - 32;
                    Top = SystemParameters.VirtualScreenTop;
                    Show();
                }
                var env = await WebView2EnvironmentHelper.GetSharedEnvironmentAsync();
                await BrowserView.EnsureCoreWebView2Async(env);
                var core = BrowserView.CoreWebView2;
                if (core == null) throw new InvalidOperationException("WebView2 未就绪。");

                core.Settings.AreDefaultContextMenusEnabled = true;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDevToolsEnabled = false;

                core.NewWindowRequested += (_, args) =>
                {
                    if (!string.IsNullOrWhiteSpace(args.Uri))
                    {
                        args.Handled = true;
                        core.Navigate(args.Uri);
                    }
                };
                core.WebResourceResponseReceived += CapturePlannerResponse;
                core.SourceChanged += (_, _) => Dispatcher.Invoke(() => UpdateAddressAndDetection(core.Source));
                core.NavigationStarting += (_, args) =>
                {
                    _navigationId = args.NavigationId;
                    _awaitingDocument = true;
                    _planner = null;
                    _navigationFailed = false;
                };
                core.ContentLoading += (_, args) =>
                {
                    if (args.NavigationId == _navigationId) _awaitingDocument = false;
                };
                core.NavigationCompleted += (_, args) =>
                {
                    if (args.NavigationId != _navigationId) return;
                    _awaitingDocument = false;
                    // D2Core serves its working planner shell with HTTP 404. The matching
                    // planner response, not the shell status, determines import success.
                    var plannerShell = args.HttpStatusCode == 404 &&
                        CommunityBuildUrlParser.TryDetect(core.Source)?.Source == CommunityBuildSource.D2Core;
                    _navigationFailed = !args.IsSuccess && !plannerShell;
                    if (_navigationFailed)
                        _logger.LogWarning("Community navigation failed: {Status}, HTTP {Code}", args.WebErrorStatus, args.HttpStatusCode);
                    UpdateAddressAndDetection(core.Source);
                };

                _initialized = true;
                if (_warmingBrowser)
                    _logger.LogInformation("Community WebView prepared, pending navigation: {Pending}", _pendingUrl != null);
                if (!string.IsNullOrWhiteSpace(_pendingUrl))
                {
                    string target = _pendingUrl;
                    _pendingUrl = null;
                    core.Navigate(target);
                }
            }
            catch (Exception ex)
            {
                _navigationFailed = true;
                _logger.LogError(ex, "[CommunityBrowser] Failed to initialize WebView2.");
                StatusText.Text = $"内置浏览器初始化失败：{ex.Message}";
            }
            finally
            {
                if (_warmingBrowser && !_allowClose)
                {
                    Hide();
                    _warmingBrowser = false;
                    RestoreBrowserPosition();
                }
            }
        }

        private void RestoreBrowserPosition()
        {
            if (Owner == null)
            {
                Left = SystemParameters.WorkArea.Left + Math.Max(0, (SystemParameters.WorkArea.Width - Width) / 2);
                Top = SystemParameters.WorkArea.Top + Math.Max(0, (SystemParameters.WorkArea.Height - Height) / 2);
                return;
            }
            Left = Owner.Left + Math.Max(0, (Owner.ActualWidth - Width) / 2);
            Top = Owner.Top + Math.Max(0, (Owner.ActualHeight - Height) / 2);
        }

        private void UpdateAddressAndDetection(string? url)
        {
            AddressBox.Text = url ?? string.Empty;
            BackBtn.IsEnabled = _initialized && BrowserView.CanGoBack;
            ForwardBtn.IsEnabled = _initialized && BrowserView.CanGoForward;

            _detected = CommunityBuildUrlParser.TryDetect(url);
            if (_detected?.Source != CommunityBuildSource.D2Core || _detected.DisplayId != _planner?.Id)
                _planner = null;
            if (_importing) return;
            if (_detected != null)
            {
                ImportBtn.IsEnabled = true;
                StatusText.Text = $"已识别 {_detected.SourceDisplayName(true)} · {_detected.DisplayId}，可导入全部阶段并启动其中一个阶段。";
            }
            else
            {
                ImportBtn.IsEnabled = false;
                StatusText.Text = "打开配装详情页后，可导入全部阶段并启动其中一个阶段。";
            }
        }

        internal Func<DetectedCommunityBuild, Task>? ImportFromBrowser { get; set; }

        private async void ImportDetectedClick(object sender, RoutedEventArgs e)
        {
            if (_detected == null || _importing) return;
            var target = _detected;
            try
            {
                if (ImportFromBrowser != null) await ImportFromBrowser(target);
                else await ImportAsync(target);
            }
            catch (Exception ex) { StatusText.Text = $"导入失败 · {ex.Message}"; }
        }

        private void BackClick(object sender, RoutedEventArgs e)
        {
            if (_initialized && BrowserView.CanGoBack) BrowserView.GoBack();
        }

        private void ForwardClick(object sender, RoutedEventArgs e)
        {
            if (_initialized && BrowserView.CanGoForward) BrowserView.GoForward();
        }

        private void ReloadClick(object sender, RoutedEventArgs e)
        {
            if (_initialized) BrowserView.Reload();
        }

        private void PortalClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string tag })
            {
                var source = CommunityBuildUrlParser.ParseSourceName(tag);
                NavigateOrFocus(CommunityBuildUrlParser.GetPortal(source).BrowseUrl);
            }
        }

        private void AddressBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                NavigateOrFocus(AddressBox.Text);
                e.Handled = true;
            }
        }

        private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                Hide();
            }
        }

        private static string NormalizeUrl(string raw)
        {
            string trimmed = raw.Trim();
            if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return "https://" + trimmed;
            }
            return trimmed;
        }
    }
}
