using System;

namespace D4Companion.Helpers
{
    public sealed record RecognitionDiagnosticSnapshot(
        bool IsOverlayEnabled,
        bool GameWindowFound,
        int DiabloProcessCount,
        int CapturedWidth,
        int CapturedHeight,
        double LastTooltipBestSimilarity,
        string LastTooltipTemplateName,
        bool LastTooltipMatched,
        string LastItemType,
        int LastMatchedAffixCount,
        DateTimeOffset UpdatedAt);

    /// <summary>
    /// Thread-safe live diagnostic telemetry for the Diablo IV capture -> tooltip detection -> OCR pipeline.
    /// Gives players instant visibility into why recognition is idle, blocked, or mis-scaled.
    /// </summary>
    public static class RecognitionDiagnostics
    {
        private static readonly object Sync = new();
        private static bool _isOverlayEnabled;
        private static bool _gameWindowFound;
        private static int _diabloProcessCount;
        private static int _capturedWidth;
        private static int _capturedHeight;
        private static double _lastTooltipBestSimilarity = 1.0;
        private static string _lastTooltipTemplateName = string.Empty;
        private static bool _lastTooltipMatched;
        private static string _lastItemType = string.Empty;
        private static int _lastMatchedAffixCount;
        private static DateTimeOffset _updatedAt = DateTimeOffset.MinValue;

        public static void UpdateCaptureState(bool isOverlayEnabled, bool gameWindowFound, int diabloProcessCount, int width = 0, int height = 0)
        {
            lock (Sync)
            {
                _isOverlayEnabled = isOverlayEnabled;
                _gameWindowFound = gameWindowFound;
                _diabloProcessCount = diabloProcessCount;
                if (!isOverlayEnabled || !gameWindowFound || width <= 0 || height <= 0)
                {
                    _capturedWidth = 0;
                    _capturedHeight = 0;
                    _lastTooltipBestSimilarity = 1.0;
                    _lastTooltipTemplateName = string.Empty;
                    _lastTooltipMatched = false;
                    _lastItemType = string.Empty;
                    _lastMatchedAffixCount = 0;
                }
                else
                {
                    _capturedWidth = width;
                    _capturedHeight = height;
                }
                _updatedAt = DateTimeOffset.UtcNow;
            }
        }

        public static void UpdateTooltipProbe(double bestSimilarity, string templateName, bool matched)
        {
            lock (Sync)
            {
                _lastTooltipBestSimilarity = bestSimilarity;
                _lastTooltipTemplateName = templateName ?? string.Empty;
                _lastTooltipMatched = matched;
                _lastItemType = string.Empty;
                _lastMatchedAffixCount = 0;
                _updatedAt = DateTimeOffset.UtcNow;
            }
        }

        public static void UpdateRecognizedItem(string itemType, int matchedAffixCount)
        {
            lock (Sync)
            {
                _lastItemType = itemType ?? string.Empty;
                _lastMatchedAffixCount = matchedAffixCount;
                _updatedAt = DateTimeOffset.UtcNow;
            }
        }

        public static RecognitionDiagnosticSnapshot GetSnapshot()
        {
            lock (Sync)
            {
                return new RecognitionDiagnosticSnapshot(
                    _isOverlayEnabled,
                    _gameWindowFound,
                    _diabloProcessCount,
                    _capturedWidth,
                    _capturedHeight,
                    _lastTooltipBestSimilarity,
                    _lastTooltipTemplateName,
                    _lastTooltipMatched,
                    _lastItemType,
                    _lastMatchedAffixCount,
                    _updatedAt);
            }
        }

        public static string FormatHumanDiagnosis(string systemPreset, double tooltipThreshold, bool isChinese)
        {
            var s = GetSnapshot();
            if (!s.IsOverlayEnabled)
            {
                return isChinese
                    ? "识别未开启：请先勾选上方「开启装备识别浮层」（或点主界面「装备浮层」）"
                    : "Overlay OFF: enable Equipment Overlay above to start scanning";
            }

            if (!s.GameWindowFound)
            {
                return isChinese
                    ? $"等待暗黑 4 窗口切到前台（当前检测到 Diablo IV 进程：{s.DiabloProcessCount} 个）"
                    : $"Waiting for Diablo IV foreground window (processes: {s.DiabloProcessCount})";
            }

            if (s.CapturedWidth > 0 && s.CapturedHeight > 0)
            {
                bool presetIs4K = systemPreset.StartsWith("2160p", StringComparison.OrdinalIgnoreCase);
                bool presetIs1440 = systemPreset.StartsWith("1440p", StringComparison.OrdinalIgnoreCase);
                bool presetIs1080 = systemPreset.StartsWith("1080p", StringComparison.OrdinalIgnoreCase);

                if ((presetIs4K && s.CapturedHeight < 1800) ||
                    (presetIs1440 && (s.CapturedHeight < 1200 || s.CapturedHeight > 1800)) ||
                    (presetIs1080 && s.CapturedHeight > 1300))
                {
                    return isChinese
                        ? $"⚠️ 分辨率不匹配！游戏捕获 {s.CapturedWidth}×{s.CapturedHeight}，当前预设却为 {systemPreset}，请去「设置→系统预设」切换！"
                        : $"Resolution mismatch: captured {s.CapturedWidth}x{s.CapturedHeight} vs preset {systemPreset}";
                }
            }

            if (s.LastTooltipMatched && !string.IsNullOrWhiteSpace(s.LastItemType))
            {
                return isChinese
                    ? $"✅ 识别正常（{s.CapturedWidth}×{s.CapturedHeight}）· {s.LastItemType} · 命中 {s.LastMatchedAffixCount} 条词缀"
                    : $"OK ({s.CapturedWidth}x{s.CapturedHeight}) · {s.LastItemType} · {s.LastMatchedAffixCount} hits";
            }

            if (s.CapturedWidth > 0)
            {
                if (string.IsNullOrWhiteSpace(s.LastTooltipTemplateName))
                {
                    return isChinese
                        ? $"已捕获暗黑 4（{s.CapturedWidth}×{s.CapturedHeight}），等待提示框模板匹配或检查模板是否可用。"
                        : $"Captured Diablo IV ({s.CapturedWidth}x{s.CapturedHeight}); waiting for tooltip matching or available templates.";
                }
                return isChinese
                    ? $"已捕获暗黑 4（{s.CapturedWidth}×{s.CapturedHeight}）· 悬停暂未匹配到装备框（误差 {s.LastTooltipBestSimilarity:F3} > {tooltipThreshold:F2}；请确认无边框+小字体，或按 Ctrl+Shift+F8 存图）"
                    : $"Captured {s.CapturedWidth}x{s.CapturedHeight} · No tooltip matched (diff {s.LastTooltipBestSimilarity:F3} > {tooltipThreshold:F2})";
            }

            return isChinese ? "已就绪：切入暗黑 4 并悬停装备即可自动识别" : "Ready: switch to Diablo IV and hover an item";
        }
    }
}
