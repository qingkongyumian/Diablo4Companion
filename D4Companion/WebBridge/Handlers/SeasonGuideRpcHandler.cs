using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class SeasonGuideRpcHandler
    {
        private readonly SeasonGuideService _seasonGuideService;
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly CharacterSnapshotService _snapshotService;
        private readonly string _dataDirectory;

        public SeasonGuideRpcHandler(
            SeasonGuideService seasonGuideService,
            IAffixManager affixManager,
            ISettingsManager settingsManager,
            CharacterSnapshotService snapshotService,
            string? dataDirectory = null)
        {
            _seasonGuideService = seasonGuideService ?? throw new ArgumentNullException(nameof(seasonGuideService));
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _snapshotService = snapshotService ?? throw new ArgumentNullException(nameof(snapshotService));
            _dataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "Data")
                : dataDirectory;
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            dispatcher.RegisterSync("season.getOverview", _ => GetOverview());
            dispatcher.RegisterSync("season.toggleMilestone", ToggleMilestone);
            dispatcher.RegisterSync("season.setStageOverride", SetStageOverride);
            dispatcher.RegisterSync("season.setSelectedClass", SetSelectedClass);
            dispatcher.RegisterSync("season.resetProgress", _ =>
            {
                _seasonGuideService.ResetProgress();
                return GetOverview();
            });
            dispatcher.RegisterSync("season.toggleLootTarget", ToggleLootTarget);
        }

        private bool IsChinese() =>
            _settingsManager.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            || _settingsManager.Settings.SelectedAffixLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        private AffixPreset? ResolveActivePreset()
        {
            string activeName = (_settingsManager.Settings.SelectedAffixPreset ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(activeName))
            {
                var found = _affixManager.AffixPresets.FirstOrDefault(p =>
                    string.Equals(p.Name, activeName, StringComparison.OrdinalIgnoreCase));
                if (found != null)
                    return found;
            }
            return _affixManager.AffixPresets.FirstOrDefault();
        }

        private object GetOverview()
        {
            bool isChinese = IsChinese();
            var activePreset = ResolveActivePreset();
            var report = _seasonGuideService.EvaluateRecommendations(
                _snapshotService.Snapshot,
                activePreset,
                DateTimeOffset.UtcNow,
                isChinese);

            var guide = _seasonGuideService.Guide;
            var progress = _seasonGuideService.Progress;

            var milestones = guide.Milestones.Select(m => new
            {
                id = m.Id,
                stage = m.Stage,
                stageLabel = SeasonGuideService.GetStageDisplayName(m.Stage, isChinese),
                category = m.Category,
                title = m.GetTitle(isChinese),
                summary = m.GetSummary(isChinese),
                roiTag = m.GetRoiTag(isChinese),
                difficulty = m.GetDifficulty(isChinese),
                liveEventTrigger = m.LiveEventTrigger,
                actionTarget = m.ActionTarget,
                completed = _seasonGuideService.IsCompleted(m.Id)
            }).ToList();

            var seasonSystems = guide.SeasonSystems.Select(s => new
            {
                id = s.Id,
                title = s.GetTitle(isChinese),
                tag = s.GetTag(isChinese),
                summary = s.GetSummary(isChinese),
                steps = s.GetSteps(isChinese),
                avoidTip = s.AvoidTipZh
            }).ToList();

            var skillPlans = guide.BuildSkillPlans.Select(p => new
            {
                classId = p.ClassId,
                className = p.GetClassName(isChinese),
                activeSkills = p.ActiveSkillsZh,
                keyPassive = p.KeyPassiveZh,
                glyphOrder = p.GlyphOrderZh,
                enchantPriority = p.EnchantPriorityZh,
                warPlanTips = p.WarPlanTipsZh
            }).ToList();

            var lootChecklist = BuildLootChecklist(activePreset, isChinese);

            return new
            {
                version = guide.Version,
                seasonName = isChinese ? guide.SeasonNameZh : guide.SeasonNameEn,
                selectedStageOverride = progress.SelectedStageOverride,
                selectedClassId = progress.SelectedClassId,
                activePresetName = activePreset?.Name ?? string.Empty,
                recommendation = new
                {
                    detectedStageKey = report.DetectedStageKey,
                    detectedStageLabel = report.DetectedStageLabel,
                    detectionSourceNote = report.DetectionSourceNote,
                    completedCount = report.CompletedCount,
                    totalCount = report.TotalCount,
                    completionPercent = report.CompletionPercent,
                    nextBestActions = report.NextBestActions.Select(a => new
                    {
                        id = a.Milestone.Id,
                        title = a.Milestone.GetTitle(isChinese),
                        summary = a.Milestone.GetSummary(isChinese),
                        stageLabel = SeasonGuideService.GetStageDisplayName(a.Milestone.Stage, isChinese),
                        priorityScore = a.PriorityScore,
                        dynamicReasonBadge = a.DynamicReasonBadge,
                        actionTarget = a.Milestone.ActionTarget
                    }).ToList()
                },
                milestones,
                seasonSystems,
                skillPlans,
                lootChecklist
            };
        }

        private List<object> BuildLootChecklist(AffixPreset? preset, bool isChinese)
        {
            if (preset == null)
                return [];

            Dictionary<string, LootGuideEntry> guideMap;
            try
            {
                guideMap = Directory.Exists(_dataDirectory)
                    ? LootGuideCatalog.Load(_dataDirectory, isChinese)
                        .GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, LootGuideEntry>(StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                guideMap = new Dictionary<string, LootGuideEntry>(StringComparer.OrdinalIgnoreCase);
            }

            var acquiredSet = (preset.AcquiredLootTargets ?? [])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var pinnedSet = (preset.PinnedFarmingTargets ?? [])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var items = new List<object>();

            foreach (var u in preset.ItemUniques.GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
            {
                string key = $"Uniques:{u.Id}";
                guideMap.TryGetValue(key, out var g);
                string name = g?.DisplayName ?? _affixManager.GetUniqueName(u.Id);
                if (string.IsNullOrWhiteSpace(name)) name = u.Id;
                items.Add(new
                {
                    key,
                    kind = "unique",
                    kindLabel = g?.IsMythic == true ? "神话暗金" : "暗金",
                    name,
                    bossName = g?.Boss?.GetName(isChinese) ?? (isChinese ? "世界 / 随机掉落" : "General drop"),
                    bossLocation = g?.Boss?.GetLocation(isChinese) ?? string.Empty,
                    bossMaterials = g?.Boss?.GetMaterials(isChinese) ?? string.Empty,
                    isMythic = g?.IsMythic ?? false,
                    acquired = acquiredSet.Contains(key),
                    pinned = pinnedSet.Contains(key)
                });
            }

            foreach (var a in preset.ItemAspects.GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
            {
                string key = $"Aspects:{a.Id}";
                guideMap.TryGetValue(key, out var g);
                string name = g?.DisplayName ?? _affixManager.GetAspectName(a.Id);
                if (string.IsNullOrWhiteSpace(name)) name = a.Id;
                items.Add(new
                {
                    key,
                    kind = "aspect",
                    kindLabel = "传奇威能",
                    name,
                    bossName = isChinese ? "秘境 / 力量法典拆解" : "Codex / Drop",
                    bossLocation = string.Empty,
                    bossMaterials = string.Empty,
                    isMythic = false,
                    acquired = acquiredSet.Contains(key),
                    pinned = pinnedSet.Contains(key)
                });
            }

            return items;
        }

        private object ToggleMilestone(JsonElement? parameters)
        {
            string id = (RpcParamReader.ReadString(parameters, "id") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(id))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing milestone id.");

            bool completed = RpcParamReader.ReadBool(parameters, "completed") ?? !_seasonGuideService.IsCompleted(id);
            _seasonGuideService.SetCompleted(id, completed);
            return GetOverview();
        }

        private object SetStageOverride(JsonElement? parameters)
        {
            string stageKey = (RpcParamReader.ReadString(parameters, "stageKey") ?? "auto").Trim();
            _seasonGuideService.SetStageOverride(stageKey);
            return GetOverview();
        }

        private object SetSelectedClass(JsonElement? parameters)
        {
            string classId = (RpcParamReader.ReadString(parameters, "classId") ?? "sorc").Trim();
            _seasonGuideService.SetSelectedClass(classId);
            return GetOverview();
        }

        private object ToggleLootTarget(JsonElement? parameters)
        {
            string key = (RpcParamReader.ReadString(parameters, "key") ?? string.Empty).Trim();
            string field = (RpcParamReader.ReadString(parameters, "field") ?? "acquired").Trim().ToLowerInvariant();
            bool? enabled = RpcParamReader.ReadBool(parameters, "enabled");
            if (string.IsNullOrWhiteSpace(key))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing loot target key.");

            var preset = ResolveActivePreset()
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "当前没有激活的构筑方案。");

            List<string> list;
            if (field == "pinned")
            {
                preset.PinnedFarmingTargets ??= [];
                list = preset.PinnedFarmingTargets;
            }
            else
            {
                preset.AcquiredLootTargets ??= [];
                list = preset.AcquiredLootTargets;
            }

            bool exists = list.Contains(key, StringComparer.OrdinalIgnoreCase);
            bool next = enabled ?? !exists;
            if (next && !exists)
            {
                list.Add(key);
            }
            else if (!next && exists)
            {
                list.RemoveAll(x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase));
            }

            _affixManager.SaveLootChecklistProgress();
            return GetOverview();
        }
    }
}
