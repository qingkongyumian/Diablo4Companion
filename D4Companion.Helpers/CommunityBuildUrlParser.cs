using System;
using System.Collections.Generic;
using System.Linq;

namespace D4Companion.Helpers
{
    public enum CommunityBuildSource
    {
        Unknown = 0,
        D2Core,
        D4Builds,
        InfinityBuilds,
        Maxroll,
        Mobalytics
    }

    public sealed record DetectedCommunityBuild(
        CommunityBuildSource Source,
        string ImportTarget,
        string DisplayId,
        string OriginalUrl)
    {
        public string SourceDisplayName(bool isChinese) => Source switch
        {
            CommunityBuildSource.D2Core => isChinese ? "暗黑核 (D2Core)" : "D2Core",
            CommunityBuildSource.D4Builds => "D4Builds",
            CommunityBuildSource.InfinityBuilds => "InfinityBuilds",
            CommunityBuildSource.Maxroll => "Maxroll",
            CommunityBuildSource.Mobalytics => "Mobalytics",
            _ => string.Empty
        };
    }

    public sealed record CommunitySitePortal(
        CommunityBuildSource Source,
        string NameEn,
        string NameZh,
        string BrowseUrl,
        string IconPath,
        string HintZh,
        string HintEn)
    {
        public string GetName(bool isChinese) => isChinese ? NameZh : NameEn;
        public string GetHint(bool isChinese) => isChinese ? HintZh : HintEn;
    }

    public static class CommunityBuildUrlParser
    {
        public static IReadOnlyList<CommunitySitePortal> Portals { get; } =
        [
            new(
                CommunityBuildSource.D2Core,
                "D2Core",
                "暗黑核",
                "https://www.d2core.com/d4/builds",
                "/Images/website_icon_d2core.png",
                "国服直连推荐 · 点开任意配装页即可自动识别并一键导入",
                "CN community planner · open any build page to auto-detect and import"),
            new(
                CommunityBuildSource.D4Builds,
                "D4Builds",
                "D4Builds",
                "https://d4builds.gg/",
                "/Images/website_icon_d4builds.png",
                "全球主流 BD 站 · 进入具体配装详情页后自动亮起导入按钮",
                "Popular global planner · open any build detail page to import"),
            new(
                CommunityBuildSource.Maxroll,
                "Maxroll",
                "Maxroll",
                "https://maxroll.gg/d4/build-guides",
                "/Images/website_icon_maxroll.png",
                "权威攻略站 · 点开攻略里的 Planner 模拟器链接即可秒速直连导入",
                "Guide hub · open a Maxroll D4 Planner link for instant direct JSON import"),
            new(
                CommunityBuildSource.Mobalytics,
                "Mobalytics",
                "Mobalytics",
                "https://mobalytics.gg/diablo-4/builds",
                "/Images/website_icon_mobalytics.png",
                "高端流派与主播合集 · 打开配装页或作者主页即可识别导入",
                "Creator builds & profiles · open a build or creator profile page to import"),
            new(
                CommunityBuildSource.InfinityBuilds,
                "InfinityBuilds",
                "InfinityBuilds",
                "https://infinitybuilds.gg/en/builds",
                "/Images/website_icon_infinitybuilds.png",
                "新锐配装站 · 进入任意流派详情页即可识别并一键导入",
                "Modern build planner · open any build page to detect and import")
        ];

        public static CommunitySitePortal GetPortal(CommunityBuildSource source) =>
            Portals.FirstOrDefault(p => p.Source == source) ?? Portals[0];

        public static CommunityBuildSource ParseSourceName(string? name) => (name ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "d2core" or "d2core.com" or "暗黑核" => CommunityBuildSource.D2Core,
            "d4builds" or "d4builds.gg" => CommunityBuildSource.D4Builds,
            "infinitybuilds" or "infinitybuilds.gg" => CommunityBuildSource.InfinityBuilds,
            "maxroll" or "maxroll.gg" => CommunityBuildSource.Maxroll,
            "mobalytics" or "mobalytics.gg" => CommunityBuildSource.Mobalytics,
            _ => CommunityBuildSource.Unknown
        };

        public static DetectedCommunityBuild? TryDetect(string? rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl))
                return null;

            string trimmed = rawUrl.Trim();
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
                return null;
            if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                !uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
                return null;

            string host = uri.Host.ToLowerInvariant();
            string path = uri.AbsolutePath;

            static bool IsDomain(string h, string root) =>
                h.Equals(root, StringComparison.Ordinal) || h.EndsWith("." + root, StringComparison.Ordinal);

