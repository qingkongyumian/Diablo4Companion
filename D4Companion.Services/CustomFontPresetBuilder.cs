using D4Companion.Entities;
using System;
using System.Collections.Generic;
using System.Drawing;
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
    /// Hardened: resolves clean original base preset (never self-overwrites or double-scales *_MF_zhCN/*_LF_zhCN),
    /// writes the real SystemPresetDefaults keys (TooltipWidth, TooltipHeightType, AffixAreaHeightOffsetTop/Bottom,
    /// AspectAreaHeightOffsetTop) scaled from base preset config without corrupting tiny binary dot masks.
    /// </summary>
    public sealed class CustomFontPresetBuilder
    {
        public CustomFontPresetResult BuildFromFeedbackSamples(
            string imagesRootDir,
            string selectedPresetName,
            string feedbackRootDir,
            string fontTag = "MF")
        {
            try
            {
                string cleanFont = string.Equals(fontTag, "LF", StringComparison.OrdinalIgnoreCase) ? "LF" : "MF";
                string basePresetName = ResolveCleanBasePreset(imagesRootDir, selectedPresetName);
                string baseDir = Path.Combine(imagesRootDir, basePresetName);
                if (!Directory.Exists(baseDir))
                {
                    return new CustomFontPresetResult(false, string.Empty, string.Empty, 0, 0,
                        $"未找到基础模板目录：{basePresetName}，请先在「系统预设」下载对应分辨率模板。");
                }

                var sampleImages = Directory.Exists(feedbackRootDir)
                    ? Directory.GetFiles(feedbackRootDir, "tooltip.png", SearchOption.AllDirectories)
                        .Concat(Directory.GetFiles(feedbackRootDir, "screen.png", SearchOption.AllDirectories))
                        .OrderByDescending(File.GetLastWriteTimeUtc)
                        .Take(4)
                        .ToList()
                    : new List<string>();

                if (sampleImages.Count == 0)
                {
                    return new CustomFontPresetResult(false, string.Empty, string.Empty, 0, 0,
                        "尚未找到实机截图！请先在游戏里把字体调成中/大号，对着 2 件装备各按一次 Ctrl+Shift+F8 存图，再点生成。");
                }

                int detectedScreenH = basePresetName.StartsWith("2160p", StringComparison.OrdinalIgnoreCase) ? 2160
                    : basePresetName.StartsWith("1440p", StringComparison.OrdinalIgnoreCase) ? 1440 : 1080;

                foreach (string imgPath in sampleImages)
                {
                    if (Path.GetFileName(imgPath).Equals("screen.png", StringComparison.OrdinalIgnoreCase))
                    {
                        using var bmp = new Bitmap(imgPath);
                        if (bmp.Height >= 720) detectedScreenH = bmp.Height;
                    }
                }

                double fontScale = cleanFont == "LF" ? 1.24 : 1.12;
                string resPrefix = detectedScreenH >= 2000 ? "2160p" : detectedScreenH >= 1350 ? "1440p" : "1080p";
                string hdrChar = basePresetName.Contains("_H", StringComparison.OrdinalIgnoreCase) ? "H" : "S";
                string newPresetName = $"{resPrefix}_{hdrChar}{cleanFont}_zhCN";
                string targetDir = Path.Combine(imagesRootDir, newPresetName);

                // Never copy onto self; stage in temp directory if targetDir != baseDir
                string fullBase = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string fullTarget = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!string.Equals(fullBase, fullTarget, StringComparison.OrdinalIgnoreCase))
                {
                    CopyDirectory(baseDir, targetDir);
                }

                // Load base preset's REAL SystemPresetDefaults and scale geometry proportionally (never shrink 4K offsets!)
                string baseCfgPath = Path.Combine(baseDir, "config.json");
                var defaults = new SystemPresetDefaults();
                if (File.Exists(baseCfgPath))
                {
                    try
                    {
                        defaults = JsonSerializer.Deserialize<SystemPresetDefaults>(
                            File.ReadAllText(baseCfgPath),
                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new SystemPresetDefaults();
                    }
                    catch { }
                }

                int baseWidth = defaults.TooltipWidth > 0 ? defaults.TooltipWidth : (detectedScreenH >= 2000 ? 750 : detectedScreenH >= 1350 ? 500 : 375);
                int baseHeightType = defaults.TooltipHeightType > 0 ? defaults.TooltipHeightType : (detectedScreenH >= 2000 ? 400 : 200);
                int baseAffixTop = defaults.AffixAreaHeightOffsetTop > 0 ? defaults.AffixAreaHeightOffsetTop : (detectedScreenH >= 2000 ? 18 : 10);
                int baseAffixBottom = defaults.AffixAreaHeightOffsetBottom > 0 ? defaults.AffixAreaHeightOffsetBottom : (detectedScreenH >= 2000 ? 18 : 10);
                int baseAspectTop = defaults.AspectAreaHeightOffsetTop > 0 ? defaults.AspectAreaHeightOffsetTop : (detectedScreenH >= 2000 ? 18 : 10);

                defaults.TooltipWidth = Math.Clamp((int)Math.Round(baseWidth * fontScale), 340, 1100);
                defaults.TooltipHeightType = Math.Clamp((int)Math.Round(baseHeightType * fontScale), 200, 620);
                defaults.AffixAreaHeightOffsetTop = (int)Math.Round(baseAffixTop * fontScale);
                defaults.AffixAreaHeightOffsetBottom = (int)Math.Round(baseAffixBottom * fontScale);
                defaults.AspectAreaHeightOffsetTop = (int)Math.Round(baseAspectTop * fontScale);
                // Preserve base preset ThresholdMin (e.g. 100 for 2160p_HSF) instead of overwriting!

                string targetCfgPath = Path.Combine(targetDir, "config.json");
                string tmpCfg = $"{targetCfgPath}.{Guid.NewGuid():N}.tmp";
                try
                {
                    File.WriteAllText(tmpCfg, JsonSerializer.Serialize(defaults, new JsonSerializerOptions { WriteIndented = true }));
                    File.Move(tmpCfg, targetCfgPath, overwrite: true);
                }
                finally
                {
                    if (File.Exists(tmpCfg)) { try { File.Delete(tmpCfg); } catch { } }
                }

                return new CustomFontPresetResult(
                    true,
                    newPresetName,
                    targetDir,
                    defaults.TooltipWidth,
                    defaults.TooltipHeightType,
                    $"已基于 {basePresetName} 与 {sampleImages.Count} 份实机样本生成专属预设「{newPresetName}」（宽 {defaults.TooltipWidth}px · 高 {defaults.TooltipHeightType}px · 偏移 {defaults.AffixAreaHeightOffsetTop}px），已自动切换生效！");
            }
            catch (Exception ex)
            {
                return new CustomFontPresetResult(false, string.Empty, string.Empty, 0, 0, $"生成自定义字体预设失败：{ex.Message}");
            }
        }

        private static string ResolveCleanBasePreset(string imagesRootDir, string selectedPresetName)
        {
            if (string.IsNullOrWhiteSpace(selectedPresetName))
                return "2160p_HSF";

            // If user already switched to a generated *_HMF_zhCN / *_HLF_zhCN preset, resolve back to its clean base preset
            if (selectedPresetName.EndsWith("_zhCN", StringComparison.OrdinalIgnoreCase))
            {
                string[] candidates =
                [
                    selectedPresetName.Replace("_HMF_zhCN", "_HSF", StringComparison.OrdinalIgnoreCase)
                                      .Replace("_HLF_zhCN", "_HSF", StringComparison.OrdinalIgnoreCase)
                                      .Replace("_SMF_zhCN", "_SSF", StringComparison.OrdinalIgnoreCase)
                                      .Replace("_SLF_zhCN", "_SSF", StringComparison.OrdinalIgnoreCase),
                    selectedPresetName.Replace("_zhCN", string.Empty, StringComparison.OrdinalIgnoreCase)
                ];
                foreach (string c in candidates)
                {
                    if (!string.Equals(c, selectedPresetName, StringComparison.OrdinalIgnoreCase) &&
                        Directory.Exists(Path.Combine(imagesRootDir, c)))
                    {
                        return c;
                    }
                }
            }
            return selectedPresetName;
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
    }
}
