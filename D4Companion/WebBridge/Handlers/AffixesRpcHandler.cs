using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Messages;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows.Media;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class AffixesRpcHandler
    {
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;

        private sealed record GearSlotDef(string Key, string Label, string ShortLabel, int[] Labels, string IconFile);

        private static readonly GearSlotDef[] GearSlots =
        [
            new(ItemTypeConstants.Helm, "头盔", "头", [16], "head_icon.png"),
            new(ItemTypeConstants.Chest, "胸甲", "胸", [17], "torso_icon.png"),
            new(ItemTypeConstants.Gloves, "手套", "手", [28], "hands_icon.png"),
            new(ItemTypeConstants.Pants, "裤子", "裤", [30], "legs_icon.png"),
            new(ItemTypeConstants.Boots, "靴子", "鞋", [29], "feet_icon.png"),
            new(ItemTypeConstants.Amulet, "项链", "链", [26], "neck_icon.png"),
            new(ItemTypeConstants.Ring, "戒指", "戒", [19], "ring_icon.png"),
            new(ItemTypeConstants.Weapon, "武器", "武", [0, 1, 2, 3, 6, 7, 9, 10, 11, 12, 13, 14, 18, 46], "mainhand_icon.png"),
            new(ItemTypeConstants.Ranged, "远程", "远", [0, 1, 2, 3, 6, 7, 9, 10, 11, 12, 13, 14, 18, 46], "ranged_icon.png"),
            new(ItemTypeConstants.Offhand, "副手", "副", [15, 23, 71], "offhand_icon.png"),
            new(ItemTypeConstants.Charm, "护身符", "符", [], "seasonal_icon.png"),
            new(ItemTypeConstants.HoradricSeal, "赫拉迪姆封印", "印", [], "aspect_seasonal.png")
        ];

        private static readonly (int Index, string Key, string Name)[] ClassDefs =
        [
            (0, "sorc", "巫师"),
            (1, "druid", "德鲁伊"),
            (2, "barb", "野蛮人"),
            (3, "rogue", "游侠"),
            (4, "necro", "死灵"),
            (5, "spiritborn", "灵巫"),
            (6, "paladin", "圣骑士"),
            (7, "warlock", "术士")
        ];

        public AffixesRpcHandler(IAffixManager affixManager, ISettingsManager settingsManager)
        {
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            dispatcher.RegisterSync("affixes.getCatalog", _ => GetCatalog());
            dispatcher.RegisterSync("affixes.getPresetRules", GetPresetRules);
            dispatcher.RegisterSync("affixes.toggleSlotMatrix", ToggleSlotMatrix);
            dispatcher.RegisterSync("affixes.updateRuleColor", UpdateRuleColor);
            dispatcher.RegisterSync("affixes.setRuleFlags", SetRuleFlags);
            dispatcher.RegisterSync("affixes.setMinimalValue", SetMinimalValue);
            dispatcher.RegisterSync("affixes.setSigilTier", SetSigilTier);
            dispatcher.RegisterSync("affixes.getEnchantPool", GetEnchantPool);
        }

        private bool IsChinese() =>
            _settingsManager.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            || _settingsManager.Settings.SelectedAffixLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        private object GetCatalog()
        {
            var slots = GearSlots.Select(s => new
            {
                key = s.Key,
                label = s.Label,
                shortLabel = s.ShortLabel,
                iconUrl = $"https://static.d4c.local/{s.IconFile}"
            }).ToList();

            var classes = ClassDefs.Select(c => new
            {
                index = c.Index,
                key = c.Key,
                name = c.Name,
                iconUrl = $"https://static.d4c.local/class_icon_{c.Key}.png"
            }).ToList();

            var affixes = _affixManager.Affixes
                .Where(a => !string.IsNullOrWhiteSpace(a.IdName) && !string.IsNullOrWhiteSpace(a.Description))
                .Select(a =>
                {
                    var allowedClasses = ExtractAllowedClasses(a.AllowedForPlayerClass);
                    bool isClassSpecific = allowedClasses.Count > 0 && allowedClasses.Count < ClassDefs.Length;
                    bool isSeasonalCharm = a.IdName.Contains("Talisman_", StringComparison.OrdinalIgnoreCase)
                        || a.IdName.Contains("X2_Transfiguration_", StringComparison.OrdinalIgnoreCase);
                    return new
                    {
                        id = a.IdName,
                        description = a.Description,
                        allowedClasses,
                        allowedSlots = ExtractAllowedSlots(a.AllowedItemLabels, isSeasonalCharm),
                        isTempering = a.IsTemperingAvailable || a.IdName.Contains("Tempered_", StringComparison.OrdinalIgnoreCase),
                        isClassSpecific,
                        isSeasonalCharm,
                        minimalValue = _affixManager.GetAffixMinimalValue(a.IdName)
                    };
                }).ToList();

            var aspects = _affixManager.Aspects
                .Where(a => !string.IsNullOrWhiteSpace(a.IdName) && !string.IsNullOrWhiteSpace(a.Name))
                .Select(a => new
                {
                    id = a.IdName,
                    name = a.Name,
                    description = a.Description,
                    category = a.Category,
                    magicType = a.MagicType,
                    iconUrl = a.IdName.Contains("Seasonal", StringComparison.OrdinalIgnoreCase) || a.IdName.Contains("S16", StringComparison.OrdinalIgnoreCase)
                        ? "https://static.d4c.local/aspect_seasonal.png"
                        : "https://static.d4c.local/aspect_icon.png",
                    allowedClasses = ExtractAllowedClasses(a.AllowedForPlayerClass),
                    allowedSlots = ExtractAllowedSlots(a.AllowedItemLabels, false)
                }).ToList();

            var uniques = _affixManager.Uniques
                .Where(u => !string.IsNullOrWhiteSpace(u.IdName) && !string.IsNullOrWhiteSpace(u.Name))
                .Select(u =>
                {
                    string cached = D2CoreAssetCache.TryResolveCachedWebAssetUrl("uniqueItem", u.IdName);
                    return new
                    {
                        id = u.IdName,
                        name = u.Name,
                        description = u.Description,
                        magicType = u.MagicType,
                        iconUrl = !string.IsNullOrWhiteSpace(cached) ? cached : "https://static.d4c.local/unique_icon.png",
                        allowedClasses = ExtractAllowedClasses(u.AllowedForPlayerClass),
                        allowedSlots = ExtractAllowedSlots(u.AllowedItemLabels, false)
                    };
                }).ToList();

            var sigils = _affixManager.Sigils
                .Where(s => !string.IsNullOrWhiteSpace(s.IdName) && !string.IsNullOrWhiteSpace(s.Name))
                .Select(s => new
                {
                    id = s.IdName,
                    name = s.Name,
                    description = s.Description,
                    type = s.Type,
                    tier = _affixManager.GetSigilDungeonTier(s.IdName),
                    isSeasonal = s.IsSeasonal,
                    zone = s.DungeonZoneInfo,
                    iconUrl = s.IsSeasonal
                        ? "https://static.d4c.local/seasonal_icon.png"
                        : "https://static.d4c.local/sigil_icon.png"
                }).ToList();

            var runes = _affixManager.Runes
                .Where(r => !string.IsNullOrWhiteSpace(r.IdName) && !string.IsNullOrWhiteSpace(r.Name))
                .Select(r => new
                {
                    id = r.IdName,
                    name = r.Name,
                    description = r.Description,
                    runeType = r.RuneType,
                    runeDescription = r.RuneDescription,
                    overflow = r.RuneOverflowBehavior,
                    iconUrl = r.RuneType.Contains("condition", StringComparison.OrdinalIgnoreCase)
                        ? "https://static.d4c.local/rune_condition.png"
                        : "https://static.d4c.local/rune_effect.png"
                }).ToList();

            return new
            {
                language = _settingsManager.Settings.SelectedAffixLanguage,
                slots,
                classes,
                affixes,
                aspects,
                uniques,
                sigils,
                runes
            };
        }

        private object GetPresetRules(JsonElement? parameters)
        {
            string? requested = ReadString(parameters, "presetName");
            var preset = ResolvePreset(requested);
            return BuildPresetRulesPayload(preset);
        }

        private object ToggleSlotMatrix(JsonElement? parameters)
        {
            string category = (ReadString(parameters, "category") ?? string.Empty).Trim().ToLowerInvariant();
            string id = (ReadString(parameters, "id") ?? string.Empty).Trim();
            string type = (ReadString(parameters, "type") ?? string.Empty).Trim().ToLowerInvariant();
            bool enabled = ReadBool(parameters, "enabled") ?? true;
            bool isGreater = ReadBool(parameters, "isGreater") ?? false;
            bool isTempered = ReadBool(parameters, "isTempered") ?? false;
            bool isImplicit = ReadBool(parameters, "isImplicit") ?? false;
            bool isAnyType = ReadBool(parameters, "isAnyType") ?? false;
            string? colorKey = ReadString(parameters, "colorKey");

            if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(id))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing category or id.");

            var preset = ResolvePreset(ReadString(parameters, "presetName"))
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "当前没有可用的词缀过滤方案，请先新建方案。");

            switch (category)
            {
                case "affix":
                {
                    if (string.IsNullOrWhiteSpace(type) && !isAnyType)
                        throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing slot type for affix.");

                    if (enabled)
                    {
                        var existing = preset.ItemAffixes.FirstOrDefault(a =>
                            string.Equals(a.Id, id, StringComparison.Ordinal) &&
                            string.Equals(a.Type, type, StringComparison.OrdinalIgnoreCase) &&
                            a.IsGreater == isGreater &&
                            a.IsTempered == isTempered &&
                            a.IsImplicit == isImplicit);

                        if (existing == null)
                        {
                            Color color = ParseColor(colorKey, _settingsManager.Settings.DefaultColorNormal);
                            preset.ItemAffixes.Add(new ItemAffix
                            {
                                Id = id,
                                Type = type,
                                Color = color,
                                IsGreater = isGreater,
                                IsTempered = isTempered,
                                IsImplicit = isImplicit,
                                IsAnyType = isAnyType,
                                TuningPrisms = _affixManager.GetAffixTuningPrismsByIdName(id)
                            });
                        }
                    }
                    else
                    {
                        preset.ItemAffixes.RemoveAll(a =>
                            string.Equals(a.Id, id, StringComparison.Ordinal) &&
                            string.Equals(a.Type, type, StringComparison.OrdinalIgnoreCase) &&
                            a.IsGreater == isGreater &&
                            a.IsTempered == isTempered &&
                            a.IsImplicit == isImplicit);
                    }

                    _affixManager.SaveAffixPresets();
                    WeakReferenceMessenger.Default.Send(new SelectedAffixesChangedMessage());
                    break;
                }
                case "aspect":
                {
                    if (string.IsNullOrWhiteSpace(type))
                        throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing slot type for aspect.");

                    if (enabled)
                    {
                        if (!preset.ItemAspects.Any(a =>
                                string.Equals(a.Id, id, StringComparison.Ordinal) &&
                                string.Equals(a.Type, type, StringComparison.OrdinalIgnoreCase)))
                        {
                            preset.ItemAspects.Add(new ItemAffix
                            {
                                Id = id,
                                Type = type,
                                Color = ParseColor(colorKey, _settingsManager.Settings.DefaultColorAspects)
                            });
                        }
                    }
                    else
                    {
                        preset.ItemAspects.RemoveAll(a =>
                            string.Equals(a.Id, id, StringComparison.Ordinal) &&
                            string.Equals(a.Type, type, StringComparison.OrdinalIgnoreCase));
                    }

                    _affixManager.SaveAffixPresets();
                    WeakReferenceMessenger.Default.Send(new SelectedAspectsChangedMessage());
                    break;
                }
                case "unique":
                {
                    if (enabled)
                    {
                        if (!preset.ItemUniques.Any(u => string.Equals(u.Id, id, StringComparison.Ordinal)))
                        {
                            preset.ItemUniques.Add(new ItemAffix
                            {
                                Id = id,
                                Type = type,
                                Color = ParseColor(colorKey, _settingsManager.Settings.DefaultColorUniques)
                            });
                        }
                    }
                    else
                    {
                        preset.ItemUniques.RemoveAll(u => string.Equals(u.Id, id, StringComparison.Ordinal));
                    }

                    _affixManager.SaveAffixPresets();
                    WeakReferenceMessenger.Default.Send(new SelectedUniquesChangedMessage());
                    break;
                }
                case "sigil":
                {
                    string sigilType = string.IsNullOrWhiteSpace(type)
                        ? (_affixManager.GetSigilType(id) is { Length: > 0 } st ? st : ItemTypeConstants.Sigil)
                        : type;
                    if (enabled)
                    {
                        if (!preset.ItemSigils.Any(s => string.Equals(s.Id, id, StringComparison.Ordinal)))
                        {
                            var defaultSigilColor = _settingsManager.Settings.SelectedSigilDisplayMode.Equals("Whitelisting", StringComparison.OrdinalIgnoreCase)
                                ? _settingsManager.Settings.DefaultColorNormal
                                : Colors.Red;
                            preset.ItemSigils.Add(new ItemAffix
                            {
                                Id = id,
                                Type = sigilType,
                                Color = ParseColor(colorKey, defaultSigilColor)
                            });
                        }
                    }
                    else
                    {
                        preset.ItemSigils.RemoveAll(s => string.Equals(s.Id, id, StringComparison.Ordinal));
                    }

                    _affixManager.SaveAffixPresets();
                    WeakReferenceMessenger.Default.Send(new SelectedSigilsChangedMessage());
                    break;
                }
                case "rune":
                {
                    if (enabled)
                    {
                        if (!preset.ItemRunes.Any(r => string.Equals(r.Id, id, StringComparison.Ordinal)))
                        {
                            preset.ItemRunes.Add(new ItemAffix
                            {
                                Id = id,
                                Type = ItemTypeConstants.Rune,
                                Color = ParseColor(colorKey, _settingsManager.Settings.DefaultColorRunes)
                            });
                        }
                    }
                    else
                    {
                        preset.ItemRunes.RemoveAll(r => string.Equals(r.Id, id, StringComparison.Ordinal));
                    }

                    _affixManager.SaveAffixPresets();
                    WeakReferenceMessenger.Default.Send(new SelectedRunesChangedMessage());
                    break;
                }
                default:
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Unsupported category \"{category}\".");
            }

            return BuildPresetRulesPayload(preset);
        }

        private object UpdateRuleColor(JsonElement? parameters)
        {
            string category = (ReadString(parameters, "category") ?? string.Empty).Trim().ToLowerInvariant();
            string id = (ReadString(parameters, "id") ?? string.Empty).Trim();
            string type = (ReadString(parameters, "type") ?? string.Empty).Trim().ToLowerInvariant();
            string colorKey = (ReadString(parameters, "colorKey") ?? "green").Trim();

            if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(id))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing category or id.");

            var preset = ResolvePreset(ReadString(parameters, "presetName"))
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "当前没有可用的词缀过滤方案。");

            Color newColor = ParseColor(colorKey, _settingsManager.Settings.DefaultColorNormal);
            ItemAffix? updatedItem = null;

            switch (category)
            {
                case "affix":
                {
                    bool? isGreater = ReadBool(parameters, "isGreater");
                    bool? isTempered = ReadBool(parameters, "isTempered");
                    bool? isImplicit = ReadBool(parameters, "isImplicit");
                    foreach (var item in preset.ItemAffixes.Where(a =>
                        string.Equals(a.Id, id, StringComparison.Ordinal) &&
                        (string.IsNullOrWhiteSpace(type) || string.Equals(a.Type, type, StringComparison.OrdinalIgnoreCase)) &&
                        (!isGreater.HasValue || a.IsGreater == isGreater.Value) &&
                        (!isTempered.HasValue || a.IsTempered == isTempered.Value) &&
                        (!isImplicit.HasValue || a.IsImplicit == isImplicit.Value)))
                    {
                        item.Color = newColor;
                        updatedItem ??= item;
                    }
                    break;
                }
                case "aspect":
                    foreach (var item in preset.ItemAspects.Where(a =>
                        string.Equals(a.Id, id, StringComparison.Ordinal) &&
                        (string.IsNullOrWhiteSpace(type) || string.Equals(a.Type, type, StringComparison.OrdinalIgnoreCase))))
                    {
                        item.Color = newColor;
                        updatedItem ??= item;
                    }
                    break;
                case "unique":
                    foreach (var item in preset.ItemUniques.Where(a => string.Equals(a.Id, id, StringComparison.Ordinal)))
                    {
                        item.Color = newColor;
                        updatedItem ??= item;
                    }
                    break;
                case "sigil":
                    foreach (var item in preset.ItemSigils.Where(a => string.Equals(a.Id, id, StringComparison.Ordinal)))
                    {
                        item.Color = newColor;
                        updatedItem ??= item;
                    }
                    break;
                case "rune":
                    foreach (var item in preset.ItemRunes.Where(a => string.Equals(a.Id, id, StringComparison.Ordinal)))
                    {
                        item.Color = newColor;
                        updatedItem ??= item;
                    }
                    break;
                default:
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Unsupported category \"{category}\".");
            }

            if (updatedItem != null)
                _affixManager.SaveAffixColor(updatedItem);

            return BuildPresetRulesPayload(preset);
        }

        private object SetRuleFlags(JsonElement? parameters)
        {
            string id = (ReadString(parameters, "id") ?? string.Empty).Trim();
            string type = (ReadString(parameters, "type") ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(id))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing id.");

            var preset = ResolvePreset(ReadString(parameters, "presetName"))
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "当前没有可用的词缀过滤方案。");

            bool? isGreater = ReadBool(parameters, "isGreater");
            bool? isTempered = ReadBool(parameters, "isTempered");
            bool? isImplicit = ReadBool(parameters, "isImplicit");
            bool? isAnyType = ReadBool(parameters, "isAnyType");

            if (isAnyType.HasValue)
            {
                foreach (var a in preset.ItemAffixes.Where(a => string.Equals(a.Id, id, StringComparison.Ordinal)))
                    a.IsAnyType = isAnyType.Value;
            }

            if (isGreater.HasValue || isTempered.HasValue || isImplicit.HasValue)
            {
                var targets = preset.ItemAffixes.Where(a =>
                    string.Equals(a.Id, id, StringComparison.Ordinal) &&
                    (string.IsNullOrWhiteSpace(type) || string.Equals(a.Type, type, StringComparison.OrdinalIgnoreCase)));
                foreach (var a in targets)
                {
                    if (isGreater.HasValue) a.IsGreater = isGreater.Value;
                    if (isTempered.HasValue) a.IsTempered = isTempered.Value;
                    if (isImplicit.HasValue) a.IsImplicit = isImplicit.Value;
                }
            }

            _affixManager.SaveAffixPresets();
            WeakReferenceMessenger.Default.Send(new SelectedAffixesChangedMessage());

            return BuildPresetRulesPayload(preset);
        }

        private object SetMinimalValue(JsonElement? parameters)
        {
            string id = (ReadString(parameters, "id") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(id))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing id.");

            double minimalValue = ReadDouble(parameters, "minimalValue") ?? 0;
            _affixManager.SetAffixMinimalValue(id, minimalValue);
            return new { id, minimalValue };
        }

        private object SetSigilTier(JsonElement? parameters)
        {
            string id = (ReadString(parameters, "id") ?? string.Empty).Trim();
            string tier = (ReadString(parameters, "tier") ?? "F").Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(id))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing id.");

            var sigil = _affixManager.Sigils.FirstOrDefault(s => string.Equals(s.IdName, id, StringComparison.Ordinal))
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到噩梦徽记「{id}」。");

            _affixManager.SetSigilDungeonTier(sigil, tier);
            return new { id, tier };
        }

        private object GetEnchantPool(JsonElement? parameters)
        {
            string slotKey = (ReadString(parameters, "slotKey") ?? ItemTypeConstants.Ring).Trim().ToLowerInvariant();
            int classIndex = ReadInt(parameters, "classIndex") ?? -1;
            string? query = ReadString(parameters, "query");

            var result = EnchantPoolService.QueryPool(
                _affixManager.Affixes,
                slotKey,
                classIndex,
                query,
                IsChinese());

            return new
            {
                slotKey = result.SlotKey,
                classIndex = result.ClassIndex,
                approximatePerRollChancePercent = Math.Round(result.ApproximatePerRollChancePercent, 1),
                enchantableAffixes = result.EnchantableAffixes.Select(e => new
                {
                    idName = e.IdName,
                    description = e.Description,
                    isTempering = e.IsTempering,
                    exclusionGroup = e.ExclusionGroup,
                    isClassSpecific = e.IsClassSpecific
                }).ToList(),
                temperingAffixes = result.TemperingAffixes.Select(e => new
                {
                    idName = e.IdName,
                    description = e.Description,
                    isTempering = e.IsTempering,
                    exclusionGroup = e.ExclusionGroup,
                    isClassSpecific = e.IsClassSpecific
                }).ToList()
            };
        }

        private AffixPreset? ResolvePreset(string? requested)
        {
            string targetName = !string.IsNullOrWhiteSpace(requested)
                ? requested.Trim()
                : (_settingsManager.Settings.SelectedAffixPreset ?? string.Empty).Trim();

            if (!string.IsNullOrWhiteSpace(targetName))
            {
                var found = _affixManager.AffixPresets.FirstOrDefault(p =>
                    string.Equals(p.Name, targetName, StringComparison.OrdinalIgnoreCase));
                if (found != null)
                    return found;
            }

            return string.IsNullOrWhiteSpace(requested)
                ? _affixManager.AffixPresets.FirstOrDefault()
                : throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到方案「{requested}」。");
        }

        private static object BuildPresetRulesPayload(AffixPreset? preset)
        {
            if (preset == null)
            {
                return new
                {
                    presetName = string.Empty,
                    affixes = Array.Empty<object>(),
                    aspects = Array.Empty<object>(),
                    uniques = Array.Empty<object>(),
                    sigils = Array.Empty<object>(),
                    runes = Array.Empty<object>()
                };
            }

            return new
            {
                presetName = preset.Name,
                affixes = preset.ItemAffixes.Select(MapRule).ToList(),
                aspects = preset.ItemAspects.Select(MapRule).ToList(),
                uniques = preset.ItemUniques.Select(MapRule).ToList(),
                sigils = preset.ItemSigils.Select(MapRule).ToList(),
                runes = preset.ItemRunes.Select(MapRule).ToList()
            };
        }

        private static object MapRule(ItemAffix item) => new
        {
            id = item.Id,
            type = (item.Type ?? string.Empty).ToLowerInvariant(),
            colorKey = MapColorToKey(item.Color),
            isGreater = item.IsGreater,
            isTempered = item.IsTempered,
            isImplicit = item.IsImplicit,
            isAnyType = item.IsAnyType
        };

        private static List<int> ExtractAllowedClasses(IReadOnlyList<int>? flags)
        {
            var result = new List<int>();
            if (flags == null || flags.Count == 0)
            {
                for (int i = 0; i < ClassDefs.Length; i++) result.Add(i);
                return result;
            }

            for (int i = 0; i < Math.Min(flags.Count, ClassDefs.Length); i++)
            {
                if (flags[i] == 1) result.Add(i);
            }

            return result;
        }

        private static List<string> ExtractAllowedSlots(IReadOnlyList<int>? labels, bool isSeasonalCharm)
        {
            var slots = new List<string>();
            if (labels != null && labels.Count > 0)
            {
                var labelSet = labels.ToHashSet();
                foreach (var slot in GearSlots)
                {
                    if (slot.Labels.Length > 0 && slot.Labels.Any(labelSet.Contains))
                        slots.Add(slot.Key);
                }
            }
            if (isSeasonalCharm)
            {
                slots.Add(ItemTypeConstants.Charm);
                slots.Add(ItemTypeConstants.HoradricSeal);
            }
            return slots;
        }

        internal static string MapColorToKey(Color color)
        {
            if (color == Colors.Gold || (color.R >= 210 && color.G >= 165 && color.B <= 90))
                return "gold";
            if (color == Colors.DeepSkyBlue || color == Colors.Cyan || (color.R <= 90 && color.G >= 160 && color.B >= 200))
                return "cyan";
            if (color == Colors.MediumOrchid || color == Colors.Purple || (color.R >= 140 && color.G <= 110 && color.B >= 170))
                return "purple";
            if (color == Colors.Orange || color == Colors.DarkOrange || (color.R >= 220 && color.G is >= 110 and < 175 && color.B <= 60))
                return "orange";
            if (color == Colors.Red || color == Colors.OrangeRed || (color.R >= 200 && color.G <= 90 && color.B <= 80))
                return "red";
            return "green";
        }

        internal static Color ParseColor(string? colorKey, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(colorKey))
                return fallback;

            return colorKey.Trim().ToLowerInvariant() switch
            {
                "green" => Colors.Green,
                "gold" => Colors.Gold,
                "cyan" => Colors.DeepSkyBlue,
                "purple" => Colors.MediumOrchid,
                "orange" => Colors.Orange,
                "red" => Colors.OrangeRed,
                _ => TryParseRawColor(colorKey, fallback)
            };
        }

        private static Color TryParseRawColor(string raw, Color fallback)
        {
            try
            {
                return (Color)ColorConverter.ConvertFromString(raw);
            }
            catch
            {
                return fallback;
            }
        }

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

        private static int? ReadInt(JsonElement? parameters, string propName)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } obj)
                return null;
            return obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int val)
                ? val
                : null;
        }

        private static double? ReadDouble(JsonElement? parameters, string propName)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } obj)
                return null;
            return obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out double val)
                ? val
                : null;
        }
    }
}
