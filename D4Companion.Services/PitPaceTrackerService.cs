using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace D4Companion.Services
{
    public sealed class PitRunRecord
    {
        public DateTimeOffset RecordedAt { get; set; } = DateTimeOffset.UtcNow;
        public string Activity { get; set; } = "深坑";
        public int Tier { get; set; } = 65;
        public string GearTag { get; set; } = "换装前";
        public double DurationSeconds { get; set; }
    }

    public sealed record PitPaceComparison(
        string BaselineTag,
        int BaselineCount,
        double BaselineAvgSec,
        string CurrentTag,
        int CurrentCount,
        double CurrentAvgSec,
        double SpeedupPercent,
        double RunsPerHourCurrent,
        string SummaryText);

    /// <summary>
    /// Phase 4.11 #7: Pit & Infernal Hordes Pace Tracker + Gear-Swap Speedup Comparison.
    /// Records clear times tagged by build/gear label and computes exact before-vs-after speedup %.
    /// Atomic JSON persistence in Config/PitPaceHistory.json.
    /// </summary>
    public sealed class PitPaceTrackerService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly object _sync = new();
        private readonly string _filePath;
        private List<PitRunRecord> _runs = new();

        public event EventHandler? HistoryChanged;

        public PitPaceTrackerService(string? filePath = null)
        {
            _filePath = string.IsNullOrWhiteSpace(filePath)
                ? Path.Combine("Config", "PitPaceHistory.json")
                : filePath;
            Load();
        }

        public IReadOnlyList<PitRunRecord> GetRunsCopy()
        {
            lock (_sync) return _runs.OrderByDescending(r => r.RecordedAt).ToList();
        }

        public void RecordRun(double durationSeconds, string gearTag, string activity = "深坑", int tier = 65)
        {
            if (durationSeconds < 5) return;
            lock (_sync)
            {
                _runs.Add(new PitRunRecord
                {
                    RecordedAt = DateTimeOffset.UtcNow,
                    Activity = string.IsNullOrWhiteSpace(activity) ? "深坑" : activity.Trim(),
                    Tier = Math.Max(1, tier),
                    GearTag = string.IsNullOrWhiteSpace(gearTag) ? "当前配装" : gearTag.Trim(),
                    DurationSeconds = Math.Round(durationSeconds, 1)
                });
                if (_runs.Count > 200)
                {
                    _runs = _runs.OrderByDescending(r => r.RecordedAt).Take(200).ToList();
                }
            }
            SaveAndNotify();
        }

        public void ClearAll()
        {
            lock (_sync) _runs.Clear();
            SaveAndNotify();
        }

        public PitPaceComparison CompareTags(string baselineTag, string currentTag, bool isChinese)
        {
            List<PitRunRecord> copy;
            lock (_sync) copy = _runs.ToList();

            var baseRuns = copy.Where(r => string.Equals(r.GearTag, baselineTag, StringComparison.OrdinalIgnoreCase)).ToList();
            var curRuns = copy.Where(r => string.Equals(r.GearTag, currentTag, StringComparison.OrdinalIgnoreCase)).ToList();

            double baseAvg = baseRuns.Count > 0 ? baseRuns.Average(r => r.DurationSeconds) : 0;
            double curAvg = curRuns.Count > 0 ? curRuns.Average(r => r.DurationSeconds) : 0;
            double runsPerHr = curAvg > 0 ? Math.Round(3600.0 / curAvg, 1) : 0;

            double speedupPct = (baseAvg > 0 && curAvg > 0)
                ? Math.Round(((baseAvg - curAvg) / baseAvg) * 100.0, 1)
                : 0;

            string summary;
            if (baseRuns.Count > 0 && curRuns.Count > 0)
            {
                string sign = speedupPct >= 0 ? "+" : "";
                summary = isChinese
                    ? $"「{baselineTag}」均时 {FormatSec(baseAvg)} ({baseRuns.Count}把) → 「{currentTag}」均时 {FormatSec(curAvg)} ({curRuns.Count}把) · 提速 {sign}{speedupPct:F1}% · 效率 {runsPerHr:F1} 把/小时"
                    : $"{baselineTag} avg {FormatSec(baseAvg)} ({baseRuns.Count}) -> {currentTag} avg {FormatSec(curAvg)} ({curRuns.Count}) · {sign}{speedupPct:F1}% ({runsPerHr:F1}/hr)";
            }
            else if (curRuns.Count > 0)
            {
                summary = isChinese
                    ? $"「{currentTag}」已录 {curRuns.Count} 把 · 均时 {FormatSec(curAvg)} · 最快 {FormatSec(curRuns.Min(r => r.DurationSeconds))} · 效率 {runsPerHr:F1} 把/小时"
                    : $"{currentTag}: {curRuns.Count} runs · avg {FormatSec(curAvg)} · {runsPerHr:F1}/hr";
            }
            else
            {
                summary = isChinese
                    ? "尚无深坑/魔潮计时记录：打完一把点「记录一圈」，换装后切换标签即可自动对比提速百分比。"
                    : "No runs yet: record laps before and after gear swaps to measure exact speedup %.";
            }

            return new PitPaceComparison(
                baselineTag, baseRuns.Count, Math.Round(baseAvg, 1),
                currentTag, curRuns.Count, Math.Round(curAvg, 1),
                speedupPct, runsPerHr, summary);
        }

        public static string FormatSec(double seconds)
        {
            var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}";
        }

        private void Load()
        {
            lock (_sync)
            {
                if (!File.Exists(_filePath)) { _runs = new(); return; }
                try
                {
                    _runs = JsonSerializer.Deserialize<List<PitRunRecord>>(File.ReadAllText(_filePath), JsonOptions) ?? new();
                }
                catch
                {
                    _runs = new();
                }
            }
        }

        private void SaveAndNotify()
        {
            string json;
            lock (_sync) json = JsonSerializer.Serialize(_runs, JsonOptions);
            try
            {
                string full = Path.GetFullPath(_filePath);
                string? dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = $"{full}.{Guid.NewGuid():N}.tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, full, overwrite: true);
            }
            catch { }

            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
