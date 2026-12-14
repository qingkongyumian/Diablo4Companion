using System;
using System.Collections.Generic;

namespace D4Companion.Entities
{
    /// <summary>
    /// Persistent local OCR snapshot of a character's currently equipped gear (Config/CharacterSnapshot.json).
    /// Captured purely from tooltip OCR frames without reading game memory.
    /// </summary>
    public class CharacterSnapshot
    {
        public int SchemaVersion { get; set; } = 1;
        public string ProfileId { get; set; } = "default";
        public BuildSections ManualSections { get; set; } = new();
        public Dictionary<string, List<int>> WarPlanProgress { get; set; } = new();
        public string CharacterName { get; set; } = string.Empty;
        public string TargetPresetName { get; set; } = string.Empty;
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
        public Dictionary<string, EquippedItemSnapshot> Slots { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class EquippedItemSnapshot
    {
        public string SlotKey { get; set; } = string.Empty;
        public string ItemType { get; set; } = string.Empty;
        public string ItemRarity { get; set; } = string.Empty;
        public int ItemPower { get; set; }
        public bool IsUnique { get; set; }
        public bool IsPartial { get; set; }
        public bool IsLocked { get; set; }
        public string AspectOrUniqueId { get; set; } = string.Empty;
        public string AspectOrUniqueName { get; set; } = string.Empty;
        public List<SnapshotAffix> Affixes { get; set; } = new();
        public DateTimeOffset CapturedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    public class SnapshotAffix
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string RawText { get; set; } = string.Empty;
        public double Value { get; set; }
        public bool IsGreater { get; set; }
        public bool IsTempered { get; set; }
        public bool IsImplicit { get; set; }
        public bool IsLowConfidence { get; set; }
    }
}
