using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace D4Companion.Services
{
    /// <summary>
    /// Native C++ RapidOCRLite (v5.x C ABI) + PP-OCRv6 CPU inference engine.
    /// Runs completely offline on CPU with zero GPU contention against Diablo IV.
    /// </summary>
    public sealed unsafe class RapidOcrLiteEngine : IDisposable
    {
        private const string NativeDllName = "rapidocrlite";
        private const string DetModelFileName = "PP-OCRv6_det_tiny.onnx";
        private const string RecModelFileName = "PP-OCRv6_rec_tiny.onnx";
        private const string DictFileName = "ppocrv6_tiny_dict.txt";

        private const int RPOCR_OK = 0;
        private const int RPOCR_BACKEND_CPU = 0;
        private const int RPOCR_MODEL_PPOCR = 1;
        private const int RPOCR_TASK_DET = 1;
        private const int RPOCR_TASK_REC = 2;

        public readonly record struct OcrLineBox(string Text, float Confidence, Rectangle Bounds);

        public static RapidOcrLiteEngine Shared { get; } = new();

        private readonly ILogger? _logger;
        private readonly string _modelsDir;
        private readonly Dictionary<(int Width, int Height, bool PreserveNewLines, bool AllowDetFallback, string Digest), string> _textCache = new();
        private readonly Queue<(int Width, int Height, bool PreserveNewLines, bool AllowDetFallback, string Digest)> _cacheOrder = new();
        private readonly Dictionary<(int Width, int Height, int MinConfKey, string Digest), IReadOnlyList<OcrLineBox>> _linesCache = new();
        private readonly Queue<(int Width, int Height, int MinConfKey, string Digest)> _linesCacheOrder = new();
        private readonly object _initLock = new();
        private readonly object _runLock = new();
        private volatile IntPtr _handle;
        private volatile bool _initAttempted;
        private bool _disposed;

        public string ModelsDirectory => _modelsDir;

        public bool IsModelPresent =>
            ResolveModelPaths(out _, out _, out _);

        public RapidOcrLiteEngine(ILogger? logger = null, string? modelsDirectory = null)
        {
            _logger = logger;
            _modelsDir = string.IsNullOrWhiteSpace(modelsDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "Data", "OcrModels")
                : modelsDirectory;
        }

        public bool EnsureInitialized()
        {
            if (_disposed) return false;
            if (_handle != IntPtr.Zero) return true;
            if (_initAttempted) return false;

            lock (_initLock)
            {
                if (_disposed) return false;
                if (_handle != IntPtr.Zero) return true;
                if (_initAttempted) return false;

                try
                {
                    if (!ResolveModelPaths(out string detPath, out string recPath, out string dictPath))
                    {
                        _logger?.LogWarning(
                            "RapidOcrLiteEngine models not found under {ModelsDir} (expected {Det}, {Rec}, {Dict}).",
                            _modelsDir, DetModelFileName, RecModelFileName, DictFileName);
                        return false;
                    }

                    var opts = new RpocrOptions();
                    rpocr_options_init_ex(ref opts, (nuint)sizeof(RpocrOptions));
                    opts.backend = RPOCR_BACKEND_CPU;
                    opts.model_type = RPOCR_MODEL_PPOCR;
                    opts.use_cls = 0;
                    opts.cls_model = IntPtr.Zero;
                    opts.rec_fast_mode = 1;
                    opts.rec_batch_size = 8;
                    opts.rec_parallelism = Math.Clamp(Environment.ProcessorCount / 4, 2, 4);
                    opts.det_limit_side_len = 640;
                    opts.det_box_threshold = 0.45f;

                    IntPtr handle = rpocr_create(detPath, recPath, dictPath, ref opts);
                    if (handle == IntPtr.Zero)
                    {
                        _logger?.LogWarning("RapidOcrLiteEngine rpocr_create failed: {Error}", GetLastError());
                        return false;
                    }

                    _handle = handle;

                    rpocr_query_cpu_info(out var cpuInfo);
                    string isa = Marshal.PtrToStringUTF8((IntPtr)cpuInfo.active_isa) ?? "unknown";
                    _logger?.LogInformation(
                        "RapidOcrLiteEngine initialized (PP-OCRv6, isa={Isa}, threads={Threads}, recParallelism={RecParallelism}) from {Dir}",
                        isa, cpuInfo.threads, opts.rec_parallelism, Path.GetDirectoryName(detPath));
                    return true;
                }
                catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or ExternalException)
                {
                    _logger?.LogWarning(ex, "RapidOcrLiteEngine failed to load native library '{Dll}'.", NativeDllName);
                    return false;
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "RapidOcrLiteEngine failed to initialize.");
                    return false;
                }
                finally
                {
                    // Set AFTER _handle assignment so concurrent callers never observe
                    // (_initAttempted == true && _handle == IntPtr.Zero) while initializing.
                    _initAttempted = true;
                }
            }
        }

        public void ClearCache()
        {
            lock (_textCache)
            {
                _textCache.Clear();
                _cacheOrder.Clear();
            }
            lock (_linesCache)
            {
                _linesCache.Clear();
                _linesCacheOrder.Clear();
            }
        }

        public string RecognizeText(Image image, bool preserveNewLines) =>
            RecognizeText(image, preserveNewLines, allowDetFallback: true);

        public string RecognizeLineOnly(Image image) =>
            RecognizeText(image, preserveNewLines: false, allowDetFallback: false);

        private string RecognizeText(Image image, bool preserveNewLines, bool allowDetFallback)
        {
            if (image == null || _disposed || !EnsureInitialized() || _handle == IntPtr.Zero)
                return string.Empty;

            try
            {
                byte[] rgb = ToPackedRgb(image, out int w, out int h);
                if (w < 2 || h < 2)
                    return string.Empty;

                var key = (w, h, preserveNewLines, allowDetFallback, Convert.ToHexString(SHA256.HashData(rgb)));
                lock (_textCache)
                {
                    if (_textCache.TryGetValue(key, out string? cached))
                        return cached;
                }

                string resultText = string.Empty;

                // Fast rec-only path for cropped single-line images (skips det & cls completely)
                if (!preserveNewLines && (!allowDetFallback || (h <= 110 && w >= h * 1.5)))
                {
                    if (TryRecognizeSingleLineRecOnly(rgb, w, h, out string recText, out float recConf)
                        && recConf >= (allowDetFallback ? 0.45f : 0.30f)
                        && !string.IsNullOrWhiteSpace(recText))
                    {
                        resultText = recText;
                    }
                }

                if (allowDetFallback && string.IsNullOrEmpty(resultText))
                {
                    var lines = RecognizeLinesFromRgb(rgb, w, h, minConfidence: 0.35f);
                    if (lines.Count > 0)
                    {
                        resultText = string.Join(preserveNewLines ? "\n" : " ", lines.Select(l => l.Text));
                    }
                }

                lock (_textCache)
                {
                    if (!_textCache.ContainsKey(key))
                    {
                        if (_textCache.Count >= 256 && _cacheOrder.Count > 0)
                        {
                            var oldest = _cacheOrder.Dequeue();
                            _textCache.Remove(oldest);
                        }
                        _textCache[key] = resultText;
                        _cacheOrder.Enqueue(key);
                    }
                }

                return resultText;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "RapidOcrLiteEngine RecognizeText failed.");
                return string.Empty;
            }
        }

        public IReadOnlyList<OcrLineBox> RecognizeLines(Image image, float minConfidence = 0.35f)
        {
            if (image == null || _disposed || !EnsureInitialized() || _handle == IntPtr.Zero)
                return Array.Empty<OcrLineBox>();

            try
            {
                byte[] rgb = ToPackedRgb(image, out int w, out int h);
                if (w < 4 || h < 4)
                    return Array.Empty<OcrLineBox>();

                int confKey = (int)Math.Round(minConfidence * 1000f);
                var key = (w, h, confKey, Convert.ToHexString(SHA256.HashData(rgb)));
                lock (_linesCache)
                {
                    if (_linesCache.TryGetValue(key, out var cached))
                        return cached;
                }

                var result = RecognizeLinesFromRgb(rgb, w, h, minConfidence);
                lock (_linesCache)
                {
                    if (!_linesCache.ContainsKey(key))
                    {
                        if (_linesCache.Count >= 128 && _linesCacheOrder.Count > 0)
                        {
                            var oldest = _linesCacheOrder.Dequeue();
                            _linesCache.Remove(oldest);
                        }
                        _linesCache[key] = result;
                        _linesCacheOrder.Enqueue(key);
                    }
                }
                return result;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "RapidOcrLiteEngine RecognizeLines failed.");
                return Array.Empty<OcrLineBox>();
            }
        }

        private bool TryRecognizeSingleLineRecOnly(byte[] rgb, int width, int height, out string text, out float confidence)
        {
            text = string.Empty;
            confidence = 0f;

            byte[] cropped = TrimHorizontalPadding(rgb, width, height, out int cropW, out int cropH);
            var boxes = RunNative(cropped, cropW, cropH, RPOCR_TASK_REC);
            if (boxes.Count == 0)
                return false;

            text = OcrTextNormalizer.NormalizeRawLine(boxes[0].Text);
            confidence = boxes[0].Confidence;
            return !string.IsNullOrWhiteSpace(text);
        }

        private IReadOnlyList<OcrLineBox> RecognizeLinesFromRgb(byte[] rgb, int width, int height, float minConfidence)
        {
            var rawBoxes = RunNative(rgb, width, height, RPOCR_TASK_DET | RPOCR_TASK_REC);
            if (rawBoxes.Count == 0)
                return Array.Empty<OcrLineBox>();

            var filtered = new List<OcrLineBox>(rawBoxes.Count);
            foreach (var box in rawBoxes)
            {
                if (box.Confidence < minConfidence)
                    continue;

                string norm = OcrTextNormalizer.NormalizeRawLine(box.Text);
                if (string.IsNullOrWhiteSpace(norm))
                    continue;

                filtered.Add(box with { Text = norm });
            }

            if (filtered.Count == 0)
                return Array.Empty<OcrLineBox>();

            return MergeVisualLines(filtered);
        }

        private List<OcrLineBox> RunNative(byte[] rgb, int width, int height, int tasks)
        {
            var output = new List<OcrLineBox>();
            if (_handle == IntPtr.Zero || rgb.Length < width * height * 3)
                return output;

            lock (_runLock)
            {
                if (_disposed || _handle == IntPtr.Zero)
                    return output;

                fixed (byte* rgbPtr = rgb)
                {
                    var img = new RpocrImage
                    {
                        width = width,
                        height = height,
                        rgb = (IntPtr)rgbPtr
                    };

                    RpocrResult res = default;
                    try
                    {
                        int status = rpocr_run(_handle, ref img, tasks, out res);
                        if (status != RPOCR_OK)
                        {
                            _logger?.LogWarning("RapidOcrLiteEngine rpocr_run failed ({Status}): {Error}", status, GetLastError());
                            return output;
                        }

                        int count = checked((int)res.count);
                        if (count <= 0 || res.items == IntPtr.Zero)
                            return output;

                        var items = (RpocrTextBox*)res.items;
                        output.Capacity = count;
                        for (int i = 0; i < count; i++)
                        {
                            ref readonly RpocrTextBox tb = ref items[i];
                            string text = tb.text != IntPtr.Zero
                                ? (Marshal.PtrToStringUTF8(tb.text) ?? string.Empty)
                                : string.Empty;

                            int bx = Math.Clamp(tb.bbox_x, 0, Math.Max(0, width - 1));
                            int by = Math.Clamp(tb.bbox_y, 0, Math.Max(0, height - 1));
                            int bw = Math.Clamp(tb.bbox_w, 1, Math.Max(1, width - bx));
                            int bh = Math.Clamp(tb.bbox_h, 1, Math.Max(1, height - by));
                            output.Add(new OcrLineBox(text, tb.confidence, new Rectangle(bx, by, bw, bh)));
                        }
                    }
                    finally
                    {
                        rpocr_result_free(ref res);
                    }
                }
            }

            return output;
        }

        private static List<OcrLineBox> MergeVisualLines(List<OcrLineBox> boxes)
        {
            boxes.Sort((a, b) =>
            {
                double ay = a.Bounds.Y + a.Bounds.Height * 0.5;
                double by = b.Bounds.Y + b.Bounds.Height * 0.5;
                int cmp = ay.CompareTo(by);
                return cmp != 0 ? cmp : a.Bounds.X.CompareTo(b.Bounds.X);
            });

            var rows = new List<List<OcrLineBox>>();
            foreach (var box in boxes)
            {
                double boxCenterY = box.Bounds.Y + box.Bounds.Height * 0.5;
                List<OcrLineBox>? targetRow = null;

                for (int i = rows.Count - 1; i >= 0; i--)
                {
                    var row = rows[i];
                    var anchor = row[0];
                    double anchorCenterY = anchor.Bounds.Y + anchor.Bounds.Height * 0.5;
                    double tol = Math.Max(6.0, Math.Min(anchor.Bounds.Height, box.Bounds.Height) * 0.55);
                    if (Math.Abs(boxCenterY - anchorCenterY) <= tol)
                    {
                        targetRow = row;
                        break;
                    }
                }

                if (targetRow == null)
                {
                    rows.Add(new List<OcrLineBox> { box });
                }
                else
                {
                    targetRow.Add(box);
                }
            }

            var merged = new List<OcrLineBox>(rows.Count);
            foreach (var row in rows)
            {
                row.Sort((a, b) => a.Bounds.X.CompareTo(b.Bounds.X));
                if (row.Count == 1)
                {
                    merged.Add(row[0]);
                    continue;
                }

                string joined = OcrTextNormalizer.NormalizeRawLine(string.Join(" ", row.Select(b => b.Text)));
                float minConf = row.Min(b => b.Confidence);
                int left = row.Min(b => b.Bounds.Left);
                int top = row.Min(b => b.Bounds.Top);
                int right = row.Max(b => b.Bounds.Right);
                int bottom = row.Max(b => b.Bounds.Bottom);
                merged.Add(new OcrLineBox(joined, minConf, Rectangle.FromLTRB(left, top, right, bottom)));
            }

            merged.Sort((a, b) => a.Bounds.Y.CompareTo(b.Bounds.Y));
            return merged;
        }

        private static byte[] TrimHorizontalPadding(byte[] rgb, int width, int height, out int cropWidth, out int cropHeight)
        {
            cropWidth = width;
            cropHeight = height;
            if (width < 48 || height < 8)
                return rgb;

            // Sample background color from 4 inner-corner pixels
            int xL = Math.Min(2, width - 1);
            int xR = Math.Max(0, width - 3);
            int yT = Math.Min(2, height - 1);
            int yB = Math.Max(0, height - 3);
            int oTL = (yT * width + xL) * 3;
            int oTR = (yT * width + xR) * 3;
            int oBL = (yB * width + xL) * 3;
            int oBR = (yB * width + xR) * 3;
            int bgR = (rgb[oTL] + rgb[oTR] + rgb[oBL] + rgb[oBR]) / 4;
            int bgG = (rgb[oTL + 1] + rgb[oTR + 1] + rgb[oBL + 1] + rgb[oBR + 1]) / 4;
            int bgB = (rgb[oTL + 2] + rgb[oTR + 2] + rgb[oBL + 2] + rgb[oBR + 2]) / 4;

            bool IsForegroundColumn(int x)
            {
                for (int y = 0; y < height; y++)
                {
                    int off = (y * width + x) * 3;
                    int diff = Math.Abs(rgb[off] - bgR) + Math.Abs(rgb[off + 1] - bgG) + Math.Abs(rgb[off + 2] - bgB);
                    if (diff > 48)
                        return true;
                }
                return false;
            }

            int left = 0;
            while (left < width && !IsForegroundColumn(left))
                left++;

            if (left >= width)
                return rgb;

            int right = width - 1;
            while (right > left && !IsForegroundColumn(right))
                right--;

            int x0 = Math.Max(0, left - 6);
            int x1 = Math.Min(width - 1, right + 6);
            int trimmedW = x1 - x0 + 1;
            if (trimmedW < 32 || trimmedW >= width - 16)
                return rgb;

            var cropped = new byte[trimmedW * height * 3];
            int rowBytes = trimmedW * 3;
            for (int y = 0; y < height; y++)
            {
                Buffer.BlockCopy(rgb, (y * width + x0) * 3, cropped, y * rowBytes, rowBytes);
            }

            cropWidth = trimmedW;
            cropHeight = height;
            return cropped;
        }

        private static byte[] ToPackedRgb(Image source, out int width, out int height)
        {
            width = source.Width;
            height = source.Height;
            if (width <= 0 || height <= 0)
                return Array.Empty<byte>();

            Bitmap? owned = null;
            Bitmap bmp;
            if (source is Bitmap srcBmp && srcBmp.PixelFormat == PixelFormat.Format24bppRgb)
            {
                bmp = srcBmp;
            }
            else
            {
                owned = new Bitmap(width, height, PixelFormat.Format24bppRgb);
                using var g = Graphics.FromImage(owned);
                g.DrawImage(source, 0, 0, width, height);
                bmp = owned;
            }

            try
            {
                var data = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    byte[] rgb = new byte[width * height * 3];
                    byte* basePtr = (byte*)data.Scan0;
                    int stride = data.Stride;

                    fixed (byte* dstBase = rgb)
                    {
                        for (int y = 0; y < height; y++)
                        {
                            byte* srcRow = basePtr + y * stride;
                            byte* dstRow = dstBase + y * width * 3;
                            for (int x = 0; x < width; x++)
                            {
                                int s = x * 3;
                                dstRow[s] = srcRow[s + 2];     // R
                                dstRow[s + 1] = srcRow[s + 1]; // G
                                dstRow[s + 2] = srcRow[s];     // B
                            }
                        }
                    }

                    return rgb;
                }
                finally
                {
                    bmp.UnlockBits(data);
                }
            }
            finally
            {
                owned?.Dispose();
            }
        }

        private bool ResolveModelPaths(out string detPath, out string recPath, out string dictPath)
        {
            string[] candidateDirs =
            {
                _modelsDir,
                Path.Combine("Data", "OcrModels")
            };

            foreach (string dir in candidateDirs)
            {
                detPath = Path.Combine(dir, DetModelFileName);
                recPath = Path.Combine(dir, RecModelFileName);
                dictPath = Path.Combine(dir, DictFileName);
                if (File.Exists(detPath) && File.Exists(recPath) && File.Exists(dictPath))
                    return true;
            }

            detPath = Path.Combine(_modelsDir, DetModelFileName);
            recPath = Path.Combine(_modelsDir, RecModelFileName);
            dictPath = Path.Combine(_modelsDir, DictFileName);
            return false;
        }

        private static string GetLastError()
        {
            IntPtr ptr = rpocr_last_error();
            return ptr == IntPtr.Zero ? string.Empty : (Marshal.PtrToStringUTF8(ptr) ?? string.Empty);
        }

        public void Dispose()
        {
            if (_disposed) return;
            lock (_runLock)
            {
                if (_disposed) return;
                _disposed = true;
                if (_handle != IntPtr.Zero)
                {
                    rpocr_destroy(_handle);
                    _handle = IntPtr.Zero;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RpocrOptions
        {
            public int struct_size;
            public int backend;
            public float det_threshold;
            public float det_box_threshold;
            public float det_unclip_ratio;
            public int det_limit_side_len;
            public int rec_height;
            public int rec_max_width;
            public int rec_batch_size;
            public int rec_batch_width_bucket;
            public int rec_parallelism;
            public int hybrid_graph_parallelism;
            public int det_batch_size;
            public int batch_preprocess_parallelism;
            public int image_batch_parallelism;
            public int det_limit_type;
            public float det_mean0;
            public float det_mean1;
            public float det_mean2;
            public float det_std0;
            public float det_std1;
            public float det_std2;
            public float rec_mean0;
            public float rec_mean1;
            public float rec_mean2;
            public float rec_std0;
            public float rec_std1;
            public float rec_std2;
            public int det_use_dilation;
            public int det_max_candidates;
            public int vulkan_device_index;
            public int rec_fast_mode;
            public int model_type;
            public int use_cls;
            public float cls_thresh;
            public int cls_batch_size;
            public int cls_height;
            public int cls_width;
            public int cls_crop_long_lines;
            public IntPtr cls_model;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RpocrImage
        {
            public int width;
            public int height;
            public IntPtr rgb;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RpocrPoint
        {
            public float x;
            public float y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RpocrTextBox
        {
            public IntPtr text;
            public float confidence;
            public int bbox_x;
            public int bbox_y;
            public int bbox_w;
            public int bbox_h;
            public RpocrPoint box0;
            public RpocrPoint box1;
            public RpocrPoint box2;
            public RpocrPoint box3;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RpocrResult
        {
            public IntPtr items;
            public nuint count;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RpocrCpuInfo
        {
            public int avx2_compiled;
            public int avx512_compiled;
            public int neon_compiled;
            public int avx2;
            public int avx512;
            public int neon;
            public int threads;
            public fixed byte active_isa[16];
        }

        [DllImport(NativeDllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern void rpocr_options_init_ex(ref RpocrOptions options, nuint size);

        [DllImport(NativeDllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr rpocr_create(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string detModel,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string recModel,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string dictionary,
            ref RpocrOptions options);

        [DllImport(NativeDllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern void rpocr_destroy(IntPtr ocr);

        [DllImport(NativeDllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern int rpocr_run(IntPtr ocr, ref RpocrImage image, int tasks, out RpocrResult result);

        [DllImport(NativeDllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern void rpocr_result_free(ref RpocrResult result);

        [DllImport(NativeDllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr rpocr_last_error();

        [DllImport(NativeDllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern void rpocr_query_cpu_info(out RpocrCpuInfo info);
    }
}
