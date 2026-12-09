using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace D4Companion.Services
{
    internal sealed record CuratedAspectRef(string Id, string Slot);

    internal sealed record CuratedBuildEntry(
        string Id,
        string ClassId,
        string Tier,
        string NameZh,
        string NameEn,
        IReadOnlyList<string> PlaystyleTags,
        string SummaryZh,
        string SummaryEn,
        CommunityBuildSource Source,
        string BrowseUrl,
        IReadOnlyList<string> CoreUniques,
        IReadOnlyList<CuratedAspectRef> CoreAspects)
    {
        public string GetName(bool isChinese) => isChinese ? NameZh : NameEn;
        public string GetSummary(bool isChinese) => isChinese ? SummaryZh : SummaryEn;
    }

    internal static class CuratedBuildsCatalog
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public static IReadOnlyList<CuratedBuildEntry> Load(string dataDirectory)
        {
            string filePath = Path.Combine(dataDirectory, "CuratedBuilds.json");
            if (!File.Exists(filePath))
                return Array.Empty<CuratedBuildEntry>();

            try
            {
                using var stream = File.OpenRead(filePath);
                var doc = JsonSerializer.Deserialize<CuratedBuildsDocument>(stream, JsonOptions);
                if (doc?.Builds == null)
                    return Array.Empty<CuratedBuildEntry>();

                return doc.Builds
                    .Where(b => !string.IsNullOrWhiteSpace(b.Id))
                    .Select(b => new CuratedBuildEntry(
                        b.Id!,
                        (b.ClassId ?? "sorc").Trim().ToLowerInvariant(),
                        string.IsNullOrWhiteSpace(b.Tier) ? "S" : b.Tier.Trim(),
                        b.NameZh ?? b.NameEn ?? b.Id!,
                        b.NameEn ?? b.NameZh ?? b.Id!,
                        b.PlaystyleTags ?? new List<string>(),
                        b.SummaryZh ?? string.Empty,
                        b.SummaryEn ?? string.Empty,
                        CommunityBuildUrlParser.ParseSourceName(b.SourceSite),
                        b.BrowseUrl ?? CommunityBuildUrlParser.GetPortal(CommunityBuildUrlParser.ParseSourceName(b.SourceSite)).BrowseUrl,
                        b.CoreUniques ?? new List<string>(),
                        (b.CoreAspects ?? new List<CuratedAspectDto>())
                            .Where(a => !string.IsNullOrWhiteSpace(a.Id))
                            .Select(a => new CuratedAspectRef(a.Id!, a.Slot ?? string.Empty))
                            .ToList()))
                    .ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return Array.Empty<CuratedBuildEntry>();
            }
        }

        public static AffixPreset BuildPreset(
            CuratedBuildEntry build,
            IAffixManager affixManager,
            ISettingsManager settingsManager,
            bool isChinese)
        {
            string baseName = build.GetName(isChinese);
            string uniqueName = baseName;
            int suffix = 2;
            while (affixManager.AffixPresets.Any(p => p.Name.Equals(uniqueName, StringComparison.OrdinalIgnoreCase)))
            {
                uniqueName = $"{baseName} ({suffix++})";
            }

            var preset = new AffixPreset
            {
                Name = uniqueName,
                LootChecklistId = Guid.NewGuid(),
                SourceSite = "Curated",
                SourceBuildId = build.Id,
                LastSyncedAt = DateTimeOffset.UtcNow
            };

            foreach (string uniqueId in build.CoreUniques)
            {
                if (affixManager.Uniques.Any(u => u.IdName.Equals(uniqueId, StringComparison.Ordinal)))
                {
                    preset.ItemUniques.Add(new ItemAffix
                    {
                        Id = uniqueId,
                        Color = settingsManager.Settings.DefaultColorUniques
                    });
                }
            }

            foreach (var aspect in build.CoreAspects)
            {
                if (affixManager.Aspects.Any(a => a.IdName.Equals(aspect.Id, StringComparison.Ordinal)))
                {
                    preset.ItemAspects.Add(new ItemAffix
                    {
                        Id = aspect.Id,
                        Type = aspect.Slot,
                        Color = settingsManager.Settings.DefaultColorAspects
                    });
                }
            }

            if (preset.ItemUniques.Count > 0)
            {
                preset.PinnedFarmingTargets = preset.ItemUniques
                    .Take(3)
                    .Select(u => $"Uniques:{u.Id}")
                    .ToList();
            }

            return preset;
        }

        private sealed record CuratedBuildsDocument(string? Version, List<CuratedBuildDto>? Builds);

        private sealed record CuratedBuildDto(
            string? Id,
            string? ClassId,
            string? Tier,
            string? NameZh,
            string? NameEn,
            List<string>? PlaystyleTags,
            string? SummaryZh,
            string? SummaryEn,
            string? SourceSite,
            string? BrowseUrl,
            List<string>? CoreUniques,
            List<CuratedAspectDto>? CoreAspects);

        private sealed record CuratedAspectDto(string? Id, string? Slot);
    }
}
