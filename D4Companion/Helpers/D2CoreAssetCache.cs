using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace D4Companion.Helpers;

/// <summary>
/// Thread-safe, disk-cached async loader for D2Core Diablo IV art assets (unique gear, talismans, runes, gems, skills)
/// using server-side PNG conversion so WPF decodes natively without WebP codecs.
/// </summary>
public static class D2CoreAssetCache
{
    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly ConcurrentDictionary<string, BitmapImage> MemoryCache = new(StringComparer.OrdinalIgnoreCase);

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        return client;
    }

    public static string GetUniqueItemUrl(string key) =>
        $"https://cloudstorage.d2core.com/data_img/d4/uniqueItem/{Uri.EscapeDataString(key)}_f.png?imageView2/2/w/128/format/png";

    public static string GetTalismanUrl(string iconId) =>
        $"https://cloudstorage.d2core.com/data_img/d4/talisman/{Uri.EscapeDataString(iconId)}.webp?imageView2/2/w/128/format/png";

    public static string GetRuneUrl(string iconId) =>
        $"https://cloudstorage.d2core.com/data_img/d4/rune/{Uri.EscapeDataString(iconId)}.webp?imageView2/2/w/128/format/png";

    public static string GetGemUrl(string iconId) =>
        $"https://cloudstorage.d2core.com/data_img/d4/gem/{Uri.EscapeDataString(iconId)}.png?imageView2/2/w/96/format/png";

    public static string GetSkillUrl(string iconId) =>
        $"https://cloudstorage.d2core.com/data_img/d4/skill/{Uri.EscapeDataString(iconId)}.png?imageView2/2/w/128/format/png";

    public static string GetGlyphIconUrl(string iconId) =>
        $"https://cloudstorage.d2core.com/data_img/d4/paragon/{Uri.EscapeDataString(iconId)}.png?imageView2/2/w/96/format/png";

    public static string GetWarPlanIconUrl(string iconId) =>
        $"https://cloudstorage.d2core.com/data_img/d4/warplan/{Uri.EscapeDataString(iconId)}.webp?imageView2/2/w/96/format/png";

    public static string GetBaseItemUrl(string? itemType)
    {
        string? relPath = (itemType ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "helm" => "data_img/d4/item/helm.webp",
            "chestarmor" or "chest" => "data_img/d4/item/chest.webp",
            "gloves" => "data_img/d4/item/bracer.webp",
            "legs" or "pants" => "data_img/d4/item/pants.webp",
            "boots" => "data_img/d4/item/boots.webp",
            "amulet" => "data_img/d4/item/amulet.webp",
            "ring" or "ring1" or "ring2" => "data_img/d4/item/ring.webp",
            "sword" => "data_img/d4/item/sword.webp",
            "axe" => "data_img/d4/item/axe.webp",
            "mace" => "data_img/d4/item/mace.webp",
            "sword2h" => "data_img/d4/item/2hsword.webp",
            "axe2h" => "data_img/d4/item/2haxe.webp",
            "mace2h" => "data_img/d4/item/2hmace.webp",
            "bow" => "data_img/d4/item/bow.webp",
            "crossbow2h" or "crossbow" => "data_img/d4/item/crossbow.webp",
            "dagger" => "data_img/d4/item/dagger.webp",
            "polearm" => "data_img/d4/item/polearm.webp",
            "scythe" => "data_img/d4/item/scythe.webp",
            "scythe2h" => "data_img/d4/item/2hscythe.webp",
            "glaive" => "data_img/d4/item/glaive.webp",
            "quarterstaff" => "data_img/d4/item/quarterstaff.webp",
            "wand" => "data_img/d4/item/wand.webp",
            "staff" => "data_img/d4/item/staff.webp",
            "shield" => "data_img/d4/item/shield.webp",
            "focus" or "offhand" => "data_img/d4/item/offhand.webp",
            "druidoffhand" or "totem" => "data_img/d4/item/totem.webp",
            "flail" => "data_img/d4/item/flail.webp",
            _ => null
        };
        return relPath == null
            ? string.Empty
            : $"https://cloudstorage.d2core.com/{relPath}?imageView2/2/w/128/format/png";
    }

    public static BitmapImage? TryLoadCached(string category, string key)
    {
        if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(key))
            return null;

        string cacheKey = $"{category}/{key}";
        if (MemoryCache.TryGetValue(cacheKey, out var mem))
            return mem;

        try
        {
            string path = GetCachePath(category, key);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= 256)
                return null;

            var img = DecodeFrozen(File.ReadAllBytes(path));
            if (img != null)
                MemoryCache.TryAdd(cacheKey, img);
            return img;
        }
        catch
        {
            return null;
        }
    }

    public static async Task<BitmapImage?> LoadAsync(string category, string key, string url, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(url))
            return null;

        var existing = TryLoadCached(category, key);
        if (existing != null)
            return existing;

        string cacheKey = $"{category}/{key}";
        try
        {
            byte[] bytes = await Http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
            if (bytes.Length <= 256)
                return null;

            var decoded = DecodeFrozen(bytes);
            if (decoded == null)
                return null;

            MemoryCache.TryAdd(cacheKey, decoded);
            string path = GetCachePath(category, key);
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

    private static string GetCachePath(string category, string key)
    {
        string safeCat = Sanitize(category);
        string safeKey = Sanitize(key);
        return Path.Combine(AppContext.BaseDirectory, "Config", "Cache", "D4Art", safeCat, $"{safeKey}.png");
    }

    private static string Sanitize(string raw)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            raw = raw.Replace(c, '_');
        return raw;
    }

    private static BitmapImage? DecodeFrozen(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = stream;
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch
        {
            return null;
        }
    }
}
