using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Services;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace D4Companion.Tests
{
    [TestFixture]
    public class CharacterSnapshotTests
    {
        private string _tempDir = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "d4c_snapshot_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); } catch { }
        }

        [Test]
        public void SnapshotMessageRequiresEquippedHeaderAndRetainsPartialStatus()
        {
            using var svc = new CharacterSnapshotService(null, Path.Combine(_tempDir, "equipped.json"));
            svc.IsCapturing = true;
            var item = new ItemTooltipDescriptor
            {
                ItemType = ItemTypeConstants.Pants,
                ItemPower = 782,
                HasUnclassifiedAffixes = true,
                OcrResultAffixes = [new() { AreaIndex = 0, OcrResult = new() { AffixId = "life", Text = "生命上限", TextValue = 504 } }]
            };
            void Publish() => CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(
                new D4Companion.Messages.TooltipDataReadyMessage(new D4Companion.Messages.TooltipDataReadyMessageParams { Tooltip = item }));

            Publish();
            Assert.That(svc.GetSnapshotCopy().Slots, Is.Empty);

            item.IsEquipped = ScreenProcessHandler.HasEquippedHeader("已 装 备\n先祖暗金裤子");
            Publish();
            var stored = svc.GetSnapshotCopy().Slots[ItemTypeConstants.Pants];
            Assert.That(stored.IsPartial, Is.True);
            Assert.That(stored.Affixes[0].Value, Is.EqualTo(504));
            Assert.That(ScreenProcessHandler.HasEquippedHeader("装备时失去属性"), Is.False);
        }

        [Test]
        public void SnapshotService_CapturesDistinctRings_DeduplicatesFrames_AndPersistsJson()
        {
            string jsonPath = Path.Combine(_tempDir, "CharacterSnapshot.json");
            using var svc = new CharacterSnapshotService(null, jsonPath);

            // Non-gear tooltip (Sigil) must be ignored
            var sigil = new ItemTooltipDescriptor
            {
                ItemType = ItemTypeConstants.Sigil,
                OcrResultAffixes = new() { new() { OcrResult = new() { AffixId = "sigil_1", TextClean = "Extra Gold" } } }
            };
            Assert.That(svc.TryCaptureFromTooltip(sigil), Is.Null);

            // Ring 1 captured
            var ring1 = new ItemTooltipDescriptor
            {
                ItemType = ItemTypeConstants.Ring,
                ItemPower = 800,
                ItemRarity = "Unique",
                IsUniqueItem = true,
                OcrResultAspect = new OcrResultAffix { AffixId = "Ring_Unique_Sorc_102", TextClean = "塔拉夏的虹彩戒环" },
                OcrResultAffixes = new()
                {
                    new() { OcrResult = new() { AffixId = "affix_cdr", TextClean = "冷却时间缩短" } }
                }
            };
            var cap1 = svc.TryCaptureFromTooltip(ring1);
            Assert.That(cap1, Is.Not.Null);
            Assert.That(cap1!.SlotKey, Is.EqualTo("ring1"));

            // Identical frame while cursor hovers Ring 1 -> skipped as duplicate
            Assert.That(svc.TryCaptureFromTooltip(ring1), Is.Null);

            // Distinct Ring 2 hovered -> automatically lands in ring2 without overwriting ring1!
            var ring2 = new ItemTooltipDescriptor
            {
                ItemType = ItemTypeConstants.Ring,
                ItemPower = 800,
                ItemRarity = "Legendary",
                OcrResultAspect = new OcrResultAffix { AffixId = "legendary_sorc_121_x2", TextClean = "分裂能量威能" },
                OcrResultAffixes = new()
                {
                    new() { OcrResult = new() { AffixId = "affix_crit", TextClean = "暴击几率" } },
                    new() { OcrResult = new() { AffixId = "affix_as", TextClean = "攻击速度" } }
                }
            };
            var cap2 = svc.TryCaptureFromTooltip(ring2);
            Assert.That(cap2, Is.Not.Null);
            Assert.That(cap2!.SlotKey, Is.EqualTo("ring2"));
            Assert.That(svc.Snapshot.Slots.Count, Is.EqualTo(2));
            Assert.That(File.Exists(jsonPath), Is.True);

            // Reload from disk in a fresh service instance
            using var reloaded = new CharacterSnapshotService(null, jsonPath);
            Assert.That(reloaded.Snapshot.Slots.ContainsKey("ring1"), Is.True);
            Assert.That(reloaded.Snapshot.Slots.ContainsKey("ring2"), Is.True);
            Assert.That(reloaded.Snapshot.Slots["ring1"].AspectOrUniqueId, Is.EqualTo("Ring_Unique_Sorc_102"));
        }

        [Test]
        public void OfflineDiagnostics_PrioritizesMissingBossUnique_AndSingleAffixOccultistReroll()
        {
            var preset = new AffixPreset
            {
                Name = "S16 冰霜巫师",
                ItemAffixes = new List<ItemAffix>
                {
                    new() { Id = "affix_int", Type = ItemTypeConstants.Helm },
                    new() { Id = "affix_life", Type = ItemTypeConstants.Helm },
                    new() { Id = "affix_cdr", Type = ItemTypeConstants.Helm },
                    new() { Id = "affix_crit", Type = ItemTypeConstants.Ring },
                    new() { Id = "affix_as", Type = ItemTypeConstants.Ring }
                },
                ItemUniques = new List<ItemAffix>
                {
                    // Mapped in BossLootTables.json to Duriel (督瑞尔)
                    new() { Id = "Ring_Unique_Sorc_102", Type = ItemTypeConstants.Ring }
                }
            };

            var snapshot = new CharacterSnapshot();
            // Helm has 2/3 target affixes + 1 disposable affix -> ideal Occultist reroll candidate
            snapshot.Slots["helm"] = new EquippedItemSnapshot
            {
                SlotKey = "helm",
                ItemType = ItemTypeConstants.Helm,
                ItemPower = 800,
                Affixes = new List<SnapshotAffix>
                {
                    new() { Id = "affix_int", DisplayName = "智力" },
                    new() { Id = "affix_life", DisplayName = "生命上限" },
                    new() { Id = "affix_thorns", DisplayName = "荆棘" }
                }
            };
            // Ring 1 is a generic legendary instead of target unique Ring_Unique_Sorc_102
            snapshot.Slots["ring1"] = new EquippedItemSnapshot
            {
                SlotKey = "ring1",
                ItemType = ItemTypeConstants.Ring,
                ItemPower = 750,
                IsUnique = false,
                AspectOrUniqueId = "some_other_aspect",
                Affixes = new List<SnapshotAffix>
                {
                    new() { Id = "affix_thorns", DisplayName = "荆棘" }
                }
            };

            string dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
            if (!Directory.Exists(dataDir))
            {
                dataDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "D4Companion", "Data"));
            }

            var report = CharacterUpgradeDiagnostics.Analyze(snapshot, preset, null, isChinese: true, dataDirectory: dataDir);

            Assert.That(report.CapturedSlotCount, Is.EqualTo(2));
            Assert.That(report.WorstGapSlot, Is.Not.Null);
            Assert.That(report.WorstGapSlot!.Status, Is.EqualTo(SlotUpgradeStatus.NeedsUniqueOrAspect));
            Assert.That(report.PriorityBoss, Is.Not.Null);
            Assert.That(report.PriorityBoss!.BossName, Is.EqualTo("督瑞尔"));

            var helm = report.Slots.First(s => s.SlotKey == "helm");
            Assert.That(helm.Status, Is.EqualTo(SlotUpgradeStatus.NeedsEnchant));
            Assert.That(helm.RecommendedAction, Does.Contain("秘术师"));
            Assert.That(helm.RecommendedAction, Does.Contain("荆棘"));

            string text = report.FormatTextReport(isChinese: true);
            Assert.That(text, Does.Contain("S16 冰霜巫师"));
            Assert.That(text, Does.Contain("督瑞尔"));
        }

        [Test]
        public void OfflineDiagnostics_DoesNotDoubleRequireSameUniqueOnSecondRingSlot()
        {
            var preset = new AffixPreset
            {
                Name = "单暗金戒BD",
                ItemUniques = new List<ItemAffix>
                {
                    new() { Id = "Ring_Unique_Sorc_102", Type = ItemTypeConstants.Ring }
                },
                ItemAffixes = new List<ItemAffix>
                {
                    new() { Id = "affix_crit", Type = ItemTypeConstants.Ring },
                    new() { Id = "affix_as", Type = ItemTypeConstants.Ring }
                }
            };

            var snapshot = new CharacterSnapshot();
            snapshot.Slots["ring1"] = new EquippedItemSnapshot
            {
                SlotKey = "ring1",
                ItemType = ItemTypeConstants.Ring,
                IsUnique = true,
                AspectOrUniqueId = "Ring_Unique_Sorc_102",
                Affixes = new() { new() { Id = "affix_crit" }, new() { Id = "affix_as" } }
            };
            snapshot.Slots["ring2"] = new EquippedItemSnapshot
            {
                SlotKey = "ring2",
                ItemType = ItemTypeConstants.Ring,
                IsUnique = false,
                Affixes = new() { new() { Id = "affix_crit" }, new() { Id = "affix_as" } }
            };

            var report = CharacterUpgradeDiagnostics.Analyze(snapshot, preset, null, isChinese: true);
            var ring1 = report.Slots.First(s => s.SlotKey == "ring1");
            var ring2 = report.Slots.First(s => s.SlotKey == "ring2");

            Assert.That(ring1.Status, Is.EqualTo(SlotUpgradeStatus.Solid));
            Assert.That(ring2.Status, Is.EqualTo(SlotUpgradeStatus.Solid));
            Assert.That(report.PriorityBoss, Is.Null);

            // Empty snapshot must report 0% readiness
            var emptyReport = CharacterUpgradeDiagnostics.Analyze(new CharacterSnapshot(), preset, null, isChinese: true);
            Assert.That(emptyReport.OverallReadinessPercent, Is.EqualTo(0));
        }
    }
}
