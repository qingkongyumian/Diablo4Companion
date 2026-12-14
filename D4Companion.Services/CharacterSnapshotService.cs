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

        public const string DefaultProfileName = "默认角色";

        private readonly object _sync = new();
        private readonly IAffixManager? _affixManager;
        private readonly string _defaultSnapshotPath;
        private readonly string _charactersDir;
        private string _snapshotPath;
        private string _activeProfileName = DefaultProfileName;
        private readonly Dictionary<string, string> _slotSignatures = new(StringComparer.OrdinalIgnoreCase);
        private bool _ringToggleNextSecond;
        private bool _isCapturing;
        private long _captureSession;
        internal long CaptureSession { get { lock (_sync) return _captureSession; } }
        private bool _disposed;

        public CharacterSnapshot Snapshot { get; private set; } = new();

        public string SnapshotFilePath => _snapshotPath;
        public string ActiveProfileName { get { lock (_sync) return _activeProfileName; } }

        public bool IsCapturing
        {
            get { lock (_sync) return _isCapturing; }
            set
            {
                bool changed;
                lock (_sync)
                {
                    changed = _isCapturing != value;
                    if (changed) _captureSession++;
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
            _defaultSnapshotPath = string.IsNullOrWhiteSpace(snapshotFilePath)
                ? Path.Combine("Config", "CharacterSnapshot.json")
                : snapshotFilePath;
            _snapshotPath = _defaultSnapshotPath;
            _charactersDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_defaultSnapshotPath)) ?? ".", "Characters");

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
                    Snapshot.WarPlanProgress ??= new();
                    Snapshot.ManualSections ??= new();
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

        private readonly object _saveLock = new();

        public void Save()
        {
            // A late OCR write must not overwrite a newer manual edit.
            lock (_saveLock) SaveCurrentState();
        }

        private void SaveCurrentState()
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

        public event EventHandler? SectionsChanged;

        public void SetManualSections(BuildSections sections)
        {
            lock (_sync)
            {
                if (Snapshot.ManualSections == sections) return;
                Snapshot.ManualSections = sections;
            }
            Save();
            SectionsChanged?.Invoke(this, EventArgs.Empty);
        }

        public void SavePlanProgress(string tree, List<int> history)
        {
            lock (_sync) Snapshot.WarPlanProgress[tree] = [.. history];
            Save();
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
                _captureSession++;
                Snapshot.WarPlanProgress.Clear();
                Snapshot.ManualSections = new();
                Snapshot.Slots.Clear();
                _slotSignatures.Clear();
                _ringToggleNextSecond = false;
                Snapshot.UpdatedAt = DateTimeOffset.UtcNow;
            }
            Save();
            SnapshotChanged?.Invoke(this, null);
        }

        public IReadOnlyList<string> ListProfiles()
        {
            var profiles = new List<string> { DefaultProfileName };
            if (!Directory.Exists(_charactersDir))
                return profiles;

            foreach (string file in Directory.EnumerateFiles(_charactersDir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string display = Path.GetFileNameWithoutExtension(file);
                try
                {
                    var loaded = JsonSerializer.Deserialize<CharacterSnapshot>(File.ReadAllText(file), JsonOptions);
                    if (!string.IsNullOrWhiteSpace(loaded?.CharacterName))
                        display = loaded.CharacterName;
                }
                catch { }
                if (!profiles.Contains(display, StringComparer.OrdinalIgnoreCase))
                    profiles.Add(display);
            }
            return profiles;
        }

        public void SwitchProfile(string profileName)
        {
            string normalized = string.IsNullOrWhiteSpace(profileName) ? DefaultProfileName : profileName.Trim();
            if (string.Equals(normalized, ActiveProfileName, StringComparison.OrdinalIgnoreCase))
                return;

            Save();
            lock (_sync)
            {
                _activeProfileName = normalized;
                _snapshotPath = ResolveProfilePath(normalized);
                _captureSession++;
                _ringToggleNextSecond = false;
            }
            Load();
            lock (_sync)
            {
                if (!string.Equals(normalized, DefaultProfileName, StringComparison.OrdinalIgnoreCase))
                {
                    Snapshot.ProfileId = SanitizeProfileId(normalized);
                    Snapshot.CharacterName = normalized;
                }
            }
            SnapshotChanged?.Invoke(this, null);
            SectionsChanged?.Invoke(this, EventArgs.Empty);
        }

        public string CreateProfile(string profileName)
        {
            string clean = string.IsNullOrWhiteSpace(profileName)
                ? $"角色 {DateTime.Now:MMdd-HHmm}"
                : profileName.Trim();
            if (string.Equals(clean, DefaultProfileName, StringComparison.OrdinalIgnoreCase))
                clean = $"{clean} 2";

            Save();
            lock (_sync)
            {
                _activeProfileName = clean;
                _snapshotPath = ResolveProfilePath(clean);
                _captureSession++;
                _ringToggleNextSecond = false;
                _slotSignatures.Clear();
                Snapshot = new CharacterSnapshot
                {
                    ProfileId = SanitizeProfileId(clean),
                    CharacterName = clean
                };
            }
            Save();
            SnapshotChanged?.Invoke(this, null);
            SectionsChanged?.Invoke(this, EventArgs.Empty);
            return clean;
        }

        public bool DeleteProfile(string profileName)
        {
            if (string.IsNullOrWhiteSpace(profileName)
                || string.Equals(profileName.Trim(), DefaultProfileName, StringComparison.OrdinalIgnoreCase))
                return false;

            string path = ResolveProfilePath(profileName.Trim());
            bool deleted = false;
            if (File.Exists(path))
            {
                try { File.Delete(path); deleted = true; } catch { }
            }

            if (string.Equals(ActiveProfileName, profileName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                lock (_sync)
                {
                    _activeProfileName = DefaultProfileName;
                    _snapshotPath = _defaultSnapshotPath;
                    _captureSession++;
                }
                Load();
                SnapshotChanged?.Invoke(this, null);
                SectionsChanged?.Invoke(this, EventArgs.Empty);
            }
            return deleted;
        }

        public bool ToggleSlotLock(string slotKey)
        {
            if (string.IsNullOrWhiteSpace(slotKey))
                return false;

            EquippedItemSnapshot? updated = null;
            lock (_sync)
            {
                if (!Snapshot.Slots.TryGetValue(slotKey, out var item))
                    return false;
                item.IsLocked = !item.IsLocked;
                Snapshot.UpdatedAt = DateTimeOffset.UtcNow;
                updated = item;
            }
            Save();
            SnapshotChanged?.Invoke(this, updated);
            return true;
        }

        public bool UpdateAffixValue(string slotKey, int affixIndex, double newValue)
        {
            if (string.IsNullOrWhiteSpace(slotKey) || double.IsNaN(newValue) || double.IsInfinity(newValue))
                return false;

            EquippedItemSnapshot? updated = null;
            lock (_sync)
            {
                if (!Snapshot.Slots.TryGetValue(slotKey, out var item)
                    || affixIndex < 0
                    || affixIndex >= item.Affixes.Count)
                    return false;

                item.Affixes[affixIndex].Value = newValue;
                item.Affixes[affixIndex].IsLowConfidence = false;
                _slotSignatures[slotKey] = BuildSignature(item);
                Snapshot.UpdatedAt = DateTimeOffset.UtcNow;
                updated = item;
            }
            Save();
            SnapshotChanged?.Invoke(this, updated);
            return true;
        }

        public bool SwapRingSlots()
        {
            lock (_sync)
            {
                bool has1 = Snapshot.Slots.TryGetValue("ring1", out var r1);
                bool has2 = Snapshot.Slots.TryGetValue("ring2", out var r2);
                if (!has1 && !has2)
                    return false;

                if (has1 && r1 != null)
                {
                    r1.SlotKey = "ring2";
                    Snapshot.Slots["ring2"] = r1;
                    _slotSignatures["ring2"] = BuildSignature(r1);
                }
                else
                {
                    Snapshot.Slots.Remove("ring2");
                    _slotSignatures.Remove("ring2");
                }

                if (has2 && r2 != null)
                {
                    r2.SlotKey = "ring1";
                    Snapshot.Slots["ring1"] = r2;
                    _slotSignatures["ring1"] = BuildSignature(r2);
                }
                else
                {
                    Snapshot.Slots.Remove("ring1");
                    _slotSignatures.Remove("ring1");
                }

                Snapshot.UpdatedAt = DateTimeOffset.UtcNow;
            }
            Save();
            SnapshotChanged?.Invoke(this, null);
            return true;
        }

        private string ResolveProfilePath(string profileName)
        {
            if (string.Equals(profileName, DefaultProfileName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(profileName, "default", StringComparison.OrdinalIgnoreCase))
                return _defaultSnapshotPath;

            if (Directory.Exists(_charactersDir))
            {
                foreach (string file in Directory.EnumerateFiles(_charactersDir, "*.json"))
                {
                    try
                    {
                        var loaded = JsonSerializer.Deserialize<CharacterSnapshot>(File.ReadAllText(file), JsonOptions);
                        if (string.Equals(loaded?.CharacterName, profileName, StringComparison.OrdinalIgnoreCase))
                            return file;
                    }
                    catch { }
                }
            }

            return Path.Combine(_charactersDir, $"{SanitizeProfileId(profileName)}.json");
        }

        private static string SanitizeProfileId(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var clean = new string(name.Trim().Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
            return string.IsNullOrWhiteSpace(clean) ? "profile" : clean;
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
                if (Snapshot.Slots.TryGetValue(slotKey, out var existing))
                {
                    if (existing.IsLocked)
                        return null;
                    if (candidate.IsPartial && !existing.IsPartial)
                        return null;
                }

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
                bool hasRing1 = Snapshot.Slots.TryGetValue("ring1", out var ring1);
                bool hasRing2 = Snapshot.Slots.TryGetValue("ring2", out var ring2);

                if (!hasRing1) return "ring1";
                if (_slotSignatures.TryGetValue("ring1", out var sig1) && sig1 == newSig) return "ring1";
                if (!hasRing2) return "ring2";
                if (_slotSignatures.TryGetValue("ring2", out var sig2) && sig2 == newSig) return "ring2";

                if (ring1?.IsLocked == true && ring2?.IsLocked != true) return "ring2";
                if (ring2?.IsLocked == true && ring1?.IsLocked != true) return "ring1";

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
                        RawText = string.IsNullOrWhiteSpace(ocr.Text) ? raw : ocr.Text,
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
