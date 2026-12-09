using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Messages;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace D4Companion.Services
{
    public sealed class SeasonGuideDocument
    {
        public string Version { get; set; } = "local";
        public string SeasonNameZh { get; set; } = string.Empty;
        public string SeasonNameEn { get; set; } = string.Empty;
        public List<SeasonMilestone> Milestones { get; set; } = new();
        public List<SeasonSystemDossier> SeasonSystems { get; set; } = new();
        public List<ClassSkillPlan> BuildSkillPlans { get; set; } = new();
    }

    public sealed class SeasonMilestone
    {
        public string Id { get; set; } = string.Empty;
        public string Stage { get; set; } = "leveling";
        public string Category { get; set; } = string.Empty;
        public string TitleZh { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public string SummaryZh { get; set; } = string.Empty;
        public string SummaryEn { get; set; } = string.Empty;
        public string RoiTagZh { get; set; } = string.Empty;
        public string RoiTagEn { get; set; } = string.Empty;
        public string DifficultyZh { get; set; } = string.Empty;
        public string DifficultyEn { get; set; } = string.Empty;
        public int EarlyBonusScore { get; set; }
        public int DifficultyPenalty { get; set; }
        public string LiveEventTrigger { get; set; } = string.Empty;
        public string ActionTarget { get; set; } = string.Empty;

        public string GetTitle(bool isChinese) => isChinese ? TitleZh : TitleEn;
        public string GetSummary(bool isChinese) => isChinese ? SummaryZh : SummaryEn;
        public string GetRoiTag(bool isChinese) => isChinese ? RoiTagZh : RoiTagEn;
        public string GetDifficulty(bool isChinese) => isChinese ? DifficultyZh : DifficultyEn;
    }

    public sealed class SeasonSystemDossier
    {
        public string Id { get; set; } = string.Empty;
        public string TitleZh { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public string TagZh { get; set; } = string.Empty;
        public string TagEn { get; set; } = string.Empty;
        public string SummaryZh { get; set; } = string.Empty;
        public string SummaryEn { get; set; } = string.Empty;
        public List<string> PriorityStepsZh { get; set; } = new();
        public List<string> PriorityStepsEn { get; set; } = new();
        public string AvoidTipZh { get; set; } = string.Empty;

        public string GetTitle(bool isChinese) => isChinese ? TitleZh : TitleEn;
        public string GetTag(bool isChinese) => isChinese ? TagZh : TagEn;
        public string GetSummary(bool isChinese) => isChinese ? SummaryZh : SummaryEn;
        public IReadOnlyList<string> GetSteps(bool isChinese) => isChinese ? PriorityStepsZh : PriorityStepsEn;
    }

    public sealed class ClassSkillPlan
    {
        public string ClassId { get; set; } = string.Empty;
        public string ClassNameZh { get; set; } = string.Empty;
        public string ClassNameEn { get; set; } = string.Empty;
        public string ActiveSkillsZh { get; set; } = string.Empty;
        public string KeyPassiveZh { get; set; } = string.Empty;
        public string GlyphOrderZh { get; set; } = string.Empty;
        public string EnchantPriorityZh { get; set; } = string.Empty;
        public string WarPlanTipsZh { get; set; } = string.Empty;

        public string GetClassName(bool isChinese) => isChinese ? ClassNameZh : ClassNameEn;
    }

    public sealed class SeasonProgressState
    {
        public string SelectedStageOverride { get; set; } = "auto";
        public string SelectedClassId { get; set; } = "sorc";
        public HashSet<string> CompletedMilestoneIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    public sealed record RecommendedSeasonAction(
        SeasonMilestone Milestone,
        int PriorityScore,
        string DynamicReasonBadge);

    public sealed record SeasonRecommendationReport(
        string DetectedStageKey,
        string DetectedStageLabel,
        string DetectionSourceNote,
        int CompletedCount,
        int TotalCount,
        int CompletionPercent,
        IReadOnlyList<RecommendedSeasonAction> NextBestActions);

    /// <summary>
    /// Phase 4.9 Season Progression, ROI Next-Best-Action Recommender, Skill/Glyph/War-Plan Reference.
    /// Zero memory reading: infers current tier from local CharacterSnapshot + Loot Checklist + live World Event timer.
    /// </summary>
    public sealed class SeasonGuideService
    {
        private static readonly string[] StageOrder = ["leveling", "torment1", "torment2_3", "torment4"];

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly object _sync = new();
        private readonly string _dataDirectory;
        private readonly string _progressPath;

        public SeasonGuideDocument Guide { get; private set; } = new();
        public SeasonProgressState Progress { get; private set; } = new();

        public SeasonGuideService(string? dataDirectory = null, string? progressFilePath = null)
        {
            _dataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "Data")
                : dataDirectory;
            _progressPath = string.IsNullOrWhiteSpace(progressFilePath)
                ? Path.Combine("Config", "SeasonProgress.json")
                : progressFilePath;

            ReloadGuide();
            LoadProgress();

            WeakReferenceMessenger.Default.Register<RemoteDataSyncedMessage>(this, (_, m) =>
            {
                if (m.AnyFileUpdated) ReloadGuide();
            });
        }

        public void ReloadGuide()
        {
            string path = Path.Combine(_dataDirectory, "SeasonGuide.json");
            if (!File.Exists(path))
            {
                string rel = Path.Combine("Data", "SeasonGuide.json");
                if (File.Exists(rel)) path = rel;
            }

            if (!File.Exists(path))
            {
                lock (_sync) Guide = new SeasonGuideDocument();
                return;
            }

            try
            {
                var doc = JsonSerializer.Deserialize<SeasonGuideDocument>(File.ReadAllText(path), JsonOptions);
                lock (_sync) Guide = doc ?? new SeasonGuideDocument();
            }
            catch
            {
                lock (_sync) Guide = new SeasonGuideDocument();
            }
        }

        public void LoadProgress()
        {
            lock (_sync)
            {
                if (!File.Exists(_progressPath))
                {
                    Progress = new SeasonProgressState();
                    return;
                }
                try
                {
                    var loaded = JsonSerializer.Deserialize<SeasonProgressState>(File.ReadAllText(_progressPath), JsonOptions);
                    Progress = loaded ?? new SeasonProgressState();
                    Progress.CompletedMilestoneIds = new HashSet<string>(
                        Progress.CompletedMilestoneIds ?? new HashSet<string>(),
                        StringComparer.OrdinalIgnoreCase);
                }
                catch
                {
                    Progress = new SeasonProgressState();
                }
            }
        }

        public void SaveProgress()
        {
            string json;
            lock (_sync)
            {
                Progress.UpdatedAt = DateTimeOffset.UtcNow;
                json = JsonSerializer.Serialize(Progress, JsonOptions);
            }

            try
            {
                string full = Path.GetFullPath(_progressPath);
                string? dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = $"{full}.{Guid.NewGuid():N}.tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, full, overwrite: true);
            }
            catch
            {
                // Keep resilient on transient locks
            }
        }

        public bool IsCompleted(string milestoneId)
        {
            lock (_sync) return Progress.CompletedMilestoneIds.Contains(milestoneId);
        }

        public void SetCompleted(string milestoneId, bool completed)
        {
            lock (_sync)
            {
                if (completed) Progress.CompletedMilestoneIds.Add(milestoneId);
                else Progress.CompletedMilestoneIds.Remove(milestoneId);
            }
            SaveProgress();
        }

        public void SetSelectedClass(string classId)
        {
            lock (_sync) Progress.SelectedClassId = classId;
            SaveProgress();
        }

        public void SetStageOverride(string stageKey)
        {
            lock (_sync) Progress.SelectedStageOverride = string.IsNullOrWhiteSpace(stageKey) ? "auto" : stageKey;
            SaveProgress();
        }

        public void ResetProgress()
        {
            lock (_sync)
            {
                Progress.CompletedMilestoneIds.Clear();
                Progress.SelectedStageOverride = "auto";
            }
            SaveProgress();
        }

        public SeasonRecommendationReport EvaluateRecommendations(
            CharacterSnapshot? snapshot,
            AffixPreset? activePreset,
            DateTimeOffset utcNow,
            bool isChinese)
        {
            SeasonGuideDocument guide;
            HashSet<string> completed;
            string stageOverride;

            lock (_sync)
            {
                guide = Guide;
                completed = new HashSet<string>(Progress.CompletedMilestoneIds, StringComparer.OrdinalIgnoreCase);
                stageOverride = Progress.SelectedStageOverride;
            }

            var (stageKey, sourceNote) = DetectCurrentStage(snapshot, activePreset, guide, completed, stageOverride, isChinese);
            int stageIdx = Math.Max(0, Array.IndexOf(StageOrder, stageKey));

            var worldEvents = WorldEventSchedule.GetState(utcNow);
            bool helltideActive = worldEvents.Helltide.IsActive;
            bool worldBossSoon = worldEvents.WorldBoss.Remaining.TotalMinutes <= 15;

            var scored = new List<RecommendedSeasonAction>();
            foreach (var ms in guide.Milestones)
            {
                if (completed.Contains(ms.Id))
                    continue;

                int msStageIdx = Math.Max(0, Array.IndexOf(StageOrder, ms.Stage));
                // Strongly favor milestones in or before the player's current stage (early-ROI tasks first!)
                int stageFit = msStageIdx == stageIdx ? 40
                    : msStageIdx < stageIdx ? 48 // Unfinished earlier high-ROI prerequisite!
                    : -35 * (msStageIdx - stageIdx);

                int eventBoost = 0;
                string badge = ms.GetRoiTag(isChinese);

                if (string.Equals(ms.LiveEventTrigger, "helltide", StringComparison.OrdinalIgnoreCase) && helltideActive)
                {
                    eventBoost = 32;
                    int minsLeft = Math.Max(1, (int)Math.Ceiling(worldEvents.Helltide.Remaining.TotalMinutes));
                    badge = isChinese
                        ? $"🔥 地狱狂潮进行中（剩 {minsLeft} 分）"
                        : $"🔥 Helltide Active ({minsLeft}m left)";
                }
                else if (string.Equals(ms.LiveEventTrigger, "worldboss", StringComparison.OrdinalIgnoreCase) && worldBossSoon)
                {
                    eventBoost = 24;
                    int minsLeft = Math.Max(1, (int)Math.Ceiling(worldEvents.WorldBoss.Remaining.TotalMinutes));
                    badge = isChinese
                        ? $"⚡ 世界首领 {minsLeft} 分钟后刷新"
                        : $"⚡ World Boss in {minsLeft}m";
                }
                else if (msStageIdx < stageIdx)
                {
                    badge = isChinese ? $"⭐ 补做极赚 · {badge}" : $"⭐ High-ROI Catchup · {badge}";
                }

                int totalScore = ms.EarlyBonusScore + stageFit + eventBoost - ms.DifficultyPenalty;
                scored.Add(new RecommendedSeasonAction(ms, totalScore, badge));
            }

            var top3 = scored
                .OrderByDescending(x => x.PriorityScore)
                .Take(3)
                .ToList();

            int total = guide.Milestones.Count;
            int done = guide.Milestones.Count(m => completed.Contains(m.Id));
            int pct = total > 0 ? (int)Math.Round(done * 100.0 / total) : 0;

            return new SeasonRecommendationReport(
                stageKey,
                GetStageDisplayName(stageKey, isChinese),
                sourceNote,
                done,
                total,
                pct,
                top3);
        }

        private static (string StageKey, string SourceNote) DetectCurrentStage(
            CharacterSnapshot? snapshot,
            AffixPreset? activePreset,
            SeasonGuideDocument guide,
            HashSet<string> completed,
            string stageOverride,
            bool isChinese)
        {
            if (!string.IsNullOrWhiteSpace(stageOverride) && !string.Equals(stageOverride, "auto", StringComparison.OrdinalIgnoreCase))
            {
                return (stageOverride, isChinese ? "已手动锁定当前阶段" : "Stage manually selected");
            }

            // 1. Infer from local CharacterSnapshot average item power & unique count (zero memory reading!)
            if (snapshot != null && snapshot.Slots.Count >= 3)
            {
                var powers = snapshot.Slots.Values.Where(s => s.ItemPower > 0).Select(s => s.ItemPower).ToList();
                double avgPower = powers.Count > 0 ? powers.Average() : 0;
                int uniques = snapshot.Slots.Values.Count(s => s.IsUnique);

                if (avgPower >= 795 && snapshot.Slots.Count >= 6)
                {
                    return ("torment4", isChinese
                        ? $"已由装备快照自动推算（录 {snapshot.Slots.Count} 件 · 均装等 {avgPower:F0} · {uniques} 件暗金）"
                        : $"Auto-detected from Gear Snapshot ({snapshot.Slots.Count} slots, avg IP {avgPower:F0})");
                }
                if (avgPower >= 760)
                {
                    return ("torment2_3", isChinese
                        ? $"已由装备快照自动推算（录 {snapshot.Slots.Count} 件 · 均装等 {avgPower:F0}）"
                        : $"Auto-detected from Gear Snapshot ({snapshot.Slots.Count} slots, avg IP {avgPower:F0})");
                }
                if (avgPower >= 700)
                {
                    return ("torment1", isChinese
                        ? $"已由装备快照自动推算（录 {snapshot.Slots.Count} 件 · 均装等 {avgPower:F0}）"
                        : $"Auto-detected from Gear Snapshot ({snapshot.Slots.Count} slots, avg IP {avgPower:F0})");
                }
            }

            // 2. Infer from completed milestones + acquired loot targets
            int acquiredCount = activePreset?.AcquiredLootTargets?.Count ?? 0;
            bool t1Done = guide.Milestones.Where(m => m.Stage == "torment1").All(m => completed.Contains(m.Id));
            bool levelingDone = guide.Milestones.Where(m => m.Stage == "leveling").Count(m => completed.Contains(m.Id)) >= 4;

            if (t1Done)
                return ("torment2_3", isChinese ? "根据你已勾选的折磨 I 进度自动推进" : "Advanced from completed Torment I milestones");
            if (levelingDone || acquiredCount >= 2)
                return ("torment1", isChinese ? $"根据已勾选进度与 {acquiredCount} 件已获目标自动推进" : $"Advanced from milestones & {acquiredCount} acquired targets");

            return ("leveling", isChinese
                ? "默认从开荒高性价比任务起步（录完装备快照或勾选进度后会自动推进阶段）"
                : "Starting from high-ROI leveling milestones (auto-advances as you check items or capture gear)");
        }

        public static string GetStageDisplayName(string stageKey, bool isChinese) => stageKey switch
        {
            "leveling" => isChinese ? "1–60 级 · 极速开荒期" : "Lv 1–60 · Leveling",
            "torment1" => isChinese ? "折磨 I · 刚满级质变期" : "Torment I · Fresh 60 Spike",
            "torment2_3" => isChinese ? "折磨 II–III · 雕文与成型期" : "Torment II–III · Glyphs & Masterwork",
            "torment4" => isChinese ? "折磨 IV · 终局太古与神话期" : "Torment IV · Endgame Mythics",
            _ => stageKey
        };
    }
}
