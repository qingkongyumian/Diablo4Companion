using D4Companion.Entities;
using D4Companion.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace D4Companion.Services
{
    /// <summary>
    /// Translates a Companion AffixPreset into a structured, game-native-ready loot filter rule payload
    /// (gear slot criteria, Greater Affix flags, minimum affix counts, aspects, uniques, runes, sigils) (P2-5).
    /// </summary>
    public static class NativeLootFilterExporter
    {
        private static readonly JsonSerializerOptions PrettyJson = new()
        {
            WriteIndented = true
        };

        public static string ExportJson(AffixPreset preset, IAffixManager affixManager, int minAffixMatches = 2)
        {
            ArgumentNullException.ThrowIfNull(preset);
            ArgumentNullException.ThrowIfNull(affixManager);

            var slotRules = preset.ItemAffixes
                .GroupBy(a => string.IsNullOrWhiteSpace(a.Type) ? "any" : a.Type, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new SlotFilterRule(
                    Slot: g.Key,
                    MinAffixMatches: Math.Clamp(minAffixMatches, 1, Math.Max(1, g.Count())),
                    Affixes: g.Select(a => new AffixFilterCriterion(
                        Id: a.Id,
                        Label: ResolveOrFallback(affixManager.GetAffixDescription(a.Id), a.Id),
                        RequireGreater: a.IsGreater,
                        IsImplicit: a.IsImplicit,
                        IsTempered: a.IsTempered,
                        AnySlot: a.IsAnyType)).ToList()))
                .ToList();

            var aspectRules = preset.ItemAspects
                .GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
                .Select(g => new NamedFilterEntry(
                    Id: g.Key,
                    Name: ResolveOrFallback(affixManager.GetAspectName(g.Key), g.Key),
                    Slots: g.Select(x => x.Type).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()))
                .ToList();

            var uniqueRules = preset.ItemUniques
                .Select(u => u.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(id => new SimpleFilterEntry(id, ResolveOrFallback(affixManager.GetUniqueName(id), id)))
                .ToList();

            var runeRules = preset.ItemRunes
                .Select(r => r.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(id => new SimpleFilterEntry(id, ResolveOrFallback(affixManager.GetRuneName(id), id)))
                .ToList();

            var sigilRules = preset.ItemSigils
                .Select(s => s.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(id => new SimpleFilterEntry(id, ResolveOrFallback(affixManager.GetSigilName(id), id)))
                .ToList();

            var doc = new NativeLootFilterDocument(
                Schema: "d4-loot-filter-v1",
                PresetName: preset.Name,
                ExportedAtUtc: DateTimeOffset.UtcNow.ToString("O"),
                SlotRules: slotRules,
                Aspects: aspectRules,
                Uniques: uniqueRules,
                Runes: runeRules,
                Sigils: sigilRules);

            return JsonSerializer.Serialize(doc, PrettyJson);
        }

        private static string ResolveOrFallback(string resolved, string fallback) =>
            string.IsNullOrWhiteSpace(resolved) ? fallback : resolved;

        private sealed record NativeLootFilterDocument(
            string Schema,
            string PresetName,
            string ExportedAtUtc,
            List<SlotFilterRule> SlotRules,
            List<NamedFilterEntry> Aspects,
            List<SimpleFilterEntry> Uniques,
            List<SimpleFilterEntry> Runes,
            List<SimpleFilterEntry> Sigils);

        private sealed record SlotFilterRule(string Slot, int MinAffixMatches, List<AffixFilterCriterion> Affixes);

        private sealed record AffixFilterCriterion(
            string Id,
            string Label,
            bool RequireGreater,
            bool IsImplicit,
            bool IsTempered,
            bool AnySlot);

        private sealed record NamedFilterEntry(string Id, string Name, List<string> Slots);

        private sealed record SimpleFilterEntry(string Id, string Name);
    }
}
