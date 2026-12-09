using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Interfaces;
using D4Companion.Messages;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace D4Companion.Services
{
    public sealed record RemoteDataSyncResult(
        bool Success,
        bool AnyFileUpdated,
        string CuratedVersion,
        string BossLootVersion,
        DateTimeOffset CheckedAt,
        string Message);

    /// <summary>
    /// Layer 1 Hot-Update: fetches updated CuratedBuilds.json and BossLootTables.json
    /// from the official GitHub repository (with China mirror fallback), validates schema strictly,
    /// and atomically updates local Data/ files without requiring an application reinstall.
    /// </summary>
    public sealed class RemoteDataSyncService
    {
        public static readonly string[] DefaultBaseUrls =
        [
            "https://raw.githubusercontent.com/qingkongyumian/Diablo4Companion/zh-cn-loot-guide/D4Companion/Data/",
            "https://ghfast.top/https://raw.githubusercontent.com/qingkongyumian/Diablo4Companion/zh-cn-loot-guide/D4Companion/Data/"
        ];

        private readonly IHttpClientHandler _httpClientHandler;
        private readonly ILogger<RemoteDataSyncService>? _logger;
        private readonly string _dataDirectory;
        private readonly IReadOnlyList<string> _baseUrls;
        private readonly SemaphoreSlim _syncLock = new(1, 1);

        public RemoteDataSyncResult? LastResult { get; private set; }

        public RemoteDataSyncService(
            IHttpClientHandler httpClientHandler,
            ILogger<RemoteDataSyncService>? logger = null,
            string? dataDirectory = null,
            IReadOnlyList<string>? baseUrls = null)
        {
            _httpClientHandler = httpClientHandler;
            _logger = logger;
            _dataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "Data")
                : dataDirectory;
            _baseUrls = baseUrls is { Count: > 0 } ? baseUrls : DefaultBaseUrls;
        }

        public string GetLocalCuratedVersion() => ReadVersionFromFile(Path.Combine(_dataDirectory, "CuratedBuilds.json"));
        public string GetLocalBossLootVersion() => ReadVersionFromFile(Path.Combine(_dataDirectory, "BossLootTables.json"));

        public async Task<RemoteDataSyncResult> SyncNowAsync(bool isChinese = true, CancellationToken cancellationToken = default)
        {
            if (!await _syncLock.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            {
                return LastResult ?? new RemoteDataSyncResult(
                    false, false, GetLocalCuratedVersion(), GetLocalBossLootVersion(),
                    DateTimeOffset.UtcNow, isChinese ? "正在同步云端数据..." : "Sync already in progress...");
            }

            try
            {
                Directory.CreateDirectory(_dataDirectory);

                var (curatedOk, curatedUpdated, curatedVer) = await SyncSingleFileAsync(
                    "CuratedBuilds.json", "builds", cancellationToken).ConfigureAwait(false);
                var (bossOk, bossUpdated, bossVer) = await SyncSingleFileAsync(
                    "BossLootTables.json", "bosses", cancellationToken).ConfigureAwait(false);
                var (seasonOk, seasonUpdated, _) = await SyncSingleFileAsync(
                    "SeasonGuide.json", "milestones", cancellationToken).ConfigureAwait(false);
                var (radarOk, radarUpdated, _) = await SyncSingleFileAsync(
                    "ValuableCrossClassAffixes.json", "rules", cancellationToken).ConfigureAwait(false);

                bool success = curatedOk || bossOk || seasonOk || radarOk;
                bool anyUpdated = curatedUpdated || bossUpdated || seasonUpdated || radarUpdated;

                string msg = !success
                    ? (isChinese ? "云端同步暂不可达，已继续使用本地数据" : "Cloud sync unreachable; using local data")
                    : anyUpdated
                        ? (isChinese ? $"云端数据已热更新（{curatedVer}）" : $"Cloud data updated ({curatedVer})")
                        : (isChinese ? $"当前已是最新赛季数据（{curatedVer}）" : $"Already up to date ({curatedVer})");

                var result = new RemoteDataSyncResult(
                    success, anyUpdated, curatedVer, bossVer, DateTimeOffset.UtcNow, msg);
                LastResult = result;

                if (anyUpdated)
                {
                    WeakReferenceMessenger.Default.Send(new RemoteDataSyncedMessage
                    {
                        AnyFileUpdated = true,
                        CuratedVersion = curatedVer,
                        BossLootVersion = bossVer,
                        Message = msg
                    });
                }

                return result;
            }
            catch (OperationCanceledException)
            {
                return new RemoteDataSyncResult(
                    false, false, GetLocalCuratedVersion(), GetLocalBossLootVersion(),
                    DateTimeOffset.UtcNow, isChinese ? "同步已取消" : "Sync canceled");
            }
            finally
            {
                _syncLock.Release();
            }
        }

        private async Task<(bool Ok, bool Updated, string Version)> SyncSingleFileAsync(
            string fileName,
            string requiredArrayProperty,
            CancellationToken cancellationToken)
        {
            string localPath = Path.Combine(_dataDirectory, fileName);
            string localVersion = ReadVersionFromFile(localPath);
            string localHash = ComputeFileHash(localPath);

            foreach (string baseUrl in _baseUrls)
            {
                string url = baseUrl.TrimEnd('/') + "/" + fileName;
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string json = await _httpClientHandler.GetRequest(url).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(json))
                        continue;

                    if (!TryValidateSchema(json, requiredArrayProperty, out string remoteVersion))
                    {
                        _logger?.LogWarning("RemoteDataSync: invalid schema for {File} from {Url}", fileName, url);
                        continue;
                    }

                    string remoteHash = ComputeStringHash(json);
                    if (string.Equals(localHash, remoteHash, StringComparison.Ordinal))
                    {
                        return (true, false, string.IsNullOrWhiteSpace(remoteVersion) ? localVersion : remoteVersion);
                    }

                    string tempPath = localPath + ".sync.tmp";
                    await File.WriteAllTextAsync(tempPath, json, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
                    File.Move(tempPath, localPath, overwrite: true);

                    _logger?.LogInformation("RemoteDataSync: hot-updated {File} -> {Version}", fileName, remoteVersion);
                    return (true, true, string.IsNullOrWhiteSpace(remoteVersion) ? localVersion : remoteVersion);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "RemoteDataSync: attempt failed for {Url}", url);
                }
            }

            return (false, false, localVersion);
        }

        public static bool TryValidateSchema(string json, string requiredArrayProperty, out string version)
        {
            version = string.Empty;
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    return false;

                if (!doc.RootElement.TryGetProperty(requiredArrayProperty, out var arr)
                    || arr.ValueKind != JsonValueKind.Array
                    || arr.GetArrayLength() == 0)
                {
                    return false;
                }

                if (doc.RootElement.TryGetProperty("version", out var ver) && ver.ValueKind == JsonValueKind.String)
                {
                    version = ver.GetString() ?? string.Empty;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ReadVersionFromFile(string path)
        {
            if (!File.Exists(path)) return "local";
            try
            {
                using var stream = File.OpenRead(path);
                using var doc = JsonDocument.Parse(stream);
                if (doc.RootElement.TryGetProperty("version", out var ver) && ver.ValueKind == JsonValueKind.String)
                {
                    string v = ver.GetString() ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(v)) return v;
                }
            }
            catch
            {
                // Ignore read failure
            }
            return "local";
        }

        private static string ComputeFileHash(string path)
        {
            if (!File.Exists(path)) return string.Empty;
            try
            {
                return ComputeStringHash(File.ReadAllText(path, Encoding.UTF8));
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string ComputeStringHash(string content)
        {
            // Normalize line endings so CRLF vs LF doesn't trigger false updates
            string normalized = content.Replace("\r\n", "\n");
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
            return Convert.ToHexString(hash);
        }
    }
}
