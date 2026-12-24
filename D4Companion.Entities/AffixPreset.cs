using System.Text.Json.Serialization;

namespace D4Companion.Entities
{
    public sealed record StageFilters(List<ItemAffix> Affixes, List<ItemAffix> Aspects,
        List<ItemAffix> Uniques, List<ItemAffix> Sigils, List<ItemAffix> Runes);

    public class AffixPreset
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, ImportedGear>? ImportedEquipment { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, StageFilters>? InactiveStageFilters { get; set; }

        public void RestoreStageFilters(AffixPreset previous, bool refresh)
        {
            var filters = previous.InactiveStageFilters == null
                ? new Dictionary<string, StageFilters>()
                : new Dictionary<string, StageFilters>(previous.InactiveStageFilters);
            if (!string.IsNullOrEmpty(previous.SourceVariantName))
                filters[previous.SourceVariantName] = new(previous.ItemAffixes, previous.ItemAspects,
                    previous.ItemUniques, previous.ItemSigils, previous.ItemRunes);

            // A hub reimport refreshes only the chosen stage. Switching in Studio keeps edits.
            if (SourceVariantName != null && filters.Remove(SourceVariantName, out var saved) && !refresh)
            {
                ItemAffixes = saved.Affixes;
                ItemAspects = saved.Aspects;
                ItemUniques = saved.Uniques;
                ItemSigils = saved.Sigils;
                ItemRunes = saved.Runes;
            }
            InactiveStageFilters = filters.Count == 0 ? null : filters;
        }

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
        public string? SourceClass { get; set; }
        // Only the default hub import follows future stage selections. Legacy and named copies stay independent.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? LinkedBuildId { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? SourceSite { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? SourceBuildId { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? SourceVariantName { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? SourceStageId { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ParagonProgressVariantName { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? CompletedEquipmentSlots { get; set; }

        public bool IsFavoriteStage { get; set; }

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
            SourceStageId ??= previous.SourceStageId;
            CompletedEquipmentSlots ??= previous.CompletedEquipmentSlots?.ToList();
            IsFavoriteStage = previous.IsFavoriteStage;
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
