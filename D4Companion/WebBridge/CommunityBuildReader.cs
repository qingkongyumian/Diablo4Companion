using D4Companion.Entities;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace D4Companion.WebBridge;

// Public reads only. No browser cookies, account tokens or caller-supplied hosts.
internal static class CommunityBuildReader
{
    private const string Documents = "projects/d4builds-a3254/databases/(default)/documents/builds/";
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All
    }) { MaxResponseContentBufferSize = 8 * 1024 * 1024 };

    internal sealed record Revision(string Document, string Updated, string Site);
    internal sealed record Snapshot(Revision Version, bool Paragon, D4BuildsBuild Build);

    internal static async Task<Revision?> RevisionAsync(string id, ILogger logger)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        try
        {
            var token = timeout.Token;
            var site = Client.GetStringAsync("https://d4builds.gg/page-data/app-data.json", token);
            var document = ReadDocumentAsync(id, token);
            await Task.WhenAll(site, document).ConfigureAwait(false);
            using var app = JsonDocument.Parse(await site);
            var hash = app.RootElement.GetProperty("webpackCompilationHash").GetString();
            var (name, updated) = await document;
            return string.IsNullOrWhiteSpace(hash) ? null : new(name, updated, hash);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
            or InvalidDataException or JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException or FormatException)
        {
            logger.LogDebug(ex, "D4Builds version unavailable");
            return null;
        }
    }

    private static async Task<(string Name, string Updated)> ReadDocumentAsync(string id, CancellationToken token)
    {
        if (!Guid.TryParseExact(id, "D", out var guid))
        {
            var path = $"/builds/{id}/";
            var json = await Client.GetStringAsync($"https://d4builds.gg/page-data{path}page-data.json", token).ConfigureAwait(false);
            using var page = JsonDocument.Parse(json);
            var root = page.RootElement;
            if (root.GetProperty("path").GetString() != path)
                throw new InvalidDataException("D4Builds 页面路径不匹配。");
            guid = root.GetProperty("result").GetProperty("pageContext").GetProperty("seoId").GetGuid();
        }
        var name = Documents + guid.ToString("D");
        var data = await Client.GetStringAsync($"https://firestore.googleapis.com/v1/{name}?mask.fieldPaths=name", token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(data);
        var revision = doc.RootElement.GetProperty("updateTime").GetString();
        if (doc.RootElement.GetProperty("name").GetString() != name || string.IsNullOrWhiteSpace(revision))
            throw new InvalidDataException("D4Builds 构筑版本不匹配。");
        return (name, revision);
    }

    internal static string CachePath(string id) => Path.Combine("Config", "Cache", "D4Builds", $"page-v1-{id}.json");

    internal static D4BuildsBuild? Match(Snapshot? snapshot, string id, Revision? current, bool paragon)
    {
        if (current == null || snapshot?.Version != current || snapshot.Paragon != paragon ||
            snapshot.Build?.Id != id || snapshot.Build.Variants is not { Count: > 0 } variants ||
            variants.Any(v => v?.AffixPreset?.ImportedEquipment is not { Count: > 0 } ||
                string.IsNullOrWhiteSpace(v.Name))) return null;
        return snapshot.Build;
    }

    internal static async Task<D4BuildsBuild?> ReadAsync(string id, Revision? current, bool paragon, ILogger logger)
    {
        if (current == null) return null;
        try
        {
            var raw = await File.ReadAllTextAsync(CachePath(id)).ConfigureAwait(false);
            return Match(JsonSerializer.Deserialize<Snapshot>(raw), id, current, paragon);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogDebug(ex, "Ignoring unavailable D4Builds snapshot");
            return null;
        }
    }

    internal static async Task SaveAsync(string id, byte[] raw, ILogger logger)
    {
        var path = CachePath(id);
        var temporary = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                await File.WriteAllBytesAsync(temporary, raw).ConfigureAwait(false);
                File.Move(temporary, path, true);
            }
            finally { File.Delete(temporary); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "Skipping optional D4Builds snapshot");
        }
    }
}
