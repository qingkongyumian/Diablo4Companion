using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Messages;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Timers;

namespace D4Companion.Services
{
    public sealed record PerformanceSummary(
        bool IsRecording,
        int SampleCount,
        double CurrentCpuPercent,
        double AverageCpuPercent,
        double P95CpuPercent,
        double CurrentRamMb,
        double MaxRamMb,
        int OcrSampleCount,
        int OcrP50Ms,
        int OcrP95Ms,
        string CsvFilePath);

    /// <summary>
    /// Built-in in-app CPU, RAM, and OCR latency monitor.
    /// Samples Process.GetCurrentProcess() every 2 seconds and writes Logging/perf_ingame.csv
    /// so players never need to run external PowerShell scripts while farming.
    /// </summary>
    public sealed class PerformanceMonitorService : IDisposable
    {
        private readonly object _sync = new();
        private readonly System.Timers.Timer _timer;
        private readonly List<double> _cpuSamples = new();
        private readonly List<int> _ocrLatenciesMs = new();
        private readonly string _csvPath;
        private readonly int _processorCount = Math.Max(1, Environment.ProcessorCount);

        private TimeSpan? _prevCpuTime;
        private DateTimeOffset? _prevSampleTime;
        private double _currentCpu;
        private double _currentRamMb;
        private double _maxRamMb;
        private bool _isRecording;
        private bool _csvHeaderWritten;
        private bool _disposed;

        public string CsvFilePath => _csvPath;

        public bool IsRecording
        {
            get { lock (_sync) return _isRecording; }
        }

        public event EventHandler<PerformanceSummary>? Updated;

