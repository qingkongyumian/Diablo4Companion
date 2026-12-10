using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace D4Companion.Services
{
    public sealed class BossPartyMember
    {
        public string Name { get; set; } = string.Empty;
        public int SummonsPaid { get; set; }
        public int RemainingSets { get; set; } = 5;
    }

    public sealed class BossRunLogEntry
    {
        public int MemberIndex { get; set; }
        public int PreviousTurnIndex { get; set; }
        public bool DecrementedRemaining { get; set; }
    }

    public sealed class BossPartySessionState
    {
        public string BossName { get; set; } = "督瑞尔";
        public int TotalRuns { get; set; }
        public int MythicDrops { get; set; }
        public int CurrentTurnIndex { get; set; }
        public List<BossPartyMember> Members { get; set; } = new();
        public List<BossRunLogEntry> RunLog { get; set; } = new();
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Phase 4.10 #3: 4-Player Boss Rotation (AA Ticket) Tracker & Group Summary Generator.
    /// Hardened: exact undo tracking (never creates phantom remaining tickets at 0, restores exact previous turn),
    /// serialized file lock, and safe Load() index clamping.
    /// </summary>
    public sealed class BossPartyTrackerService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly object _sync = new();
        private readonly object _fileLock = new();
        private readonly string _filePath;
        private BossPartySessionState _state = CreateDefaultState();

        public event EventHandler? StateChanged;

        public BossPartyTrackerService(string? filePath = null)
        {
            _filePath = string.IsNullOrWhiteSpace(filePath)
                ? Path.Combine("Config", "BossPartyTracker.json")
                : filePath;
            Load();
        }

        public BossPartySessionState GetSnapshot()
        {
            string json;
            lock (_sync) json = JsonSerializer.Serialize(_state, JsonOptions);
            return JsonSerializer.Deserialize<BossPartySessionState>(json, JsonOptions) ?? CreateDefaultState();
        }

        public void SetBossName(string bossName)
        {
            lock (_sync) _state.BossName = string.IsNullOrWhiteSpace(bossName) ? "督瑞尔" : bossName.Trim();
            SaveAndNotify();
        }

        public void UpdateMember(int index, string name, int remainingSets)
        {
            lock (_sync)
            {
                if (index < 0 || index >= _state.Members.Count) return;
                _state.Members[index].Name = string.IsNullOrWhiteSpace(name) ? $"队友{index + 1}" : name.Trim();
                _state.Members[index].RemainingSets = Math.Max(0, remainingSets);
            }
            SaveAndNotify();
        }

        public void RecordRunForCurrentTurn()
        {
            lock (_sync)
            {
                if (_state.Members.Count == 0) return;
                int idx = Math.Clamp(_state.CurrentTurnIndex, 0, _state.Members.Count - 1);
                RecordInternal(idx);
            }
            SaveAndNotify();
        }

        public void RecordRunForMember(int memberIndex)
        {
            lock (_sync)
            {
                if (memberIndex < 0 || memberIndex >= _state.Members.Count) return;
                RecordInternal(memberIndex);
            }
            SaveAndNotify();
        }

        private void RecordInternal(int memberIndex)
        {
            int prevTurn = Math.Clamp(_state.CurrentTurnIndex, 0, _state.Members.Count - 1);
            var m = _state.Members[memberIndex];
            m.SummonsPaid++;
            bool decremented = false;
            if (m.RemainingSets > 0)
            {
                m.RemainingSets--;
                decremented = true;
            }
            _state.TotalRuns++;
            _state.RunLog.Add(new BossRunLogEntry
            {
                MemberIndex = memberIndex,
                PreviousTurnIndex = prevTurn,
                DecrementedRemaining = decremented
            });
            _state.CurrentTurnIndex = (memberIndex + 1) % _state.Members.Count;
        }

        public void UndoLastRun()
        {
            lock (_sync)
            {
                if (_state.RunLog.Count == 0) return;
                var last = _state.RunLog[^1];
                _state.RunLog.RemoveAt(_state.RunLog.Count - 1);
                if (last.MemberIndex >= 0 && last.MemberIndex < _state.Members.Count)
                {
                    if (_state.Members[last.MemberIndex].SummonsPaid > 0)
                        _state.Members[last.MemberIndex].SummonsPaid--;
                    if (last.DecrementedRemaining)
                        _state.Members[last.MemberIndex].RemainingSets++;
                }
                _state.CurrentTurnIndex = Math.Clamp(last.PreviousTurnIndex, 0, Math.Max(0, _state.Members.Count - 1));
                if (_state.TotalRuns > 0) _state.TotalRuns--;
            }
            SaveAndNotify();
        }

        public void IncrementMythicDrop(int delta = 1)
        {
            lock (_sync) _state.MythicDrops = Math.Max(0, _state.MythicDrops + delta);
            SaveAndNotify();
        }

        public void ResetSession()
        {
            lock (_sync)
            {
                string boss = _state.BossName;
                var names = _state.Members.Select(m => m.Name).ToList();
                _state = CreateDefaultState();
                _state.BossName = boss;
                for (int i = 0; i < Math.Min(names.Count, _state.Members.Count); i++)
                    _state.Members[i].Name = names[i];
            }
            SaveAndNotify();
        }

        public string FormatGroupReport(bool isChinese)
        {
            var s = GetSnapshot();
            var sb = new StringBuilder();
            if (isChinese)
            {
                sb.AppendLine($"【暗黑4 {s.BossName} AA车队战报】共刷 {s.TotalRuns} 轮 · 出货神话紫装 {s.MythicDrops} 件");
                for (int i = 0; i < s.Members.Count; i++)
                {
                    var m = s.Members[i];
                    string nextMark = i == s.CurrentTurnIndex ? " ◀ 下一轮放票" : string.Empty;
                    sb.AppendLine($"- {m.Name}：已出 {m.SummonsPaid} 轮 / 剩 {m.RemainingSets} 轮{nextMark}");
                }
            }
            else
            {
                sb.AppendLine($"[D4 {s.BossName} Rotation Report] {s.TotalRuns} runs · {s.MythicDrops} Mythics");
                for (int i = 0; i < s.Members.Count; i++)
                {
                    var m = s.Members[i];
                    string nextMark = i == s.CurrentTurnIndex ? " <- NEXT" : string.Empty;
                    sb.AppendLine($"- {m.Name}: paid {m.SummonsPaid} / left {m.RemainingSets}{nextMark}");
                }
            }
            return sb.ToString().TrimEnd();
        }

        private static BossPartySessionState CreateDefaultState() => new()
        {
            BossName = "督瑞尔",
            Members =
            [
                new BossPartyMember { Name = "我", RemainingSets = 5 },
                new BossPartyMember { Name = "队友2", RemainingSets = 5 },
                new BossPartyMember { Name = "队友3", RemainingSets = 5 },
                new BossPartyMember { Name = "队友4", RemainingSets = 5 }
            ]
        };

        private void Load()
        {
            lock (_sync)
            {
                if (!File.Exists(_filePath))
                {
                    _state = CreateDefaultState();
                    return;
                }
                try
                {
                    var loaded = JsonSerializer.Deserialize<BossPartySessionState>(File.ReadAllText(_filePath), JsonOptions);
                    _state = loaded != null && loaded.Members is { Count: 4 } ? loaded : CreateDefaultState();
                    _state.RunLog ??= new();
                    _state.CurrentTurnIndex = Math.Clamp(_state.CurrentTurnIndex, 0, _state.Members.Count - 1);
                }
                catch
                {
                    _state = CreateDefaultState();
                }
            }
        }

        private void SaveAndNotify()
        {
            lock (_fileLock)
            {
                string json;
                lock (_sync)
                {
                    _state.UpdatedAt = DateTimeOffset.UtcNow;
                    json = JsonSerializer.Serialize(_state, JsonOptions);
                }

                string? tmp = null;
                try
                {
                    string full = Path.GetFullPath(_filePath);
                    string? dir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    tmp = $"{full}.{Guid.NewGuid():N}.tmp";
                    File.WriteAllText(tmp, json);
                    File.Move(tmp, full, overwrite: true);
                    tmp = null;
                }
                catch { }
                finally
                {
                    if (tmp != null) { try { File.Delete(tmp); } catch { } }
                }
            }

            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
