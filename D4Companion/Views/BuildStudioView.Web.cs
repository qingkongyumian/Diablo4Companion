using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Messages;
using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace D4Companion.Views
{
    public partial class BuildStudioView
    {
        private enum StudioViewMode
        {
            D2CoreWeb,
            OfflineNative
        }

        private StudioViewMode _viewMode = StudioViewMode.D2CoreWeb;
        private bool _userForcedOfflineMode;
        private bool _webInitialized;
        private bool _webInitializing;
        private string _loadedD2CoreBuildId = string.Empty;
        private string _pendingD2CoreBuildId = string.Empty;
        private string _pendingD2CoreVariantName = string.Empty;
        private bool _isDrawerOpen;
        private bool _suppressDrawerSlotEvent;

        private static readonly Brush ActiveModeBgBrush = FreezeBrush("#2A2012");
        private static readonly Brush ActiveModeTextBrush = FreezeBrush("#FFCC4D");
        private static readonly Brush InactiveModeTextBrush = FreezeBrush("#9A948C");

        private void InitWebDefaults()
        {
            try
            {
                D2CoreWebView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 14, 14, 16);
            }
            catch
            {
                // Design-time or headless test safety
            }

            IsVisibleChanged += (_, _) =>
            {
                if (IsLoaded && IsVisible)
                    SyncBuildStudioPresentation();
            };
        }

        private void SyncBuildStudioPresentation()
        {
            bool hasD2Core = _activeD2CoreBuild != null && !string.IsNullOrWhiteSpace(_activeD2CoreBuild.Id);
            _viewMode = (hasD2Core && !_userForcedOfflineMode)
                ? StudioViewMode.D2CoreWeb
                : StudioViewMode.OfflineNative;

            bool isWeb = _viewMode == StudioViewMode.D2CoreWeb;
            ViewModeD2CoreButton.IsEnabled = hasD2Core;
            ViewModeD2CoreButton.Opacity = hasD2Core ? 1.0 : 0.45;
            ViewModeD2CoreButton.Background = isWeb ? ActiveModeBgBrush : Brushes.Transparent;
            ViewModeD2CoreButton.Foreground = isWeb ? ActiveModeTextBrush : InactiveModeTextBrush;

            ViewModeOfflineButton.Background = !isWeb ? ActiveModeBgBrush : Brushes.Transparent;
            ViewModeOfflineButton.Foreground = !isWeb ? ActiveModeTextBrush : InactiveModeTextBrush;

            WebReloadButton.Visibility = isWeb ? Visibility.Visible : Visibility.Collapsed;
            WebOpenExternalButton.Visibility = isWeb ? Visibility.Visible : Visibility.Collapsed;

            D2CoreWebContainer.Visibility = isWeb ? Visibility.Visible : Visibility.Collapsed;
            StudioTabs.Visibility = !isWeb ? Visibility.Visible : Visibility.Collapsed;

            if (isWeb && IsLoaded && IsVisible && _activeD2CoreBuild != null)
            {
                string buildId = _activeD2CoreBuild.Id.Trim();
                string variantName = _activeD2CoreVariant?.Name ?? string.Empty;
                NavigateOrSyncD2CoreWeb(buildId, variantName);
            }
        }

        private void NavigateOrSyncD2CoreWeb(string buildId, string variantName)
        {
            if (string.IsNullOrWhiteSpace(buildId))
                return;

            if (!_webInitialized)
            {
                _pendingD2CoreBuildId = buildId;
                _pendingD2CoreVariantName = variantName;
                D2CoreWebLoadingOverlay.Visibility = Visibility.Visible;
                _ = EnsureD2CoreWebInitializedAsync();
                return;
            }

            if (string.Equals(_loadedD2CoreBuildId, buildId, StringComparison.OrdinalIgnoreCase))
            {
                _pendingD2CoreVariantName = variantName;
                _ = PushKnownVariantsToWebAsync();
                if (!string.IsNullOrWhiteSpace(variantName))
                    _ = SelectD2CoreVariantInWebAsync(variantName);
                return;
            }

            _pendingD2CoreBuildId = buildId;
            _pendingD2CoreVariantName = variantName;
            _loadedD2CoreBuildId = buildId;
            D2CoreWebLoadingOverlay.Visibility = Visibility.Visible;

            string targetUrl = $"https://www.d2core.com/d4/planner?bd={Uri.EscapeDataString(buildId)}";
            try
            {
                D2CoreWebView.CoreWebView2?.Navigate(targetUrl);
            }
            catch
            {
                FallbackToOfflineMode("无法访问暗黑核网页，已自动切换至离线视图");
            }
        }

        private async Task EnsureD2CoreWebInitializedAsync()
        {
            if (_webInitialized || _webInitializing)
                return;

            _webInitializing = true;
            try
            {
                var env = await WebView2EnvironmentHelper.GetSharedEnvironmentAsync();
                await D2CoreWebView.EnsureCoreWebView2Async(env);

                var core = D2CoreWebView.CoreWebView2;
                if (core == null)
                {
                    FallbackToOfflineMode("WebView2 初始化未完成，已切换离线视图");
                    return;
                }

                core.Settings.AreDefaultContextMenusEnabled = true;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;

                await core.AddScriptToExecuteOnDocumentCreatedAsync(BuildD2CoreImmersionScript());

                core.NewWindowRequested += OnCoreWebNewWindowRequested;
                core.NavigationCompleted += OnCoreWebNavigationCompleted;
                core.WebMessageReceived += OnCoreWebMessageReceived;

                _webInitialized = true;

                if (!string.IsNullOrWhiteSpace(_pendingD2CoreBuildId))
                {
                    string buildId = _pendingD2CoreBuildId;
                    _loadedD2CoreBuildId = buildId;
                    core.Navigate($"https://www.d2core.com/d4/planner?bd={Uri.EscapeDataString(buildId)}");
                }
            }
            catch
            {
                FallbackToOfflineMode("系统缺少 WebView2 运行时，已自动切换离线视图");
            }
            finally
            {
                _webInitializing = false;
            }
        }

        private void OnCoreWebNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs args)
        {
            if (string.IsNullOrWhiteSpace(args.Uri))
                return;

            args.Handled = true;
            if (args.Uri.Contains("d2core.com/d4/planner", StringComparison.OrdinalIgnoreCase))
            {
                D2CoreWebView.CoreWebView2?.Navigate(args.Uri);
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(args.Uri) { UseShellExecute = true });
            }
            catch
            {
                // Ignore shell open failure
            }
        }

        private async void OnCoreWebNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            D2CoreWebLoadingOverlay.Visibility = Visibility.Collapsed;

            if (!args.IsSuccess && args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
            {
                FallbackToOfflineMode("暗黑核页面加载失败，已自动切换至离线视图");
                return;
            }

            try
            {
                await D2CoreWebView.CoreWebView2.ExecuteScriptAsync("if (window.__d4cApplyImmersion) window.__d4cApplyImmersion();");
                await PushKnownVariantsToWebAsync();
                if (!string.IsNullOrWhiteSpace(_pendingD2CoreVariantName))
                    await SelectD2CoreVariantInWebAsync(_pendingD2CoreVariantName);
            }
            catch
            {
                // Ignore transient script execution issues during fast navigation
            }
        }

        private void OnCoreWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            try
            {
                string raw = args.TryGetWebMessageAsString();
                if (string.IsNullOrWhiteSpace(raw))
                    return;

                using var doc = JsonDocument.Parse(raw);
                if (!doc.RootElement.TryGetProperty("type", out var typeProp) ||
                    !string.Equals(typeProp.GetString(), "variantClicked", StringComparison.Ordinal))
                    return;

                string? clickedName = doc.RootElement.TryGetProperty("name", out var nameProp)
                    ? nameProp.GetString()
                    : null;
                if (string.IsNullOrWhiteSpace(clickedName))
                    return;

                Dispatcher.InvokeAsync(() => HandleWebVariantClicked(clickedName));
            }
            catch
            {
                // Ignore malformed messages from page scripts
            }
        }

        private void HandleWebVariantClicked(string variantName)
        {
            if (_activeD2CoreBuild == null || _affixManager == null || _settingsManager == null || _snapshotService == null)
                return;

            var variant = _activeD2CoreBuild.Data.Variants.FirstOrDefault(v =>
                string.Equals(v.Name?.Trim(), variantName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (variant == null)
                return;

            string targetPresetName = $"{_activeD2CoreBuild.Name} - {variant.Name}";
            var preset = _affixManager.AffixPresets.FirstOrDefault(p =>
                (!string.IsNullOrWhiteSpace(p.SourceBuildId) &&
                 string.Equals(p.SourceBuildId, _activeD2CoreBuild.Id, StringComparison.OrdinalIgnoreCase) &&
                 string.Equals(p.SourceVariantName, variant.Name, StringComparison.OrdinalIgnoreCase)) ||
                string.Equals(p.Name, targetPresetName, StringComparison.OrdinalIgnoreCase));

            if (preset == null && _buildsManagerD2Core != null)
            {
                _buildsManagerD2Core.CreatePresetFromD2CoreBuild(_activeD2CoreBuild, variant.Name, targetPresetName);
                preset = _affixManager.AffixPresets.FirstOrDefault(p =>
                    string.Equals(p.Name, targetPresetName, StringComparison.OrdinalIgnoreCase));
            }

            if (preset == null)
                return;

            if (_activeD2CoreVariant != null &&
                string.Equals(_activeD2CoreVariant.Name, variant.Name, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_settingsManager.Settings.SelectedAffixPreset, preset.Name, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _activeD2CoreVariant = variant;
            _pendingD2CoreVariantName = variant.Name;

            _suppressPresetEvent = true;
            try
            {
                BuildPresetCombo.ItemsSource = _affixManager.AffixPresets.ToList();
                BuildPresetCombo.SelectedItem = preset;
            }
            finally
            {
                _suppressPresetEvent = false;
            }

            _settingsManager.Settings.SelectedAffixPreset = preset.Name;
            _settingsManager.SaveSettings();
            _snapshotService.SetTargetPreset(preset.Name);
            WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
            {
                PresetName = preset.Name
            }));

            RenderPaperdollAndDiagnostics(preset, _artCts?.Token ?? System.Threading.CancellationToken.None);
            UpdateSyncFilterUi(preset);
            ShowFeedback($"已同步阶段：{variant.Name}");
        }

        private async Task PushKnownVariantsToWebAsync()
        {
            if (!_webInitialized || D2CoreWebView.CoreWebView2 == null || _activeD2CoreBuild == null)
                return;

            var names = _activeD2CoreBuild.Data.Variants
                .Select(v => v.Name?.Trim())
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            string json = JsonSerializer.Serialize(names);
            await D2CoreWebView.CoreWebView2.ExecuteScriptAsync($"if (window.__d4cSetKnownVariants) window.__d4cSetKnownVariants({json});");
        }

        private async Task SelectD2CoreVariantInWebAsync(string variantName)
        {
            if (!_webInitialized || D2CoreWebView.CoreWebView2 == null || string.IsNullOrWhiteSpace(variantName))
                return;

            string json = JsonSerializer.Serialize(variantName.Trim());
            await D2CoreWebView.CoreWebView2.ExecuteScriptAsync($"if (window.__d4cSelectVariant) window.__d4cSelectVariant({json});");
        }

        private void FallbackToOfflineMode(string message)
        {
            _userForcedOfflineMode = true;
            D2CoreWebLoadingOverlay.Visibility = Visibility.Collapsed;
            SyncBuildStudioPresentation();
            ShowFeedback(message);
        }

        private void SwitchViewModeD2CoreClick(object sender, RoutedEventArgs e)
        {
            if (_activeD2CoreBuild == null || string.IsNullOrWhiteSpace(_activeD2CoreBuild.Id))
            {
                ShowFeedback("当前构筑非暗黑核来源，仅支持离线视图");
                return;
            }

            _userForcedOfflineMode = false;
            SyncBuildStudioPresentation();
        }

        private void SwitchViewModeOfflineClick(object sender, RoutedEventArgs e)
        {
            _userForcedOfflineMode = true;
            SyncBuildStudioPresentation();
        }

        private void ToggleLiveDrawerClick(object sender, RoutedEventArgs e)
        {
            _isDrawerOpen = !_isDrawerOpen;
            UpdateDrawerUiState();
        }

        private void CloseLiveDrawerClick(object sender, RoutedEventArgs e)
        {
            _isDrawerOpen = false;
            UpdateDrawerUiState();
        }

        private void UpdateDrawerUiState()
        {
            LiveCompanionDrawer.Visibility = _isDrawerOpen ? Visibility.Visible : Visibility.Collapsed;
            int readiness = _currentReport?.OverallReadinessPercent ?? 0;
            LiveDrawerToggleButton.Content = _isDrawerOpen ? $"收起对比 {readiness}%" : $"实机对比 {readiness}%";
        }

        private void DrawerSlotSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressDrawerSlotEvent || DrawerSlotList.SelectedItem is not StudioSlotRow row)
                return;

            if (!ReferenceEquals(SlotList.SelectedItem, row))
            {
                SlotList.SelectedItem = row;
                RenderInlineSlotBar(row);
            }
        }

        private void SyncFilterClick(object sender, RoutedEventArgs e)
        {
            if (_settingsManager == null || _snapshotService == null)
                return;

            var preset = BuildPresetCombo.SelectedItem as AffixPreset;
            if (preset == null)
                return;

            _settingsManager.Settings.SelectedAffixPreset = preset.Name;
            _settingsManager.SaveSettings();
            _snapshotService.SetTargetPreset(preset.Name);
            WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
            {
                PresetName = preset.Name
            }));
            UpdateSyncFilterUi(preset);
            ShowFeedback($"已同步到全局拾取过滤：{preset.Name}");
        }

        private void UpdateSyncFilterUi(AffixPreset? preset)
        {
            bool synced = preset != null &&
                _settingsManager != null &&
                string.Equals(_settingsManager.Settings.SelectedAffixPreset, preset.Name, StringComparison.OrdinalIgnoreCase);

            SyncFilterButton.Content = synced ? "✓ 过滤已同步" : "一键同步过滤";
        }

        private void WebReloadClick(object sender, RoutedEventArgs e)
        {
            if (_webInitialized && D2CoreWebView.CoreWebView2 != null)
            {
                D2CoreWebLoadingOverlay.Visibility = Visibility.Visible;
                D2CoreWebView.Reload();
            }
            else if (_activeD2CoreBuild != null)
            {
                NavigateOrSyncD2CoreWeb(_activeD2CoreBuild.Id, _activeD2CoreVariant?.Name ?? string.Empty);
            }
        }

        private void WebOpenExternalClick(object sender, RoutedEventArgs e)
        {
            string url = _activeD2CoreBuild != null && !string.IsNullOrWhiteSpace(_activeD2CoreBuild.Id)
                ? $"https://www.d2core.com/d4/planner?bd={Uri.EscapeDataString(_activeD2CoreBuild.Id)}"
                : "https://www.d2core.com/d4/planner";
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
                // Ignore browser launch errors
            }
        }

        private static string BuildD2CoreImmersionScript() => """
(() => {
  if (window.__d4cImmersionBooted) return;
  window.__d4cImmersionBooted = true;
  window.__d4cKnownVariants = window.__d4cKnownVariants || [];
  window.__d4cApplyingVariant = false;

  const ensureStyle = () => {
    const styleId = 'd4c-immersion-css';
    if (document.getElementById(styleId)) return;
    const style = document.createElement('style');
    style.id = styleId;
    style.textContent = `
      html, body, #app {
        background-color: #0e0e10 !important;
        color-scheme: dark;
      }
      .adsbygoogle, ins.adsbygoogle, iframe[src*="googlesyndication"], iframe[src*="doubleclick"], [id^="google_ads"], [class*="ad-banner"] {
        display: none !important;
      }
      ::-webkit-scrollbar { width: 8px; height: 8px; }
      ::-webkit-scrollbar-track { background: #101013; }
      ::-webkit-scrollbar-thumb { background: #36333c; border-radius: 4px; }
      ::-webkit-scrollbar-thumb:hover { background: #564b35; }
    `;
    (document.head || document.documentElement).appendChild(style);
  };

  const isGlobalNavCandidate = (el) => {
    if (!el || el.nodeType !== 1) return false;
    const tag = el.tagName;
    if (tag === 'BODY' || tag === 'HTML' || el.id === 'app') return false;
    const rect = el.getBoundingClientRect();
    if (rect.height <= 0 || rect.height > 84 || rect.top > 12 || rect.width < 320) return false;
    const txt = (el.innerText || '').trim();
    if (txt.includes('总览') && txt.includes('技能') && txt.includes('巅峰')) return false;
    const hasGlobalHref = !!el.querySelector('a[href*="/d4/db"], a[href*="/d4/market"], a[href*="/d4/map"], a[href="/"]');
    const hasGlobalLabels = txt.includes('暗黑核') && (txt.includes('数据库') || txt.includes('交易') || txt.includes('集市') || txt.includes('登录'));
    return hasGlobalHref || hasGlobalLabels;
  };

  const applyCleanup = () => {
    ensureStyle();
    try {
      const nodes = document.querySelectorAll('header, nav, .uni-page-head, #app > div, #app > div > div');
      for (const el of nodes) {
        if (el.dataset.d4cHidden === '1') continue;
        if (isGlobalNavCandidate(el)) {
          const h = Math.round(el.getBoundingClientRect().height);
          el.style.setProperty('display', 'none', 'important');
          el.dataset.d4cHidden = '1';
          if (document.body && parseFloat(getComputedStyle(document.body).paddingTop) >= h - 4) {
            document.body.style.setProperty('padding-top', '0px', 'important');
          }
          const sib = el.nextElementSibling;
          if (sib) {
            const sibStyle = getComputedStyle(sib);
            if (parseFloat(sibStyle.paddingTop) >= h - 4 && parseFloat(sibStyle.paddingTop) <= 100) {
              sib.style.setProperty('padding-top', '0px', 'important');
            }
            if (parseFloat(sibStyle.marginTop) >= h - 4 && parseFloat(sibStyle.marginTop) <= 100) {
              sib.style.setProperty('margin-top', '0px', 'important');
            }
          }
        }
      }

      const footers = document.querySelectorAll('footer, [class*="footer"], a[href*="beian.miit.gov.cn"]');
      for (const f of footers) {
        const box = f.tagName === 'A' ? (f.closest('footer, div') || f) : f;
        const txt = (box.innerText || '').trim();
        if (txt.includes('ICP备') || txt.includes('beian.miit.gov.cn') || txt.includes('下载暗黑核APP')) {
          box.style.setProperty('display', 'none', 'important');
        }
      }
    } catch (_) {}
  };

  window.__d4cApplyImmersion = applyCleanup;

  let timer = null;
  const scheduleCleanup = () => {
    if (timer) return;
    timer = setTimeout(() => {
      timer = null;
      applyCleanup();
    }, 120);
  };

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', applyCleanup);
  } else {
    applyCleanup();
  }

  const obs = new MutationObserver(scheduleCleanup);
  obs.observe(document.documentElement, { childList: true, subtree: true });

  window.__d4cSetKnownVariants = (arr) => {
    window.__d4cKnownVariants = Array.isArray(arr) ? arr.map(s => String(s || '').trim()).filter(Boolean) : [];
  };

  const findExactVariantElement = (targetName) => {
    const clean = String(targetName || '').trim();
    if (!clean) return null;
    const candidates = document.querySelectorAll('a, button, div, span, li');
    let best = null;
    for (const el of candidates) {
      if (el.dataset && el.dataset.d4cHidden === '1') continue;
      if (el.childElementCount > 2) continue;
      const txt = (el.innerText || '').trim();
      if (txt !== clean) continue;
      const r = el.getBoundingClientRect();
      if (r.width <= 0 || r.height <= 0) continue;
      best = el;
      if (r.left > window.innerWidth * 0.65 || r.top < 140) return el;
    }
    return best;
  };

  window.__d4cSelectVariant = (targetName) => {
    let attempts = 0;
    const tryClick = () => {
      attempts++;
      const el = findExactVariantElement(targetName);
      if (el) {
        window.__d4cApplyingVariant = true;
        try {
          el.click();
        } finally {
          setTimeout(() => { window.__d4cApplyingVariant = false; }, 120);
        }
        return;
      }
      if (attempts < 14) setTimeout(tryClick, 250);
    };
    tryClick();
  };

  document.addEventListener('click', (e) => {
    if (window.__d4cApplyingVariant) return;
    if (!window.__d4cKnownVariants || window.__d4cKnownVariants.length === 0) return;
    let node = e.target;
    for (let depth = 0; node && depth < 4; depth++, node = node.parentElement) {
      const txt = (node.innerText || '').trim();
      if (!txt || txt.length > 64) continue;
      const matched = window.__d4cKnownVariants.find(v => v.toLowerCase() === txt.toLowerCase());
      if (matched && window.chrome && window.chrome.webview) {
        window.chrome.webview.postMessage(JSON.stringify({ type: 'variantClicked', name: matched }));
        return;
      }
    }
  }, true);
})();
""";
    }
}
