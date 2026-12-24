using D4Companion.Entities;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace D4Companion.Helpers;

public sealed record ClassVisualInfo(string D2CoreKey, string ShortCode, string ChineseName);

/// <summary>
/// Resolves Diablo IV class metadata and asynchronously caches D2Core paperdoll backdrop portraits.
/// </summary>
public static class PaperdollArtCache
{
    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly ConcurrentDictionary<string, byte> InFlightPortraits = new(StringComparer.OrdinalIgnoreCase);

    private static readonly (string[] Tokens, ClassVisualInfo Info)[] ClassMap =
    [
        (["sorcerer", "sorc", "巫师", "法师"], new("Sorcerer", "sorc", "巫师")),
        (["barbarian", "barb", "野蛮人"], new("Barbarian", "barb", "野蛮人")),
        (["druid", "德鲁伊"], new("Druid", "druid", "德鲁伊")),
        (["necromancer", "necro", "死灵"], new("Necromancer", "necro", "死灵")),
        (["rogue", "游侠"], new("Rogue", "rogue", "游侠")),
        (["spiritborn", "spirit", "灵巫"], new("Spiritborn", "spiritborn", "灵巫")),
        (["paladin", "圣骑士"], new("Paladin2", "paladin", "圣骑士")),
        (["warlock", "术士"], new("Warlock", "warlock", "术士"))
    ];

    private static readonly ClassVisualInfo DefaultClass = ClassMap[0].Info;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        return client;
    }

    public static ClassVisualInfo DetectClass(AffixPreset? preset)
    {
        if (preset == null)
            return DefaultClass;

        string? sourceClass = preset.SourceClass;
        if (string.IsNullOrWhiteSpace(sourceClass) &&
            string.Equals(preset.SourceSite, "D4Builds", StringComparison.OrdinalIgnoreCase))
        {
            // A shared aspect can carry a different class prefix across all ten slot rules.
            var segments = preset.SourceBuildId?.Split('-', StringSplitOptions.RemoveEmptyEntries) ?? [];
            var matches = ClassMap.Where(entry => segments.Contains(entry.Info.D2CoreKey, StringComparer.OrdinalIgnoreCase)
                || segments.Contains(entry.Info.ShortCode, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (matches.Length == 1) return matches[0].Info;
        }
        if (string.IsNullOrWhiteSpace(sourceClass) &&
            string.Equals(preset.SourceSite, "InfinityBuilds", StringComparison.OrdinalIgnoreCase))
        {
            // Older cached InfinityBuilds drafts do not record classId in their presets.
            var slug = Uri.TryCreate(preset.SourceBuildId, UriKind.Absolute, out var url)
                ? url.Segments.LastOrDefault()?.TrimEnd('/') : preset.SourceBuildId;
            var segments = slug?.Split('-', StringSplitOptions.RemoveEmptyEntries);
            if (segments is { Length: >= 3 })
                sourceClass = segments[^2];
        }

        foreach (var (tokens, info) in ClassMap)
            if (tokens.Contains(sourceClass, StringComparer.OrdinalIgnoreCase))
                return info;

        string[] candidates =
        [
            preset.TargetSections?.Skills ?? string.Empty,
            string.Join(" ", preset.ItemAspects.Select(a => a.Id).Take(6)),
            string.Join(" ", preset.ItemUniques.Select(u => u.Id).Take(6)),
            preset.Name ?? string.Empty
        ];

        foreach (string text in candidates)
        {
            if (string.IsNullOrWhiteSpace(text))
                continue;

            foreach (var (tokens, info) in ClassMap)
            {
                foreach (string token in tokens)
                {
                    if (text.Contains(token, StringComparison.OrdinalIgnoreCase))
                        return info;
                }
            }
        }

        return DefaultClass;
    }

    public static string GetFallbackEmblemUri(string shortCode) =>
        $"pack://application:,,,/D4Companion;component/Images/class_icon_{shortCode}.png";

    public static string GetCachePath(string d2CoreKey) =>
        Path.Combine(AppContext.BaseDirectory, "Config", "Cache", "Paperdoll", $"{d2CoreKey}.png");

    public static string ResolveWebPortraitUrl(string d2CoreKey)
    {
        if (string.IsNullOrWhiteSpace(d2CoreKey))
            return string.Empty;

        try
        {
            var file = new FileInfo(GetCachePath(d2CoreKey));
            if (file.Exists && file.Length > 1024)
                return $"https://assets.d4c.local/Paperdoll/{Uri.EscapeDataString(d2CoreKey)}.png";
        }
        catch
        {
            return string.Empty;
        }

        string remoteUrl = $"https://cloudstorage.d2core.com/data_img/d4/ui/gear-frame/{Uri.EscapeDataString(d2CoreKey)}.png?imageView2/2/w/640/q/80";
        if (InFlightPortraits.TryAdd(d2CoreKey, 1))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await LoadAsync(d2CoreKey, CancellationToken.None).ConfigureAwait(false);
                }
                finally
                {
                    InFlightPortraits.TryRemove(d2CoreKey, out _);
                }
            });
        }

        return remoteUrl;
    }

    public static BitmapImage? TryLoadCached(string d2CoreKey)
    {
        try
        {
            string path = GetCachePath(d2CoreKey);
            var file = new FileInfo(path);
            if (!file.Exists || file.Length <= 1024)
                return null;

            return DecodeFrozen(File.ReadAllBytes(path));
        }
        catch
        {
            return null;
        }
    }

    public static async Task<BitmapImage?> LoadAsync(string d2CoreKey, CancellationToken ct)
    {
        var cached = TryLoadCached(d2CoreKey);
        if (cached != null)
            return cached;

        try
        {
            string url = $"https://cloudstorage.d2core.com/data_img/d4/ui/gear-frame/{d2CoreKey}.png?imageView2/2/w/640/q/80";
            byte[] bytes = await Http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
            if (bytes.Length <= 1024)
                return null;

            var decoded = DecodeFrozen(bytes);
            if (decoded == null)
                return null;

            string path = GetCachePath(d2CoreKey);
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(tempPath, bytes, ct).ConfigureAwait(false);
            File.Move(tempPath, path, overwrite: true);

            return decoded;
        }
        catch
        {
            return null;
        }
    }

    private static BitmapImage? DecodeFrozen(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }
}