            // 1. D2Core: https://www.d2core.com/d4/planner?bd=1abc
            if (IsDomain(host, "d2core.com"))
            {
                string? bd = GetQueryParam(uri.Query, "bd");
                if (!string.IsNullOrWhiteSpace(bd) && bd.Length >= 4 && bd.All(char.IsLetterOrDigit))
                {
                    return new DetectedCommunityBuild(CommunityBuildSource.D2Core, bd, bd, trimmed);
                }
                return null;
            }

            // 2. D4Builds: https://d4builds.gg/builds/<id>/...
            if (IsDomain(host, "d4builds.gg"))
            {
                var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                int buildsIdx = Array.FindIndex(segments, s => s.Equals("builds", StringComparison.OrdinalIgnoreCase));
                if (buildsIdx >= 0 && buildsIdx + 1 < segments.Length)
                {
                    string buildId = segments[buildsIdx + 1];
                    if (buildId.Length == 36 || buildId.Contains('-'))
                    {
                        return new DetectedCommunityBuild(CommunityBuildSource.D4Builds, buildId, buildId, trimmed);
                    }
                }
                return null;
            }

            // 3. InfinityBuilds: https://infinitybuilds.gg/en/builds/<slug>
            if (IsDomain(host, "infinitybuilds.gg"))
            {
                var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                int buildsIdx = Array.FindIndex(segments, s => s.Equals("builds", StringComparison.OrdinalIgnoreCase));
                if (buildsIdx >= 0 && buildsIdx + 1 < segments.Length)
                {
                    string slug = segments[buildsIdx + 1];
                    string cleanUrl = $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}".TrimEnd('/');
                    return new DetectedCommunityBuild(CommunityBuildSource.InfinityBuilds, cleanUrl, slug, trimmed);
                }
                return null;
            }

            // 4. Maxroll: https://maxroll.gg/d4/planner/<8-char-id> or https://planners.maxroll.gg/profiles/d4/<id>
            if (IsDomain(host, "maxroll.gg"))
            {
                var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                int plannerIdx = Array.FindIndex(segments, s => s.Equals("planner", StringComparison.OrdinalIgnoreCase));
                if (plannerIdx >= 0 && plannerIdx + 1 < segments.Length)
                {
                    string buildId = segments[plannerIdx + 1];
                    if (buildId.Length == 8 && buildId.All(char.IsLetterOrDigit))
                    {
                        return new DetectedCommunityBuild(CommunityBuildSource.Maxroll, buildId, buildId, trimmed);
                    }
                }
                int profilesIdx = Array.FindIndex(segments, s => s.Equals("d4", StringComparison.OrdinalIgnoreCase));
                if (host.StartsWith("planners.", StringComparison.Ordinal) && profilesIdx >= 0 && profilesIdx + 1 < segments.Length)
                {
                    string buildId = segments[profilesIdx + 1];
                    if (buildId.Length == 8 && buildId.All(char.IsLetterOrDigit))
                    {
                        return new DetectedCommunityBuild(CommunityBuildSource.Maxroll, buildId, buildId, trimmed);
                    }
                }
                return null;
            }

            // 5. Mobalytics: https://mobalytics.gg/diablo-4/builds/<slug> or /profile/<name>/builds/<slug>
            if (IsDomain(host, "mobalytics.gg"))
            {
                var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                int buildsIdx = Array.FindIndex(segments, s => s.Equals("builds", StringComparison.OrdinalIgnoreCase));
                int profileIdx = Array.FindIndex(segments, s => s.Equals("profile", StringComparison.OrdinalIgnoreCase));
                bool isSpecificBuild = buildsIdx >= 0 && buildsIdx + 1 < segments.Length;
                bool isSpecificProfile = profileIdx >= 0 && profileIdx + 1 < segments.Length;
                if (isSpecificBuild || isSpecificProfile)
                {
                    string cleanUrl = trimmed.Split('?')[0].TrimEnd('/');
                    string displayId = isSpecificBuild ? segments[buildsIdx + 1] : segments[profileIdx + 1];
                    return new DetectedCommunityBuild(CommunityBuildSource.Mobalytics, cleanUrl, displayId, trimmed);
                }
                return null;
            }

            return null;
        }

        private static string? GetQueryParam(string query, string key)
        {
            if (string.IsNullOrWhiteSpace(query))
                return null;

            foreach (string pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                string k = pair[..eq];
                if (k.Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    return Uri.UnescapeDataString(pair[(eq + 1)..]);
                }
            }

            return null;
        }
    }
}
