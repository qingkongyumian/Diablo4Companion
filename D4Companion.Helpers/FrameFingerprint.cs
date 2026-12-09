using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace D4Companion.Helpers
{
    /// <summary>
    /// Compact perceptual fingerprint (64-bit dHash + 16x16 luminance sample grid)
    /// for fast tooltip/ROI deduplication before running template matching or OCR.
    /// </summary>
    public sealed class FrameFingerprint
    {
        private const int DHashWidth = 9;
        private const int DHashHeight = 8;
        private const int SampleGridSize = 16;

        public ulong DHash { get; }
        public byte[] SampleGrid { get; }
        public int Width { get; }
        public int Height { get; }

        public FrameFingerprint(ulong dHash, byte[] sampleGrid, int width, int height)
        {
            DHash = dHash;
            SampleGrid = sampleGrid ?? throw new ArgumentNullException(nameof(sampleGrid));
            Width = width;
            Height = height;
        }

        public static int ComputeHammingDistance(ulong a, ulong b)
        {
            return BitOperations.PopCount(a ^ b);
        }

        public static double ComputeMeanAbsoluteDiff(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
        {
            if (a.Length == 0 || a.Length != b.Length)
            {
                return double.MaxValue;
            }

            long sum = 0;
            for (int i = 0; i < a.Length; i++)
            {
                sum += Math.Abs(a[i] - b[i]);
            }

            return (double)sum / a.Length;
        }

        public bool IsSimilarTo(
            FrameFingerprint? other,
            int maxHammingDistance = 3,
            double maxMeanAbsDiff = 2.5,
            int maxSizeDelta = 2)
        {
            if (other == null)
            {
                return false;
            }

            if (Math.Abs(Width - other.Width) > maxSizeDelta ||
                Math.Abs(Height - other.Height) > maxSizeDelta)
            {
                return false;
            }

            if (ComputeHammingDistance(DHash, other.DHash) > maxHammingDistance)
            {
                return false;
            }

            return ComputeMeanAbsoluteDiff(SampleGrid, other.SampleGrid) <= maxMeanAbsDiff;
        }

        /// <summary>
        /// Computes a fingerprint from a packed BGR24 or BGRA32 byte buffer.
        /// </summary>
        public static FrameFingerprint? ComputeFromPixelBuffer(
            ReadOnlySpan<byte> buffer,
            int stride,
            int bytesPerPixel,
            int imageWidth,
            int imageHeight,
            Rectangle roi)
        {
            if (bytesPerPixel < 3 || imageWidth <= 0 || imageHeight <= 0 || stride <= 0)
            {
                return null;
            }

            var clamped = Rectangle.Intersect(new Rectangle(0, 0, imageWidth, imageHeight), roi);
            if (clamped.Width < 2 || clamped.Height < 2)
            {
                return null;
            }

            int requiredBytes = (clamped.Bottom - 1) * stride + clamped.Right * bytesPerPixel;
            if (buffer.Length < requiredBytes)
            {
                return null;
            }

            // 1. 9x8 grayscale grid for 64-bit horizontal difference hash (dHash)
            Span<byte> dHashGrid = stackalloc byte[DHashWidth * DHashHeight];
            for (int gy = 0; gy < DHashHeight; gy++)
            {
                int sy = clamped.Y + ((gy * clamped.Height) / DHashHeight);
                int rowOffset = sy * stride;
                for (int gx = 0; gx < DHashWidth; gx++)
                {
                    int sx = clamped.X + ((gx * clamped.Width) / DHashWidth);
                    int idx = rowOffset + (sx * bytesPerPixel);
                    byte b = buffer[idx];
                    byte g = buffer[idx + 1];
                    byte r = buffer[idx + 2];
                    dHashGrid[gy * DHashWidth + gx] = (byte)((r * 77 + g * 150 + b * 29) >> 8);
                }
            }

            ulong hash = 0;
            int bit = 0;
            for (int gy = 0; gy < DHashHeight; gy++)
            {
                int row = gy * DHashWidth;
                for (int gx = 0; gx < DHashWidth - 1; gx++)
                {
                    if (dHashGrid[row + gx] > dHashGrid[row + gx + 1])
                    {
                        hash |= 1UL << bit;
                    }
                    bit++;
                }
            }

            // 2. 16x16 fine luminance sample grid to detect small text/number changes
            var sampleGrid = new byte[SampleGridSize * SampleGridSize];
            for (int gy = 0; gy < SampleGridSize; gy++)
            {
                int sy = clamped.Y + (((gy * 2 + 1) * clamped.Height) / (SampleGridSize * 2));
                if (sy >= clamped.Bottom) sy = clamped.Bottom - 1;
                int rowOffset = sy * stride;
                for (int gx = 0; gx < SampleGridSize; gx++)
                {
                    int sx = clamped.X + (((gx * 2 + 1) * clamped.Width) / (SampleGridSize * 2));
                    if (sx >= clamped.Right) sx = clamped.Right - 1;
                    int idx = rowOffset + (sx * bytesPerPixel);
                    byte b = buffer[idx];
                    byte g = buffer[idx + 1];
                    byte r = buffer[idx + 2];
                    sampleGrid[gy * SampleGridSize + gx] = (byte)((r * 77 + g * 150 + b * 29) >> 8);
                }
            }

            return new FrameFingerprint(hash, sampleGrid, clamped.Width, clamped.Height);
        }

        /// <summary>
        /// Computes a fingerprint directly from a System.Drawing.Bitmap using LockBits.
        /// </summary>
        public static FrameFingerprint? ComputeFromBitmap(Bitmap? bitmap, Rectangle roi)
        {
            if (bitmap == null || bitmap.Width < 2 || bitmap.Height < 2)
            {
                return null;
            }

            var clamped = Rectangle.Intersect(new Rectangle(0, 0, bitmap.Width, bitmap.Height), roi);
            if (clamped.Width < 2 || clamped.Height < 2)
            {
                return null;
            }

            int bytesPerPixel = bitmap.PixelFormat switch
            {
                PixelFormat.Format24bppRgb => 3,
                PixelFormat.Format32bppRgb => 4,
                PixelFormat.Format32bppArgb => 4,
                PixelFormat.Format32bppPArgb => 4,
                _ => 0
            };

            if (bytesPerPixel == 0)
            {
                return null;
            }

            BitmapData? data = null;
            try
            {
                data = bitmap.LockBits(clamped, ImageLockMode.ReadOnly, bitmap.PixelFormat);
                int strideAbs = Math.Abs(data.Stride);
                // Zero-LOH row-by-row sampling: only copy the <=24 distinct scanlines needed instead of
                // allocating a 5–33 MB full-ROI byte[] buffer on every 4K frame.
                byte[] rowBuf = new byte[strideAbs];

                var dHashGrid = new byte[DHashWidth * DHashHeight];
                for (int gy = 0; gy < DHashHeight; gy++)
                {
                    int sy = (((gy * 2 + 1) * clamped.Height) / (DHashHeight * 2));
                    if (sy >= clamped.Height) sy = clamped.Height - 1;
                    IntPtr rowPtr = IntPtr.Add(data.Scan0, sy * data.Stride);
                    Marshal.Copy(rowPtr, rowBuf, 0, strideAbs);
                    for (int gx = 0; gx < DHashWidth; gx++)
                    {
                        int sx = (((gx * 2 + 1) * clamped.Width) / (DHashWidth * 2));
                        if (sx >= clamped.Width) sx = clamped.Width - 1;
                        int idx = sx * bytesPerPixel;
                        byte b = rowBuf[idx];
                        byte g = rowBuf[idx + 1];
                        byte r = rowBuf[idx + 2];
                        dHashGrid[gy * DHashWidth + gx] = (byte)((r * 77 + g * 150 + b * 29) >> 8);
                    }
                }

                ulong hash = 0;
                int bit = 0;
                for (int gy = 0; gy < DHashHeight; gy++)
                {
                    int row = gy * DHashWidth;
                    for (int gx = 0; gx < DHashWidth - 1; gx++)
                    {
                        if (dHashGrid[row + gx] > dHashGrid[row + gx + 1])
                        {
                            hash |= 1UL << bit;
                        }
                        bit++;
                    }
                }

                var sampleGrid = new byte[SampleGridSize * SampleGridSize];
                for (int gy = 0; gy < SampleGridSize; gy++)
                {
                    int sy = (((gy * 2 + 1) * clamped.Height) / (SampleGridSize * 2));
                    if (sy >= clamped.Height) sy = clamped.Height - 1;
                    IntPtr rowPtr = IntPtr.Add(data.Scan0, sy * data.Stride);
                    Marshal.Copy(rowPtr, rowBuf, 0, strideAbs);
                    for (int gx = 0; gx < SampleGridSize; gx++)
                    {
                        int sx = (((gx * 2 + 1) * clamped.Width) / (SampleGridSize * 2));
                        if (sx >= clamped.Width) sx = clamped.Width - 1;
                        int idx = sx * bytesPerPixel;
                        byte b = rowBuf[idx];
                        byte g = rowBuf[idx + 1];
                        byte r = rowBuf[idx + 2];
                        sampleGrid[gy * SampleGridSize + gx] = (byte)((r * 77 + g * 150 + b * 29) >> 8);
                    }
                }

                return new FrameFingerprint(hash, sampleGrid, clamped.Width, clamped.Height);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (data != null)
                {
                    bitmap.UnlockBits(data);
                }
            }
        }
    }
}
