using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Messages;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media;

namespace D4Companion.Services
{
    public sealed class FarmingSessionRecord
    {
        public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset EndedAt { get; set; } = DateTimeOffset.UtcNow;
        public double DurationSeconds { get; set; }
        public int LapCount { get; set; }
        public int InspectedItems { get; set; }
        public int KeeperItems { get; set; }
        public int UniqueItems { get; set; }
        public int JunkItems { get; set; }
        public string PresetName { get; set; } = string.Empty;
    }

    public sealed record FarmingTelemetrySnapshot(
        bool IsRunning,
        TimeSpan Elapsed,
        int LapCount,
        TimeSpan AverageLapDuration,
        int InspectedItems,
        int KeeperItems,
        int UniqueItems,
        int JunkItems,
        double KeepersPerHour,
        IReadOnlyList<FarmingSessionRecord> History);

    /// <summary>
    /// Silent visual farming session timer &amp; loot telemetry tracker (zero memory reading, zero audio/TTS).
    /// Counts unique hovered items, high-match keepers, uniques/mythics, and redundant junk from live OCR events,
    /// persisting completed sessions to Config/FarmingSessions.json.
    /// </summary>
    public sealed class FarmingTelemetryService : IDisposable
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private readonly object _sync = new();
        private readonly ISettingsManager? _settingsManager;
        private readonly string _historyPath;
        private readonly List<FarmingSessionRecord> _history = new();

        private bool _isRunning;
        private DateTimeOffset? _sessionStartedAt;
        private DateTimeOffset? _resumedAt;
        private TimeSpan _accumulatedElapsed = TimeSpan.Zero;
        private int _lapCount;
        private int _inspectedItems;
        private int _keeperItems;
        private int _uniqueItems;
        private int _junkItems;
        private string _lastItemSignature = string.Empty;
        private DateTimeOffset _lastItemCountedAt = DateTimeOffset.MinValue;
        private bool _disposed;

        public event EventHandler<FarmingTelemetrySnapshot>? Updated;

        public FarmingTelemetryService(ISettingsManager? settingsManager = null, string? historyFilePath = null)
        {
            _settingsManager = settingsManager;
            _historyPath = string.IsNullOrWhiteSpace(historyFilePath)
                ? Path.Combine("Config", "FarmingSessions.json")
                : historyFilePath;

            LoadHistory();
            WeakReferenceMessenger.Default.Register<TooltipDataReadyMessage>(this, OnTooltipReady);
        }

        public void StartOrResume()
        {
            lock (_sync)
            {
                if (_isRunning) return;
                _isRunning = true;
                var now = DateTimeOffset.UtcNow;
                _sessionStartedAt ??= now;
                _resumedAt = now;
            }
            Updated?.Invoke(this, GetSnapshot());
        }

        public void Pause()
        {
            lock (_sync)
            {
                if (!_isRunning) return;
                if (_resumedAt.HasValue)
                {
                    _accumulatedElapsed += DateTimeOffset.UtcNow - _resumedAt.Value;
                    _resumedAt = null;
                }
                _isRunning = false;
            }
            Updated?.Invoke(this, GetSnapshot());
        }

        public void RecordLap()
        {
            lock (_sync)
            {
                if (!_isRunning)
                {
                    _isRunning = true;
                    var now = DateTimeOffset.UtcNow;
                    _sessionStartedAt ??= now;
                    _resumedAt = now;
                }
                _lapCount++;
            }
            Updated?.Invoke(this, GetSnapshot());
        }

        public FarmingSessionRecord? FinishAndSaveSession()
        {
            FarmingSessionRecord? saved = null;
            lock (_sync)
            {
                var elapsed = GetElapsedLocked();
                if (elapsed.TotalSeconds >= 1 || _inspectedItems > 0 || _lapCount > 0)
                {
                    saved = new FarmingSessionRecord
                    {
                        StartedAt = _sessionStartedAt ?? DateTimeOffset.UtcNow,
                        EndedAt = DateTimeOffset.UtcNow,
                        DurationSeconds = Math.Round(elapsed.TotalSeconds, 1),
                        LapCount = _lapCount,
                        InspectedItems = _inspectedItems,
                        KeeperItems = _keeperItems,
                        UniqueItems = _uniqueItems,
                        JunkItems = _junkItems,
                        PresetName = _settingsManager?.Settings.SelectedAffixPreset ?? string.Empty
                    };
                    _history.Insert(0, saved);
                    if (_history.Count > 50)
                        _history.RemoveRange(50, _history.Count - 50);
                }

                _isRunning = false;
                _sessionStartedAt = null;
                _resumedAt = null;
                _accumulatedElapsed = TimeSpan.Zero;
                _lapCount = 0;
                _inspectedItems = 0;
                _keeperItems = 0;
                _uniqueItems = 0;
                _junkItems = 0;
                _lastItemSignature = string.Empty;
            }

            if (saved != null)
                SaveHistory();

            Updated?.Invoke(this, GetSnapshot());
            return saved;
        }

