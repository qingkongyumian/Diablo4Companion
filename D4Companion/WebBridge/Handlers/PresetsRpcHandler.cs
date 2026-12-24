using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Messages;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class PresetsRpcHandler
    {
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly CharacterSnapshotService _snapshotService;
        private readonly Action? _enablePickupCapture;
        private readonly IBuildsManagerD2Core? _d2Core;

        public PresetsRpcHandler(
            IAffixManager affixManager,
            ISettingsManager settingsManager,
            CharacterSnapshotService snapshotService,
            Action? enablePickupCapture = null,
            IBuildsManagerD2Core? d2Core = null)
        {
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _snapshotService = snapshotService ?? throw new ArgumentNullException(nameof(snapshotService));
            _enablePickupCapture = enablePickupCapture;
            _d2Core = d2Core;
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            dispatcher.RegisterSync("presets.list", _ => ListPresets());
            dispatcher.RegisterSync("presets.activate", ActivatePreset);
            dispatcher.RegisterSync("presets.setFilterPaused", SetFilterPaused);
            dispatcher.RegisterSync("presets.updateStageProgress", UpdateStageProgress);
            dispatcher.RegisterSync("presets.create", CreatePreset);
            dispatcher.RegisterSync("presets.rename", RenamePreset);
            dispatcher.RegisterSync("presets.delete", DeletePreset);
            dispatcher.RegisterSync("presets.deleteGroup", DeleteGroup);
            dispatcher.RegisterSync("presets.exportCode", ExportShareCode);
            dispatcher.RegisterSync("presets.importCode", ImportShareCode);
        }

        public object ListPresets()
        {
            string activeName = _settingsManager.Settings.SelectedAffixPreset ?? string.Empty;
            var builds = _d2Core?.D2CoreBuilds.ToLookup(b => b.Id, StringComparer.OrdinalIgnoreCase);
            var presets = _affixManager.AffixPresets.Select(p =>
            {
                var cls = PaperdollArtCache.DetectClass(p);
                var source = p.SourceSite == "D2Core" && p.SourceBuildId != null
                    ? builds?[p.SourceBuildId].FirstOrDefault() : null;
                return new
                {
                    name = p.Name,
                    classKey = cls.D2CoreKey,
                    classShortCode = cls.ShortCode,
                    className = cls.ChineseName,
                    linkedBuildId = p.LinkedBuildId,
                    sourceSite = p.SourceSite ?? string.Empty,
                    sourceAuthor = source?.Data.OwnerNick,
                    sourceBuildId = p.SourceBuildId ?? string.Empty,
                    sourceVariantName = p.SourceVariantName ?? string.Empty,
                    sourceStageId = p.SourceStageId,
                    isLastUsedStage = p.SourceStageId != null &&
                        _settingsManager.Settings.LastStageByBuild.GetValueOrDefault($"{p.SourceSite}:{p.SourceBuildId}") == p.SourceStageId,
                    lastSyncedAt = p.LastSyncedAt?.ToString("O") ?? string.Empty,
                    isActive = string.Equals(p.Name, activeName, StringComparison.OrdinalIgnoreCase),
                    affixCount = p.ItemAffixes?.Count ?? 0,
                    aspectCount = p.ItemAspects?.Count ?? 0,
                    uniqueCount = p.ItemUniques?.Count ?? 0,
                    sigilCount = p.ItemSigils?.Count ?? 0,
                    runeCount = p.ItemRunes?.Count ?? 0,
                    paragonBoardCount = p.ParagonBoardsList?.Sum(g => g.Count) ?? 0
                };
            }).ToList();

            return new
            {
                activePresetName = activeName,
                filterPaused = _settingsManager.Settings.IsPickupFilterPaused,
                presets
            };
        }

        private object ActivatePreset(JsonElement? parameters)
        {
            string? name = ReadString(parameters, "name");
            if (string.IsNullOrWhiteSpace(name))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing required parameter \"name\".");

            var preset = FindPreset(name.Trim())
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Preset \"{name}\" was not found.");

            bool resume = ReadBool(parameters, "resumeFilter") == true;
            if (resume) _settingsManager.Settings.IsPickupFilterPaused = false;
            if (preset.SourceStageId != null)
                _settingsManager.Settings.LastStageByBuild[$"{preset.SourceSite}:{preset.SourceBuildId}"] = preset.SourceStageId;
            ActivateAndSync(preset.Name);
            if (resume) _enablePickupCapture?.Invoke();
            return new { activePresetName = preset.Name };
        }

        private object SetFilterPaused(JsonElement? parameters)
        {
            bool paused = ReadBool(parameters, "paused") ??
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "缺少过滤状态。");
            if (!paused && FindPreset(_settingsManager.Settings.SelectedAffixPreset) == null)
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "请先启动一个构筑阶段。");
            _settingsManager.Settings.IsPickupFilterPaused = paused;
            _settingsManager.SaveSettings();
            if (!paused) _enablePickupCapture?.Invoke();
            return ListPresets();
        }

        private object UpdateStageProgress(JsonElement? parameters)
        {
            var preset = FindPreset(ReadString(parameters, "name") ?? string.Empty)
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "构筑阶段已移除。");
            string? slotKey = ReadString(parameters, "slotKey");
            bool? completed = ReadBool(parameters, "completed");
            bool? favorite = ReadBool(parameters, "favorite");
            if (slotKey != null && (slotKey.Length is < 1 or > 40 || !completed.HasValue))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "装备部位无效。");

            var previous = preset.CompletedEquipmentSlots;
            bool previousFavorite = preset.IsFavoriteStage;
            if (slotKey != null)
            {
                var slots = new HashSet<string>(previous ?? [], StringComparer.Ordinal);
                if (completed == true) slots.Add(slotKey);
                else slots.Remove(slotKey);
                preset.CompletedEquipmentSlots = slots.OrderBy(slot => slot).ToList();
            }
            if (favorite.HasValue) preset.IsFavoriteStage = favorite.Value;

            try
            {
                _affixManager.SaveAffixPresets();
            }
            catch
            {
                preset.CompletedEquipmentSlots = previous;
                preset.IsFavoriteStage = previousFavorite;
                throw;
            }
            return new { completedSlots = preset.CompletedEquipmentSlots ?? [], favorite = preset.IsFavoriteStage };
        }

        private object CreatePreset(JsonElement? parameters)
        {
            string? rawName = ReadString(parameters, "name");
            string name = (rawName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "方案名称不能为空。");

            if (FindPreset(name) != null)
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"已存在同名方案「{name}」。");

            string? copyFrom = ReadString(parameters, "copyFrom");
            AffixPreset? source = string.IsNullOrWhiteSpace(copyFrom) ? null : FindPreset(copyFrom.Trim());

            var created = new AffixPreset
            {
                Name = name,
                LootChecklistId = Guid.NewGuid(),
                LastSyncedAt = DateTimeOffset.UtcNow
            };

            if (source != null)
            {
                created.ItemAffixes = CloneItemAffixes(source.ItemAffixes);
                created.ItemAspects = CloneItemAffixes(source.ItemAspects);
                created.ItemUniques = CloneItemAffixes(source.ItemUniques);
                created.ItemSigils = CloneItemAffixes(source.ItemSigils);
                created.ItemRunes = CloneItemAffixes(source.ItemRunes);
            }

            _affixManager.AddAffixPreset(created);
            ActivateAndSync(created.Name);

            return new
            {
                presetName = created.Name,
                list = ListPresets()
            };
        }

        private object RenamePreset(JsonElement? parameters)
        {
            string oldName = (ReadString(parameters, "oldName") ?? string.Empty).Trim();
            string newName = (ReadString(parameters, "newName") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "原名称与新名称均不能为空。");

            var target = FindPreset(oldName)
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"方案「{oldName}」不存在。");

            var collision = FindPreset(newName);
            if (collision != null && !ReferenceEquals(collision, target))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"已存在同名方案「{newName}」。");

            string prevActive = _settingsManager.Settings.SelectedAffixPreset ?? string.Empty;
            bool wasActive = string.Equals(target.Name, prevActive, StringComparison.OrdinalIgnoreCase);

            _affixManager.RenamePreset(target.Name, newName);

            if (wasActive)
            {
                _snapshotService.SetTargetPreset(newName);
                WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
                {
                    PresetName = newName
                }));
            }
            else if (!string.IsNullOrWhiteSpace(prevActive))
            {
                // Preserve previously active preset when renaming an inactive entry
                _settingsManager.Settings.SelectedAffixPreset = prevActive;
                _settingsManager.SaveSettings();
            }

            return new
            {
                oldName,
                newName,
                list = ListPresets()
            };
        }

        private object DeletePreset(JsonElement? parameters)
        {
            string name = (ReadString(parameters, "name") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing required parameter \"name\".");

            var target = FindPreset(name)
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"方案「{name}」不存在。");

            bool wasActive = string.Equals(
                target.Name,
                _settingsManager.Settings.SelectedAffixPreset,
                StringComparison.OrdinalIgnoreCase);

            bool pauseOnDelete = ReadBool(parameters, "pauseOnDelete") == true;
            if (wasActive && pauseOnDelete)
            {
                _settingsManager.Settings.IsPickupFilterPaused = true;
                _settingsManager.SaveSettings();
            }
            _affixManager.RemoveAffixPreset(target);

            string nextActive = _settingsManager.Settings.SelectedAffixPreset ?? string.Empty;
            if (wasActive)
            {
                nextActive = pauseOnDelete ? string.Empty : _affixManager.AffixPresets.FirstOrDefault()?.Name ?? string.Empty;
                ActivateAndSync(nextActive);
            }

            return new
            {
                deleted = true,
                activePresetName = nextActive,
                list = ListPresets()
            };
        }

        private object DeleteGroup(JsonElement? parameters)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } args ||
                !args.TryGetProperty("names", out var names) || names.ValueKind != JsonValueKind.Array ||
                names.EnumerateArray().Any(name => name.ValueKind != JsonValueKind.String))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "请选择要删除的构筑阶段。");
            var targets = names.EnumerateArray().Select(name => FindPreset(name.GetString() ?? "")).Distinct().ToArray();
            if (targets.Length == 0 || targets.Any(target => target == null))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "方案库已变更，请重新选择。");

            string activeName = _settingsManager.Settings.SelectedAffixPreset;
            if (targets.Any(p => string.Equals(p!.Name, activeName, StringComparison.OrdinalIgnoreCase)))
            {
                _settingsManager.Settings.IsPickupFilterPaused = true;
                activeName = string.Empty;
                ActivateAndSync(activeName);
            }

            foreach (var target in targets)
                _affixManager.RemoveAffixPreset(target!);

            return new { deleted = true, activePresetName = activeName, list = ListPresets() };
        }

        private object ExportShareCode(JsonElement? parameters)
        {
            string name = (ReadString(parameters, "name") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
                name = (_settingsManager.Settings.SelectedAffixPreset ?? string.Empty).Trim();

            var target = FindPreset(name)
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"方案「{name}」不存在。");

            return new
            {
                name = target.Name,
                code = PresetShareCode.Encode(target)
            };
        }

        private object ImportShareCode(JsonElement? parameters)
        {
            string code = ReadString(parameters, "code") ?? string.Empty;
            if (!PresetShareCode.TryDecode(code, _settingsManager.Settings, out var decoded, out string error) || decoded == null)
            {
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, MapShareCodeError(error));
            }

            string? customName = ReadString(parameters, "customName");
            string baseName = !string.IsNullOrWhiteSpace(customName) ? customName.Trim() : decoded.Name;
            decoded.Name = EnsureUniqueName(baseName);
            decoded.SourceSite = string.IsNullOrWhiteSpace(decoded.SourceSite) ? "ShareCode" : decoded.SourceSite;
            decoded.LastSyncedAt = DateTimeOffset.UtcNow;

            _affixManager.AddAffixPreset(decoded);
            _affixManager.SaveLootChecklistProgress();

            bool activate = ReadBool(parameters, "activate") ?? true;
            if (activate)
                ActivateAndSync(decoded.Name);

            return new
            {
                presetName = decoded.Name,
                affixCount = decoded.ItemAffixes.Count,
                aspectCount = decoded.ItemAspects.Count,
                uniqueCount = decoded.ItemUniques.Count,
                sigilCount = decoded.ItemSigils.Count,
                runeCount = decoded.ItemRunes.Count,
                list = ListPresets()
            };
        }

        private AffixPreset? FindPreset(string name) =>
            _affixManager.AffixPresets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        private string EnsureUniqueName(string baseName)
        {
            string candidate = baseName;
            int suffix = 2;
            while (FindPreset(candidate) != null)
            {
                candidate = $"{baseName} ({suffix++})";
            }
            return candidate;
        }

        private void ActivateAndSync(string presetName)
        {
            _settingsManager.Settings.SelectedAffixPreset = presetName;
            _settingsManager.SaveSettings();
            _snapshotService.SetTargetPreset(presetName);

            WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
            {
                PresetName = presetName
            }));
        }

        private static List<ItemAffix> CloneItemAffixes(IEnumerable<ItemAffix> items) =>
            items.Select(item => new ItemAffix
            {
                Id = item.Id,
                Type = item.Type,
                Color = item.Color,
                IsAnyType = item.IsAnyType,
                IsGreater = item.IsGreater,
                IsImplicit = item.IsImplicit,
                IsTempered = item.IsTempered,
                TuningPrisms = item.TuningPrisms?.ToList() ?? []
            }).ToList();

        private static string MapShareCodeError(string error) => error switch
        {
            "empty" or "empty_body" => "分享码不能为空。",
            "invalid_prefix" => "无效分享码：必须以 D4C1: 开头。",
            "invalid_base64" or "corrupted_stream" or "invalid_json" or "invalid_payload" => "分享码格式损坏或无法解析，请确认复制完整。",
            "payload_too_large" => "分享码内容超出安全长度上限。",
            _ => $"分享码解析失败 ({error})。"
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
