using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace D4Companion.Services
{
    /// <summary>
    /// Local CPU PaddleOCR PP-OCRv5 ONNX recognition engine (zero cloud calls, zero GPU contention).
    /// Reads the official embedded character dictionary directly from the ONNX model metadata,
    /// slices multi-line Diablo IV tooltip crops via fast horizontal projection, and decodes via CTC.
    /// </summary>
    public sealed class PaddleOcrOnnxEngine : IDisposable
    {
        private const int TargetHeight = 48;
        private const int MaxWidth = 960;

        private readonly ILogger? _logger;
        private readonly string _modelPath;
        private readonly object _initLock = new();
        private volatile InferenceSession? _session;
        private string _inputName = "x";
        private string[] _dictionary = Array.Empty<string>();
        private volatile bool _initAttempted;
        private bool _disposed;

        public string ModelPath => _modelPath;

        public bool IsModelPresent => File.Exists(_modelPath);

        public PaddleOcrOnnxEngine(ILogger? logger = null, string? modelPath = null)
        {
            _logger = logger;
            _modelPath = string.IsNullOrWhiteSpace(modelPath)
                ? Path.Combine(AppContext.BaseDirectory, "Data", "OcrModels", "ch_PP-OCRv5_rec_mobile.onnx")
                : modelPath;
        }

        public bool EnsureInitialized()
        {
            if (_session != null) return true;
            if (_initAttempted) return false;

            lock (_initLock)
            {
                if (_session != null) return true;
                if (_initAttempted) return false;

                try
                {
                    string path = _modelPath;
                    if (!File.Exists(path))
                    {
                        string fallback = Path.Combine("Data", "OcrModels", "ch_PP-OCRv5_rec_mobile.onnx");
                        if (File.Exists(fallback)) path = fallback;
                        else
                        {
                            _logger?.LogWarning("PaddleOCR model not found at {ModelPath}", _modelPath);
                            return false;
                        }
                    }

                    using var opts = new SessionOptions
                    {
                        IntraOpNumThreads = 2,
                        InterOpNumThreads = 1,
                        GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
                    };
                    var session = new InferenceSession(path, opts);
                    _inputName = session.InputMetadata.Keys.FirstOrDefault() ?? "x";

                    // RapidOCR PP-OCRv5 ONNX embeds the full character list in CustomMetadataMap["character"]
                    if (session.ModelMetadata.CustomMetadataMap.TryGetValue("character", out string? rawDict)
                        && !string.IsNullOrEmpty(rawDict))
                    {
                        var chars = rawDict.Split('\n').Select(s => s.TrimEnd('\r')).ToList();
                        // CTC index 0 = blank, 1..N = dictionary characters, N+1 = space
                        var full = new List<string>(chars.Count + 2) { string.Empty };
                        full.AddRange(chars);
                        full.Add(" ");
                        _dictionary = full.ToArray();
                    }
                    else
                    {
                        _logger?.LogWarning("PaddleOcrOnnxEngine: ONNX model missing embedded 'character' metadata.");
                        session.Dispose();
                        return false;
                    }

                    _session = session;
                    _logger?.LogInformation("PaddleOcrOnnxEngine initialized ({Chars} chars) from {Path}", _dictionary.Length, path);
                    return true;
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "PaddleOcrOnnxEngine failed to initialize.");
                    return false;
                }
                finally
                {
                    // Set AFTER _session assignment so concurrent Parallel.For threads never observe
                    // (_initAttempted == true && _session == null) while loading is still in progress.
                    _initAttempted = true;
                }
            }
        }

        public string RecognizeText(Image image, bool preserveNewLines)
        {
            if (image == null || _disposed || !EnsureInitialized() || _session == null)
                return string.Empty;

            try
            {
                using var bmp = To24BppRgb(image);
                var lineRects = SliceTextLines(bmp);
                if (lineRects.Count == 0)
                    lineRects.Add(new Rectangle(0, 0, bmp.Width, bmp.Height));

                var lines = new List<string>(lineRects.Count);
                foreach (var rect in lineRects)
                {
                    if (rect.Width < 4 || rect.Height < 6)
                        continue;

                    using var lineBmp = CropAndResizeToHeight(bmp, rect, TargetHeight, MaxWidth);
                    string decoded = RunSingleLineInference(lineBmp);
                    decoded = OcrTextNormalizer.NormalizeRawLine(decoded);
                    if (!string.IsNullOrWhiteSpace(decoded))
                        lines.Add(decoded);
                }

                return string.Join(preserveNewLines ? "\n" : " ", lines);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "PaddleOcrOnnxEngine inference failed.");
                return string.Empty;
            }
        }

        private string RunSingleLineInference(Bitmap lineBmp)
        {
            if (_session == null) return string.Empty;

            int w = lineBmp.Width;
            int h = lineBmp.Height;
            var tensor = new DenseTensor<float>(new[] { 1, 3, h, w });

            var lockRect = new Rectangle(0, 0, w, h);
            var data = lineBmp.LockBits(lockRect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = Math.Abs(data.Stride);
                byte[] bytes = new byte[stride * h];
                Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);

                // PaddleOCR rec expects BGR float normalized to [-1, 1]: (v / 255.0 - 0.5) / 0.5
                for (int y = 0; y < h; y++)
                {
                    int rowOff = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int px = rowOff + x * 3;
                        tensor[0, 0, y, x] = (bytes[px] / 255f - 0.5f) / 0.5f;     // B
                        tensor[0, 1, y, x] = (bytes[px + 1] / 255f - 0.5f) / 0.5f; // G
                        tensor[0, 2, y, x] = (bytes[px + 2] / 255f - 0.5f) / 0.5f; // R
                    }
                }
            }
            finally
            {
                lineBmp.UnlockBits(data);
            }

            var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor(_inputName, tensor) };
            using var results = _session.Run(inputs);
            var output = results.First().AsTensor<float>();

            // Output shape: [1, timeSteps, numClasses]
            int timeSteps = output.Dimensions[1];
            int numClasses = output.Dimensions[2];
            int dictLen = _dictionary.Length;

            var sb = new StringBuilder(timeSteps);
            int prevIdx = 0;
            for (int t = 0; t < timeSteps; t++)
            {
                int bestIdx = 0;
                float bestVal = output[0, t, 0];
                for (int c = 1; c < numClasses; c++)
                {
                    float v = output[0, t, c];
                    if (v > bestVal)
                    {
                        bestVal = v;
                        bestIdx = c;
                    }
                }

                // CTC greedy decode: collapse repeats and skip blank (0)
                if (bestIdx != 0 && bestIdx != prevIdx && bestIdx < dictLen)
                {
                    sb.Append(_dictionary[bestIdx]);
                }
                prevIdx = bestIdx;
            }

            return sb.ToString();
        }

        /// <summary>
        /// Splits a tooltip image (dark text on white OR light text on dark) into horizontal text line bands.
        /// </summary>
        private static List<Rectangle> SliceTextLines(Bitmap bmp)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            var result = new List<Rectangle>();
            if (w < 4 || h < 8) return result;

            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            int[] rowActivity = new int[h];
            int[] rowMinX = new int[h];
            int[] rowMaxX = new int[h];
            Array.Fill(rowMinX, w);
            Array.Fill(rowMaxX, -1);

            try
            {
                int stride = Math.Abs(data.Stride);
                byte[] bytes = new byte[stride * h];
                Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);

                // Estimate background polarity from corner rows
                long sumBorder = 0;
                int borderCount = 0;
                for (int x = 0; x < w; x += 2)
                {
                    sumBorder += bytes[x * 3] + bytes[x * 3 + 1] + bytes[x * 3 + 2];
                    int bot = (h - 1) * stride + x * 3;
                    sumBorder += bytes[bot] + bytes[bot + 1] + bytes[bot + 2];
                    borderCount += 2;
                }
                double avgBg = borderCount > 0 ? sumBorder / (borderCount * 3.0) : 0;
                bool darkBg = avgBg < 128.0;

                for (int y = 0; y < h; y++)
                {
                    int rowOff = y * stride;
                    int active = 0;
                    for (int x = 0; x < w; x++)
                    {
                        int px = rowOff + x * 3;
                        int lum = (bytes[px] + bytes[px + 1] + bytes[px + 2]) / 3;
                        bool isFg = darkBg ? (lum - avgBg > 32) : (avgBg - lum > 32);
                        if (isFg)
                        {
                            active++;
                            if (x < rowMinX[y]) rowMinX[y] = x;
                            if (x > rowMaxX[y]) rowMaxX[y] = x;
                        }
                    }
                    rowActivity[y] = active;
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }

            void EmitBand(int startY, int endY)
            {
                int minX = w, maxX = -1;
                for (int y = startY; y <= endY; y++)
                {
                    if (rowMinX[y] < minX) minX = rowMinX[y];
                    if (rowMaxX[y] > maxX) maxX = rowMaxX[y];
                }
                if (maxX <= minX) return;

                int x0 = Math.Max(0, minX - 6);
                int x1 = Math.Min(w - 1, maxX + 6);
                int y0 = Math.Max(0, startY - 4);
                int y1 = Math.Min(h - 1, endY + 4);
                result.Add(new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1));
            }

            int minPixelsPerRow = Math.Max(2, w / 120);
            int start = -1;
            int gap = 0;
            for (int y = 0; y < h; y++)
            {
                if (rowActivity[y] >= minPixelsPerRow)
                {
                    if (start < 0) start = y;
                    gap = 0;
                }
                else if (start >= 0)
                {
                    gap++;
                    if (gap >= 3)
                    {
                        int end = y - gap;
                        if (end - start + 1 >= 7) EmitBand(start, end);
                        start = -1;
                        gap = 0;
                    }
                }
            }

            if (start >= 0 && h - start >= 7)
            {
                EmitBand(start, h - 1);
            }

            return result;
        }

        private static Bitmap To24BppRgb(Image source)
        {
            var bmp = new Bitmap(source.Width, source.Height, PixelFormat.Format24bppRgb);
            using var g = Graphics.FromImage(bmp);
            g.DrawImage(source, 0, 0, source.Width, source.Height);
            return bmp;
        }

        private static Bitmap CropAndResizeToHeight(Bitmap src, Rectangle rect, int targetH, int maxW)
        {
            double ratio = (double)rect.Width / Math.Max(1, rect.Height);
            int targetW = Math.Clamp((int)Math.Ceiling(targetH * ratio), 32, maxW);
            var dst = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb);
            using var g = Graphics.FromImage(dst);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, new Rectangle(0, 0, targetW, targetH), rect, GraphicsUnit.Pixel);
            return dst;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _session?.Dispose();
            _session = null;
        }
    }
}
