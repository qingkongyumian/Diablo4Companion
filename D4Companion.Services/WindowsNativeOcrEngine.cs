using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace D4Companion.Services
{
    /// <summary>
    /// Windows 10/11 built-in WinRT OCR engine (0 MB extra binary footprint, ~15-30ms/tooltip).
    /// Supports Simplified Chinese (zh-Hans-CN) and English natively on Windows PCs with language packs installed.
    /// </summary>
    public sealed class WindowsNativeOcrEngine
    {
        private readonly ILogger? _logger;
        private readonly object _lock = new();
        private string _activeTag = string.Empty;
        private OcrEngine? _engine;

        public WindowsNativeOcrEngine(ILogger? logger = null)
        {
            _logger = logger;
        }

        public bool IsAvailable(string affixLanguage)
        {
            return GetOrCreateEngine(affixLanguage) != null;
        }

        public string RecognizeText(Image image, string affixLanguage, bool preserveNewLines, bool filterRightAligned = false)
        {
            if (image == null) return string.Empty;
            var engine = GetOrCreateEngine(affixLanguage);
            if (engine == null) return string.Empty;

            try
            {
                // Run WinRT async work on a thread-pool thread so WPF UI/dispatcher threads never deadlock
                return Task.Run(() => RecognizeInternalAsync(image, engine, preserveNewLines, filterRightAligned))
                    .GetAwaiter()
                    .GetResult();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "WindowsNativeOcrEngine failed on frame.");
                return string.Empty;
            }
        }

        private OcrEngine? GetOrCreateEngine(string affixLanguage)
        {
            string tag = MapLanguageTag(affixLanguage);
            lock (_lock)
            {
                if (_engine != null && string.Equals(_activeTag, tag, StringComparison.OrdinalIgnoreCase))
                    return _engine;

                OcrEngine? created = null;
                try
                {
                    var lang = new Language(tag);
                    if (OcrEngine.IsLanguageSupported(lang))
                    {
                        created = OcrEngine.TryCreateFromLanguage(lang);
                    }
                    else if (!tag.StartsWith("zh", StringComparison.OrdinalIgnoreCase) &&
                             !tag.StartsWith("ja", StringComparison.OrdinalIgnoreCase) &&
                             !tag.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
                    {
                        // Never feed CJK images into an English fallback engine (it emits Latin gibberish and blocks Tesseract chi_sim fallback)
                        created = OcrEngine.TryCreateFromUserProfileLanguages();
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "WindowsNativeOcrEngine could not initialize language {Tag}", tag);
                }

                _activeTag = tag;
                _engine = created;
                return _engine;
            }
        }

        private static async Task<string> RecognizeInternalAsync(
            Image image,
            OcrEngine engine,
            bool preserveNewLines,
            bool filterRightAligned)
        {
            using var ms = new MemoryStream();
            image.Save(ms, ImageFormat.Png);
            byte[] pngBytes = ms.ToArray();

            using var ras = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(ras.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(pngBytes);
                await writer.StoreAsync().AsTask().ConfigureAwait(false);
                await writer.FlushAsync().AsTask().ConfigureAwait(false);
                writer.DetachStream();
            }

            ras.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(ras).AsTask().ConfigureAwait(false);
            using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied).AsTask().ConfigureAwait(false);

            var ocrResult = await engine.RecognizeAsync(softwareBitmap).AsTask().ConfigureAwait(false);
            if (ocrResult == null || ocrResult.Lines.Count == 0)
                return string.Empty;

            var lineItems = new List<(string Text, double MinX)>();
            foreach (var line in ocrResult.Lines)
            {
                double minX = line.Words.Count > 0 ? line.Words.Min(w => w.BoundingRect.X) : 0;
                string cleaned = OcrTextNormalizer.NormalizeRawLine(line.Text);
                if (!string.IsNullOrWhiteSpace(cleaned))
                    lineItems.Add((cleaned, minX));
            }

            if (filterRightAligned && lineItems.Count > 0)
            {
                double startX = lineItems[0].MinX;
                lineItems.RemoveAll(l => l.MinX > startX + 20);
            }

            return string.Join(preserveNewLines ? "\n" : " ", lineItems.Select(l => l.Text));
        }

        private static string MapLanguageTag(string affixLanguage) => affixLanguage switch
        {
            "zhCN" => "zh-Hans-CN",
            "zhTW" => "zh-Hant-TW",
            "jaJP" => "ja-JP",
            "koKR" => "ko-KR",
            "deDE" => "de-DE",
            "frFR" => "fr-FR",
            "esES" or "esMX" => "es-ES",
            "ruRU" => "ru-RU",
            _ => "en-US"
        };
    }
}
