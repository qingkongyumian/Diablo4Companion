using D4Companion.Constants;
using D4Companion.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace D4Companion.Services
{
    public sealed record MultiBuildHitSummary(
        string BuildName,
        Color BuildColor,
        int MatchedAffixes,
        int TotalAffixes,
        bool AspectMatched)
    {
        public string FormatBadge(bool isChinese)
        {
            string aspectSuffix = AspectMatched ? (isChinese ? "+威能" : "+Aspect") : string.Empty;
            return $"{BuildName} {MatchedAffixes}/{TotalAffixes}{aspectSuffix}";
        }
    }

    public sealed record JunkScreeningResult(
        bool IsJunk,
        int BestMatchedAffixes,
        int TotalAffixes);

    /// <summary>
    /// Evaluates multi-build item match summaries (P1-3) and redundant/junk gear screening (P2-3)
    /// from the recognized tooltip descriptor without modifying game memory or inputs.
    /// </summary>
    public static class ItemScreeningEvaluator
    {
        public static IReadOnlyList<MultiBuildHitSummary> EvaluateMultiBuildHits(
            ItemTooltipDescriptor tooltip,
            IReadOnlyList<MultiBuild> multiBuilds)
        {
            ArgumentNullException.ThrowIfNull(tooltip);
            ArgumentNullException.ThrowIfNull(multiBuilds);

            if (tooltip.ItemAffixesBuildList.Count == 0 || multiBuilds.Count == 0)
                return Array.Empty<MultiBuildHitSummary>();

            int totalAffixes = Math.Max(tooltip.ItemAffixLocations.Count, tooltip.ItemAffixes.Count);
            if (totalAffixes == 0)
                return Array.Empty<MultiBuildHitSummary>();

            var hits = new List<MultiBuildHitSummary>();
            string redColor = Colors.Red.ToString();

            for (int i = 0; i < tooltip.ItemAffixesBuildList.Count && i < multiBuilds.Count; i++)
            {
                var build = multiBuilds[i];
                if (string.IsNullOrWhiteSpace(build.Name))
                    continue;

                var buildAffixes = tooltip.ItemAffixesBuildList[i];
                int matched = buildAffixes.Count(a => !a.Item2.Color.ToString().Equals(redColor, StringComparison.Ordinal));
                bool aspectMatched = i < tooltip.ItemAspectBuildList.Count
                    && !string.IsNullOrWhiteSpace(tooltip.ItemAspectBuildList[i].Id)
                    && !tooltip.ItemAspectBuildList[i].Color.ToString().Equals(redColor, StringComparison.Ordinal);

                if (matched > 0 || aspectMatched)
                {
                    hits.Add(new MultiBuildHitSummary(build.Name, build.Color, matched, totalAffixes, aspectMatched));
                }
            }

            return hits
                .OrderByDescending(h => h.MatchedAffixes)
                .ThenByDescending(h => h.AspectMatched)
                .ToList();
        }

        public static JunkScreeningResult EvaluateJunkScreening(
            ItemTooltipDescriptor tooltip,
            bool isMultiBuildMode,
            int minAffixMatches)
        {
            ArgumentNullException.ThrowIfNull(tooltip);

            int threshold = Math.Clamp(minAffixMatches, 1, 5);
            int totalAffixes = Math.Max(tooltip.ItemAffixLocations.Count, tooltip.ItemAffixes.Count);
            if (tooltip.HasUnclassifiedAffixes)
                return new JunkScreeningResult(false, tooltip.TrackedAffixIndices.Count, totalAffixes);

            if (totalAffixes == 0)
                return new JunkScreeningResult(false, 0, 0);

            // Never flag Sigils, Runes, or Runewords as gear junk
            if (tooltip.ItemType.Contains(ItemTypeConstants.Sigil, StringComparison.OrdinalIgnoreCase)
                || tooltip.ItemType.Contains(ItemTypeConstants.Rune, StringComparison.OrdinalIgnoreCase))
            {
                return new JunkScreeningResult(false, 0, totalAffixes);
            }

            string redColor = Colors.Red.ToString();

            // Protect wanted Aspects / Uniques
            bool mainAspectMatched = !string.IsNullOrWhiteSpace(tooltip.ItemAspect.Id)
                && !tooltip.ItemAspect.Color.ToString().Equals(redColor, StringComparison.Ordinal);
            if (mainAspectMatched)
                return new JunkScreeningResult(false, totalAffixes, totalAffixes);

            if (isMultiBuildMode && tooltip.ItemAffixesBuildList.Count > 0)
            {
                bool anyBuildAspect = tooltip.ItemAspectBuildList.Any(a =>
                    !string.IsNullOrWhiteSpace(a.Id) && !a.Color.ToString().Equals(redColor, StringComparison.Ordinal));
                if (anyBuildAspect)
                    return new JunkScreeningResult(false, totalAffixes, totalAffixes);

                int bestMatch = tooltip.ItemAffixesBuildList.Max(list =>
                    list.Count(a => !a.Item2.Color.ToString().Equals(redColor, StringComparison.Ordinal)));

                return new JunkScreeningResult(bestMatch < threshold, bestMatch, totalAffixes);
            }
            else
            {
                int matched = tooltip.TrackedAffixIndices.Count;

                return new JunkScreeningResult(matched < threshold, matched, totalAffixes);
            }
        }
    }
}
