using D4Companion.Helpers;
using D4Companion.Services;
using System;
using System.Text.Json;

namespace D4Companion.WebBridge.Handlers
{
    public interface IOverlayRuntimeBridge
    {
        OverlayRuntimeStateDto GetState();
        OverlayRuntimeStateDto ToggleOverlay();
        void OpenToolWindow(string target);
        OcrFeedbackCaptureResult RecordFeedback(string note);
    }

    public sealed class AppRuntimeOverlayBridge : IOverlayRuntimeBridge
    {
        private readonly AppRuntimeHost _runtimeHost;

        public AppRuntimeOverlayBridge(AppRuntimeHost runtimeHost)
        {
            _runtimeHost = runtimeHost ?? throw new ArgumentNullException(nameof(runtimeHost));
        }

        public OverlayRuntimeStateDto GetState() => _runtimeHost.GetOverlayRuntimeState();

        public OverlayRuntimeStateDto ToggleOverlay() => _runtimeHost.ToggleOverlay();

        public void OpenToolWindow(string target)
        {
            switch (target)
            {
                case "quickhud":
                    _runtimeHost.ToggleQuickHud();
                    break;
                case "paragonoverlay":
                    _runtimeHost.OpenParagonOverlay();
                    break;
                case "lootguide":
                    _runtimeHost.OpenLootGuide();
                    break;
                case "lootchecklist":
                    _runtimeHost.OpenLootChecklist();
                    break;
                case "bossparty":
                    _runtimeHost.OpenBossPartyTracker();
                    break;
                case "itemcomparison":
                    _runtimeHost.OpenItemComparison();
                    break;
                case "runewordcraft":
                    _runtimeHost.OpenRunewordCraft();
                    break;
                default:
                    throw new WebRpcException(
                        WebRpcErrorCodes.InvalidParams,
                        $"Unsupported overlay tool window \"{target}\".");
            }
        }

        public OcrFeedbackCaptureResult RecordFeedback(string note) =>
            _runtimeHost.RecordOcrFeedback(note);
    }

    public sealed class OverlayRpcHandler
    {
        private readonly IOverlayRuntimeBridge _bridge;

        public OverlayRpcHandler(AppRuntimeHost runtimeHost)
            : this(new AppRuntimeOverlayBridge(runtimeHost))
        {
        }

        public OverlayRpcHandler(IOverlayRuntimeBridge bridge)
        {
            _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            dispatcher.RegisterSync("overlay.getState", _ => MapState(_bridge.GetState()));
            dispatcher.RegisterSync("overlay.toggle", _ => MapState(_bridge.ToggleOverlay()));
            dispatcher.RegisterSync("overlay.openToolWindow", HandleOpenToolWindow);
            dispatcher.RegisterSync("overlay.recordFeedback", HandleRecordFeedback);
        }

        private object HandleOpenToolWindow(JsonElement? parameters)
        {
            string rawTarget = (RpcParamReader.ReadString(parameters, "target") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(rawTarget))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing required parameter \"target\".");

            string normalized = rawTarget.ToLowerInvariant();
            if (normalized is not (
                "quickhud" or
                "paragonoverlay" or
                "lootguide" or
                "lootchecklist" or
                "bossparty" or
                "itemcomparison" or
                "runewordcraft"))
            {
                throw new WebRpcException(
                    WebRpcErrorCodes.InvalidParams,
                    $"Unsupported overlay tool window \"{rawTarget}\".");
            }

            _bridge.OpenToolWindow(normalized);
            return new
            {
                opened = rawTarget,
                state = MapState(_bridge.GetState())
            };
        }

        private object HandleRecordFeedback(JsonElement? parameters)
        {
            string note = (RpcParamReader.ReadString(parameters, "note") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(note))
                note = "WebUI";

            var result = _bridge.RecordFeedback(note);
            return new
            {
                success = result.Success,
                summary = result.SummaryMessage,
                sampleFolder = result.BundleDirectory ?? string.Empty
            };
        }

        public static object MapState(OverlayRuntimeStateDto state) => new
        {
            isEnabled = state.IsEnabled,
            isScreencaptureLocked = state.IsScreencaptureLocked,
            overlayMarkerMode = state.OverlayMarkerMode,
            isQuickHudOpen = state.IsQuickHudOpen,
            isParagonOverlayOpen = state.IsParagonOverlayOpen,
            isLootGuideOpen = state.IsLootGuideOpen
        };
    }
}
