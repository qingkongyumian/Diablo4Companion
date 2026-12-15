using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Services;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class SnapshotRpcHandler
    {
        private readonly CharacterSnapshotService _snapshotService;
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly Action<string>? _onDeleted;

        public SnapshotRpcHandler(
            CharacterSnapshotService snapshotService,
            IAffixManager affixManager,
            ISettingsManager settingsManager, Action<string>? onDeleted = null)
        {
            _onDeleted = onDeleted;
            _snapshotService = snapshotService ?? throw new ArgumentNullException(nameof(snapshotService));
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);

            dispatcher.RegisterSync("snapshot.listProfiles", _ => new
            {
                activeProfile = _snapshotService.ActiveProfileName,
                profiles = _snapshotService.ListProfiles()
            });

            dispatcher.RegisterSync("snapshot.createProfile", p =>
            {
                string name = ReadString(p, "name") ?? string.Empty;
                string created = _snapshotService.CreateProfile(name);
                return BuildDiagnosticsPayload(ReadString(p, "presetName"));
            });

            dispatcher.RegisterSync("snapshot.switchProfile", p =>
            {
                string name = RequireString(p, "name");
                _snapshotService.SwitchProfile(name);
                return BuildDiagnosticsPayload(ReadString(p, "presetName"));
            });

            dispatcher.RegisterSync("snapshot.deleteProfile", p =>
            {
                string name = RequireString(p, "name");
                bool deleted = _snapshotService.DeleteProfile(name);
                if (deleted) _onDeleted?.Invoke(name);
                return new
                {
                    deleted,
                    diagnostics = BuildDiagnosticsPayload(ReadString(p, "presetName"))
                };
            });

            dispatcher.RegisterSync("snapshot.getDiagnostics", p => BuildDiagnosticsPayload(ReadString(p, "presetName")));

            dispatcher.RegisterSync("snapshot.toggleCapture", p =>
            {
                bool? explicitState = ReadBool(p, "enabled");
                _snapshotService.IsCapturing = explicitState ?? !_snapshotService.IsCapturing;
                return new
                {
                    isCapturing = _snapshotService.IsCapturing
                };
            });

            dispatcher.RegisterSync("snapshot.updateAffixValue", p =>
            {
                string slotKey = RequireString(p, "slotKey");
                int affixIndex = RequireInt(p, "affixIndex");
                double newValue = RequireDouble(p, "newValue");
                bool updated = _snapshotService.UpdateAffixValue(slotKey, affixIndex, newValue);
                if (!updated)
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Unable to update affix {affixIndex} on slot \"{slotKey}\".");
                return BuildDiagnosticsPayload(ReadString(p, "presetName"));
            });

            dispatcher.RegisterSync("snapshot.toggleLock", p =>
            {
                string slotKey = RequireString(p, "slotKey");
                bool updated = _snapshotService.ToggleSlotLock(slotKey);
                if (!updated)
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Slot \"{slotKey}\" is not captured.");
                return BuildDiagnosticsPayload(ReadString(p, "presetName"));
            });

            dispatcher.RegisterSync("snapshot.swapRings", p =>
            {
                _snapshotService.SwapRingSlots();
                return BuildDiagnosticsPayload(ReadString(p, "presetName"));
            });

            dispatcher.RegisterSync("snapshot.removeSlot", p =>
            {
                string slotKey = RequireString(p, "slotKey");
                _snapshotService.RemoveSlot(slotKey);
                return BuildDiagnosticsPayload(ReadString(p, "presetName"));
            });

            dispatcher.RegisterSync("snapshot.clear", p =>
            {
                _snapshotService.Clear();
                return BuildDiagnosticsPayload(ReadString(p, "presetName"));
            });
        }

        public object BuildDiagnosticsPayload(string? presetName = null)
        {
            string preferredName = !string.IsNullOrWhiteSpace(presetName)
                ? presetName.Trim()
                : _settingsManager.Settings.SelectedAffixPreset;

            AffixPreset? targetPreset = _affixManager.AffixPresets.FirstOrDefault(p =>
                string.Equals(p.Name, preferredName, StringComparison.OrdinalIgnoreCase))
                ?? _affixManager.AffixPresets.FirstOrDefault();

            var snapshot = _snapshotService.GetSnapshotCopy();
            bool isChinese = (_settingsManager.Settings.SelectedAppLanguage ?? "zh-CN")
                .StartsWith("zh", StringComparison.OrdinalIgnoreCase)
                || (_settingsManager.Settings.SelectedAffixLanguage ?? "zhCN")
                .StartsWith("zh", StringComparison.OrdinalIgnoreCase);

            string dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
            var report = CharacterUpgradeDiagnostics.Analyze(snapshot, targetPreset, _affixManager, isChinese, dataDir);

            return new
            {
                activeProfile = _snapshotService.ActiveProfileName,
                profiles = _snapshotService.ListProfiles(),
                isCapturing = _snapshotService.IsCapturing,
                manualSections = new
                {
                    charms = snapshot.ManualSections.Charms,
                    skills = snapshot.ManualSections.Skills,
                    paragon = snapshot.ManualSections.Paragon,
                    warPlans = snapshot.ManualSections.WarPlans
                },
                targetSections = new
                {
                    charms = BuildSectionFormatter.FormatCharms(targetPreset?.TargetSections?.Charms),
                    skills = BuildSectionFormatter.FormatSkills(targetPreset?.TargetSections?.Skills),
                    paragon = !string.IsNullOrWhiteSpace(targetPreset?.TargetParagon)
                        ? targetPreset.TargetParagon
                        : (targetPreset?.TargetSections?.Paragon ?? string.Empty),
                    warPlans = BuildSectionFormatter.FormatWarPlans(targetPreset?.TargetSections?.WarPlans)
                },
                warPlanProgressCount = snapshot.WarPlanProgress.Values.Sum(v => v.Count),
                textReport = report.FormatTextReport(isChinese),
                report = new
                {
                    presetName = report.PresetName,
                    overallReadinessPercent = report.OverallReadinessPercent,
                    capturedSlotCount = report.CapturedSlotCount,
                    activeSlotCount = report.ActiveSlotCount,
                    worstGapSlot = MapSlotReport(report.WorstGapSlot),
                    bestEnchantSlot = MapSlotReport(report.BestEnchantSlot),
                    priorityBoss = report.PriorityBoss == null ? null : new
                    {
                        bossName = report.PriorityBoss.BossName,
                        location = report.PriorityBoss.Location,
                        materials = report.PriorityBoss.Materials,
                        missingUniqueNames = report.PriorityBoss.MissingUniqueNames
                    },
                    slots = report.Slots.Select(MapSlotReport).ToList()
                }
            };
        }

        private static object? MapSlotReport(SlotDiagnosticReport? slot)
        {
            if (slot == null) return null;

            return new
            {
                slotKey = slot.SlotKey,
                slotDisplayName = slot.SlotDisplayName,
                baseItemType = slot.BaseItemType,
                status = slot.Status.ToString(),
                statusLabel = slot.StatusLabel,
                priorityScore = slot.PriorityScore,
                matchedAffixCount = slot.MatchedAffixCount,
                targetAffixCount = slot.TargetAffixCount,
                matchFractionText = slot.MatchFractionText,
                powerBadgeText = slot.PowerBadgeText,
                matchedAffixNames = slot.MatchedAffixNames,
                missingAffixNames = slot.MissingAffixNames,
                disposableAffixNames = slot.DisposableAffixNames,
                expectedAspectOrUniqueName = slot.ExpectedAspectOrUniqueName,
                aspectOrUniqueMatched = slot.AspectOrUniqueMatched,
                targetBossName = slot.TargetBossName,
                targetBossLocation = slot.TargetBossLocation,
                targetBossMaterials = slot.TargetBossMaterials,
                enchantPerRollChancePercent = slot.EnchantPerRollChancePercent,
                enchantPoolSize = slot.EnchantPoolSize,
                recommendedAction = slot.RecommendedAction,
                equippedItem = slot.EquippedItem == null ? null : new
                {
                    slotKey = slot.EquippedItem.SlotKey,
                    itemType = slot.EquippedItem.ItemType,
                    itemRarity = slot.EquippedItem.ItemRarity,
                    itemPower = slot.EquippedItem.ItemPower,
                    isUnique = slot.EquippedItem.IsUnique,
                    isPartial = slot.EquippedItem.IsPartial,
                    isLocked = slot.EquippedItem.IsLocked,
                    aspectOrUniqueId = slot.EquippedItem.AspectOrUniqueId,
                    aspectOrUniqueName = slot.EquippedItem.AspectOrUniqueName,
                    affixes = slot.EquippedItem.Affixes.Select((a, idx) => new
                    {
                        index = idx,
                        id = a.Id,
                        displayName = string.IsNullOrWhiteSpace(a.DisplayName) ? a.RawText : a.DisplayName,
                        rawText = a.RawText,
                        value = a.Value,
                        isGreater = a.IsGreater,
                        isTempered = a.IsTempered,
                        isImplicit = a.IsImplicit,
                        isLowConfidence = a.IsLowConfidence
                    }).ToList()
                }
            };
        }

        private static string? ReadString(JsonElement? parameters, string propName)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } obj)
                return null;
            return obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.String
                ? el.GetString()
                : null;
        }

        private static string RequireString(JsonElement? parameters, string propName)
        {
            string? val = ReadString(parameters, propName);
            if (string.IsNullOrWhiteSpace(val))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Missing required parameter \"{propName}\".");
            return val.Trim();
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

        private static int RequireInt(JsonElement? parameters, string propName)
        {
            if (parameters is { ValueKind: JsonValueKind.Object } obj &&
                obj.TryGetProperty(propName, out var el) &&
                el.ValueKind == JsonValueKind.Number &&
                el.TryGetInt32(out int val))
            {
                return val;
            }
            throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Missing or invalid integer parameter \"{propName}\".");
        }

        private static double RequireDouble(JsonElement? parameters, string propName)
        {
            if (parameters is { ValueKind: JsonValueKind.Object } obj &&
                obj.TryGetProperty(propName, out var el) &&
                el.ValueKind == JsonValueKind.Number &&
                el.TryGetDouble(out double val))
            {
                return val;
            }
            throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Missing or invalid numeric parameter \"{propName}\".");
        }
    }
}
