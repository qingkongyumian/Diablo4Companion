using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Services;
using System;
using System.Linq;
using System.Text.Json;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class ToolsRpcHandler
    {
        private readonly ItemComparisonService _comparisonService;
        private readonly BossPartyTrackerService _bossPartyService;
        private readonly RunewordCraftAnalyzer _runewordAnalyzer;
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;

        public ToolsRpcHandler(
            ItemComparisonService comparisonService,
            BossPartyTrackerService bossPartyService,
            RunewordCraftAnalyzer runewordAnalyzer,
            IAffixManager affixManager,
            ISettingsManager settingsManager)
        {
            _comparisonService = comparisonService ?? throw new ArgumentNullException(nameof(comparisonService));
            _bossPartyService = bossPartyService ?? throw new ArgumentNullException(nameof(bossPartyService));
            _runewordAnalyzer = runewordAnalyzer ?? throw new ArgumentNullException(nameof(runewordAnalyzer));
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            dispatcher.RegisterSync("events.getWorldEvents", _ => GetWorldEvents());
            dispatcher.RegisterSync("tools.compare.getState", _ => GetCompareState());
            dispatcher.RegisterSync("tools.compare.control", ControlCompare);
            dispatcher.RegisterSync("tools.bossParty.getState", _ => GetBossPartyState());
            dispatcher.RegisterSync("tools.bossParty.action", BossPartyAction);
            dispatcher.RegisterSync("tools.runes.getReport", _ => GetRunesReport());
            dispatcher.RegisterSync("tools.runes.setOwnedCount", SetRuneOwnedCount);
        }

        private bool IsChinese() =>
            _settingsManager.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            || _settingsManager.Settings.SelectedAffixLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        private AffixPreset? ResolveActivePreset()
        {
            string name = (_settingsManager.Settings.SelectedAffixPreset ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(name))
            {
                var found = _affixManager.AffixPresets.FirstOrDefault(p =>
                    string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
            }
            return _affixManager.AffixPresets.FirstOrDefault();
        }

        private object GetWorldEvents()
        {
            bool isChinese = IsChinese();
            var now = DateTimeOffset.UtcNow;
            var state = WorldEventSchedule.GetState(now);

            return new
            {
                serverUtc = now.ToString("O"),
                remindersEnabled = _settingsManager.Settings.IsWorldEventRemindersEnabled,
                helltide = MapWorldEvent(state.Helltide, isChinese),
                worldBoss = MapWorldEvent(state.WorldBoss, isChinese),
                legion = MapWorldEvent(state.Legion, isChinese)
            };
        }

        private static object MapWorldEvent(WorldEventSnapshot snap, bool isChinese) => new
        {
            kind = snap.Kind.ToString().ToLowerInvariant(),
            isActive = snap.IsActive,
            isSoon = snap.IsSoon,
            remainingSeconds = Math.Max(0, (int)Math.Ceiling(snap.Remaining.TotalSeconds)),
            countdownText = snap.FormatCountdown(),
            nextBoundaryUtc = snap.NextBoundaryUtc.ToString("O"),
            detail = snap.GetDetail(isChinese)
        };

        public object GetCompareState()
        {
            bool isChinese = IsChinese();
            var activePreset = ResolveActivePreset();
            var verdict = _comparisonService.Compare(activePreset, isChinese);

            return new
            {
                captureMode = _comparisonService.CaptureMode.ToString(),
                slotA = MapCompareSlot(_comparisonService.SlotA, activePreset),
                slotB = MapCompareSlot(_comparisonService.SlotB, activePreset),
                verdict = new
                {
                    scoreA = verdict.ScoreA,
                    scoreB = verdict.ScoreB,
                    deltaPercent = verdict.DeltaPercent,
                    winnerKey = verdict.WinnerKey,
                    headline = verdict.Headline,
                    detailReason = verdict.DetailReason,
                    enchantTip = verdict.EnchantTip
                }
            };
        }

        private static object? MapCompareSlot(ComparedItemSlot? slot, AffixPreset? activePreset)
        {
            if (slot == null) return null;
            return new
            {
                itemType = slot.ItemType,
                itemPower = slot.ItemPower,
                isUnique = slot.IsUnique,
                capturedAt = slot.CapturedAt.ToString("O"),
                affixes = slot.Affixes.Select(a => new
                {
                    affixId = a.AffixId,
                    displayText = a.DisplayText,
                    value = a.Value,
                    isTargetMatch = ItemComparisonService.IsAffixMatchingPreset(a, slot.ItemType, activePreset),
                    isGreater = a.IsGreater,
                    isTempered = a.IsTempered,
                    isImplicit = a.IsImplicit
                }).ToList()
            };
        }

        private object ControlCompare(JsonElement? parameters)
        {
            string action = (RpcParamReader.ReadString(parameters, "action") ?? string.Empty).Trim().ToLowerInvariant();
            switch (action)
            {
                case "idle":
                    _comparisonService.SetCaptureMode(CompareCaptureMode.Idle);
                    break;
                case "capturea":
                    _comparisonService.SetCaptureMode(CompareCaptureMode.CaptureA);
                    break;
                case "captureb":
                    _comparisonService.SetCaptureMode(CompareCaptureMode.CaptureB);
                    break;
                case "auto":
                    _comparisonService.SetCaptureMode(CompareCaptureMode.AutoAlternate);
                    break;
                case "swap":
                    _comparisonService.SwapSlots();
                    break;
                case "clear":
                    _comparisonService.Clear();
                    break;
                default:
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Unsupported compare action \"{action}\".");
            }
            return GetCompareState();
        }

        public object GetBossPartyState()
        {
            bool isChinese = IsChinese();
            var snap = _bossPartyService.GetSnapshot();
            return new
            {
                state = new
                {
                    bossName = snap.BossName,
                    totalRuns = snap.TotalRuns,
                    mythicDrops = snap.MythicDrops,
                    currentTurnIndex = snap.CurrentTurnIndex,
                    canUndo = snap.RunLog.Count > 0,
                    members = snap.Members.Select((m, idx) => new
                    {
                        index = idx,
                        name = m.Name,
                        summonsPaid = m.SummonsPaid,
                        remainingSets = m.RemainingSets
                    }).ToList()
                },
                reportText = _bossPartyService.FormatGroupReport(isChinese)
            };
        }

        private object BossPartyAction(JsonElement? parameters)
        {
            string action = (RpcParamReader.ReadString(parameters, "action") ?? string.Empty).Trim().ToLowerInvariant();
            switch (action)
            {
                case "setboss":
                    _bossPartyService.SetBossName(RpcParamReader.ReadString(parameters, "bossName") ?? "督瑞尔");
                    break;
                case "updatemember":
                    _bossPartyService.UpdateMember(
                        RpcParamReader.ReadInt(parameters, "index") ?? -1,
                        RpcParamReader.ReadString(parameters, "name") ?? string.Empty,
                        RpcParamReader.ReadInt(parameters, "remainingSets") ?? 0);
                    break;
                case "recordturn":
                    _bossPartyService.RecordRunForCurrentTurn();
                    break;
                case "recordmember":
                    _bossPartyService.RecordRunForMember(RpcParamReader.ReadInt(parameters, "index") ?? -1);
                    break;
                case "undo":
                    _bossPartyService.UndoLastRun();
                    break;
                case "mythic":
                    _bossPartyService.IncrementMythicDrop(RpcParamReader.ReadInt(parameters, "delta") ?? 1);
                    break;
                case "reset":
                    _bossPartyService.ResetSession();
                    break;
                default:
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Unsupported bossParty action \"{action}\".");
            }
            return GetBossPartyState();
        }

        private object GetRunesReport()
        {
            bool isChinese = IsChinese();
            var activePreset = ResolveActivePreset();
            var report = _runewordAnalyzer.Analyze(_affixManager, activePreset, isChinese);
            return new
            {
                totalTrackedRunes = report.TotalTrackedRunes,
                ownedTrackedRunes = report.OwnedTrackedRunes,
                missingTrackedRunes = report.MissingTrackedRunes,
                safeCraftableCopies = report.SafeCraftableCopies,
                threeToOneBatches = report.ThreeToOneBatches,
                entries = report.Entries.Select(e => new
                {
                    runeId = e.RuneId,
                    displayName = e.DisplayName,
                    roleTag = e.RoleTag,
                    ownedCount = e.OwnedCount,
                    disposition = e.Disposition.ToString(),
                    dispositionLabel = e.DispositionLabel,
                    adviceText = e.AdviceText
                }).ToList()
            };
        }

        private object SetRuneOwnedCount(JsonElement? parameters)
        {
            string runeId = (RpcParamReader.ReadString(parameters, "runeId") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(runeId))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing runeId.");

            int count = Math.Max(0, RpcParamReader.ReadInt(parameters, "count") ?? 0);
            _runewordAnalyzer.SetOwnedCount(runeId, count);
            return GetRunesReport();
        }
    }
}