        public PerformanceMonitorService(string? csvFilePath = null)
        {
            _csvPath = string.IsNullOrWhiteSpace(csvFilePath)
                ? Path.Combine("Logging", "perf_ingame.csv")
                : csvFilePath;

            _timer = new System.Timers.Timer(2000) { AutoReset = true };
            _timer.Elapsed += (_, _) => SampleNow();

            WeakReferenceMessenger.Default.Register<TooltipDataReadyMessage>(this, OnTooltipReady);
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_isRecording) return;
                _isRecording = true;
                _prevCpuTime = null;
                _prevSampleTime = null;
            }
            _timer.Start();
            SampleNow();
        }

        public void Stop()
        {
            lock (_sync)
            {
                if (!_isRecording) return;
                _isRecording = false;
            }
            _timer.Stop();
            Updated?.Invoke(this, GetSummary());
        }

        public void Reset()
        {
            lock (_sync)
            {
                _cpuSamples.Clear();
                _ocrLatenciesMs.Clear();
                _currentCpu = 0;
                _maxRamMb = _currentRamMb;
                _prevCpuTime = null;
                _prevSampleTime = null;
                _csvHeaderWritten = false;
            }
            Updated?.Invoke(this, GetSummary());
        }

        public void RecordOcrLatencyMs(int totalMs)
        {
            if (totalMs <= 0) return;
            lock (_sync)
            {
                _ocrLatenciesMs.Add(totalMs);
                if (_ocrLatenciesMs.Count > 2000)
                    _ocrLatenciesMs.RemoveRange(0, 500);
            }
        }

        public void SampleNow()
        {
            PerformanceSummary summary;
            string? csvLine = null;
            bool writeHeader = false;

            try
            {
                using var proc = Process.GetCurrentProcess();
                var now = DateTimeOffset.Now;
                TimeSpan cpuTime = proc.TotalProcessorTime;
                double ramMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1);

                lock (_sync)
                {
                    _currentRamMb = ramMb;
                    if (ramMb > _maxRamMb) _maxRamMb = ramMb;

                    if (_prevCpuTime.HasValue && _prevSampleTime.HasValue)
                    {
                        double dt = (now - _prevSampleTime.Value).TotalSeconds;
                        if (dt > 0.05)
                        {
                            double deltaCpu = (cpuTime - _prevCpuTime.Value).TotalSeconds;
                            double pct = Math.Clamp(Math.Round((deltaCpu / (dt * _processorCount)) * 100.0, 2), 0, 100);
                            _currentCpu = pct;
                            if (_isRecording)
                            {
                                _cpuSamples.Add(pct);
                                if (_cpuSamples.Count > 5000)
                                    _cpuSamples.RemoveRange(0, 1000);

                                if (!_csvHeaderWritten)
                                {
                                    writeHeader = true;
                                    _csvHeaderWritten = true;
                                }
                                int p95Ocr = ComputePercentileInt(_ocrLatenciesMs, 0.95);
                                csvLine = string.Create(CultureInfo.InvariantCulture,
                                    $"{now:yyyy-MM-dd HH:mm:ss},{pct:F2},{ramMb:F1},{p95Ocr}");
                            }
                        }
                    }

                    _prevCpuTime = cpuTime;
                    _prevSampleTime = now;
                    summary = BuildSummaryLocked();
                }

                if (csvLine != null)
                {
                    AppendCsv(writeHeader, csvLine);
                }

                Updated?.Invoke(this, summary);
            }
            catch
            {
                // Keep background monitor resilient
            }
        }

        public PerformanceSummary GetSummary()
        {
            lock (_sync) return BuildSummaryLocked();
        }

        public IReadOnlyList<double> GetRecentCpuSamples(int maxCount = 60)
        {
            if (maxCount <= 0) return Array.Empty<double>();
            lock (_sync)
            {
                if (_cpuSamples.Count == 0) return Array.Empty<double>();
                int skip = Math.Max(0, _cpuSamples.Count - maxCount);
                return _cpuSamples.Skip(skip).ToArray();
            }
        }

        public IReadOnlyList<int> GetRecentOcrLatencies(int maxCount = 60)
        {
            if (maxCount <= 0) return Array.Empty<int>();
            lock (_sync)
            {
                if (_ocrLatenciesMs.Count == 0) return Array.Empty<int>();
                int skip = Math.Max(0, _ocrLatenciesMs.Count - maxCount);
                return _ocrLatenciesMs.Skip(skip).ToArray();
            }
        }

        private PerformanceSummary BuildSummaryLocked()
        {
            double avgCpu = _cpuSamples.Count > 0 ? Math.Round(_cpuSamples.Average(), 2) : 0;
            double p95Cpu = ComputePercentileDouble(_cpuSamples, 0.95);
            int p50Ocr = ComputePercentileInt(_ocrLatenciesMs, 0.50);
            int p95Ocr = ComputePercentileInt(_ocrLatenciesMs, 0.95);

            return new PerformanceSummary(
                _isRecording,
                _cpuSamples.Count,
                _currentCpu,
                avgCpu,
                p95Cpu,
                _currentRamMb,
                _maxRamMb,
                _ocrLatenciesMs.Count,
                p50Ocr,
                p95Ocr,
                _csvPath);
        }

        private void AppendCsv(bool writeHeader, string line)
        {
            try
            {
                string full = Path.GetFullPath(_csvPath);
                string? dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                if (writeHeader && !File.Exists(full))
                {
                    File.AppendAllText(full, "Timestamp,CpuPct,RamMB,OcrP95Ms" + Environment.NewLine);
                }
                File.AppendAllText(full, line + Environment.NewLine);
            }
            catch
            {
                // Ignore transient file lock
            }
        }

        private void OnTooltipReady(object recipient, TooltipDataReadyMessage message)
        {
            var tooltip = message.Value?.Tooltip;
            var perf = tooltip?.PerformanceResults;
            if (perf == null || string.IsNullOrWhiteSpace(tooltip?.ItemType))
                return;

            // Only count real OCR passes (exclude 1ms frame-dedup cache hits and empty-screen scans)
            bool executedOcr = (perf.TryGetValue("Affixes", out int affixMs) && affixMs > 0)
                || (perf.TryGetValue("ItemTypePower", out int typeMs) && typeMs > 0);
            if (executedOcr && perf.TryGetValue("Total", out int totalMs) && totalMs > 0)
            {
                RecordOcrLatencyMs(totalMs);
            }
        }

        private static double ComputePercentileDouble(List<double> values, double percentile)
        {
            if (values.Count == 0) return 0;
            var sorted = values.OrderBy(v => v).ToArray();
            int idx = Math.Clamp((int)Math.Floor(sorted.Length * percentile), 0, sorted.Length - 1);
            return Math.Round(sorted[idx], 2);
        }

        private static int ComputePercentileInt(List<int> values, double percentile)
        {
            if (values.Count == 0) return 0;
            var sorted = values.OrderBy(v => v).ToArray();
            int idx = Math.Clamp((int)Math.Floor(sorted.Length * percentile), 0, sorted.Length - 1);
            return sorted[idx];
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _timer.Stop();
            _timer.Dispose();
            WeakReferenceMessenger.Default.UnregisterAll(this);
        }
    }
}
