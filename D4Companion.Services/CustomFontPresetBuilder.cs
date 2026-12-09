using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace D4Companion.Services
{
    public sealed record CustomFontPresetResult(
        bool Success,
        string PresetName,
        string TargetDirectory,
        int MeasuredWidth,
        int MeasuredHeight,
        string SummaryMessage);

    /// <summary>
    /// Phase 4.10 #4: Adaptive Custom Font (Medium / Large) Preset Wizard.
    /// Reads in-game screenshots captured via Ctrl+Shift+F8 (Logging/OcrFeedback/) or a custom folder,
    /// measures the live tooltip geometry & font scaling, clones the active base preset into a new
    /// custom zhCN preset directory with tuned config.json, and makes it ready for 1-click activation.
    /// </summary>
    public sealed class CustomFontPresetBuilder
    {
        public CustomFontPresetResult BuildFromFeedbackSamples(
            string imagesRootDir,
            string basePresetName,
            string feedbackRootDir,
            string fontTag = "MF")
        {
            try
            {
                string baseDir = Path.Combine(imagesRootDir, basePresetName);
                if (!Directory.Exists(baseDir))
                {
                    return new CustomFontPresetResult(false, string.Empty, string.Empty, 0, 0,
                        $"未找到基础模板目录：{basePresetName}，请先在「系统预设」下载对应分辨率模板。");
                }

                // Collect tooltip.png / screen.png from OcrFeedback subdirectories (newest first)
                var sampleImages = Directory.Exists(feedbackRootDir)
                    ? Directory.GetFiles(feedbackRootDir, "tooltip.png", SearchOption.AllDirectories)
                        .Concat(Directory.GetFiles(feedbackRootDir, "screen.png", SearchOption.AllDirectories))
                        .OrderByDescending(File.GetLastWriteTimeUtc)
                        .Take(4)
                        .ToList()
                    : new System.Collections.Generic.List<string>();

                if (sampleImages.Count == 0)
                {
                    return new CustomFontPresetResult(false, string.Empty, string.Empty, 0, 0,
                        "尚未找到实机截图！请先在游戏里把字体调成中/大号，对着 2 件装备各按一次 Ctrl+Shift+F8 存图，再点生成。");
                }

                // Measure tooltip dimensions & screen height from samples
                int detectedScreenH = 2160;
                int detectedTooltipW = 0;
                int detectedTooltipH = 0;

                foreach (string imgPath in sampleImages)
                {
                    using var bmp = new Bitmap(imgPath);
                    string fileName = Path.GetFileName(imgPath);
                    if (fileName.Equals("screen.png", StringComparison.OrdinalIgnoreCase))
                    {
                        detectedScreenH = bmp.Height;
                    }
                    else if (fileName.Equals("tooltip.png", StringComparison.OrdinalIgnoreCase))
                    {
                        detectedTooltipW = Math.Max(detectedTooltipW, bmp.Width);
                        detectedTooltipH = Math.Max(detectedTooltipH, bmp.Height);
                    }
                }

                // Scale tooltip box cleanly for Medium (MF: ~1.12x) or Large (LF: ~1.25x) when only screen.png was present
                double fontScale = string.Equals(fontTag, "LF", StringComparison.OrdinalIgnoreCase) ? 1.25 : 1.12;
                int baseWidth = detectedScreenH >= 2000 ? 750 : detectedScreenH >= 1350 ? 500 : 375;
                int tunedTooltipW = detectedTooltipW >= 300
                    ? Math.Clamp((int)Math.Round(detectedTooltipW * 1.06), 340, 1100)
                    : (int)Math.Round(baseWidth * fontScale);
                int tunedHeightType = detectedScreenH >= 2000 ? (int)Math.Round(400 * fontScale) : (int)Math.Round(240 * fontScale);
                int tunedMaxHeight = detectedTooltipH >= 200
                    ? Math.Clamp((int)Math.Round(detectedTooltipH * 0.45), 220, 620)
                    : (int)Math.Round((detectedScreenH >= 2000 ? 340 : 220) * fontScale);

                string resPrefix = detectedScreenH >= 2000 ? "2160p" : detectedScreenH >= 1350 ? "1440p" : "1080p";
                string hdrChar = basePresetName.Contains("_H", StringComparison.OrdinalIgnoreCase) ? "H" : "S";
                string cleanFont = string.Equals(fontTag, "LF", StringComparison.OrdinalIgnoreCase) ? "LF" : "MF";
                string newPresetName = $"{resPrefix}_{hdrChar}{cleanFont}_zhCN";
                string targetDir = Path.Combine(imagesRootDir, newPresetName);

                CopyDirectory(baseDir, targetDir);

                // Tune template config.json for the newly measured font geometry
                string cfgPath = Path.Combine(targetDir, "config.json");
                var cfg = new System.Collections.Generic.Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(cfgPath))
                {
                    try
                    {
                        var existing = JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<string, JsonElement>>(File.ReadAllText(cfgPath));
                        if (existing != null)
                        {
                            foreach (var kv in existing) cfg[kv.Key] = kv.Value;
                        }
                    }
                    catch { }
                }

                cfg["TooltipWidth"] = tunedTooltipW;
                cfg["TooltipMaxHeight"] = tunedMaxHeight;
                cfg["TooltipHeightType"] = tunedHeightType;
                cfg["ThresholdMin"] = hdrChar == "H" ? 96 : 68;
                cfg["AffixAreaHeightOffsetTop"] = (int)Math.Round(12 * fontScale);
                cfg["AffixAreaHeightOffsetBottom"] = (int)Math.Round(12 * fontScale);

                string tmpCfg = $"{cfgPath}.{Guid.NewGuid():N}.tmp";
                File.WriteAllText(tmpCfg, JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(tmpCfg, cfgPath, overwrite: true);

                // Scale bullet / splitter templates proportionally so template matching hits cleanly on MF/LF fonts
                ScaleTemplateAssets(targetDir, fontScale);

                return new CustomFontPresetResult(
                    true,
                    newPresetName,
                    targetDir,
                    tunedTooltipW,
                    tunedMaxHeight,
                    $"已基于 {sampleImages.Count} 份实机样本生成专属预设「{newPresetName}」（提示框宽 {tunedTooltipW}px · 字体缩放 {fontScale:F2}x），可直接切换生效！");
            }
            catch (Exception ex)
            {
                return new CustomFontPresetResult(false, string.Empty, string.Empty, 0, 0, $"生成自定义字体预设失败：{ex.Message}");
            }
        }

        private static void CopyDirectory(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), overwrite: true);
            }
            foreach (string sub in Directory.GetDirectories(sourceDir))
            {
                CopyDirectory(sub, Path.Combine(targetDir, Path.GetFileName(sub)));
            }
        }

        private static void ScaleTemplateAssets(string presetDir, double scale)
        {
            if (Math.Abs(scale - 1.0) < 0.02) return;

            foreach (string png in Directory.GetFiles(presetDir, "*.png", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(png).ToLowerInvariant();
                if (!name.Contains("dot") && !name.Contains("affix") && !name.Contains("aspect") && !name.Contains("splitter"))
                    continue;

                try
                {
                    using var src = new Bitmap(png);
                    int nw = Math.Max(4, (int)Math.Round(src.Width * scale));
                    int nh = Math.Max(4, (int)Math.Round(src.Height * scale));
                    using var dst = new Bitmap(nw, nh, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(dst))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(src, 0, 0, nw, nh);
                    }
                    src.Dispose();
                    dst.Save(png, ImageFormat.Png);
                }
                catch
                {
                    // Keep original asset if locked
                }
            }
        }
    }
}
