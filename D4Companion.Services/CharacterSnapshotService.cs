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

namespace D4Companion.Services
{
    /// <summary>
    /// Captures and persists a character's equipped gear from live OCR tooltip events (TooltipDataReadyMessage)
    /// into Config/CharacterSnapshot.json. 100% compliant visual capture with zero memory reading.
    /// </summary>
    public sealed class CharacterSnapshotService : IDisposable
    {
        public static readonly string[] CanonicalSlotOrder =
        [
            "helm", "chest", "gloves", "pants", "boots",
            "amulet", "ring1", "ring2",
            "weapon", "offhand", "ranged", "weapon2"
        ];

        private static readonly HashSet<string> NonEquipmentTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            ItemTypeConstants.Sigil,
            ItemTypeConstants.Rune,
            ItemTypeConstants.DungeonEscalation,
            ItemTypeConstants.Charm,
            ItemTypeConstants.HoradricSeal
        };

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private readonly object _sync = new();
        private readonly IAffixManager? _affixManager;
        private readonly string _snapshotPath;
        private readonly Dictionary<string, string> _slotSignatures = new(StringComparer.OrdinalIgnoreCase);
        private bool _ringToggleNextSecond;
        private bool _isCapturing;
        private bool _disposed;

        public CharacterSnapshot Snapshot { get; private set; } = new();

        public string SnapshotFilePath => _snapshotPath;

        public bool IsCapturing
        {
            get { lock (_sync) return _isCapturing; }
            set
            {
                bool changed;
                lock (_sync)
                {
                    changed = _isCapturing != value;
                    _isCapturing = value;
                }
                if (changed)
                {
                    CaptureStateChanged?.Invoke(this, value);
                }
            }
        }

        public event EventHandler<EquippedItemSnapshot?>? SnapshotChanged;
        public event EventHandler<bool>? CaptureStateChanged;

        public CharacterSnapshotService(IAffixManager? affixManager, string? snapshotFilePath = null)
        {
            _affixManager = affixManager;
            _snapshotPath = string.IsNullOrWhiteSpace(snapshotFilePath)
                ? Path.Combine("Config", "CharacterSnapshot.json")
                : snapshotFilePath;

            Load();
            WeakReferenceMessenger.Default.Register<TooltipDataReadyMessage>(this, OnTooltipDataReady);
        }

        public void Load()
        {
            lock (_sync)
            {
                _slotSignatures.Clear();
                if (!File.Exists(_snapshotPath))
                {
                    Snapshot = new CharacterSnapshot();
                    return;
                }

                try
                {
                    string json = File.ReadAllText(_snapshotPath);
                    var loaded = JsonSerializer.Deserialize<CharacterSnapshot>(json, JsonOptions);
                    Snapshot = loaded ?? new CharacterSnapshot();
                    Snapshot.Slots ??= new Dictionary<string, EquippedItemSnapshot>(StringComparer.OrdinalIgnoreCase);
                    // Ensure case-insensitive slot lookup after deserialization
                    Snapshot.Slots = new Dictionary<string, EquippedItemSnapshot>(Snapshot.Slots, StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in Snapshot.Slots)
                    {
                        _slotSignatures[kv.Key] = BuildSignature(kv.Value);
                    }
                }
                catch
                {
                    Snapshot = new CharacterSnapshot();
                }
            }
        }

        public CharacterSnapshot GetSnapshotCopy()
        {
            string json;
            lock (_sync)
            {
                json = JsonSerializer.Serialize(Snapshot, JsonOptions);
            }
            return JsonSerializer.Deserialize<CharacterSnapshot>(json, JsonOptions) ?? new CharacterSnapshot();
        }

