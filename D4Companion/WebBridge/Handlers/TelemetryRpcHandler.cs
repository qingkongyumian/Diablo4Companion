using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class TelemetryRpcHandler
    {
        private readonly FarmingTelemetryService _farmingService;
        private readonly PerformanceMonitorService _performanceService;
        private readonly OcrFeedbackRecorder _feedbackRecorder;
        private readonly ISettingsManager _settingsManager;
        private readonly Func<string, bool>? _openFolderCallback;

        public TelemetryRpcHandler(
            FarmingTelemetryService farmingService,
            PerformanceMonitorService performanceService,
            OcrFeedbackRecorder feedbackRecorder,
            ISettingsManager settingsManager,
            Func<string, bool>? openFolderCallback = null)
        {
            _farmingService = farmingService ?? throw new ArgumentNullException(nameof(farmingService));
            _performanceService = performanceService ?? throw new ArgumentNullException(nameof(performanceService));
            _feedbackRecorder = feedbackRecorder ?? throw new ArgumentNullException(nameof(feedbackRecorder));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _openFolderCallback = openFolderCallback;
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            dispatcher.RegisterSync("telemetry.getSnapshot", _ => BuildSnapshotPayload());
            dispatcher.RegisterSync("telemetry.farmingControl", FarmingControl);
            dispatcher.RegisterSync("telemetry.perfControl", PerfControl);
            dispatcher.RegisterSync("telemetry.recordFeedback", RecordFeedback);
            dispatcher.RegisterSync("telemetry.openFeedbackFolder", _ => OpenFeedbackFolder());
        }

        public object BuildSnapshotPayload()
        {
            var farming = _farmingService.GetSnapshot();
            var perf = _performanceService.GetSummary();
            var recentCpuSamples = _performanceService.GetRecentCpuSamples(48);
            var recentOcrLatencies = _performanceService.GetRecentOcrLatencies(48);
            var samples = ListRecentFeedbackSamples();
            string engine = _settingsManager.Settings.OcrEngineType ?? "Tesseract";

            return new
            {
                ocrEngine = OcrHandler.UseRapidOcr(engine) ? "RapidOcrV6" : "Tesseract",
                farming = new
                {
                    isRunning = farming.IsRunning,
                    elapsedSeconds = Math.Round(farming.Elapsed.TotalSeconds, 1),
                    elapsedText = farming.Elapsed.ToString(@"hh\:mm\:ss"),
                    lapCount = farming.LapCount,
                    averageLapSeconds = Math.Round(farming.AverageLapDuration.TotalSeconds, 1),
                    inspectedItems = farming.InspectedItems,
                    keeperItems = farming.KeeperItems,
                    uniqueItems = farming.UniqueItems,
                    junkItems = farming.JunkItems,
                    keepersPerHour = farming.KeepersPerHour,
                    history = farming.History.Take(20).Select(h => new
                    {
                        startedAt = h.StartedAt.ToString("O"),
                        endedAt = h.EndedAt.ToString("O"),
                        durationSeconds = h.DurationSeconds,
                        lapCount = h.LapCount,
                        inspectedItems = h.InspectedItems,
                        keeperItems = h.KeeperItems,
                        uniqueItems = h.UniqueItems,
                        junkItems = h.JunkItems,
                        presetName = h.PresetName
                    }).ToList()
                },
                performance = new
                {
                    isRecording = perf.IsRecording,
                    sampleCount = perf.SampleCount,
                    currentCpuPercent = perf.CurrentCpuPercent,
                    averageCpuPercent = perf.AverageCpuPercent,
                    p95CpuPercent = perf.P95CpuPercent,
                    currentRamMb = perf.CurrentRamMb,
                    maxRamMb = perf.MaxRamMb,
                    ocrSampleCount = perf.OcrSampleCount,
                    ocrP50Ms = perf.OcrP50Ms,
                    ocrP95Ms = perf.OcrP95Ms,
                    csvFilePath = perf.CsvFilePath,
                    recentCpuSamples,
                    recentOcrLatencies
                },
                feedbackCount = _feedbackRecorder.RecordedCount,
                feedbackRootDir = Path.GetFullPath(_feedbackRecorder.RootDirectory),
                recentFeedbackSamples = samples
            };
        }

        private object FarmingControl(JsonElement? parameters)
        {
            string action = (RpcParamReader.ReadString(parameters, "action") ?? string.Empty).Trim().ToLowerInvariant();
            switch (action)
            {
                case "start":
                    _farmingService.StartOrResume();
                    break;
                case "pause":
                    _farmingService.Pause();
                    break;
                case "lap":
                    _farmingService.RecordLap();
                    break;
                case "finish":
                    _farmingService.FinishAndSaveSession();
                    break;
                default:
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Unsupported farmingControl action \"{action}\".");
            }
            return BuildSnapshotPayload();
        }

        private object PerfControl(JsonElement? parameters)
        {
            string action = (RpcParamReader.ReadString(parameters, "action") ?? string.Empty).Trim().ToLowerInvariant();
            switch (action)
            {
                case "start":
                    _performanceService.Start();
                    break;
                case "stop":
                    _performanceService.Stop();
                    break;
                case "reset":
                    _performanceService.Reset();
                    break;
                case "sample":
                    _performanceService.SampleNow();
                    break;
                default:
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Unsupported perfControl action \"{action}\".");
            }
            return BuildSnapshotPayload();
        }

        private object RecordFeedback(JsonElement? parameters)
        {
            string? note = RpcParamReader.ReadString(parameters, "note");
            var res = _feedbackRecorder.RecordCurrentSample(note, sendOverlayNotification: false);
            return new
            {
                result = new
                {
                    success = res.Success,
                    totalRecordedCount = res.TotalRecordedCount,
                    bundleDirectory = res.BundleDirectory,
                    summaryMessage = res.SummaryMessage
                },
                snapshot = BuildSnapshotPayload()
            };
        }

        private object OpenFeedbackFolder()
        {
            string fullPath = Path.GetFullPath(_feedbackRecorder.RootDirectory);
            Directory.CreateDirectory(fullPath);

            if (_openFolderCallback != null)
            {
                bool ok = _openFolderCallback(fullPath);
                return new { opened = ok, path = fullPath };
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = fullPath,
                    UseShellExecute = true
                });
                return new { opened = true, path = fullPath };
            }
            catch (Exception ex)
            {
                throw new WebRpcException(WebRpcErrorCodes.InternalError, $"无法打开目录：{ex.Message}");
            }
        }

        private List<object> ListRecentFeedbackSamples()
        {
            try
            {
                string root = _feedbackRecorder.RootDirectory;
                if (!Directory.Exists(root))
                    return [];

                return Directory.GetDirectories(root)
                    .OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                    .Take(20)
                    .Select(dir =>
                    {
                        string folderName = Path.GetFileName(dir) ?? dir;
                        string note = string.Empty;
                        string itemType = string.Empty;
                        int itemPower = 0;
                        string ocrEngine = string.Empty;
                        int affixCount = 0;

                        string jsonPath = Path.Combine(dir, "ocr_result.json");
                        if (File.Exists(jsonPath))
                        {
                            try
                            {
                                using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
                                var rootEl = doc.RootElement;
                                if (rootEl.TryGetProperty("note", out var nEl) && nEl.ValueKind == JsonValueKind.String)
                                    note = nEl.GetString() ?? string.Empty;
                                if (rootEl.TryGetProperty("itemType", out var tEl) && tEl.ValueKind == JsonValueKind.String)
                                    itemType = tEl.GetString() ?? string.Empty;
                                if (rootEl.TryGetProperty("itemPower", out var pEl) && pEl.ValueKind == JsonValueKind.Number)
                                    itemPower = pEl.GetInt32();
                                if (rootEl.TryGetProperty("ocrEngine", out var eEl) && eEl.ValueKind == JsonValueKind.String)
                                    ocrEngine = eEl.GetString() ?? string.Empty;
                                if (rootEl.TryGetProperty("affixOcrResults", out var aEl) && aEl.ValueKind == JsonValueKind.Array)
                                    affixCount = aEl.GetArrayLength();
                            }
                            catch
                            {
                                // Ignore malformed sample json
                            }
                        }

                        return (object)new
                        {
                            folderName,
                            path = Path.GetFullPath(dir),
                            note,
                            itemType,
                            itemPower,
                            ocrEngine,
                            affixCount,
                            hasScreenshot = File.Exists(Path.Combine(dir, "screen.png"))
                        };
                    })
                    .ToList();
            }
            catch
            {
                return [];
            }
        }
    }
}
