using D4Companion.Interfaces;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class AppRpcHandler
    {
        private readonly ISettingsManager _settingsManager;
        private readonly IAffixManager _affixManager;
        private readonly IWebShellWindowController _windowController;
        private readonly Func<string, bool> _launchExternal;
        private readonly IReleaseManager? _releaseManager;

        public AppRpcHandler(
            ISettingsManager settingsManager,
            IAffixManager affixManager,
            IWebShellWindowController windowController,
            Func<string, bool>? launchExternal = null,
            IReleaseManager? releaseManager = null)
        {
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _windowController = windowController ?? throw new ArgumentNullException(nameof(windowController));
            _launchExternal = launchExternal ?? DefaultLaunch;
            _releaseManager = releaseManager;
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);

            dispatcher.RegisterSync("app.getBootstrap", _ => GetBootstrap());
            dispatcher.RegisterSync("app.windowControl", HandleWindowControl);
            dispatcher.RegisterSync("app.openExternal", HandleOpenExternal);
            dispatcher.RegisterSync("app.openPath", HandleOpenPath);
        }

        public object GetBootstrap()
        {
            var settings = _settingsManager.Settings;
            string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0.0";
            var windowState = _windowController.GetState();

            return new
            {
                appVersion = version,
                appLanguage = settings.SelectedAppLanguage,
                affixLanguage = settings.SelectedAffixLanguage,
                theme = "obsidian-dark",
                activePreset = settings.SelectedAffixPreset,
                presetCount = _affixManager.AffixPresets?.Count ?? 0,
                isDebugMode = settings.DebugMode || settings.DevMode,
                isWebViewHost = true,
                isMaximized = windowState.IsMaximized,
                webViewVersion = _windowController.WebViewVersion,
                virtualHosts = new
                {
                    app = "https://app.d4c.local",
                    assets = "https://assets.d4c.local",
                    @static = "https://static.d4c.local"
                },
                startRoute = _windowController.StartRoute,
                timestampUtc = DateTime.UtcNow.ToString("O"),
                updateInfo = BuildUpdateInfo(_releaseManager)
            };
        }

        public static object? BuildUpdateInfo(IReleaseManager? releaseManager)
        {
            if (releaseManager == null)
                return null;

            var current = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0, 0);
            var latest = releaseManager.GetLatestRelease(current);
            if (latest == null)
                return null;

            releaseManager.UpdateAvailable = true;
            string releaseUrl = !string.IsNullOrWhiteSpace(latest.HtmlUrl)
                ? latest.HtmlUrl
                : $"https://github.com/qingkongyumian/Diablo4Companion/releases/tag/{Uri.EscapeDataString(latest.Version)}";

            return new
            {
                available = true,
                latestTag = latest.Version,
                releaseUrl
            };
        }

        private object HandleWindowControl(JsonElement? parameters)
        {
            string? action = ReadStringParam(parameters, "action");
            if (string.IsNullOrWhiteSpace(action))
            {
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing required parameter \"action\".");
            }

            switch (action.Trim())
            {
                case "getState":
                    return _windowController.GetState();
                case "minimize":
                    return _windowController.Minimize();
                case "toggleMaximize":
                    return _windowController.ToggleMaximize();
                case "close":
                    _windowController.CloseWindow();
                    return _windowController.GetState();
                case "startDrag":
                    _windowController.StartDrag();
                    return _windowController.GetState();
                default:
                    throw new WebRpcException(
                        WebRpcErrorCodes.InvalidParams,
                        $"Unsupported windowControl action \"{action}\".");
            }
        }

        private object HandleOpenExternal(JsonElement? parameters)
        {
            string? url = ReadStringParam(parameters, "url");
            if (string.IsNullOrWhiteSpace(url) ||
                !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ||
                (!uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                 !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            {
                throw new WebRpcException(
                    WebRpcErrorCodes.InvalidParams,
                    "Only absolute http:// or https:// URLs are allowed for app.openExternal.");
            }

            _launchExternal(uri.AbsoluteUri);
            return new { opened = uri.AbsoluteUri };
        }

        private object HandleOpenPath(JsonElement? parameters)
        {
            string? target = ReadStringParam(parameters, "target");
            if (string.IsNullOrWhiteSpace(target))
            {
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing required parameter \"target\".");
            }

            string baseDir = AppContext.BaseDirectory;
            string resolved = target.Trim().ToLowerInvariant() switch
            {
                "config" => Path.Combine(baseDir, "Config"),
                "cache" => Path.Combine(baseDir, "Config", "Cache"),
                "logs" => Path.Combine(baseDir, "Logging"),
                "webui" => Path.Combine(baseDir, "WebUI"),
                _ => throw new WebRpcException(
                    WebRpcErrorCodes.InvalidParams,
                    $"Unsupported openPath target \"{target}\". Allowed: config, cache, logs, webui.")
            };

            Directory.CreateDirectory(resolved);
            _launchExternal(resolved);
            return new { opened = resolved };
        }

        private static string? ReadStringParam(JsonElement? parameters, string propertyName)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } obj)
                return null;

            if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
                return prop.GetString();

            return null;
        }

        private static bool DefaultLaunch(string target)
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
    }
}