        public void Save()
        {
            string json;
            lock (_sync)
            {
                Snapshot.UpdatedAt = DateTimeOffset.UtcNow;
                json = JsonSerializer.Serialize(Snapshot, JsonOptions);
            }

            try
            {
                string fullPath = Path.GetFullPath(_snapshotPath);
                string? dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, fullPath, overwrite: true);
            }
            catch
            {
                // Ignore transient file lock; state remains in memory for next save.
            }
        }

        public void SetTargetPreset(string presetName)
        {
            lock (_sync)
            {
                Snapshot.TargetPresetName = presetName ?? string.Empty;
            }
            Save();
        }

        public void Clear()
        {
            lock (_sync)
            {
                Snapshot.Slots.Clear();
                _slotSignatures.Clear();
                _ringToggleNextSecond = false;
                Snapshot.UpdatedAt = DateTimeOffset.UtcNow;
            }
            Save();
            SnapshotChanged?.Invoke(this, null);
        }

        public bool RemoveSlot(string slotKey)
        {
            if (string.IsNullOrWhiteSpace(slotKey))
                return false;

            bool removed;
            lock (_sync)
            {
                removed = Snapshot.Slots.Remove(slotKey);
                _slotSignatures.Remove(slotKey);
                if (removed)
                    Snapshot.UpdatedAt = DateTimeOffset.UtcNow;
            }

            if (removed)
            {
                Save();
                SnapshotChanged?.Invoke(this, null);
            }
            return removed;
        }

        public void UpsertSlot(EquippedItemSnapshot item, bool persist = true)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (string.IsNullOrWhiteSpace(item.SlotKey))
                return;

            lock (_sync)
            {
                Snapshot.Slots[item.SlotKey] = item;
                _slotSignatures[item.SlotKey] = BuildSignature(item);
                Snapshot.UpdatedAt = DateTimeOffset.UtcNow;
            }

            if (persist) Save();
            SnapshotChanged?.Invoke(this, item);
        }

        /// <summary>
        /// Attempts to convert a recognized ItemTooltipDescriptor into an equipped slot entry.
        /// Returns the captured snapshot item if newly added or updated; null if ignored or duplicate.
        /// </summary>
        public EquippedItemSnapshot? TryCaptureFromTooltip(ItemTooltipDescriptor? tooltip)
        {
            if (tooltip == null || (tooltip.HasUnclassifiedAffixes && !tooltip.IsEquipped) || string.IsNullOrWhiteSpace(tooltip.ItemType))
                return null;

            string normalizedType = NormalizeItemType(tooltip.ItemType);
            if (string.IsNullOrEmpty(normalizedType) || NonEquipmentTypes.Contains(normalizedType))
                return null;

            var affixes = ExtractAffixes(tooltip);
            string aspectId = !string.IsNullOrWhiteSpace(tooltip.OcrResultAspect?.AffixId)
                ? tooltip.OcrResultAspect.AffixId
                : tooltip.ItemAspect?.Id ?? string.Empty;

            if (affixes.Count == 0 && string.IsNullOrWhiteSpace(aspectId))
                return null;

            string aspectName = ResolveAspectOrUniqueName(aspectId, tooltip.IsUniqueItem, tooltip.OcrResultAspect?.TextClean);

            var candidate = new EquippedItemSnapshot
            {
                ItemType = normalizedType,
                ItemRarity = string.IsNullOrWhiteSpace(tooltip.ItemRarity)
                    ? (tooltip.IsUniqueItem ? "Unique" : "Legendary")
                    : tooltip.ItemRarity,
                ItemPower = tooltip.ItemPower,
                IsPartial = tooltip.HasUnclassifiedAffixes,
                IsUnique = tooltip.IsUniqueItem || string.Equals(tooltip.ItemRarity, "Unique", StringComparison.OrdinalIgnoreCase),
                AspectOrUniqueId = aspectId,
                AspectOrUniqueName = aspectName,
                Affixes = affixes,
                CapturedAt = DateTimeOffset.UtcNow
            };

            string newSig = BuildSignature(candidate);
            EquippedItemSnapshot captured;

            lock (_sync)
            {
                string slotKey = ResolveTargetSlotKeyLocked(normalizedType, newSig);
                candidate.SlotKey = slotKey;
                if (candidate.IsPartial && Snapshot.Slots.TryGetValue(slotKey, out var existing) && !existing.IsPartial)
                    return null;

                // Skip identical repeated tooltip frames while cursor hovers on the same item
                if (_slotSignatures.TryGetValue(slotKey, out string? existingSig) &&
                    string.Equals(existingSig, newSig, StringComparison.Ordinal))
                {
                    return null;
                }

                Snapshot.Slots[slotKey] = candidate;
                _slotSignatures[slotKey] = newSig;
                Snapshot.UpdatedAt = DateTimeOffset.UtcNow;
                captured = candidate;
            }

            Save();
            SnapshotChanged?.Invoke(this, captured);
            return captured;
        }

        public static string NormalizeItemType(string rawType)
        {
            string trimmed = (rawType ?? string.Empty).Trim().ToLowerInvariant();
            if (trimmed.Contains("helm")) return ItemTypeConstants.Helm;
            if (trimmed.Contains("chest")) return ItemTypeConstants.Chest;
            if (trimmed.Contains("glove")) return ItemTypeConstants.Gloves;
            if (trimmed.Contains("pant")) return ItemTypeConstants.Pants;
            if (trimmed.Contains("boot")) return ItemTypeConstants.Boots;
            if (trimmed.Contains("amulet")) return ItemTypeConstants.Amulet;
            if (trimmed.Contains("ring")) return ItemTypeConstants.Ring;
            if (trimmed.Contains("offhand") || trimmed.Contains("focus") || trimmed.Contains("shield") || trimmed.Contains("totem"))
                return ItemTypeConstants.Offhand;
            if (trimmed.Contains("ranged") || trimmed.Contains("bow") || trimmed.Contains("crossbow"))
                return ItemTypeConstants.Ranged;
            if (trimmed.Contains("weapon") || trimmed.Contains("sword") || trimmed.Contains("staff")
                || trimmed.Contains("wand") || trimmed.Contains("dagger") || trimmed.Contains("axe")
                || trimmed.Contains("mace") || trimmed.Contains("polearm") || trimmed.Contains("scythe")
                || trimmed.Contains("glaive") || trimmed.Contains("quarterstaff"))
                return ItemTypeConstants.Weapon;
            return trimmed;
        }

        public static string BaseItemTypeForSlot(string slotKey) => slotKey.ToLowerInvariant() switch
        {
            "ring1" or "ring2" => ItemTypeConstants.Ring,
            "weapon2" => ItemTypeConstants.Weapon,
            _ => slotKey.ToLowerInvariant()
        };

        public static string GetSlotDisplayName(string slotKey, bool isChinese) => slotKey.ToLowerInvariant() switch
        {
            "helm" => isChinese ? "头盔" : "Helm",
            "chest" => isChinese ? "胸甲" : "Chest",
            "gloves" => isChinese ? "手套" : "Gloves",
            "pants" => isChinese ? "护腿" : "Pants",
            "boots" => isChinese ? "靴子" : "Boots",
            "amulet" => isChinese ? "护符" : "Amulet",
            "ring1" => isChinese ? "戒指 1" : "Ring 1",
            "ring2" => isChinese ? "戒指 2" : "Ring 2",
            "ring" => isChinese ? "戒指" : "Ring",
            "weapon" => isChinese ? "主手武器" : "Weapon",
            "weapon2" => isChinese ? "副手武器" : "Weapon 2",
            "offhand" => isChinese ? "副手" : "Offhand",
            "ranged" => isChinese ? "远程武器" : "Ranged",
            _ => slotKey
        };

        private void OnTooltipDataReady(object recipient, TooltipDataReadyMessage message)
        {
            if (!IsCapturing)
                return;

            if (message.Value?.Tooltip is { IsEquipped: true } tooltip)
                TryCaptureFromTooltip(tooltip);
        }

        private string ResolveTargetSlotKeyLocked(string normalizedType, string newSig)
        {
            if (string.Equals(normalizedType, ItemTypeConstants.Ring, StringComparison.OrdinalIgnoreCase))
            {
                bool hasRing1 = Snapshot.Slots.ContainsKey("ring1");
                bool hasRing2 = Snapshot.Slots.ContainsKey("ring2");

                if (!hasRing1) return "ring1";
                if (_slotSignatures.TryGetValue("ring1", out var sig1) && sig1 == newSig) return "ring1";
                if (!hasRing2) return "ring2";
                if (_slotSignatures.TryGetValue("ring2", out var sig2) && sig2 == newSig) return "ring2";

                // Both rings already filled and a 3rd distinct ring hovered -> alternate cleanly
                _ringToggleNextSecond = !_ringToggleNextSecond;
                return _ringToggleNextSecond ? "ring2" : "ring1";
            }

            return normalizedType;
        }

        private List<SnapshotAffix> ExtractAffixes(ItemTooltipDescriptor tooltip)
        {
            var result = new List<SnapshotAffix>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Prefer detailed OCR affix list when available (contains ALL affixes on the item, not just tracked ones)
            if (tooltip.OcrResultAffixes is { Count: > 0 })
            {
                foreach (var desc in tooltip.OcrResultAffixes)
                {
                    var ocr = desc.OcrResult;
                    if (ocr == null) continue;
                    string id = ocr.AffixId ?? string.Empty;
                    string raw = !string.IsNullOrWhiteSpace(ocr.TextClean) ? ocr.TextClean : ocr.Text;
                    if (string.IsNullOrWhiteSpace(id) && string.IsNullOrWhiteSpace(raw))
                        continue;

                    if (!string.IsNullOrWhiteSpace(id) && !seenIds.Add(id))
                        continue;

                    string display = !string.IsNullOrWhiteSpace(id)
                        ? ResolveAffixName(id, raw)
                        : raw;

                    result.Add(new SnapshotAffix
                    {
                        Id = id,
                        DisplayName = display,
                        RawText = raw,
                        Value = ocr.TextValue,
                        IsGreater = EnchantDecisionEvaluator.IsGreaterAffix(tooltip, desc.AreaIndex),
                        IsTempered = EnchantDecisionEvaluator.IsTemperedAffix(tooltip, desc.AreaIndex),
                        IsImplicit = EnchantDecisionEvaluator.IsImplicitAffix(tooltip, desc.AreaIndex),
                        IsLowConfidence = ocr.IsLowConfidence || tooltip.HasUnclassifiedAffixes
                    });
                }
            }

            // Fallback to matched ItemAffixes when OCR raw list is absent (e.g., synthetic descriptors or preset tests)
            if (result.Count == 0 && tooltip.ItemAffixes is { Count: > 0 })
            {
                foreach (var (_, affix) in tooltip.ItemAffixes)
                {
                    if (string.IsNullOrWhiteSpace(affix.Id) || !seenIds.Add(affix.Id))
                        continue;

                    result.Add(new SnapshotAffix
                    {
                        Id = affix.Id,
                        DisplayName = ResolveAffixName(affix.Id, affix.Id),
                        RawText = ResolveAffixName(affix.Id, affix.Id),
                        IsGreater = affix.IsGreater,
                        IsTempered = affix.IsTempered,
                        IsImplicit = affix.IsImplicit
                    });
                }
            }

            return result;
        }

        private string ResolveAffixName(string affixId, string fallback)
        {
            if (_affixManager != null && !string.IsNullOrWhiteSpace(affixId))
            {
                string desc = _affixManager.GetAffixDescription(affixId);
                if (!string.IsNullOrWhiteSpace(desc))
                    return desc;
            }
            return string.IsNullOrWhiteSpace(fallback) ? affixId : fallback;
        }

        private string ResolveAspectOrUniqueName(string id, bool isUnique, string? fallback)
        {
            if (_affixManager != null && !string.IsNullOrWhiteSpace(id))
            {
                string name = isUnique ? _affixManager.GetUniqueName(id) : _affixManager.GetAspectName(id);
                if (string.IsNullOrWhiteSpace(name))
                    name = isUnique ? _affixManager.GetAspectName(id) : _affixManager.GetUniqueName(id);
                if (!string.IsNullOrWhiteSpace(name))
                    return name;
            }
            return !string.IsNullOrWhiteSpace(fallback) ? fallback : id;
        }

        private static string BuildSignature(EquippedItemSnapshot item)
        {
            string affixKey = string.Join("|", item.Affixes
                .Select(a => FormattableString.Invariant($"{(string.IsNullOrWhiteSpace(a.Id) ? a.RawText : a.Id)}:{a.Value:R}:{a.IsGreater}:{a.IsTempered}:{a.IsImplicit}"))
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase));
            return $"{item.ItemType}:{item.ItemPower}:{item.IsUnique}:{item.IsPartial}:{item.AspectOrUniqueId}:{affixKey}";
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            WeakReferenceMessenger.Default.UnregisterAll(this);
        }
    }
}
