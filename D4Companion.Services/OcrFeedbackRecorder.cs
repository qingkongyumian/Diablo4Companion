using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Messages;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace D4Companion.Services
{
    public sealed record OcrFeedbackCaptureResult(
        bool Success,
        int TotalRecordedCount,
        string BundleDirectory,
        string SummaryMessage);

    /// <summary>
    /// One-key (Ctrl+Shift+F8) / one-click OCR misrecognition bundle recorder.
    /// Captures the exact in-game screen + cropped tooltip + full structured OCR metadata
    /// into Logging/OcrFeedback/<timestamp>_<itemType>/ for offline accuracy tuning.
    /// Completely silent (visual overlay toast only, zero audio/TTS).
    /// </summary>
    public sealed class OcrFeedbackRecorder : IDisposable
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly object _sync = new();
        private readonly ISettingsManager? _settingsManager;
        private readonly string _rootDirectory;

        private Bitmap? _latestScreen;
        private Bitmap? _lastTooltipScreen;
        private ItemTooltipDescriptor? _lastTooltip;
        private string _lastTooltipSig = string.Empty;
        private int _recordedCount;
        private bool _disposed;

        public string RootDirectory => _rootDirectory;
        public int RecordedCount { get { lock (_sync) return _recordedCount; } }

        public event EventHandler<OcrFeedbackCaptureResult>? SampleRecorded;

        public OcrFeedbackRecorder(ISettingsManager? settingsManager = null, string? rootDirectory = null)
        {
            _settingsManager = settingsManager;
            _rootDirectory = string.IsNullOrWhiteSpace(rootDirectory)
                ? Path.Combine("Logging", "OcrFeedback")
                : rootDirectory;

            if (Directory.Exists(_rootDirectory))
            {
                _recordedCount = Directory.GetDirectories(_rootDirectory).Length;
            }

            // Do NOT clone full-screen bitmaps on every ScreenCaptureReadyMessage (33 MB/frame at 4K + cross-thread GDI+ disposal race).
            // Capture the live screen lazily only when Ctrl+Shift+F8 is actually pressed, or use test-injected bitmaps.
            WeakReferenceMessenger.Default.Register<TooltipDataReadyMessage>(this, OnTooltipReady);
        }

        public OcrFeedbackCaptureResult RecordCurrentSample(string? userNote = null, bool sendOverlayNotification = true)
        {
            Bitmap? screenCopy = null;
            ItemTooltipDescriptor? tooltipSnapshot = null;

            lock (_sync)
            {
                tooltipSnapshot = _lastTooltip;
                var sourceBmp = _lastTooltipScreen ?? _latestScreen;
                if (sourceBmp != null)
                {
                    try { screenCopy = new Bitmap(sourceBmp); } catch { screenCopy = null; }
                }
            }

            // Always capture desktop screenshot fallback on Ctrl+Shift+F8 even when FindTooltips missed,
            // so players can capture a real diagnostic bundle even when recognition is 0%!
            if (screenCopy == null)
            {
                screenCopy = CaptureDesktopScreenFallback();
            }

            if (tooltipSnapshot == null && screenCopy == null)
            {
                return new OcrFeedbackCaptureResult(
                    false, RecordedCount, string.Empty,
                    "无法获取当前桌面画面，请稍后重试");
            }

            try
            {
                Directory.CreateDirectory(_rootDirectory);
                string itemTag = SanitizeFileName(string.IsNullOrWhiteSpace(tooltipSnapshot?.ItemType) ? "unknown" : tooltipSnapshot!.ItemType);
                string folderName = $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_{itemTag}";
                string bundleDir = Path.Combine(_rootDirectory, folderName);
                Directory.CreateDirectory(bundleDir);

                using (screenCopy)
                {
                    if (screenCopy != null)
                    {
                        string screenPath = Path.Combine(bundleDir, "screen.png");
                        screenCopy.Save(screenPath, ImageFormat.Png);

                        if (tooltipSnapshot != null && tooltipSnapshot.Location.Width > 10 && tooltipSnapshot.Location.Height > 10)
                        {
                            var screenRect = new Rectangle(
                                tooltipSnapshot.Location.X + tooltipSnapshot.OffsetX,
                                tooltipSnapshot.Location.Y,
                                tooltipSnapshot.Location.Width,
                                tooltipSnapshot.Location.Height);
                            var bounds = Rectangle.Intersect(
                                new Rectangle(0, 0, screenCopy.Width, screenCopy.Height),
                                screenRect);
                            if (bounds.Width > 10 && bounds.Height > 10)
                            {
                                using var crop = screenCopy.Clone(bounds, screenCopy.PixelFormat);
                                crop.Save(Path.Combine(bundleDir, "tooltip.png"), ImageFormat.Png);
                            }
                        }
                    }
                }

                var diag = RecognitionDiagnostics.GetSnapshot();
                var payload = new
                {
                    capturedAt = DateTimeOffset.Now,
                    note = userNote ?? string.Empty,
                    ocrEngine = _settingsManager?.Settings.OcrEngineType ?? "Tesseract",
                    affixLanguage = _settingsManager?.Settings.SelectedAffixLanguage ?? "zhCN",
                    systemPreset = _settingsManager?.Settings.SelectedSystemPreset ?? string.Empty,
                    tooltipWidth = _settingsManager?.Settings.TooltipWidth ?? 0,
                    tooltipMaxHeight = _settingsManager?.Settings.TooltipMaxHeight ?? 0,
                    thresholdMin = _settingsManager?.Settings.ThresholdMin ?? 0,
                    thresholdSimilarityTooltip = _settingsManager?.Settings.ThresholdSimilarityTooltip ?? 0,
                    activeBuildPreset = _settingsManager?.Settings.SelectedAffixPreset ?? string.Empty,
                    lowConfidenceThreshold = _settingsManager?.Settings.OcrLowConfidenceThreshold ?? 78,
                    pipelineDiagnostics = diag,
                    itemType = tooltipSnapshot?.ItemType ?? string.Empty,
                    itemRarity = tooltipSnapshot?.ItemRarity ?? string.Empty,
                    itemPower = tooltipSnapshot?.ItemPower ?? 0,
                    isUnique = tooltipSnapshot?.IsUniqueItem ?? false,
                    tooltipRect = tooltipSnapshot != null
                        ? new { tooltipSnapshot.Location.X, tooltipSnapshot.Location.Y, tooltipSnapshot.Location.Width, tooltipSnapshot.Location.Height }
                        : null,
                    aspectOcr = tooltipSnapshot?.OcrResultAspect,
                    affixOcrResults = tooltipSnapshot?.OcrResultAffixes.Select(a => new
                    {
                        a.AreaIndex,
                        a.OcrResult.Text,
                        a.OcrResult.TextClean,
                        a.OcrResult.AffixId,
                        a.OcrResult.TextValue,
                        a.OcrResult.Similarity,
                        a.OcrResult.IsLowConfidence
                    }).ToList(),
                    performanceMs = tooltipSnapshot?.PerformanceResults
                };

                File.WriteAllText(
                    Path.Combine(bundleDir, "ocr_result.json"),
                    JsonSerializer.Serialize(payload, JsonOptions));

                int count;
                lock (_sync) { count = ++_recordedCount; }

                string msg = $"已记录 OCR 复盘样本 #{count}（{itemTag}）";
                var result = new OcrFeedbackCaptureResult(true, count, bundleDir, msg);

                if (sendOverlayNotification)
                {
                    WeakReferenceMessenger.Default.Send(new InfoOccurredMessage(new InfoOccurredMessageParams
                    {
                        Message = msg
                    }));
                }

                SampleRecorded?.Invoke(this, result);
                return result;
            }
            catch (Exception ex)
            {
                return new OcrFeedbackCaptureResult(false, RecordedCount, string.Empty, $"记录复盘样本失败: {ex.Message}");
            }
        }

        public void InjectSnapshotForTest(ItemTooltipDescriptor tooltip, Bitmap? screen)
        {
            lock (_sync)
            {
                _lastTooltip = tooltip;
                _lastTooltipScreen?.Dispose();
                _lastTooltipScreen = screen != null ? new Bitmap(screen) : null;
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        private static Bitmap? CaptureDesktopScreenFallback()
        {
            try
            {
                int w = GetSystemMetrics(0); // SM_CXSCREEN
                int h = GetSystemMetrics(1); // SM_CYSCREEN
                if (w <= 0 || h <= 0) return null;
                var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
                using var g = Graphics.FromImage(bmp);
                g.CopyFromScreen(0, 0, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private void OnTooltipReady(object recipient, TooltipDataReadyMessage message)
        {
            var tooltip = message.Value?.Tooltip;
            if (tooltip == null || string.IsNullOrWhiteSpace(tooltip.ItemType))
                return;

            string sig = $"{tooltip.ItemType}:{tooltip.ItemPower}:{tooltip.OcrResultAffixes.Count}:{tooltip.OcrResultAspect?.AffixId}";
            lock (_sync)
            {
                _lastTooltip = tooltip;
                if (!string.Equals(sig, _lastTooltipSig, StringComparison.Ordinal) && _latestScreen != null)
                {
                    _lastTooltipSig = sig;
                    try
                    {
                        var clone = new Bitmap(_latestScreen);
                        _lastTooltipScreen?.Dispose();
                        _lastTooltipScreen = clone;
                    }
                    catch
                    {
                        // Ignore transient clone failure
                    }
                }
            }
        }

        private static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            WeakReferenceMessenger.Default.UnregisterAll(this);
            lock (_sync)
            {
                _latestScreen?.Dispose();
                _lastTooltipScreen?.Dispose();
                _latestScreen = null;
                _lastTooltipScreen = null;
            }
        }
    }
}
