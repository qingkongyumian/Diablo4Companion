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
        private readonly IBuildsManagerD2Core _buildsManagerD2Core;
        private readonly IBuildsManagerD4Builds _buildsManagerD4Builds;
        private readonly IBuildsManagerInfinityBuilds _buildsManagerInfinityBuilds;
        private readonly IBuildsManagerMaxroll _buildsManagerMaxroll;
        private readonly IBuildsManagerMobalytics _buildsManagerMobalytics;

        private bool _initialized;
        private bool _initializing;
        private bool _allowClose;
        private string? _pendingUrl;
        private DetectedCommunityBuild? _detected;

        public CommunityBrowserWindow(
            ILogger logger,
            IBuildsManagerD2Core buildsManagerD2Core,
            IBuildsManagerD4Builds buildsManagerD4Builds,
            IBuildsManagerInfinityBuilds buildsManagerInfinityBuilds,
            IBuildsManagerMaxroll buildsManagerMaxroll,
            IBuildsManagerMobalytics buildsManagerMobalytics)
        {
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

            Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();

            await EnsureBrowserAsync(target);
            if (_initialized && BrowserView.CoreWebView2 != null)
            {
                try
                {
                    BrowserView.CoreWebView2.Navigate(target);
                }
                catch (Exception ex)
                {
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

        private async Task EnsureBrowserAsync(string initialUrl)
        {
            if (_initialized || _initializing)
                return;

            _initializing = true;
            _pendingUrl = initialUrl;
            try
            {
                var env = await WebView2EnvironmentHelper.GetSharedEnvironmentAsync();
                await BrowserView.EnsureCoreWebView2Async(env);
                var core = BrowserView.CoreWebView2;
                if (core == null)
                    return;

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
                core.SourceChanged += (_, _) => Dispatcher.Invoke(() => UpdateAddressAndDetection(core.Source));
                core.NavigationCompleted += (_, _) => Dispatcher.Invoke(() => UpdateAddressAndDetection(core.Source));

                _initialized = true;
                if (!string.IsNullOrWhiteSpace(_pendingUrl))
                {
                    string target = _pendingUrl;
                    _pendingUrl = null;
                    core.Navigate(target);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[CommunityBrowser] Failed to initialize WebView2.");
                StatusText.Text = $"内置浏览器初始化失败：{ex.Message}";
            }
            finally
            {
                _initializing = false;
            }
        }

        private void UpdateAddressAndDetection(string? url)
        {
            AddressBox.Text = url ?? string.Empty;
            BackBtn.IsEnabled = _initialized && BrowserView.CanGoBack;
            ForwardBtn.IsEnabled = _initialized && BrowserView.CanGoForward;

            _detected = CommunityBuildUrlParser.TryDetect(url);
            if (_detected != null)
            {
                ImportBtn.IsEnabled = true;
                StatusText.Text = $"已识别 {_detected.SourceDisplayName(true)} · {_detected.DisplayId} — 可点击右侧按钮立即抓取到构筑库。";
            }
            else
            {
                ImportBtn.IsEnabled = false;
                StatusText.Text = "打开任意具体配装详情页后，系统将自动识别 BD ID 并高亮「一键抓取到构筑库」。";
            }
        }

        private void ImportDetectedClick(object sender, RoutedEventArgs e)
        {
            if (_detected == null)
                return;

            var target = _detected;
            ImportBtn.IsEnabled = false;
            StatusText.Text = $"正在后台抓取 {target.SourceDisplayName(true)} ({target.DisplayId})，完成后将自动同步到 BD 大厅...";

            _ = Task.Run(() =>
            {
                switch (target.Source)
                {
                    case CommunityBuildSource.D2Core:
                        _buildsManagerD2Core.DownloadD2CoreBuild(target.ImportTarget);
                        break;
                    case CommunityBuildSource.D4Builds:
                        _buildsManagerD4Builds.DownloadD4BuildsBuild(target.ImportTarget);
                        break;
                    case CommunityBuildSource.InfinityBuilds:
                        _buildsManagerInfinityBuilds.DownloadInfinityBuildsBuild(target.ImportTarget);
                        break;
                    case CommunityBuildSource.Maxroll:
                        _buildsManagerMaxroll.DownloadMaxrollBuild(target.ImportTarget);
                        break;
                    case CommunityBuildSource.Mobalytics:
                        _buildsManagerMobalytics.DownloadMobalyticsBuild(target.ImportTarget);
                        break;
                }
            });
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
