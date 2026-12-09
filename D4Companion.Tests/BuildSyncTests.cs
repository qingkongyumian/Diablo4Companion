using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Services;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace D4Companion.Tests
{
    [TestFixture]
    public class BuildSyncTests
    {
        private sealed class FakeHttpClientHandler : IHttpClientHandler
        {
            private readonly Dictionary<string, string> _responses;
            public FakeHttpClientHandler(Dictionary<string, string> responses) => _responses = responses;

            public Task DownloadZip(string uri) => Task.CompletedTask;
            public Task DownloadZipSystemPreset(string uri) => Task.CompletedTask;

            public Task<string> GetRequest(string uri)
            {
                if (_responses.TryGetValue(uri, out var body))
                    return Task.FromResult(body);
                return Task.FromResult(string.Empty);
            }
        }

        private string _tempDir = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "d4c_sync_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); } catch { }
        }

        [Test]
        public async Task RemoteDataSyncService_HotUpdatesValidJson_AndSkipsIdenticalHash()
        {
            string localCurated = Path.Combine(_tempDir, "CuratedBuilds.json");
            string localBosses = Path.Combine(_tempDir, "BossLootTables.json");
            await File.WriteAllTextAsync(localCurated, """{"version":"s16-v1","builds":[{"id":"old"}]}""");
            await File.WriteAllTextAsync(localBosses, """{"version":"s16-v1","bosses":[{"english":"Duriel","items":["A"]}]}""");

            string newCurated = """{"version":"s17-v1","builds":[{"id":"new-s17"}]}""";
            string newBosses = """{"version":"s17-v1","bosses":[{"english":"Duriel","items":["A","B"]}]}""";

            var http = new FakeHttpClientHandler(new Dictionary<string, string>
            {
                ["https://primary.test/CuratedBuilds.json"] = newCurated,
                ["https://primary.test/BossLootTables.json"] = newBosses
            });

            var svc = new RemoteDataSyncService(http, null, _tempDir, ["https://primary.test/"]);
            var first = await svc.SyncNowAsync(isChinese: true);

            Assert.That(first.Success, Is.True);
            Assert.That(first.AnyFileUpdated, Is.True);
            Assert.That(first.CuratedVersion, Is.EqualTo("s17-v1"));
            Assert.That(svc.GetLocalCuratedVersion(), Is.EqualTo("s17-v1"));
            Assert.That(await File.ReadAllTextAsync(localCurated), Does.Contain("new-s17"));

            // Second run with identical remote content -> Success=true, AnyFileUpdated=false
            var second = await svc.SyncNowAsync(isChinese: true);
            Assert.That(second.Success, Is.True);
            Assert.That(second.AnyFileUpdated, Is.False);
        }

        [Test]
        public async Task RemoteDataSyncService_RejectsMalformedJson_AndFallsBackToMirror()
        {
            string localCurated = Path.Combine(_tempDir, "CuratedBuilds.json");
            await File.WriteAllTextAsync(localCurated, """{"version":"s16-v1","builds":[{"id":"safe"}]}""");

            var http = new FakeHttpClientHandler(new Dictionary<string, string>
            {
                // Primary returns HTML error page / invalid schema
                ["https://primary.test/CuratedBuilds.json"] = "<html>502 Bad Gateway</html>",
                // Mirror returns valid JSON
                ["https://mirror.test/CuratedBuilds.json"] = """{"version":"s17-mirror","builds":[{"id":"mirror-ok"}]}"""
            });

            var svc = new RemoteDataSyncService(http, null, _tempDir, ["https://primary.test/", "https://mirror.test/"]);
            var res = await svc.SyncNowAsync(isChinese: true);

            Assert.That(res.Success, Is.True);
            Assert.That(res.AnyFileUpdated, Is.True);
            Assert.That(res.CuratedVersion, Is.EqualTo("s17-mirror"));
            Assert.That(await File.ReadAllTextAsync(localCurated), Does.Contain("mirror-ok"));
        }

        [Test]
        public void AffixPreset_PreservesChecklistProgressAndSyncSourceMetadata()
        {
            var oldId = Guid.NewGuid();
            var oldPreset = new AffixPreset
            {
                Name = "闪电矛",
                LootChecklistId = oldId,
                AcquiredLootTargets = ["Uniques:Ring_Unique_Sorc_102"],
                PinnedFarmingTargets = ["Uniques:Chest_Unique_Sorc_100_x2"],
                SourceSite = "D2Core",
                SourceBuildId = "1a2B",
                SourceVariantName = "终局冲层",
                LastSyncedAt = DateTimeOffset.UtcNow.AddDays(-1)
            };

            var syncedPreset = new AffixPreset
            {
                Name = "闪电矛",
                SourceSite = "D2Core",
                SourceBuildId = "1a2B",
                SourceVariantName = "终局冲层",
                LastSyncedAt = DateTimeOffset.UtcNow
            };
            syncedPreset.PreserveProgressFrom(oldPreset);

            Assert.That(syncedPreset.HasSyncSource, Is.True);
            Assert.That(syncedPreset.LootChecklistId, Is.EqualTo(oldId));
            Assert.That(syncedPreset.AcquiredLootTargets, Does.Contain("Uniques:Ring_Unique_Sorc_102"));
            Assert.That(syncedPreset.PinnedFarmingTargets, Does.Contain("Uniques:Chest_Unique_Sorc_100_x2"));

            string json = JsonSerializer.Serialize(syncedPreset);
            var deserialized = JsonSerializer.Deserialize<AffixPreset>(json);
            Assert.That(deserialized, Is.Not.Null);
            Assert.That(deserialized!.SourceSite, Is.EqualTo("D2Core"));
            Assert.That(deserialized.SourceBuildId, Is.EqualTo("1a2B"));
            Assert.That(deserialized.HasSyncSource, Is.True);
        }
    }
}
