using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Messages;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace D4Companion.WebBridge.Handlers
{
    public sealed partial class BuildsRpcHandler
    {
        private static readonly string[] LeftSideSlots = ["helm", "chest", "gloves", "pants", "boots"];
        private static readonly string[] SlotOrder =
        [
            "helm", "chest", "gloves", "pants", "boots",
            "amulet", "ring1", "ring2", "weapon", "offhand", "ranged", "weapon2"
        ];

        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly IBuildsManagerD2Core _buildsManagerD2Core;
        private readonly CharacterSnapshotService _snapshotService;
        private readonly BuildsHubRpcHandler? _hub;

        [GeneratedRegex(@"\+?(\d+(?:\.\d+)?)\s*(智力|力量|敏捷|意力|全属性|Intelligence|Strength|Dexterity|Willpower)", RegexOptions.IgnoreCase)]
        private static partial Regex StatAmountRegex();

        public BuildsRpcHandler(
            IAffixManager affixManager,
            ISettingsManager settingsManager,
            IBuildsManagerD2Core buildsManagerD2Core,
            CharacterSnapshotService snapshotService,
            BuildsHubRpcHandler? hub = null)
        {
            _hub = hub;
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _buildsManagerD2Core = buildsManagerD2Core ?? throw new ArgumentNullException(nameof(buildsManagerD2Core));
            _snapshotService = snapshotService ?? throw new ArgumentNullException(nameof(snapshotService));
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);

            dispatcher.RegisterSync("builds.getStudioContext", p =>
                BuildStudioContext(ReadString(p, "presetName"), ReadString(p, "variantName")));

            dispatcher.RegisterSync("builds.switchVariant", SwitchVariant);
            dispatcher.RegisterSync("builds.saveWarPlanProgress", SaveWarPlanProgress);
        }

        private object SwitchVariant(JsonElement? parameters)
        {
            string? stageId = ReadString(parameters, "stageId");
            string? variantName = ReadString(parameters, "variantName");
            if (string.IsNullOrWhiteSpace(stageId) && string.IsNullOrWhiteSpace(variantName))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing required parameter \"variantName\".");

            string? buildId = ReadString(parameters, "buildId");
            string? presetName = ReadString(parameters, "presetName");
            bool syncFilter = ReadBool(parameters, "syncFilter") ?? true;

            var preset = ResolvePreset(presetName, _settingsManager.Settings.SelectedAffixPreset ?? "");
            if (!string.IsNullOrWhiteSpace(presetName) && !string.Equals(preset?.Name, presetName, StringComparison.OrdinalIgnoreCase))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "方案已移除，请重新选择。");

            if (stageId != null)
            {
                var origin = preset != null ? _hub?.FindBuild(preset) : null;
                var stage = origin?.Stages.FirstOrDefault(s => s.Id == stageId);
                if (origin == null || stage == null || (buildId != null && buildId != origin.Id))
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "本地构筑阶段已变更，请重新选择。");
                if (!syncFilter)
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "请通过大厅浏览阶段，或启动所选阶段。");
                var selected = _hub!.ImportStage(origin, stage);
                _hub.ActivateAndSync(selected.Name, origin, stage.Id);
                return BuildStudioContext(selected.Name);
            }

            variantName = variantName!.Trim();
            if (preset?.SourceSite is { Length: > 0 } site &&
                CommunityBuildUrlParser.ParseSourceName(site) != CommunityBuildSource.D2Core)
            {
                var imported = _hub?.FindBuild(preset);
                if (imported == null || (!string.IsNullOrEmpty(buildId) && buildId != imported.Id))
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "本地构筑已变更，请重新选择。");
                if (!syncFilter)
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "切换外站阶段需要同步过滤方案。");
                var name = _hub!.ApplyStage(imported, variantName, true, origin: preset);
                return BuildStudioContext(name);
            }

            var build = ResolveD2CoreBuild(preset, buildId);
            if (build != null)
            {
                string buildTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                string expectedPresetName = $"{buildTitle} - {variantName.Trim()}";

                var existingPreset = _affixManager.AffixPresets.FirstOrDefault(p =>
                    (string.Equals(p.SourceBuildId, build.Id, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(p.SourceVariantName, variantName.Trim(), StringComparison.OrdinalIgnoreCase)) ||
                    string.Equals(p.Name, expectedPresetName, StringComparison.OrdinalIgnoreCase));

                if (syncFilter)
                {
                    if (existingPreset == null)
                    {
                        _buildsManagerD2Core.CreatePresetFromD2CoreBuild(build, variantName.Trim(), expectedPresetName);
                        existingPreset = _affixManager.AffixPresets.FirstOrDefault(p =>
                            string.Equals(p.Name, expectedPresetName, StringComparison.OrdinalIgnoreCase));
                    }

                    if (existingPreset != null)
                    {
                        _settingsManager.Settings.SelectedAffixPreset = existingPreset.Name;
                        _settingsManager.SaveSettings();
                        _snapshotService.SetTargetPreset(existingPreset.Name);
                        WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
                        {
                            PresetName = existingPreset.Name
                        }));
                        presetName = existingPreset.Name;
                    }
                }
                else if (existingPreset != null)
                {
                    presetName = existingPreset.Name;
                }
            }

            return BuildStudioContext(presetName, variantName.Trim());
        }

        private object SaveWarPlanProgress(JsonElement? parameters)
        {
            string? treeKey = ReadString(parameters, "treeKey");
            if (string.IsNullOrWhiteSpace(treeKey))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing required parameter \"treeKey\".");

            var history = new List<int>();
            if (parameters is { ValueKind: JsonValueKind.Object } obj &&
                obj.TryGetProperty("history", out var histEl) &&
                histEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in histEl.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int id))
                        history.Add(id);
                }
            }

            _snapshotService.SavePlanProgress(treeKey.Trim(), history);
            return new
            {
                ok = true,
                treeKey = treeKey.Trim(),
                count = history.Count
            };
        }

        public object BuildStudioContext(string? requestedPresetName = null, string? requestedVariantName = null)
        {
            D2CoreCatalogCache.EnsureInitialized();

            string selectedGlobalPreset = _settingsManager.Settings.SelectedAffixPreset ?? string.Empty;
            AffixPreset? preset = ResolvePreset(requestedPresetName, selectedGlobalPreset);
            D2CoreBuild? build = ResolveD2CoreBuild(preset, null);
            D2CoreBuildDataVariantJson? variant = ResolveVariant(build, preset, requestedVariantName);

            var classInfo = !string.IsNullOrWhiteSpace(build?.Data.Char)
                ? DetectClassFromCharKey(build.Data.Char)
                : PaperdollArtCache.DetectClass(preset);

            var snapshot = _snapshotService.GetSnapshotCopy();
            bool isChinese = (_settingsManager.Settings.SelectedAppLanguage ?? "zh-CN")
                .StartsWith("zh", StringComparison.OrdinalIgnoreCase)
                || (_settingsManager.Settings.SelectedAffixLanguage ?? "zhCN")
                .StartsWith("zh", StringComparison.OrdinalIgnoreCase);

            var diagnosticReport = CharacterUpgradeDiagnostics.Analyze(
                snapshot,
                preset,
                _affixManager,
                isChinese,
                Path.Combine(AppContext.BaseDirectory, "Data"));

            string buildTitle = build != null && !string.IsNullOrWhiteSpace(build.Name)
                ? build.Name
                : (preset?.Name ?? "未选择构筑");
            string activeVariantName = variant?.Name ?? preset?.SourceVariantName ?? string.Empty;
            string effectivePresetName = preset?.Name ?? string.Empty;
            bool isFilterSynced = !string.IsNullOrWhiteSpace(effectivePresetName) &&
                string.Equals(effectivePresetName, selectedGlobalPreset, StringComparison.OrdinalIgnoreCase);

            var imported = preset != null ? _hub?.FindBuild(preset) : null;
            var variants = imported == null ? BuildVariantSummaries(build, variant, preset)
                : imported.Stages.Select(stage =>
                {
                    var stagePreset = _hub!.FindStagePreset(imported, stage);
                    return (object)new
                    {
                        id = stage.Id, name = stage.Name,
                        isSelected = preset?.SourceStageId is { } selectedStageId
                            ? stage.Id == selectedStageId
                            : stage.Name == activeVariantName,
                        presetName = stagePreset?.Name ?? string.Empty,
                        favorite = stagePreset?.IsFavoriteStage ?? false,
                        gearCount = stage.GearCount, paragonCount = stage.ParagonCount,
                        warPlanCount = 0
                    };
                }).ToList();
            var slots = BuildSlots(diagnosticReport, variant, preset?.ImportedEquipment, classInfo.D2CoreKey, out int validCapturedCount);
            var charms = BuildCharms(variant);
            var runes = BuildRunes(variant, preset);
            var skills = BuildSkills(variant, classInfo.D2CoreKey);
            var paragon = BuildParagon(variant, preset, classInfo.D2CoreKey);
            var warPlan = BuildWarPlan(build, variant, snapshot.WarPlanProgress);
            var guide = BuildGuide(build, variant);
            var affixChecklist = BuildAffixChecklist(slots);
            var expertise = BuildExpertise(variant, classInfo.D2CoreKey);
            var mercenary = BuildMercenary(variant);

            int activeSlotCount = slots.Count > 0 || preset?.ImportedEquipment != null ? slots.Count : diagnosticReport.ActiveSlotCount;
            int capturedSlotCount = slots.Count > 0 || preset?.ImportedEquipment != null ? validCapturedCount : diagnosticReport.CapturedSlotCount;

            return new
            {
                presetName = effectivePresetName,
                stageId = preset?.SourceStageId,
                activeGlobalPreset = selectedGlobalPreset,
                isFilterSynced,
                filterPaused = _settingsManager.Settings.IsPickupFilterPaused,
                completedSlots = preset?.CompletedEquipmentSlots ?? [],
                favorite = preset?.IsFavoriteStage ?? false,
                buildId = build?.Id ?? imported?.Id ?? string.Empty,
                buildTitle = imported?.Title ?? buildTitle,
                variantName = activeVariantName,
                paragonProgressVariantName = preset?.ParagonProgressVariantName,
                classKey = classInfo.D2CoreKey,
                classShortCode = classInfo.ShortCode,
                className = classInfo.ChineseName,
                classIconUrl = $"https://static.d4c.local/class_icon_{classInfo.ShortCode}.png",
                paperdollUrl = PaperdollArtCache.ResolveWebPortraitUrl(classInfo.D2CoreKey),
                overallReadinessPercent = diagnosticReport.OverallReadinessPercent,
                capturedSlotCount,
                activeSlotCount,
                variants,
                slots,
                charms,
                runes,
                skills,
                paragon,
                warPlan,
                guide,
                affixChecklist,
                expertise,
                mercenary
            };
        }

        private AffixPreset? ResolvePreset(string? requestedName, string selectedGlobalName)
        {
            if (!string.IsNullOrWhiteSpace(requestedName))
            {
                var found = _affixManager.AffixPresets.FirstOrDefault(p =>
                    string.Equals(p.Name, requestedName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
            }

            if (!string.IsNullOrWhiteSpace(selectedGlobalName))
            {
                var found = _affixManager.AffixPresets.FirstOrDefault(p =>
                    string.Equals(p.Name, selectedGlobalName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
            }

            return _settingsManager.Settings.IsPickupFilterPaused ? null : _affixManager.AffixPresets.FirstOrDefault();
        }

        private D2CoreBuild? ResolveD2CoreBuild(AffixPreset? preset, string? explicitBuildId)
        {
            var builds = _buildsManagerD2Core.D2CoreBuilds;
            if (builds == null || builds.Count == 0)
                return null;

            if (!string.IsNullOrWhiteSpace(explicitBuildId))
            {
                var byExplicit = builds.FirstOrDefault(b =>
                    string.Equals(b.Id, explicitBuildId.Trim(), StringComparison.OrdinalIgnoreCase));
                return byExplicit;
            }

            if (preset != null)
            {
                if (!string.IsNullOrWhiteSpace(preset.SourceSite) &&
                    CommunityBuildUrlParser.ParseSourceName(preset.SourceSite) != CommunityBuildSource.D2Core)
                    return null;
                if (!string.IsNullOrWhiteSpace(preset.SourceBuildId))
                {
                    var bySourceId = builds.FirstOrDefault(b =>
                        string.Equals(b.Id, preset.SourceBuildId, StringComparison.OrdinalIgnoreCase));
                    return bySourceId;
                }

                var byNamePrefix = builds.FirstOrDefault(b =>
                    !string.IsNullOrWhiteSpace(b.Name) &&
                    preset.Name.StartsWith(b.Name, StringComparison.OrdinalIgnoreCase));
                return byNamePrefix;
            }

            return null;
        }

        private static D2CoreBuildDataVariantJson? ResolveVariant(
            D2CoreBuild? build,
            AffixPreset? preset,
            string? requestedVariantName)
        {
            if (build == null || build.Data.Variants.Count == 0)
                return null;

            if (requestedVariantName == null && preset?.SourceStageId is { } stageId)
            {
                var exact = BuildsHubRpcHandler.D2CoreStageIds(build)
                    .FirstOrDefault(pair => pair.Value == stageId).Key;
                if (exact != null) return exact;
                var matches = build.Data.Variants.Where(v => v.Name == preset.SourceVariantName).Take(2).ToArray();
                return matches.Length == 1 ? matches[0] : null;
            }

            if (!string.IsNullOrWhiteSpace(requestedVariantName))
            {
                var byReq = build.Data.Variants.FirstOrDefault(v =>
                    string.Equals(v.Name, requestedVariantName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (byReq != null) return byReq;
            }

            if (preset != null)
            {
                if (!string.IsNullOrWhiteSpace(preset.SourceVariantName))
                {
                    var bySource = build.Data.Variants.FirstOrDefault(v =>
                        string.Equals(v.Name, preset.SourceVariantName, StringComparison.OrdinalIgnoreCase));
                    if (bySource != null) return bySource;
                }

                string buildTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                var bySuffix = build.Data.Variants.FirstOrDefault(v =>
                    string.Equals($"{buildTitle} - {v.Name}", preset.Name, StringComparison.OrdinalIgnoreCase) ||
                    preset.Name.EndsWith($" - {v.Name}", StringComparison.OrdinalIgnoreCase));
                if (bySuffix != null) return bySuffix;
            }

            return build.Data.Variants.FirstOrDefault();
        }

        private List<object> BuildVariantSummaries(
            D2CoreBuild? build,
            D2CoreBuildDataVariantJson? activeVariant,
            AffixPreset? preset)
        {
            if (build != null && build.Data.Variants.Count > 0)
            {
                string buildTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                return build.Data.Variants.Select(v =>
                {
                    string matchedPresetName = _affixManager.AffixPresets.FirstOrDefault(p =>
                        (string.Equals(p.SourceBuildId, build.Id, StringComparison.OrdinalIgnoreCase) &&
                         string.Equals(p.SourceVariantName, v.Name, StringComparison.OrdinalIgnoreCase)) ||
                        string.Equals(p.Name, $"{buildTitle} - {v.Name}", StringComparison.OrdinalIgnoreCase))?.Name
                        ?? $"{buildTitle} - {v.Name}";

                    return (object)new
                    {
                        name = v.Name,
                        isSelected = ReferenceEquals(v, activeVariant),
                        presetName = matchedPresetName,
                        gearCount = v.Gear?.Count ?? 0,
                        paragonCount = v.Paragon?.Values.Count(p => !p.Deleted) ?? 0,
                        warPlanCount = CountAllocatedWarPlanTrees(v.WarPlan)
                    };
                }).ToList();
            }

            if (preset != null)
            {
                return
                [
                    new
                    {
                        name = preset.Name,
                        isSelected = true,
                        presetName = preset.Name,
                        gearCount = 0,
                        paragonCount = preset.ParagonBoardsList?.Sum(g => g.Count) ?? 0,
                        warPlanCount = 0
                    }
                ];
            }

            return [];
        }

        private List<object> BuildSlots(CharacterDiagnosticReport report, D2CoreBuildDataVariantJson? variant, Dictionary<string, ImportedGear>? equipment, string classKey, out int capturedSlotCount)
        {
            var d2GearMap = BuildD2CoreGearSlotMap(variant);
            var diagBySlot = report.Slots.ToDictionary(s => s.SlotKey, StringComparer.OrdinalIgnoreCase);

            capturedSlotCount = 0;
            var result = new List<object>();
            foreach (string slotKey in SlotOrder)
            {
                var imported = equipment?.GetValueOrDefault(slotKey);
                if (equipment != null && imported == null) continue;
                if (imported == null && !IsSlotAllowedForClass(slotKey, classKey))
                    continue;

                d2GearMap.TryGetValue(slotKey, out var d2Gear);
                diagBySlot.TryGetValue(slotKey, out var diag);
                if (d2GearMap.Count > 0 && d2Gear == null)
                    continue;
                if (d2Gear == null && diag == null && imported == null)
                    continue;
                if (diag?.EquippedItem != null)
                    capturedSlotCount++;

                string slotDisplay = diag?.SlotDisplayName ?? GetSlotDisplayName(slotKey);
                string side = LeftSideSlots.Contains(slotKey, StringComparer.OrdinalIgnoreCase) ? "left" : "right";
                string rarity = ResolveRarity(d2Gear, d2Gear == null ? diag : null);
                string itemName = ResolveSlotItemName(d2Gear, diag, slotDisplay);
                string itemType = !string.IsNullOrWhiteSpace(d2Gear?.ItemType)
                    ? d2Gear.ItemType
                    : MapSlotKeyToItemType(slotKey);
                int itemPower = d2Gear?.ItemPower ?? diag?.EquippedItem?.ItemPower ?? 0;
                int quality = d2Gear?.Quality ?? 0;
                string baseStatText = ResolveBaseStatText(slotKey, itemType, itemPower);
                string dropSource = ResolveDropSource(d2Gear, diag, rarity);

                string slotIconUrl = ResolveSlotStaticIconUrl(slotKey);
                string iconUrl = ResolveGearIconUrl(d2Gear, itemType);
                if (string.IsNullOrWhiteSpace(iconUrl))
                    iconUrl = slotIconUrl;

                var sockets = BuildSockets(d2Gear, slotKey);
                var affixes = BuildSlotAffixes(d2Gear, diag);
                string aspectName = ResolveAspectTitle(d2Gear, diag);
                var (effect, flavorText) = D2CoreCatalogCache.ItemEffect(d2Gear?.Key, rarity is "unique" or "mythic", rarity == "mythic");
                string aspectDesc = effect.Length > 0 ? effect : ResolveAspectDescription(d2Gear);
                if (imported != null)
                {
                    var item = DescribeGear(imported, slotDisplay, diag);
                    itemName = item.Name;
                    aspectName = item.Name;
                    aspectDesc = item.Description;
                    rarity = item.Rarity;
                    if (item.Icon.Length > 0) iconUrl = item.Icon;
                    affixes = item.Affixes;
                    itemPower = 0;
                    baseStatText = string.Empty;
                }
                string aspectIconUrl = rarity is "unique" or "mythic"
                    ? "https://static.d4c.local/unique_icon.png"
                    : "https://static.d4c.local/aspect_icon.png";
                string transfiguredText = !string.IsNullOrWhiteSpace(d2Gear?.TransfiguredAspectName)
                    ? $"赫拉迪姆变体：{d2Gear.TransfiguredAspectName}"
                    : string.Empty;
                string transfiguredIconUrl = !string.IsNullOrWhiteSpace(transfiguredText)
                    ? "https://static.d4c.local/aspect_seasonal.png"
                    : string.Empty;
                string horadricText = d2Gear?.Horadric != null && !string.IsNullOrWhiteSpace(d2Gear.Horadric.Key)
                    ? D2CoreCatalogCache.FormatHoradricAffix(
                        d2Gear.Horadric.Key,
                        d2Gear.Horadric.Rolls,
                        itemPower > 0 ? itemPower : 900,
                        IsTwoHandedItemType(itemType))
                    : string.Empty;
                string horadricKind = d2Gear?.Horadric?.Key.Contains("HellfireTorch", StringComparison.OrdinalIgnoreCase) == true
                    ? "setCount"
                    : (!string.IsNullOrWhiteSpace(horadricText) ? "seal" : string.Empty);

                string liveState = diag?.EquippedItem == null
                    ? "none"
                    : diag.Status switch
                    {
                        SlotUpgradeStatus.Solid => "matched",
                        SlotUpgradeStatus.NeedsEnchant => "partial",
                        _ => "missing"
                    };

                string liveGapText = diag?.EquippedItem != null
                    ? $"{diag.StatusLabel}（命中 {diag.MatchFractionText}）· {diag.RecommendedAction}"
                    : (diag?.RecommendedAction ?? "尚未录入实机装备");

                result.Add(new
                {
                    slotKey,
                    slotDisplayName = slotDisplay,
                    side,
                    rarity,
                    itemName,
                    itemType,
                    itemPower,
                    quality,
                    baseStatText,
                    dropSource,
                    isCore = d2Gear?.Core ?? false,
                    iconUrl,
                    slotIconUrl,
                    sockets,
                    affixes,
                    aspectName,
                    aspectDescription = aspectDesc,
                    flavorText,
                    aspectIconUrl,
                    transfiguredText,
                    transfiguredIconUrl,
                    horadricText,
                    horadricKind,
                    liveState,
                    liveStatus = diag?.Status.ToString() ?? "Missing",
                    liveStatusLabel = diag?.StatusLabel ?? "未录入",
                    liveMatchFraction = diag?.MatchFractionText ?? "0",
                    liveGapText,
                    recommendedAction = diag?.RecommendedAction ?? string.Empty,
                    hasEquipped = diag?.EquippedItem != null
                });
            }

            return result;
        }

        private string ResolveGearIconUrl(D2CoreBuildVariantGearJson? d2Gear, string itemType)
        {
            if (d2Gear != null &&
                d2Gear.Type.Equals("uniqueItem", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(d2Gear.Key))
            {
                return D2CoreAssetCache.ResolveWebAssetUrl("uniqueItem", d2Gear.Key, D2CoreAssetCache.GetUniqueItemUrl(d2Gear.Key));
            }

            string baseUrl = D2CoreAssetCache.GetBaseItemUrl(itemType);
            return D2CoreAssetCache.ResolveWebAssetUrl("baseitem", itemType, baseUrl);
        }

        private List<object> BuildSockets(D2CoreBuildVariantGearJson? d2Gear, string slotKey)
        {
            if (d2Gear == null || d2Gear.Sockets.Count == 0)
                return [];

            return d2Gear.Sockets.Select(s =>
            {
                bool isRune = s.Type.Equals("rune", StringComparison.OrdinalIgnoreCase);
                string iconId = ExtractJsonStringOrNumber(s.Icon);
                string runeId = s.Key.StartsWith("Item_", StringComparison.OrdinalIgnoreCase) ? s.Key : $"Item_{s.Key}";
                var (name, effect) = isRune
                    ? (ResolveRuneTitle(runeId, s.Key), ResolveRuneEffect(runeId))
                    : DescribeGemSocket(s.Key, slotKey);
                string iconUrl = string.IsNullOrWhiteSpace(iconId)
                    ? string.Empty
                    : (isRune
                        ? D2CoreAssetCache.ResolveWebAssetUrl("rune", iconId, D2CoreAssetCache.GetRuneUrl(iconId))
                        : D2CoreAssetCache.ResolveWebAssetUrl("gem", iconId, D2CoreAssetCache.GetGemUrl(iconId)));

                return (object)new
                {
                    type = isRune ? "rune" : "gem",
                    name,
                    iconUrl,
                    effect
                };
            }).ToList();
        }

        private List<object> BuildSlotAffixes(D2CoreBuildVariantGearJson? d2Gear, SlotDiagnosticReport? diag)
        {
            var matchedSet = new HashSet<string>(diag?.MatchedAffixNames ?? [], StringComparer.OrdinalIgnoreCase);

            if (d2Gear != null && d2Gear.Mods.Count > 0)
            {
                static bool AddsQuality(string key) => key is "X2_Transfiguration_AddQuality" or "X2_Transfiguration_AddQuality_Lesser";
                double gearQuality = d2Gear.Quality + (d2Gear.Mods.FirstOrDefault(m => AddsQuality(m.Name))?.Value ?? 0);
                return d2Gear.Mods.Select(m =>
                {
                    bool isTempered = m.Name.Contains("Tempered", StringComparison.OrdinalIgnoreCase);
                    var (label, valText) = FormatAuthorModParts(m, AddsQuality(m.Name) ? 0 : gearQuality, d2Gear.ItemPower, IsTwoHandedItemType(d2Gear.ItemType), AddsQuality(m.Name));
                    int critTier = Math.Clamp(m.CritLevel, 0, 3);
                    bool isMatched = matchedSet.Any(n => label.Contains(n, StringComparison.OrdinalIgnoreCase) || n.Contains(label, StringComparison.OrdinalIgnoreCase));

                    return (object)new
                    {
                        label,
                        value = valText,
                        greater = m.Greater,
                        tempered = isTempered,
                        masterworkTier = critTier,
                        matched = isMatched,
                        missing = diag?.EquippedItem != null && !isMatched
                    };
                }).ToList();
            }

            if (diag != null)
            {
                var list = new List<object>();
                foreach (string m in diag.MatchedAffixNames)
                    list.Add(new { label = m, value = (string?)null, greater = false, tempered = false, masterworkTier = 0, matched = true, missing = false });
                foreach (string miss in diag.MissingAffixNames)
                    list.Add(new { label = miss, value = (string?)null, greater = false, tempered = false, masterworkTier = 0, matched = false, missing = diag.EquippedItem != null });
                return list;
            }

            return [];
        }

        private (string Label, string? Value) FormatAuthorModParts(D2CoreBuildVariantGearModJson mod, double gearQuality, int power, bool twoHanded, bool addsQuality)
        {
            var info = _affixManager.GetAffixInfoByIdName(mod.Name);
            string template = !string.IsNullOrWhiteSpace(info?.Description)
                ? info.Description
                : (!string.IsNullOrWhiteSpace(info?.DescriptionClean) ? info.DescriptionClean : BuildSectionFormatter.FormatCharms(mod.Name));

            bool greater = mod.Greater && !addsQuality;
            double multiplier = D2CoreCatalogCache.AffixMultiplier(gearQuality, greater, mod.CritLevel);
            if (mod.Value.HasValue && template.Contains('#', StringComparison.Ordinal))
            {
                var (number, range) = D2CoreCatalogCache.FormatRoll(mod.Name, power, mod.Value.Value,
                    multiplier, template.Contains('%') && Math.Abs(mod.Value.Value) <= 5, greater, twoHanded);
                return (template.Replace("#", number, StringComparison.Ordinal) + (range.Length > 0 ? " " + range : ""), null);
            }

            if (mod.Value.HasValue && mod.Value.Value != 0)
            {
                double v = mod.Value.Value * multiplier;
                string numText = Math.Abs(v - Math.Round(v)) < 0.05
                    ? Math.Round(v).ToString("0", CultureInfo.InvariantCulture)
                    : v.ToString("0.0", CultureInfo.InvariantCulture);
                return (template, numText);
            }

            return (template, null);
        }

        private string ResolveAspectTitle(D2CoreBuildVariantGearJson? d2Gear, SlotDiagnosticReport? diag)
        {
            if (d2Gear != null && !string.IsNullOrWhiteSpace(d2Gear.Name))
                return d2Gear.Name;
            return diag?.ExpectedAspectOrUniqueName ?? string.Empty;
        }

        private string ResolveAspectDescription(D2CoreBuildVariantGearJson? d2Gear)
        {
            if (d2Gear == null) return string.Empty;

            if (d2Gear.Type.Equals("uniqueItem", StringComparison.OrdinalIgnoreCase))
            {
                string key = d2Gear.Key ?? string.Empty;
                string trimmedKey = key.EndsWith("_x2", StringComparison.OrdinalIgnoreCase) ? key[..^3] : key;
                var u = _affixManager.Uniques.FirstOrDefault(x =>
                            x.IdNameItem.Equals(key, StringComparison.OrdinalIgnoreCase) ||
                            x.IdNameItemActor.Equals(key, StringComparison.OrdinalIgnoreCase) ||
                            x.IdName.Equals(key, StringComparison.OrdinalIgnoreCase) ||
                            x.IdNameItemList.Any(id => id.Equals(key, StringComparison.OrdinalIgnoreCase)))
                     ?? (!string.IsNullOrWhiteSpace(trimmedKey)
                        ? _affixManager.Uniques.FirstOrDefault(x =>
                            x.IdNameItem.Equals(trimmedKey, StringComparison.OrdinalIgnoreCase) ||
                            x.IdNameItemActor.Equals(trimmedKey, StringComparison.OrdinalIgnoreCase) ||
                            x.IdName.Equals(trimmedKey, StringComparison.OrdinalIgnoreCase))
                        : null)
                     ?? (!string.IsNullOrWhiteSpace(d2Gear.Name)
                        ? _affixManager.Uniques.FirstOrDefault(x => x.Name.Equals(d2Gear.Name, StringComparison.OrdinalIgnoreCase))
                        : null);

                return CleanItemFlavorDescription(u?.Description, u?.DescriptionClean);
            }

            if (!string.IsNullOrWhiteSpace(d2Gear.Key))
            {
                string cleanKey = d2Gear.Key.StartsWith("Affix_", StringComparison.OrdinalIgnoreCase)
                    ? d2Gear.Key["Affix_".Length..]
                    : d2Gear.Key;
                string trimmedKey = cleanKey.EndsWith("_x2", StringComparison.OrdinalIgnoreCase) ? cleanKey[..^3] : cleanKey;
                string cleanName = (d2Gear.Name ?? string.Empty).Replace("之威能", string.Empty, StringComparison.Ordinal).Replace("威能", string.Empty, StringComparison.Ordinal).Trim();

                var a = _affixManager.Aspects.FirstOrDefault(x => x.IdName.Equals(cleanKey, StringComparison.OrdinalIgnoreCase))
                     ?? (!string.IsNullOrWhiteSpace(trimmedKey)
                        ? _affixManager.Aspects.FirstOrDefault(x => x.IdName.Equals(trimmedKey, StringComparison.OrdinalIgnoreCase))
                        : null)
                     ?? _affixManager.Aspects.FirstOrDefault(x => x.IdNameList.Any(id =>
                            id.Equals(cleanKey, StringComparison.OrdinalIgnoreCase) ||
                            (!string.IsNullOrWhiteSpace(trimmedKey) && id.Equals(trimmedKey, StringComparison.OrdinalIgnoreCase))))
                     ?? (!string.IsNullOrWhiteSpace(d2Gear.Name)
                        ? _affixManager.Aspects.FirstOrDefault(x =>
                            !string.IsNullOrWhiteSpace(x.Name) &&
                            (x.Name.Equals(d2Gear.Name, StringComparison.OrdinalIgnoreCase) ||
                             x.Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase)))
                        : null);

                return CleanItemFlavorDescription(a?.Description, a?.DescriptionClean);
            }

            return string.Empty;
        }

        private static string CleanItemFlavorDescription(string? description, string? fallbackClean)
        {
            string raw = !string.IsNullOrWhiteSpace(description) ? description : (fallbackClean ?? string.Empty);
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            return Regex.Replace(raw.Replace("\r\n", "\n"), @"\n{2,}", "\n").Trim();
        }

        private object BuildCharms(D2CoreBuildDataVariantJson? variant)
        {
            if (variant == null || variant.Charms.ValueKind != JsonValueKind.Array)
            {
                return new
                {
                    seal = (object?)null,
                    items = Array.Empty<object>(),
                    sets = Array.Empty<object>()
                };
            }

            object? sealItem = null;
            var charmItems = new List<object>();
            var setCounts = new Dictionary<string, (string SetName, int CharmCount, int GearBonusCount, CatalogCharmSetInfo? Info)>(StringComparer.OrdinalIgnoreCase);

            foreach (var el in variant.Charms.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object) continue;

                string key = el.TryGetProperty("key", out var kp) ? kp.GetString() ?? string.Empty : string.Empty;
                string type = el.TryGetProperty("type", out var tp) ? tp.GetString() ?? string.Empty : string.Empty;
                string quality = el.TryGetProperty("itemQuality", out var qp) ? qp.GetString() ?? string.Empty : string.Empty;
                bool isMythic = el.TryGetProperty("mythic", out var mp) && mp.ValueKind == JsonValueKind.True;
                int itemPower = el.TryGetProperty("itemPower", out var ipEl) && ipEl.ValueKind == JsonValueKind.Number ? ipEl.GetInt32() : 0;
                if (isMythic) quality = "Mythic";

                var catalogCharm = D2CoreCatalogCache.TryGetCharmOrSeal(key);
                if (catalogCharm != null && string.IsNullOrWhiteSpace(quality))
                    quality = catalogCharm.Quality;

                string iconId = ExtractJsonStringOrNumber(el, "icon");
                string fullName = !string.IsNullOrWhiteSpace(catalogCharm?.Name) ? catalogCharm.Name : FormatCharmName(key);
                string iconUrl = !string.IsNullOrWhiteSpace(iconId)
                    ? D2CoreAssetCache.ResolveWebAssetUrl("talisman", iconId, D2CoreAssetCache.GetTalismanUrl(iconId))
                    : string.Empty;

                var mods = new List<string>();
                if (catalogCharm != null && catalogCharm.AffixDescs.Count > 0)
                    mods.AddRange(catalogCharm.AffixDescs);

                if (el.TryGetProperty("mods", out var modsEl) && modsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var m in modsEl.EnumerateArray())
                    {
                        if (m.ValueKind != JsonValueKind.Object) continue;
                        string mName = m.TryGetProperty("name", out var mn) ? mn.GetString() ?? string.Empty : string.Empty;
                        double? val = m.TryGetProperty("value", out var mv) && mv.ValueKind == JsonValueKind.Number ? mv.GetDouble() : null;
                        if (string.IsNullOrWhiteSpace(mName)) continue;

                        string localizedMod = D2CoreCatalogCache.FormatCharmAffix(mName, val);
                        mods.Add(!string.IsNullOrWhiteSpace(localizedMod)
                            ? localizedMod
                            : (val.HasValue ? $"{BuildSectionFormatter.FormatCharms(mName)} ({val:0.##})" : BuildSectionFormatter.FormatCharms(mName)));
                    }
                }

                string setKey = catalogCharm?.SetKey ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(setKey))
                {
                    var setInfo = D2CoreCatalogCache.TryGetCharmSet(setKey);
                    string setName = !string.IsNullOrWhiteSpace(setInfo?.Name) ? setInfo.Name : setKey;
                    setCounts[setKey] = setCounts.TryGetValue(setKey, out var cur)
                        ? (setName, cur.CharmCount + 1, cur.GearBonusCount, setInfo)
                        : (setName, 1, 0, setInfo);
                }

                var dto = new
                {
                    key,
                    name = fullName,
                    rarity = MapRarityName(quality),
                    qualityLabel = FormatCharmQualityLabel(quality),
                    itemPower,
                    iconUrl,
                    setKey,
                    affixes = mods,
                    isSeal = type.Equals("HoradricSeal", StringComparison.OrdinalIgnoreCase) || key.Contains("Seal", StringComparison.OrdinalIgnoreCase)
                };

                if (sealItem == null && dto.isSeal)
                    sealItem = dto;
                else
                    charmItems.Add(dto);
            }

            // 统计装备上的 S16 赫拉迪姆套装计数（例如：HellfireTorch_Sorc_03_IQM -> 装备附加计数 +1）
            foreach (var g in variant.Gear.Values)
            {
                string? hKey = g.Horadric?.Key;
                if (string.IsNullOrWhiteSpace(hKey)) continue;
                var hInfo = D2CoreCatalogCache.TryGetHoradricAffix(hKey);
                string? sKey = hInfo?.SetKey;
                if (string.IsNullOrWhiteSpace(sKey)) continue;
                if (!hKey.Contains("HellfireTorch", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(hInfo?.Kind, "setCount", StringComparison.OrdinalIgnoreCase))
                    continue;

                var setInfo = D2CoreCatalogCache.TryGetCharmSet(sKey);
                string setName = !string.IsNullOrWhiteSpace(setInfo?.Name) ? setInfo.Name : sKey;
                setCounts[sKey] = setCounts.TryGetValue(sKey, out var cur)
                    ? (setName, cur.CharmCount, cur.GearBonusCount + 1, setInfo)
                    : (setName, 0, 1, setInfo);
            }

            var sets = setCounts.Select(pair =>
            {
                var entry = pair.Value;
                int total = entry.CharmCount + entry.GearBonusCount;
                return new
                {
                    setKey = pair.Key,
                    setName = entry.SetName,
                    charmCount = entry.CharmCount,
                    gearBonusCount = entry.GearBonusCount,
                    equippedCount = total,
                    bonuses = entry.Info?.Bonuses.Select(b => new
                    {
                        required = b.Required,
                        active = total >= b.Required,
                        description = string.Join("；", b.AffixDescs)
                    }).ToList() ?? []
                };
            }).ToList();

            return new
            {
                seal = sealItem,
                items = charmItems,
                sets
            };
        }

        private List<object> BuildRunes(D2CoreBuildDataVariantJson? variant, AffixPreset? preset)
        {
            var pairs = new List<object>();

            if (variant != null)
            {
                foreach (var g in variant.Gear.Values)
                {
                    var runes = g.Sockets.Where(s => s.Type.Equals("rune", StringComparison.OrdinalIgnoreCase)).ToList();
                    for (int i = 0; i + 1 < runes.Count; i += 2)
                    {
                        pairs.Add(CreateRunePairDto(
                            runes[i].Key,
                            ExtractJsonStringOrNumber(runes[i].Icon),
                            runes[i + 1].Key,
                            ExtractJsonStringOrNumber(runes[i + 1].Icon)));
                    }
                }
            }
            else if (preset != null && preset.ItemRunes.Count > 0)
            {
                var conds = preset.ItemRunes.Where(r => r.Id.Contains("Condition", StringComparison.OrdinalIgnoreCase)).ToList();
                var effs = preset.ItemRunes.Where(r => r.Id.Contains("Effect", StringComparison.OrdinalIgnoreCase)).ToList();
                int count = Math.Min(conds.Count, effs.Count);
                for (int i = 0; i < count; i++)
                {
                    pairs.Add(CreateRunePairDto(conds[i].Id, string.Empty, effs[i].Id, string.Empty));
                }
            }

            return pairs;
        }

        private object CreateRunePairDto(string condKey, string condIconId, string effKey, string effIconId)
        {
            string cId = condKey.StartsWith("Item_", StringComparison.OrdinalIgnoreCase) ? condKey : $"Item_{condKey}";
            string eId = effKey.StartsWith("Item_", StringComparison.OrdinalIgnoreCase) ? effKey : $"Item_{effKey}";

            return new
            {
                ritualName = ResolveRuneTitle(cId, condKey),
                ritualDescription = ResolveRuneEffect(cId),
                ritualIconUrl = !string.IsNullOrWhiteSpace(condIconId)
                    ? D2CoreAssetCache.ResolveWebAssetUrl("rune", condIconId, D2CoreAssetCache.GetRuneUrl(condIconId))
                    : string.Empty,
                invocationName = ResolveRuneTitle(eId, effKey),
                invocationDescription = ResolveRuneEffect(eId),
                invocationIconUrl = !string.IsNullOrWhiteSpace(effIconId)
                    ? D2CoreAssetCache.ResolveWebAssetUrl("rune", effIconId, D2CoreAssetCache.GetRuneUrl(effIconId))
                    : string.Empty
            };
        }

        private object BuildSkills(D2CoreBuildDataVariantJson? variant, string d2CoreClassKey)
        {
            var allocations = variant?.Skill.ValueKind == JsonValueKind.Object
                ? variant.Skill.EnumerateObject()
                    .Where(p => p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int rank) && rank > 0)
                    .ToDictionary(p => p.Name, p => p.Value.GetInt32(), StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var unknownAllocations = new Dictionary<string, int>();
            var branches = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (id, points) in allocations)
            {
                int separator = id.IndexOf('_');
                if (separator < 0) continue;
                string parentId = id[..separator];
                string branchId = id[(separator + 1)..];
                var parent = D2CoreCatalogCache.TryGetSkillById(parentId);
                if (parent == null || !parent.Mods.Any(mod => mod.Id == branchId))
                {
                    unknownAllocations[id] = points;
                    continue;
                }
                if (!branches.TryGetValue(parentId, out var invested))
                    branches[parentId] = invested = new Dictionary<string, int>();
                invested[branchId] = points;
            }

            int BranchPoints(string parent, string branch) =>
                branches.TryGetValue(parent, out var invested) ? invested.GetValueOrDefault(branch) : 0;

            var activeBar = new List<object>();
            var equippedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lookup = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            if (variant != null && variant.EquipSkills.ValueKind == JsonValueKind.Array)
            {
                foreach (var sk in variant.EquipSkills.EnumerateArray())
                {
                    string key = sk.TryGetProperty("key", out var kp) ? kp.GetString() ?? string.Empty : string.Empty;
                    int rank = sk.TryGetProperty("rank", out var rp) && rp.ValueKind == JsonValueKind.Number ? rp.GetInt32() : 1;
                    string iconId = ExtractJsonStringOrNumber(sk, "icon");

                    var rawMods = new List<string>();
                    if (sk.TryGetProperty("mods", out var mp) && mp.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var m in mp.EnumerateArray())
                        {
                            if (m.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(m.GetString()))
                                rawMods.Add(m.GetString()!);
                        }
                    }

                    var catSkill = D2CoreCatalogCache.TryGetSkillByKeyOrIcon(key, iconId);
                    if (catSkill != null && !string.IsNullOrWhiteSpace(catSkill.Id))
                        equippedIds.Add(catSkill.Id);

                    string display = !string.IsNullOrWhiteSpace(catSkill?.Name) ? catSkill.Name : FormatSkillKey(key);
                    string desc = catSkill?.GetRankedDescription(rank) ?? string.Empty;
                    string iconUrl = !string.IsNullOrWhiteSpace(iconId)
                        ? D2CoreAssetCache.ResolveWebAssetUrl("skill", iconId, D2CoreAssetCache.GetSkillUrl(iconId))
                        : (!string.IsNullOrWhiteSpace(catSkill?.Icon)
                            ? D2CoreAssetCache.ResolveWebAssetUrl("skill", catSkill.Icon, D2CoreAssetCache.GetSkillUrl(catSkill.Icon))
                            : string.Empty);

                    var resolvedMods = catSkill?.Mods
                        .Where(mod => BranchPoints(catSkill.Id, mod.Id) > 0 ||
                            rawMods.Any(raw => catSkill.ModsByIdOrEngName.TryGetValue(raw, out var match) && match == mod))
                        .Select(mod => new
                        {
                            name = string.IsNullOrWhiteSpace(mod.Name) ? mod.EngName : mod.Name,
                            description = mod.Desc,
                            isMajorVariant = mod.IsMajorVariant,
                            points = BranchPoints(catSkill.Id, mod.Id)
                        }).ToList() ?? [];
                    var unresolvedMods = rawMods
                        .Where(raw => catSkill == null || !catSkill.ModsByIdOrEngName.ContainsKey(raw))
                        .Select(raw => new { name = raw, description = "当前技能目录未识别此分支。", isMajorVariant = false, points = 0 });
                    resolvedMods.AddRange(unresolvedMods);

                    string primaryVariant = resolvedMods.FirstOrDefault(m => m.isMajorVariant)?.name
                        ?? resolvedMods.FirstOrDefault()?.name ?? "基础主动";

                    var barItem = new
                    {
                        id = catSkill?.Id ?? key,
                        key,
                        name = display,
                        rank,
                        iconUrl,
                        description = desc,
                        primaryVariant,
                        mods = resolvedMods
                    };

                    activeBar.Add(barItem);
                    if (!string.IsNullOrWhiteSpace(display))
                        lookup.TryAdd(display, new { name = display, rank, description = desc, category = catSkill?.PrimaryCategory ?? "主动技能" });
                }
            }

            var grouped = new Dictionary<string, List<object>>(StringComparer.OrdinalIgnoreCase);
            int totalPoints = allocations.Values.Sum();
            foreach (string id in allocations.Keys.Where(id => !id.Contains('_')).Concat(branches.Keys).Distinct())
            {
                int rank = allocations.GetValueOrDefault(id);
                var catSkill = D2CoreCatalogCache.TryGetSkillById(id);
                if (catSkill == null)
                {
                    unknownAllocations[id] = rank;
                    continue;
                }
                string name = string.IsNullOrWhiteSpace(catSkill.Name) ? $"技能 {id}" : catSkill.Name;
                string category = string.IsNullOrWhiteSpace(catSkill.PrimaryCategory) ? "其他技能" : catSkill.PrimaryCategory;
                string desc = rank > 0 ? catSkill.GetRankedDescription(rank) : string.Empty;
                string iconUrl = !string.IsNullOrWhiteSpace(catSkill?.Icon)
                    ? D2CoreAssetCache.ResolveWebAssetUrl("skill", catSkill.Icon, D2CoreAssetCache.GetSkillUrl(catSkill.Icon))
                    : string.Empty;

                if (!grouped.TryGetValue(category, out var list))
                {
                    list = [];
                    grouped[category] = list;
                }

                bool isEquipped = catSkill != null && equippedIds.Contains(catSkill.Id);
                var mods = catSkill?.Mods.Select(m => new
                {
                    name = !string.IsNullOrWhiteSpace(m.Name) ? m.Name : m.EngName,
                    description = m.Desc,
                    isMajorVariant = m.IsMajorVariant,
                    points = BranchPoints(id, m.Id)
                }).OrderByDescending(m => m.points).ToList() ?? [];

                list.Add(new
                {
                    id,
                    key = catSkill?.Key ?? string.Empty,
                    name,
                    rank,
                    isActiveSkill = catSkill?.IsActive ?? false,
                    isEquippedBar = isEquipped,
                    category,
                    iconUrl,
                    description = desc,
                    mods
                });

                lookup.TryAdd(name, new { name, rank, description = desc, category });
            }

            var groups = grouped.Select(kv => new
            {
                category = kv.Key,
                skills = kv.Value
            }).ToList();

            return new
            {
                activeBar,
                groups,
                totalPoints,
                skillLookup = lookup,
                unknownAllocations
            };
        }

        private object BuildParagon(D2CoreBuildDataVariantJson? variant, AffixPreset? preset, string d2CoreClassKey)
        {
            const int gridSize = 21;
            var boardDtos = new List<object>();
            int totalActiveNodes = 0;

            if (variant != null && variant.Paragon.Count > 0)
            {
                var ordered = variant.Paragon
                    .Where(kv => !kv.Value.Deleted)
                    .OrderBy(kv => kv.Value.Index)
                    .ToList();

                foreach (var (boardKey, boardData) in ordered)
                {
                    var boardDef = D2CoreCatalogCache.TryGetParagonBoard(d2CoreClassKey, boardKey);
                    string boardName = !string.IsNullOrWhiteSpace(boardDef?.Name)
                        ? boardDef.Name
                        : _affixManager.GetParagonBoardLocalisation(boardKey);

                    int rot = ((boardData.Rotate % 4) + 4) % 4;
                    string glyphRaw = boardData.Glyph?.Values.FirstOrDefault() ?? string.Empty;
                    int glyphRank = boardData.GlyphRank?.Values.FirstOrDefault() ?? 0;
                    var glyphDef = !string.IsNullOrWhiteSpace(glyphRaw)
                        ? D2CoreCatalogCache.TryGetParagonGlyph(d2CoreClassKey, glyphRaw)
                        : null;
                    string glyphName = !string.IsNullOrWhiteSpace(glyphDef?.Name)
                        ? glyphDef.Name
                        : ResolveGlyphName(glyphRaw);
                    string glyphIconUrl = !string.IsNullOrWhiteSpace(glyphDef?.Icon)
                        ? D2CoreAssetCache.ResolveWebAssetUrl("glyph", glyphDef.Icon, D2CoreAssetCache.GetGlyphIconUrl(glyphDef.Icon))
                        : string.Empty;

                    var rawActive = new List<(int R, int C, string Key)>();
                    foreach (string entry in boardData.Data)
                    {
                        string[] parts = entry.Split('_', 3);
                        if (parts.Length >= 3 && int.TryParse(parts[0], out int r) && int.TryParse(parts[1], out int c))
                            rawActive.Add((r, c, parts[2]));
                    }

                    bool rotateActiveCoords = false;
                    if (rot != 0 && boardDef != null && boardDef.Rows.Count >= gridSize && rawActive.Count > 0)
                    {
                        int matchRaw = 0;
                        foreach (var (r, c, key) in rawActive.Take(12))
                        {
                            if (r >= 0 && r < boardDef.Rows.Count && c >= 0 && c < boardDef.Rows[r].Length &&
                                string.Equals(boardDef.Rows[r][c], key, StringComparison.OrdinalIgnoreCase))
                            {
                                matchRaw++;
                            }
                        }
                        rotateActiveCoords = matchRaw > 0;
                    }

                    var activeMap = new Dictionary<(int R, int C), string>();
                    foreach (var (r, c, key) in rawActive)
                    {
                        var (fr, fc) = rotateActiveCoords ? RotateCoord(r, c, gridSize, rot) : (r, c);
                        if (fr >= 0 && fr < gridSize && fc >= 0 && fc < gridSize)
                            activeMap[(fr, fc)] = key;
                    }

                    var cellKeyMap = new Dictionary<(int R, int C), string>();
                    if (boardDef != null)
                    {
                        for (int r = 0; r < boardDef.Rows.Count && r < gridSize; r++)
                        {
                            string[] cols = boardDef.Rows[r];
                            for (int c = 0; c < cols.Length && c < gridSize; c++)
                            {
                                string nk = cols[c];
                                if (string.IsNullOrWhiteSpace(nk)) continue;
                                var (fr, fc) = RotateCoord(r, c, gridSize, rot);
                                cellKeyMap[(fr, fc)] = nk;
                            }
                        }
                    }

                    foreach (var kv in activeMap)
                        cellKeyMap.TryAdd(kv.Key, kv.Value);

                    (int R, int C)? socketCoord = null;
                    foreach (var kv in cellKeyMap)
                    {
                        if (kv.Value.Contains("Socket", StringComparison.OrdinalIgnoreCase))
                        {
                            socketCoord = kv.Key;
                            break;
                        }
                    }

                    int glyphRadius = glyphRank >= 46
                        ? 5
                        : glyphRank >= 15
                            ? 4
                            : (glyphRank > 0 || !string.IsNullOrWhiteSpace(glyphRaw) ? 4 : 3);

                    var cells = new List<object>(cellKeyMap.Count);
                    var keyNodes = new List<object>();

                    foreach (var ((r, c), nodeKey) in cellKeyMap.OrderBy(kv => kv.Key.R).ThenBy(kv => kv.Key.C))
                    {
                        bool isActive = activeMap.ContainsKey((r, c));
                        bool isSocket = nodeKey.Contains("Socket", StringComparison.OrdinalIgnoreCase);
                        bool isStart = nodeKey.StartsWith("StartNode", StringComparison.OrdinalIgnoreCase);
                        bool isGate = nodeKey.Contains("Gate", StringComparison.OrdinalIgnoreCase);

                        var nodeDef = D2CoreCatalogCache.TryGetParagonNode(d2CoreClassKey, nodeKey);
                        int rarity = nodeDef?.Rarity ?? 0;
                        string title = FormatParagonNodeTitle(nodeKey, nodeDef, isSocket, isStart, isGate, glyphName);
                        string desc = isSocket
                            ? (glyphDef != null
                                ? string.Join(" · ", new[] { glyphDef.FormatEffectDesc(glyphRank), glyphDef.BonusDesc }.Where(s => !string.IsNullOrWhiteSpace(s)))
                                : "雕文插槽")
                            : (!string.IsNullOrWhiteSpace(nodeDef?.Desc) ? nodeDef.Desc : nodeKey);
                        if (isSocket && string.IsNullOrWhiteSpace(desc))
                            desc = "雕文插槽";
                        var (statType, statAmount) = ParseParagonStat(nodeKey, desc);

                        bool inGlyphRadius = false;
                        if (socketCoord.HasValue)
                        {
                            int dr = Math.Abs(r - socketCoord.Value.R);
                            int dc = Math.Abs(c - socketCoord.Value.C);
                            inGlyphRadius = (dr + dc) <= glyphRadius && (dr + dc) > 0;
                        }

                        cells.Add(new
                        {
                            row = r,
                            col = c,
                            key = nodeKey,
                            name = title,
                            description = desc,
                            rarity,
                            iconIndex = nodeDef?.IconIndex ?? -1,
                            isActive,
                            isSocket,
                            isStart,
                            isGate,
                            inGlyphRadius,
                            statType,
                            statAmount
                        });

                        if (isActive && (rarity >= 3 || isSocket || isGate))
                        {
                            keyNodes.Add(new
                            {
                                row = r,
                                col = c,
                                name = title,
                                description = desc,
                                rarity,
                                isSocket,
                                isGate
                            });
                        }
                    }

                    int activeCount = activeMap.Count;
                    totalActiveNodes += activeCount;

                    boardDtos.Add(new
                    {
                        boardKey,
                        boardName,
                        index = boardData.Index,
                        rotate = rot,
                        rotateLabel = rot switch
                        {
                            1 => "旋转 1 次",
                            2 => "旋转 2 次",
                            3 => "旋转 3 次",
                            _ => "不旋转"
                        },
                        worldX = boardData.X,
                        worldY = boardData.Y,
                        activeCount,
                        glyph = string.IsNullOrWhiteSpace(glyphRaw) && string.IsNullOrWhiteSpace(glyphName)
                            ? null
                            : new
                            {
                                key = glyphRaw,
                                name = glyphName,
                                iconUrl = glyphIconUrl,
                                rank = glyphRank,
                                maxRank = glyphDef?.MaxRank ?? 150,
                                effectDesc = glyphDef?.FormatEffectDesc(glyphRank) ?? string.Empty,
                                bonusDesc = glyphDef?.BonusDesc ?? string.Empty,
                                legendaryBonusDesc = glyphDef?.LegendaryBonusDesc ?? string.Empty,
                                socketRow = socketCoord?.R ?? 10,
                                socketCol = socketCoord?.C ?? 10
                            },
                        cells,
                        keyNodes
                    });
                }
            }
            else if (preset != null && preset.ParagonBoardsList.Count > 0)
            {
                bool chinese = _settingsManager.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                var boards = preset.ParagonBoardsList.SelectMany(g => g).ToList();
                for (int i = 0; i < boards.Count; i++)
                {
                    var b = boards[i];
                    // Imported node coordinates already include the rotation.
                    int turns = b.Rotation switch { "90°" => 1, "180°" => 2, "270°" => 3, _ => 0 };
                    var cells = new List<object>();
                    int activeCount = 0;
                    for (int idx = 0; idx < b.Nodes.Length && idx < gridSize * gridSize; idx++)
                    {
                        int r = idx / gridSize;
                        int c = idx % gridSize;
                        bool active = b.Nodes[idx];
                        if (active) activeCount++;
                        cells.Add(new
                        {
                            row = r,
                            col = c,
                            key = $"Cell_{r}_{c}",
                            name = $"节点 ({r}, {c})",
                            description = string.Empty,
                            rarity = 0,
                            iconIndex = -1,
                            isActive = active,
                            isSocket = r == 10 && c == 10,
                            isStart = false,
                            isGate = false,
                            inGlyphRadius = (Math.Abs(r - 10) + Math.Abs(c - 10)) <= 4 && (r != 10 || c != 10),
                            statType = "none",
                            statAmount = 0
                        });
                    }
                    totalActiveNodes += activeCount;
                    boardDtos.Add(new
                    {
                        boardKey = $"PresetBoard_{i}",
                        originalBoardName = b.Name,
                        boardName = chinese ? ImportedParagonName(b.Name, d2CoreClassKey, false) : b.Name,
                        index = i,
                        rotate = turns,
                        rotateLabel = turns > 0 ? $"旋转 {turns} 次" : b.Rotation == "0°" ? "不旋转" : "旋转未知",
                        worldX = 0,
                        worldY = -i,
                        activeCount,
                        glyph = string.IsNullOrWhiteSpace(b.Glyph) ? null : new
                        {
                            key = b.Glyph,
                            name = chinese ? ImportedParagonName(b.Glyph, d2CoreClassKey, true) : b.Glyph,
                            iconUrl = string.Empty,
                            rank = 0,
                            maxRank = 150,
                            effectDesc = string.Empty,
                            bonusDesc = string.Empty,
                            legendaryBonusDesc = string.Empty,
                            socketRow = 10,
                            socketCol = 10
                        },
                        cells,
                        keyNodes = Array.Empty<object>()
                    });
                }
            }

            return new
            {
                totalActiveNodes,
                boards = boardDtos
            };
        }

        private object BuildWarPlan(
            D2CoreBuild? build,
            D2CoreBuildDataVariantJson? variant,
            Dictionary<string, List<int>> savedProgress)
        {
            D2CoreBuildDataVariantJson? sourceVariant = null;
            string sourceVariantName = variant?.Name ?? string.Empty;
            bool isFallbackPeer = false;

            if (variant != null && HasAllocatedWarPlan(variant.WarPlan))
            {
                sourceVariant = variant;
            }
            else if (build != null)
            {
                sourceVariant = build.Data.Variants.FirstOrDefault(v => HasAllocatedWarPlan(v.WarPlan));
                if (sourceVariant != null)
                {
                    sourceVariantName = sourceVariant.Name;
                    isFallbackPeer = true;
                }
            }

            var allTrees = D2CoreCatalogCache.GetAllWarPlanTrees();
            var trees = new List<object>();

            foreach (var tree in allTrees)
            {
                var allocMap = new Dictionary<int, int>();
                int allocatedPoints = 0;

                if (sourceVariant != null &&
                    sourceVariant.WarPlan.ValueKind == JsonValueKind.Object &&
                    sourceVariant.WarPlan.TryGetProperty(tree.Key, out var treeObj) &&
                    treeObj.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in treeObj.EnumerateObject())
                    {
                        int rank = prop.Value.ValueKind == JsonValueKind.Number ? prop.Value.GetInt32() : 0;
                        if (rank > 0 && int.TryParse(prop.Name, out int nodeId))
                        {
                            allocMap[nodeId] = rank;
                            allocatedPoints += rank;
                        }
                    }
                }

                int budget = tree.MaxPoints > 0
                    ? tree.MaxPoints
                    : (tree.Key switch { "Warplans_General" => 12, "Warplans_Seasonal_General" => 132, _ => 7 });

                var userHistory = savedProgress.TryGetValue(tree.Key, out var hist) ? hist : [];

                var nodes = tree.Nodes.Select(n =>
                {
                    int allocRank = allocMap.TryGetValue(n.Id, out int r) ? r : 0;
                    string iconUrl = !string.IsNullOrWhiteSpace(n.Icon)
                        ? D2CoreAssetCache.ResolveWebAssetUrl("warplan", n.Icon, D2CoreAssetCache.GetWarPlanIconUrl(n.Icon))
                        : string.Empty;

                    return new
                    {
                        index = n.Index,
                        id = n.Id,
                        x = n.X,
                        y = n.Y,
                        isRoot = n.IsRoot,
                        isJoint = n.IsJoint,
                        name = string.IsNullOrWhiteSpace(n.Name) ? tree.Name : n.Name,
                        iconUrl,
                        maxRanks = n.MaxRanks,
                        allocatedRank = allocRank,
                        descByRank = n.DescByRank
                    };
                }).ToList();

                var connections = tree.Connections.Select(c => new
                {
                    node1Index = c.Node1Index,
                    node2Index = c.Node2Index
                }).ToList();

                trees.Add(new
                {
                    key = tree.Key,
                    name = tree.Name,
                    iconUrl = !string.IsNullOrWhiteSpace(tree.Icon)
                        ? D2CoreAssetCache.ResolveWebAssetUrl("warplan", tree.Icon, D2CoreAssetCache.GetWarPlanIconUrl(tree.Icon))
                        : string.Empty,
                    budget,
                    allocatedPoints,
                    userHistory,
                    nodes,
                    connections
                });
            }

            return new
            {
                sourceVariantName,
                isFallbackPeer,
                trees
            };
        }

        private static object BuildGuide(D2CoreBuild? build, D2CoreBuildDataVariantJson? variant)
        {
            var sections = new List<object>();

            var buildSections = build?.Data.PublishedGuide?.Sections ?? build?.Data.Guide?.Sections;
            if (buildSections != null)
            {
                foreach (var s in buildSections)
                {
                    if (string.IsNullOrWhiteSpace(s.Content)) continue;
                    sections.Add(new
                    {
                        id = s.Id ?? Guid.NewGuid().ToString("N"),
                        title = string.IsNullOrWhiteSpace(s.Title) ? "构筑攻略" : s.Title,
                        scope = s.Scope ?? "build",
                        htmlContent = s.Content
                    });
                }
            }

            if (variant?.GuideSections != null)
            {
                foreach (var s in variant.GuideSections)
                {
                    if (string.IsNullOrWhiteSpace(s.Content)) continue;
                    sections.Add(new
                    {
                        id = s.Id ?? Guid.NewGuid().ToString("N"),
                        title = string.IsNullOrWhiteSpace(s.Title) ? "变体说明" : s.Title,
                        scope = s.Scope ?? "variant",
                        htmlContent = s.Content
                    });
                }
            }

            return new { sections };
        }

        private static List<object> BuildAffixChecklist(List<object> slots)
        {
            return slots;
        }

        private static object? BuildExpertise(D2CoreBuildDataVariantJson? variant, string classKey)
        {
            if (variant == null || variant.Expertise.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                return null;

            string title = classKey.ToLowerInvariant() switch
            {
                "sorcerer" => "巫师双附魔槽",
                "barbarian" => "野蛮人武器专精",
                "rogue" => "游侠专精",
                "druid" => "德鲁伊灵恩",
                "necromancer" => "死灵亡者之书",
                "spiritborn" => "灵巫灵魂殿堂",
                "paladin2" or "paladin" => "圣骑士誓言专精",
                "warlock" => "术士契约专精",
                _ => "职业专属机制"
            };

            var items = new List<object>();
            if (variant.Expertise.ValueKind == JsonValueKind.Array)
            {
                int slotIdx = 1;
                foreach (var el in variant.Expertise.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.String) continue;
                    string key = el.GetString() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(key)) continue;

                    var info = D2CoreCatalogCache.TryGetSkillByKeyOrIcon(key);
                    string iconUrl = !string.IsNullOrWhiteSpace(info?.Icon)
                        ? D2CoreAssetCache.ResolveWebAssetUrl("skill", info.Icon, D2CoreAssetCache.GetSkillUrl(info.Icon))
                        : string.Empty;
                    string name = !string.IsNullOrWhiteSpace(info?.Name) ? info.Name : FormatSkillKey(key);
                    string desc = classKey.Equals("Sorcerer", StringComparison.OrdinalIgnoreCase)
                        ? info?.EnchantmentDescription ?? string.Empty
                        : info?.GetRankedDescription(1) ?? string.Empty;
                    items.Add(new
                    {
                        key,
                        name,
                        iconUrl,
                        description = desc,
                        roleLabel = classKey.Equals("Sorcerer", StringComparison.OrdinalIgnoreCase)
                            ? $"附魔槽 #{slotIdx}"
                            : $"专精 #{slotIdx}"
                    });
                    slotIdx++;
                }
            }
            else if (variant.Expertise.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in variant.Expertise.EnumerateObject())
                {
                    string rawVal = prop.Value.ValueKind == JsonValueKind.String
                        ? (prop.Value.GetString() ?? string.Empty)
                        : prop.Value.GetRawText();
                    if (string.IsNullOrWhiteSpace(rawVal)) continue;

                    var info = D2CoreCatalogCache.TryGetSkillByKeyOrIcon(rawVal);
                    string iconUrl = !string.IsNullOrWhiteSpace(info?.Icon)
                        ? D2CoreAssetCache.ResolveWebAssetUrl("skill", info.Icon, D2CoreAssetCache.GetSkillUrl(info.Icon))
                        : string.Empty;
                    items.Add(new
                    {
                        key = rawVal,
                        name = !string.IsNullOrWhiteSpace(info?.Name) ? info.Name : FormatSkillKey(rawVal),
                        iconUrl,
                        description = info?.GetRankedDescription(1) ?? string.Empty,
                        roleLabel = prop.Name
                    });
                }
            }

            if (items.Count == 0)
                return null;

            return new
            {
                title,
                items
            };
        }

        private static object? BuildMercenary(D2CoreBuildDataVariantJson? variant)
        {
            if (variant == null || variant.Mercenary.ValueKind != JsonValueKind.Object)
                return null;

            string primaryKey = ReadString(variant.Mercenary, "primary") ?? string.Empty;
            string reinforcementKey = ReadString(variant.Mercenary, "reinforcement") ?? string.Empty;
            string oppKey = ReadString(variant.Mercenary, "opportunity") ?? string.Empty;
            string skillKey = ReadString(variant.Mercenary, "skill") ?? string.Empty;
            if (string.IsNullOrWhiteSpace(primaryKey) && string.IsNullOrWhiteSpace(reinforcementKey))
                return null;

            var spentSkills = new List<string>();
            if (variant.Mercenary.TryGetProperty("spentMap", out var spentEl) && spentEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in spentEl.EnumerateObject())
                {
                    if (p.Value.ValueKind == JsonValueKind.Number && p.Value.GetInt32() > 0)
                        spentSkills.Add(FormatMercenarySkillName(p.Name));
                }
            }

            return new
            {
                primaryKey,
                primaryName = FormatMercenaryName(primaryKey),
                reinforcementKey,
                reinforcementName = FormatMercenaryName(reinforcementKey),
                opportunityText = FormatMercenaryOpportunity(oppKey),
                reinforcementSkillName = FormatMercenarySkillName(skillKey),
                spentSkills
            };
        }

        private static string FormatMercenaryName(string key) => key switch
        {
            "Mercenary_BountyHunter" => "苏波（赏金猎人）",
            "Mercenary_ShieldBearer" => "拉赫尔（持盾者）",
            "Mercenary_BerserkerCrone" => "瓦里亚娜（狂战老妪）",
            "Mercenary_CursedChild" => "阿尔德金（诅咒之子）",
            _ => string.IsNullOrWhiteSpace(key) ? "未配置" : key.Replace("Mercenary_", string.Empty, StringComparison.OrdinalIgnoreCase)
        };

        private static string FormatMercenaryOpportunity(string key) => key switch
        {
            "Opportunity_Cast_When_Health_Low" => "生命值较低 / 受伤时触发",
            "Opportunity_Cast_When_CC" => "受到控制效果时触发",
            "Opportunity_Cast_With_Core" => "施放核心技能时协同触发",
            "Opportunity_Cast_With_Defensive" => "施放防御技能时协同触发",
            "Opportunity_Cast_With_Mobility" => "施放机动技能时协同触发",
            "Opportunity_Cast_With_Ultimate" => "施放终极技能时协同触发",
            "Opportunity_Cast_With_Basic" => "施放基础技能时协同触发",
            _ => string.IsNullOrWhiteSpace(key) ? "自动协同触发" : key.Replace("Opportunity_", string.Empty, StringComparison.OrdinalIgnoreCase).Replace('_', ' ')
        };

        private static string FormatMercenarySkillName(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return string.Empty;
            string clean = key;
            foreach (string prefix in new[]
            {
                "NPC_Mercenary_BountyHunter_",
                "NPC_Mercenary_ShieldBearer_",
                "NPC_Mercenary_BerserkerCrone_",
                "NPC_Mercenary_CursedChild_"
            })
            {
                if (clean.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    clean = clean[prefix.Length..];
                    break;
                }
            }
            return clean switch
            {
                "Bastion" => "壁垒（减伤不可阻挡护盾）",
                "ConcussiveTrap" => "震荡陷阱（晕眩聚怪）",
                "Perk" => "基础专长（搜寻/全图感测）",
                "Volley" => "齐射箭雨",
                "Provoke" => "挑衅嘲讽",
                "Crater" => "震地裂谷",
                _ => clean
            };
        }

        private static (int R, int C) RotateCoord(int r, int c, int size, int steps) => steps switch
        {
            1 => (c, size - 1 - r),
            2 => (size - 1 - r, size - 1 - c),
            3 => (size - 1 - c, r),
            _ => (r, c)
        };

        private static (string StatType, int Amount) ParseParagonStat(string nodeKey, string desc)
        {
            string statType = "none";
            if (nodeKey.Contains("_Int", StringComparison.OrdinalIgnoreCase) || desc.Contains("智力", StringComparison.Ordinal))
                statType = "int";
            else if (nodeKey.Contains("_Str", StringComparison.OrdinalIgnoreCase) || desc.Contains("力量", StringComparison.Ordinal))
                statType = "str";
            else if (nodeKey.Contains("_Dex", StringComparison.OrdinalIgnoreCase) || desc.Contains("敏捷", StringComparison.Ordinal))
                statType = "dex";
            else if (nodeKey.Contains("_Will", StringComparison.OrdinalIgnoreCase) || desc.Contains("意力", StringComparison.Ordinal))
                statType = "will";

            if (statType == "none")
                return ("none", 0);

            var m = StatAmountRegex().Match(desc);
            if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double amt))
                return (statType, (int)Math.Round(amt));

            return (statType, 5);
        }

        private static string FormatParagonNodeTitle(
            string nodeKey,
            CatalogParagonNodeDef? nodeDef,
            bool isSocket,
            bool isStart,
            bool isGate,
            string glyphName)
        {
            if (isSocket)
                return string.IsNullOrWhiteSpace(glyphName) ? "雕文插槽" : $"雕文槽 · {glyphName}";
            if (isStart)
                return "起始节点";
            if (isGate)
                return "连接关口";
            if (!string.IsNullOrWhiteSpace(nodeDef?.Name))
                return nodeDef.Name;
            return nodeKey;
        }

        private static bool HasAllocatedWarPlan(JsonElement warPlanEl)
        {
            if (warPlanEl.ValueKind != JsonValueKind.Object)
                return false;

            foreach (var treeProp in warPlanEl.EnumerateObject())
            {
                if (treeProp.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var nodeProp in treeProp.Value.EnumerateObject())
                {
                    if (nodeProp.Value.ValueKind == JsonValueKind.Number && nodeProp.Value.GetInt32() > 0)
                        return true;
                }
            }
            return false;
        }

        private static int CountAllocatedWarPlanTrees(JsonElement warPlanEl)
        {
            if (warPlanEl.ValueKind != JsonValueKind.Object)
                return 0;

            int count = 0;
            foreach (var treeProp in warPlanEl.EnumerateObject())
            {
                if (treeProp.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var nodeProp in treeProp.Value.EnumerateObject())
                {
                    if (nodeProp.Value.ValueKind == JsonValueKind.Number && nodeProp.Value.GetInt32() > 0)
                    {
                        count++;
                        break;
                    }
                }
            }
            return count;
        }

        private static Dictionary<string, D2CoreBuildVariantGearJson> BuildD2CoreGearSlotMap(D2CoreBuildDataVariantJson? variant)
        {
            var map = new Dictionary<string, D2CoreBuildVariantGearJson>(StringComparer.OrdinalIgnoreCase);
            if (variant == null)
                return map;

            bool ring1Used = false;
            foreach (var g in variant.Gear.Values)
            {
                string? slotKey = MapD2CoreItemType(g.ItemType);
                if (slotKey == null) continue;

                if (slotKey == "ring1")
                {
                    if (!ring1Used)
                    {
                        ring1Used = true;
                        map["ring1"] = g;
                    }
                    else
                    {
                        map["ring2"] = g;
                    }
                }
                else
                {
                    map.TryAdd(slotKey, g);
                }
            }
            return map;
        }

        private static string ResolveRarity(D2CoreBuildVariantGearJson? d2Gear, SlotDiagnosticReport? diag)
        {
            if (d2Gear?.Mythic == true || diag?.EquippedItem?.ItemRarity.Equals("Mythic", StringComparison.OrdinalIgnoreCase) == true)
                return "mythic";
            if (d2Gear?.Type.Equals("uniqueItem", StringComparison.OrdinalIgnoreCase) == true || diag?.EquippedItem?.IsUnique == true)
                return "unique";
            if (d2Gear?.Type.Equals("rare", StringComparison.OrdinalIgnoreCase) == true)
                return "rare";
            if (d2Gear?.Type.Equals("magic", StringComparison.OrdinalIgnoreCase) == true)
                return "magic";
            return "legendary";
        }

        private static string ResolveSlotItemName(D2CoreBuildVariantGearJson? d2Gear, SlotDiagnosticReport? diag, string slotDisplay)
        {
            if (d2Gear != null && !string.IsNullOrWhiteSpace(d2Gear.Name))
                return d2Gear.Name;
            if (!string.IsNullOrWhiteSpace(diag?.ExpectedAspectOrUniqueName))
                return diag.ExpectedAspectOrUniqueName;
            return $"{slotDisplay}（目标词缀）";
        }

        private static readonly Lazy<List<RuneInfo>> ChineseRunes = new(() => ReadCatalog<RuneInfo>("Runes", "zhCN"));

        private RuneInfo? DisplayRune(string runeId)
        {
            if (_settingsManager.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                var chinese = ChineseRunes.Value.FirstOrDefault(r => r.IdName.Equals(runeId, StringComparison.OrdinalIgnoreCase));
                if (chinese != null) return chinese;
            }
            return _affixManager.Runes.FirstOrDefault(r => r.IdName.Equals(runeId, StringComparison.OrdinalIgnoreCase));
        }

        private string ResolveRuneTitle(string runeId, string fallbackKey)
        {
            string? name = DisplayRune(runeId)?.Name;
            return !string.IsNullOrWhiteSpace(name) ? name : fallbackKey.Replace("Item_Rune_", string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        private string ResolveRuneEffect(string runeId)
        {
            var rune = DisplayRune(runeId);
            string raw = !string.IsNullOrWhiteSpace(rune?.Description) ? rune.Description : (rune?.DescriptionClean ?? string.Empty);
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;
            var text = Regex.Replace(raw, @"\{/?[^}]+\}", string.Empty).Replace("\r\n", " ").Replace("\n", " ").Trim();
            return FormatImportedEffect(text, "", _settingsManager.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsSlotAllowedForClass(string slotKey, string classKey) => slotKey.ToLowerInvariant() switch
        {
            "ranged" => classKey.Equals("Rogue", StringComparison.OrdinalIgnoreCase),
            "weapon2" => classKey.Equals("Barbarian", StringComparison.OrdinalIgnoreCase)
                      || classKey.Equals("Rogue", StringComparison.OrdinalIgnoreCase),
            _ => true
        };

        private static string ResolveBaseStatText(string slotKey, string itemType, int itemPower)
        {
            int ip = itemPower > 0 ? itemPower : 800;
            return slotKey.ToLowerInvariant() switch
            {
                "helm" => $"{Math.Round(ip * 1200.0 / 900.0):#,0} 护甲",
                "chest" => $"{Math.Round(ip * 1500.0 / 900.0):#,0} 护甲",
                "gloves" => $"{Math.Round(ip * 600.0 / 900.0):#,0} 护甲",
                "pants" => $"{Math.Round(ip * 1200.0 / 900.0):#,0} 护甲",
                "boots" => $"{Math.Round(ip * 600.0 / 900.0):#,0} 护甲",
                "offhand" when itemType.Equals("Shield", StringComparison.OrdinalIgnoreCase)
                    => $"{Math.Round(ip * 1200.0 / 900.0):#,0} 护甲 · 格挡几率",
                _ => string.Empty
            };
        }

        private static readonly Lazy<Dictionary<string, string>> BossDropLookup = new(() =>
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "Data", "BossLootTables.json");
                if (!File.Exists(path))
                    path = Path.Combine("Data", "BossLootTables.json");
                if (!File.Exists(path))
                    return map;

                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("bosses", out var bossesEl) || bossesEl.ValueKind != JsonValueKind.Array)
                    return map;

                foreach (var boss in bossesEl.EnumerateArray())
                {
                    string name = boss.TryGetProperty("chinese", out var cn) ? (cn.GetString() ?? string.Empty) : string.Empty;
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    string loc = boss.TryGetProperty("locationChinese", out var lc) ? (lc.GetString() ?? string.Empty) : string.Empty;
                    string label = string.IsNullOrWhiteSpace(loc) ? name : $"{name} · {loc}";

                    if (boss.TryGetProperty("items", out var itemsEl) && itemsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var itemEl in itemsEl.EnumerateArray())
                        {
                            string? id = itemEl.GetString();
                            if (!string.IsNullOrWhiteSpace(id))
                                map.TryAdd(id, label);
                        }
                    }
                }
            }
            catch
            {
                // Optional drop source enrichment
            }
            return map;
        });

        private static string ResolveDropSource(D2CoreBuildVariantGearJson? d2Gear, SlotDiagnosticReport? diag, string rarity)
        {
            if (diag != null && !string.IsNullOrWhiteSpace(diag.TargetBossName))
            {
                return string.IsNullOrWhiteSpace(diag.TargetBossLocation)
                    ? diag.TargetBossName
                    : $"{diag.TargetBossName} · {diag.TargetBossLocation}";
            }

            if (d2Gear != null && d2Gear.Type.Equals("uniqueItem", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(d2Gear.Key))
            {
                string key = d2Gear.Key;
                string trimmed = key.EndsWith("_x2", StringComparison.OrdinalIgnoreCase) ? key[..^3] : key;
                var map = BossDropLookup.Value;
                if (map.TryGetValue(key, out string? found) || (!string.IsNullOrWhiteSpace(trimmed) && map.TryGetValue(trimmed, out found)))
                    return found;

                if (rarity == "mythic")
                    return "折磨巢穴首领通用神话掉落池 / 秘术铁匠璀璨火花打造";
                return "通用暗金掉落池 / 狂潮宝箱 / 低语古树";
            }

            return string.Empty;
        }

        private static string ResolveGlyphName(string glyphKey)
        {
            if (string.IsNullOrWhiteSpace(glyphKey))
                return "未指定雕文";
            return glyphKey.Replace("ParagonGlyph_", "雕文 #", StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatCharmName(string key) => key switch
        {
            "Talisman_Seal_First" => "赫拉迪姆起始封印",
            _ => key.Replace("Talisman_", string.Empty, StringComparison.OrdinalIgnoreCase)
        };

        private static string FormatCharmQualityLabel(string quality) => quality.ToLowerInvariant() switch
        {
            "mythic" => "神话暗金",
            "unique" => "暗金",
            "legendary" => "传奇",
            "rare" => "稀有",
            "set" => "套装",
            "" => "品质未提供",
            _ => "魔法"
        };

        private static string MapRarityName(string quality) => quality.ToLowerInvariant() switch
        {
            "mythic" => "mythic",
            "unique" => "unique",
            "legendary" => "legendary",
            "rare" => "rare",
            "set" => "unique",
            _ => "magic"
        };

        private static string FormatSkillKey(string key) =>
            string.IsNullOrWhiteSpace(key) ? "技能" : key.Replace('_', ' ');

        private static ClassVisualInfo DetectClassFromCharKey(string charKey) => charKey.ToLowerInvariant() switch
        {
            "barbarian" or "barb" => new("Barbarian", "barb", "野蛮人"),
            "druid" => new("Druid", "druid", "德鲁伊"),
            "necromancer" or "necro" => new("Necromancer", "necro", "死灵"),
            "rogue" => new("Rogue", "rogue", "游侠"),
            "spiritborn" => new("Spiritborn", "spiritborn", "灵巫"),
            "paladin" or "paladin2" => new("Paladin2", "paladin", "圣骑士"),
            "warlock" => new("Warlock", "warlock", "术士"),
            _ => new("Sorcerer", "sorc", "巫师")
        };

        private static string? MapD2CoreItemType(string itemType) => itemType switch
        {
            "Helm" => "helm",
            "ChestArmor" => "chest",
            "Gloves" => "gloves",
            "Legs" => "pants",
            "Boots" => "boots",
            "Amulet" => "amulet",
            "Ring" => "ring1",
            "DruidOffhand" or "Focus" or "Shield" => "offhand",
            "Bow" or "Crossbow2H" => "ranged",
            _ when !string.IsNullOrWhiteSpace(itemType) => "weapon",
            _ => null
        };

        private static string MapSlotKeyToItemType(string slotKey) => slotKey.ToLowerInvariant() switch
        {
            "helm" => "Helm",
            "chest" => "ChestArmor",
            "gloves" => "Gloves",
            "pants" => "Legs",
            "boots" => "Boots",
            "amulet" => "Amulet",
            "ring1" or "ring2" => "Ring",
            "offhand" => "Focus",
            "ranged" => "Bow",
            "weapon2" => "Sword",
            _ => "Wand"
        };

        private static string ResolveSlotStaticIconUrl(string slotKey)
        {
            string file = slotKey.ToLowerInvariant() switch
            {
                "helm" => "head_icon.png",
                "chest" => "torso_icon.png",
                "gloves" => "hands_icon.png",
                "pants" => "legs_icon.png",
                "boots" => "feet_icon.png",
                "amulet" => "neck_icon.png",
                "ring1" or "ring2" or "ring" => "ring_icon.png",
                "offhand" => "offhand_icon.png",
                "ranged" => "ranged_icon.png",
                _ => "mainhand_icon.png"
            };
            return $"https://static.d4c.local/{file}";
        }

        private static bool IsTwoHandedItemType(string? itemType)
        {
            string k = (itemType ?? string.Empty).Trim().ToLowerInvariant();
            return k.Contains("2h", StringComparison.Ordinal)
                || k.Contains("twohanded", StringComparison.Ordinal)
                || k is "staff" or "bow" or "crossbow" or "polearm" or "glaive" or "quarterstaff";
        }

        private static string GetSlotDisplayName(string slotKey) => slotKey.ToLowerInvariant() switch
        {
            "helm" => "头盔",
            "chest" => "胸甲",
            "gloves" => "手套",
            "pants" => "裤子",
            "boots" => "鞋子",
            "amulet" => "护符",
            "ring1" => "戒指 1",
            "ring2" => "戒指 2",
            "weapon" => "主手武器",
            "offhand" => "副手",
            "ranged" => "远程武器",
            "weapon2" => "副武器",
            _ => slotKey
        };

        private static string ExtractJsonStringOrNumber(JsonElement el, string prop)
        {
            if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty(prop, out var val))
                return string.Empty;
            return ExtractJsonStringOrNumber(val);
        }

        private static string ExtractJsonStringOrNumber(JsonElement val) => val.ValueKind switch
        {
            JsonValueKind.String => val.GetString() ?? string.Empty,
            JsonValueKind.Number => val.GetRawText(),
            _ => string.Empty
        };

        private static string? ReadString(JsonElement? parameters, string propName)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } obj)
                return null;
            return obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.String
                ? el.GetString()
                : null;
        }

        private static bool? ReadBool(JsonElement? parameters, string propName)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } obj)
                return null;
            if (!obj.TryGetProperty(propName, out var el))
                return null;
            return el.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null
            };
        }
    }
}
