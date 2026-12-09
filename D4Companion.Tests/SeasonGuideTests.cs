using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Services;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace D4Companion.Tests
{
    [TestFixture]
    public class SeasonGuideTests
    {
        private sealed class FakeHttpClientHandler : IHttpClientHandler
        {
            private readonly Dictionary<string, string> _responses;
            public FakeHttpClientHandler(Dictionary<string, string> responses) => _responses = responses;

            public Task DownloadZip(string uri) => Task.CompletedTask;
            public Task DownloadZipSystemPreset(string uri) => Task.CompletedTask;

            public Task<string> GetRequest(string uri)
            {
                return Task.FromResult(_responses.TryGetValue(uri, out var body) ? body : string.Empty);
            }
        }

        private string _tempDir = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "d4c_sg_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); } catch { }
        }

        private static string ResolveDataDir()
        {
            string baseData = Path.Combine(AppContext.BaseDirectory, "Data");
            if (File.Exists(Path.Combine(baseData, "SeasonGuide.json")))
                return baseData;

            string repoData = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "D4Companion", "Data"));
            if (File.Exists(Path.Combine(repoData, "SeasonGuide.json")))
                return repoData;

            return baseData;
        }

        [Test]
        public void SeasonGuideJson_LoadsAllStagesSystemsAndEightClasses()
        {
            string progressPath = Path.Combine(_tempDir, "SeasonProgress.json");
            var svc = new SeasonGuideService(ResolveDataDir(), progressPath);

            Assert.That(svc.Guide.Milestones.Count, Is.GreaterThanOrEqualTo(15));
            Assert.That(svc.Guide.Milestones.Select(m => m.Stage).Distinct(),
                Is.SupersetOf(new[] { "leveling", "torment1", "torment2_3", "torment4" }));

            var sysIds = svc.Guide.SeasonSystems.Select(s => s.Id).ToList();
            Assert.That(sysIds, Does.Contain("sys-cube"));
            Assert.That(sysIds, Does.Contain("sys-warplan"));
            Assert.That(sysIds, Does.Contain("sys-tyrael"));
            Assert.That(sysIds, Does.Contain("sys-helltide"));
            Assert.That(sysIds, Does.Contain("sys-enchant-temper"));

            var classIds = svc.Guide.BuildSkillPlans.Select(c => c.ClassId).ToList();
            Assert.That(classIds.Count, Is.EqualTo(8));
            Assert.That(classIds, Is.SupersetOf(new[]
            {
                "sorc", "barb", "druid", "necro", "rogue", "spiritborn", "paladin", "warlock"
            }));
        }

        [Test]
        public void SeasonGuideService_AutoInfersStageBoostsLiveHelltideAndPersistsProgress()
        {
            string progressPath = Path.Combine(_tempDir, "SeasonProgress.json");
            var svc = new SeasonGuideService(ResolveDataDir(), progressPath);

            // 1. Fresh player during active Helltide (minute 20 of hour -> Helltide is active)
            var activeHelltideUtc = new DateTimeOffset(2026, 12, 9, 12, 20, 0, TimeSpan.Zero);
            var freshReport = svc.EvaluateRecommendations(null, null, activeHelltideUtc, isChinese: true);

            Assert.That(freshReport.DetectedStageKey, Is.EqualTo("leveling"));
            Assert.That(freshReport.NextBestActions.Count, Is.EqualTo(3));
            Assert.That(freshReport.NextBestActions.Any(a => a.DynamicReasonBadge.Contains("地狱狂潮进行中")), Is.True);

            // 2. Mark top recommendation completed and verify atomic JSON persistence across reload
            string topId = freshReport.NextBestActions[0].Milestone.Id;
            svc.SetCompleted(topId, true);
            svc.SetSelectedClass("spiritborn");

            var reloaded = new SeasonGuideService(ResolveDataDir(), progressPath);
            Assert.That(reloaded.IsCompleted(topId), Is.True);
            Assert.That(reloaded.Progress.SelectedClassId, Is.EqualTo("spiritborn"));

            // 3. Auto-detect Torment IV from local 6-slot 800-IP CharacterSnapshot (zero memory reading)
            var t4Snapshot = new CharacterSnapshot
            {
                Slots = new Dictionary<string, EquippedItemSnapshot>
                {
                    ["helm"] = new() { ItemType = "helm", ItemPower = 800, IsUnique = true },
                    ["chest"] = new() { ItemType = "chest", ItemPower = 800, IsUnique = true },
                    ["gloves"] = new() { ItemType = "gloves", ItemPower = 800 },
                    ["pants"] = new() { ItemType = "pants", ItemPower = 800 },
                    ["boots"] = new() { ItemType = "boots", ItemPower = 800 },
                    ["amulet"] = new() { ItemType = "amulet", ItemPower = 800 }
                }
            };

            var t4Report = reloaded.EvaluateRecommendations(t4Snapshot, null, activeHelltideUtc, isChinese: true);
            Assert.That(t4Report.DetectedStageKey, Is.EqualTo("torment4"));
            Assert.That(t4Report.DetectionSourceNote, Does.Contain("装备快照"));
            Assert.That(t4Report.NextBestActions.All(a => a.Milestone.Id != topId), Is.True);
        }

        [Test]
        public async Task RemoteDataSyncService_HotUpdatesSeasonGuideJson_AndProtectsAgainstInvalidPayload()
        {
            string localGuide = Path.Combine(_tempDir, "SeasonGuide.json");
            await File.WriteAllTextAsync(localGuide, """{"version":"s16-guide-v1","milestones":[{"id":"m1"}]}""");

            string validRemote = """{"version":"s17-guide-v1","milestones":[{"id":"m1"},{"id":"m2"}]}""";
            var httpOk = new FakeHttpClientHandler(new Dictionary<string, string>
            {
                ["https://primary.test/SeasonGuide.json"] = validRemote
            });

            var svc = new RemoteDataSyncService(httpOk, null, _tempDir, ["https://primary.test/"]);
            var res = await svc.SyncNowAsync(isChinese: true);

            Assert.That(res.Success, Is.True);
            Assert.That(res.AnyFileUpdated, Is.True);
            Assert.That(await File.ReadAllTextAsync(localGuide), Does.Contain("s17-guide-v1"));

            // Malformed payload must NOT overwrite valid local SeasonGuide.json
            var httpBad = new FakeHttpClientHandler(new Dictionary<string, string>
            {
                ["https://primary.test/SeasonGuide.json"] = """{"version":"broken","milestones":[]}"""
            });
            var svcBad = new RemoteDataSyncService(httpBad, null, _tempDir, ["https://primary.test/"]);
            await svcBad.SyncNowAsync(isChinese: true);
            Assert.That(await File.ReadAllTextAsync(localGuide), Does.Contain("s17-guide-v1"));
        }
    }
}