        public void ProcessTooltip(ItemTooltipDescriptor? tooltip)
        {
            if (tooltip == null || string.IsNullOrWhiteSpace(tooltip.ItemType))
                return;

            // Ignore non-gear tooltips (Sigils, Runes)
            if (tooltip.ItemType.Contains(ItemTypeConstants.Sigil, StringComparison.OrdinalIgnoreCase)
                || tooltip.ItemType.Contains(ItemTypeConstants.Rune, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string affixSig = string.Join("|", tooltip.OcrResultAffixes
                .Select(a => string.IsNullOrWhiteSpace(a.OcrResult.AffixId) ? a.OcrResult.TextClean : a.OcrResult.AffixId)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase));
            string sig = $"{tooltip.ItemType}:{tooltip.ItemPower}:{tooltip.IsUniqueItem}:{tooltip.ItemAspect.Id}:{affixSig}";

            var now = DateTimeOffset.UtcNow;
            bool changed = false;

            lock (_sync)
            {
                // Deduplicate stationary hover on the exact same item within 6 seconds
                if (string.Equals(sig, _lastItemSignature, StringComparison.Ordinal)
                    && (now - _lastItemCountedAt).TotalSeconds < 6)
                {
                    return;
                }

                _lastItemSignature = sig;
                _lastItemCountedAt = now;

                // Auto-start session when user begins inspecting gear
                if (!_isRunning)
                {
                    _isRunning = true;
                    _sessionStartedAt ??= now;
                    _resumedAt = now;
                }

                _inspectedItems++;
                if (tooltip.IsUniqueItem) _uniqueItems++;

                int minMatches = _settingsManager?.Settings.JunkScreeningMinAffixMatches ?? 2;
                bool isMultiBuild = _settingsManager?.Settings.IsMultiBuildModeEnabled ?? false;
                var junkEval = ItemScreeningEvaluator.EvaluateJunkScreening(tooltip, isMultiBuild, minMatches);
                if (junkEval.IsJunk)
                {
                    _junkItems++;
                }
                else
                {
                    string red = Colors.Red.ToString();
                    bool hasMatchedAspect = !string.IsNullOrWhiteSpace(tooltip.ItemAspect.Id)
                        && !tooltip.ItemAspect.Color.ToString().Equals(red, StringComparison.Ordinal);
                    if (tooltip.IsUniqueItem || hasMatchedAspect || junkEval.BestMatchedAffixes >= minMatches)
                    {
                        _keeperItems++;
                    }
                }
                changed = true;
            }

            if (changed)
                Updated?.Invoke(this, GetSnapshot());
        }

        public FarmingTelemetrySnapshot GetSnapshot()
        {
            lock (_sync)
            {
                var elapsed = GetElapsedLocked();
                var avgLap = _lapCount > 0
                    ? TimeSpan.FromSeconds(elapsed.TotalSeconds / _lapCount)
                    : TimeSpan.Zero;
                double hours = Math.Max(elapsed.TotalHours, 1.0 / 60.0);
                double keepersPerHour = _keeperItems > 0 ? Math.Round(_keeperItems / hours, 1) : 0;

                return new FarmingTelemetrySnapshot(
                    _isRunning,
                    elapsed,
                    _lapCount,
                    avgLap,
                    _inspectedItems,
                    _keeperItems,
                    _uniqueItems,
                    _junkItems,
                    keepersPerHour,
                    _history.ToList());
            }
        }

        private TimeSpan GetElapsedLocked()
        {
            var elapsed = _accumulatedElapsed;
            if (_isRunning && _resumedAt.HasValue)
            {
                elapsed += DateTimeOffset.UtcNow - _resumedAt.Value;
            }
            return elapsed;
        }

        private void OnTooltipReady(object recipient, TooltipDataReadyMessage message)
        {
            ProcessTooltip(message.Value?.Tooltip);
        }

        private void LoadHistory()
        {
            if (!File.Exists(_historyPath)) return;
            try
            {
                var loaded = JsonSerializer.Deserialize<List<FarmingSessionRecord>>(
                    File.ReadAllText(_historyPath), JsonOptions);
                if (loaded != null)
                {
                    lock (_sync)
                    {
                        _history.Clear();
                        _history.AddRange(loaded);
                    }
                }
            }
            catch
            {
                // Ignore malformed history
            }
        }

        private void SaveHistory()
        {
            List<FarmingSessionRecord> copy;
            lock (_sync) copy = _history.ToList();

            try
            {
                string full = Path.GetFullPath(_historyPath);
                string? dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = full + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(copy, JsonOptions));
                File.Move(tmp, full, overwrite: true);
            }
            catch
            {
                // Ignore transient write lock
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            WeakReferenceMessenger.Default.UnregisterAll(this);
        }
    }
}
