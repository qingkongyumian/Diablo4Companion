using System.Text.Json.Serialization;

namespace D4Companion.Entities
{
    public class AffixPreset
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, ImportedGear>? ImportedEquipment { get; set; }

        public string Name { get; set; } = string.Empty;
        public List<ItemAffix> ItemAffixes { get; set; } = new List<ItemAffix>();
        public List<ItemAffix> ItemAspects { get; set; } = new List<ItemAffix>();
        public List<ItemAffix> ItemSigils { get; set; } = new List<ItemAffix>();
        public List<ItemAffix> ItemUniques { get; set; } = new List<ItemAffix>();
        public List<ItemAffix> ItemRunes { get; set; } = new List<ItemAffix>();
        public List<List<ParagonBoard>> ParagonBoardsList { get; set; } = new List<List<ParagonBoard>>();

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? AcquiredLootTargets { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? PinnedFarmingTargets { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? LootChecklistId { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? SourceSite { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? SourceBuildId { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? SourceVariantName { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTimeOffset? LastSyncedAt { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? BuildNotes { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public BuildSections? TargetSections { get; set; }

        [JsonIgnore]
        public string TargetParagon => string.Join("\n", ParagonBoardsList.SelectMany(group => group)
            .Select(board => $"{board.Name} · {board.Glyph} · {board.Nodes.Count(active => active)}"));

        [JsonIgnore]
        public bool HasSyncSource => !string.IsNullOrWhiteSpace(SourceSite) && !string.IsNullOrWhiteSpace(SourceBuildId);

        public void PreserveProgressFrom(AffixPreset? previous)
        {
            if (previous == null) return;
            if ((AcquiredLootTargets == null || AcquiredLootTargets.Count == 0) && previous.AcquiredLootTargets is { Count: > 0 })
                AcquiredLootTargets = new List<string>(previous.AcquiredLootTargets);
            if ((PinnedFarmingTargets == null || PinnedFarmingTargets.Count == 0) && previous.PinnedFarmingTargets is { Count: > 0 })
                PinnedFarmingTargets = new List<string>(previous.PinnedFarmingTargets);
            LootChecklistId ??= previous.LootChecklistId;
            if (string.IsNullOrWhiteSpace(SourceSite) && !string.IsNullOrWhiteSpace(previous.SourceSite))
                SourceSite = previous.SourceSite;
            if (string.IsNullOrWhiteSpace(SourceBuildId) && !string.IsNullOrWhiteSpace(previous.SourceBuildId))
                SourceBuildId = previous.SourceBuildId;
            if (string.IsNullOrWhiteSpace(SourceVariantName) && !string.IsNullOrWhiteSpace(previous.SourceVariantName))
                SourceVariantName = previous.SourceVariantName;
        }

        public AffixPreset Clone()
        {
            return (AffixPreset)this.MemberwiseClone();
        }
    }
}
