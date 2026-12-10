using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Services;
using D4Companion.Messages;
using CommunityToolkit.Mvvm.Messaging;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace D4Companion.Tests
{
    [TestFixture]
    public class Phase410And411Tests
    {
        private string _tempDir = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "d4c_p410_" + Guid.NewGuid().ToString("N"));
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
            if (File.Exists(Path.Combine(baseData, "ValuableCrossClassAffixes.json")))
                return baseData;
            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "D4Companion", "Data"));
        }

        [Test]
        public void CrossClassValueRadar_DetectsValuableAmuletBaseWithGA()
        {
            var radar = new CrossClassValueRadar(ResolveDataDir());
            Assert.That(radar.RuleCount, Is.GreaterThanOrEqualTo(5));

            var tooltip = new ItemTooltipDescriptor
            {
                ItemType = "amulet",
                ItemPower = 800,
                ItemAffixLocations =
                [
                    new ItemAffixLocationDescriptor { Name = "affix_greater_dot" },
                    new ItemAffixLocationDescriptor { Name = "affix_greater_dot" }
                ],
                OcrResultAffixes =
                [
                    new() { AreaIndex = 0, OcrResult = new() { AffixId = "CooldownReductionCDR", TextClean = "冷却时间缩短" } },
                    new() { AreaIndex = 1, OcrResult = new() { AffixId = "CritChance", TextClean = "暴击几率" } }
                ]
            };

            var hit = radar.Evaluate(tooltip, isChinese: true);
            Assert.That(hit, Is.Not.Null);
            Assert.That(hit!.GreaterAffixCount, Is.EqualTo(2));
            Assert.That(hit.OverlayBadge, Does.Contain("2太古"));
            Assert.That(hit.OverlayBadge, Does.Contain("别拆"));
        }

        [Test]
        public void ItemComparisonCanRecaptureSameItemAfterRearming()
        {
            using var service = new ItemComparisonService();
            var tooltip = new ItemTooltipDescriptor
            {
                ItemType = "amulet",
                ItemPower = 800,
                OcrResultAffixes = [new() { AreaIndex = 0, OcrResult = new() { AffixId = "CooldownReductionCDR" } }]
            };
            var message = new TooltipDataReadyMessage(new TooltipDataReadyMessageParams { Tooltip = tooltip });

            service.SetCaptureMode(CompareCaptureMode.CaptureA);
            WeakReferenceMessenger.Default.Send(message);
            service.SetCaptureMode(CompareCaptureMode.CaptureB);
            WeakReferenceMessenger.Default.Send(message);

            Assert.That(service.SlotA, Is.Not.Null);
            Assert.That(service.SlotB, Is.Not.Null);
            Assert.That(service.CaptureMode, Is.EqualTo(CompareCaptureMode.Idle));
        }

        [Test]
        public void ItemComparisonService_RanksHigherGAAndTargetHitsAsWinnerWithEnchantTip()
        {
            using var svc = new ItemComparisonService();
            var preset = new AffixPreset
            {
                Name = "TestSorc",
                ItemAffixes =
                [
                    new ItemAffix { Id = "CooldownReductionCDR", Type = "amulet" },
                    new ItemAffix { Id = "CritChance", Type = "amulet" }
                ]
            };

            svc.SetSlotForTest(true, new ComparedItemSlot("amulet", 800, false,
            [
                new("CooldownReductionCDR", "冷却时间缩短 12%", 12, true, true, false),
                new("CritChance", "暴击几率 10%", 10, true, false, false),
                new("Armor", "护甲 +120", 120, false, false, false)
            ], DateTimeOffset.Now));

            svc.SetSlotForTest(false, new ComparedItemSlot("amulet", 750, false,
            [
                new("CritChance", "暴击几率 7%", 7, true, false, false),
                new("Armor", "护甲 +100", 100, false, false, false),
                new("Resist", "抗性 +30", 30, false, false, false)
            ], DateTimeOffset.Now));

            var verdict = svc.Compare(preset, isChinese: true);
            Assert.That(verdict.WinnerKey, Is.EqualTo("A"));
            Assert.That(verdict.ScoreA, Is.GreaterThan(verdict.ScoreB));
            Assert.That(verdict.EnchantTip, Does.Contain("第 3 条"));
        }

        [Test]
        public void BossPartyTrackerService_RotatesTurnsUndoAndFormatsGroupReport()
        {
            string path = Path.Combine(_tempDir, "BossPartyTracker.json");
            var svc = new BossPartyTrackerService(path);
            svc.SetBossName("督瑞尔");
            svc.RecordRunForCurrentTurn(); // member 0
            svc.RecordRunForCurrentTurn(); // member 1
            svc.IncrementMythicDrop(1);

            var snap = svc.GetSnapshot();
            Assert.That(snap.TotalRuns, Is.EqualTo(2));
            Assert.That(snap.CurrentTurnIndex, Is.EqualTo(2));
            Assert.That(snap.MythicDrops, Is.EqualTo(1));

            svc.UndoLastRun();
            snap = svc.GetSnapshot();
            Assert.That(snap.TotalRuns, Is.EqualTo(1));
            Assert.That(snap.CurrentTurnIndex, Is.EqualTo(1));

            string report = svc.FormatGroupReport(isChinese: true);
            Assert.That(report, Does.Contain("督瑞尔"));
            Assert.That(report, Does.Contain("神话紫装 1 件"));
        }

        [Test]
        public void CustomFontPresetBuilder_CreatesScaledCustomZhCnPresetFromFeedbackSamples()
        {
            string imagesDir = Path.Combine(_tempDir, "Images");
            string basePresetDir = Path.Combine(imagesDir, "2160p_HSF");
            string feedbackDir = Path.Combine(_tempDir, "Feedback", "20261209_amulet");
            Directory.CreateDirectory(basePresetDir);
            Directory.CreateDirectory(feedbackDir);

            File.WriteAllText(Path.Combine(basePresetDir, "config.json"), """{"TooltipWidth":750,"TooltipMaxHeight":340}""");
            using (var dot = new Bitmap(20, 20)) dot.Save(Path.Combine(basePresetDir, "affix_dot.png"), ImageFormat.Png);
            using (var tip = new Bitmap(820, 960)) tip.Save(Path.Combine(feedbackDir, "tooltip.png"), ImageFormat.Png);

            var builder = new CustomFontPresetBuilder();
            var res = builder.BuildFromFeedbackSamples(imagesDir, "2160p_HSF", Path.Combine(_tempDir, "Feedback"), "MF");

            Assert.That(res.Success, Is.True);
            Assert.That(res.PresetName, Is.EqualTo("2160p_HMF_zhCN"));
            Assert.That(File.Exists(Path.Combine(res.TargetDirectory, "config.json")), Is.True);
            Assert.That(res.MeasuredWidth, Is.GreaterThan(800));
        }

        [Test]
        public void ParagonGuideService_CoversAllEightClassesAndPersistsBoardAndGlyphProgress()
        {
            string path = Path.Combine(_tempDir, "ParagonProgress.json");
            var svc = new ParagonGuideService(path);
            Assert.That(svc.GetAllClasses().Count, Is.EqualTo(8));
            foreach (var c in svc.GetAllClasses())
                Assert.That(svc.GetBoardsForClass(c.ClassId).Count, Is.EqualTo(5));

            svc.SetClass("spiritborn");
            svc.SetBoardCompleted("sb-b1", true);
            svc.SetGlyph46("sb-b1", true);

            var reloaded = new ParagonGuideService(path);
            var st = reloaded.GetStateCopy();
            Assert.That(st.SelectedClassId, Is.EqualTo("spiritborn"));
            Assert.That(st.CompletedBoardIds.Contains("sb-b1"), Is.True);
            Assert.That(st.Glyph46BoardIds.Contains("sb-b1"), Is.True);
        }

        [Test]
        public void PitPaceTrackerService_ComputesExactBeforeVsAfterSpeedupPercent()
        {
            string path = Path.Combine(_tempDir, "PitPace.json");
            var svc = new PitPaceTrackerService(path);
            svc.RecordRun(150, "换装前");
            svc.RecordRun(150, "换装前");
            svc.RecordRun(120, "换装后");
            svc.RecordRun(120, "换装后");

            var cmp = svc.CompareTags("换装前", "换装后", isChinese: true);
            Assert.That(cmp.SpeedupPercent, Is.EqualTo(20.0));
            Assert.That(cmp.RunsPerHourCurrent, Is.EqualTo(30.0));
            Assert.That(cmp.SummaryText, Does.Contain("+20.0%"));
        }

        [Test]
        public void AnyTypeAffixIsFoundAfterSlotSpecificEntryWithSameId()
        {
            var settings = new SettingsManager();
            var manager = new AffixManager(null!, settings);
            var specific = new ItemAffix { Id = "test-affix", Type = "helm" };
            var anyType = new ItemAffix { Id = "test-affix", Type = "gloves", IsAnyType = true };
            var preset = new AffixPreset { Name = "any-type-regression", ItemAffixes = [specific, anyType] };
            manager.AffixPresets.Add(preset);
            settings.Settings.SelectedAffixPreset = preset.Name;

            Assert.That(manager.GetAffix("test-affix", "normal", "ring"), Is.SameAs(anyType));
        }

        [Test]
        public void AnySlotAndComparisonRespectImplicitAndTemperedAffixKinds()
        {
            var settings = new SettingsManager();
            var manager = new AffixManager(null!, settings);
            var normal = new ItemAffix { Id = "shared", Type = "helm", IsAnyType = true };
            var tempered = new ItemAffix { Id = "shared", Type = "helm", IsAnyType = true, IsTempered = true };
            var preset = new AffixPreset { Name = "affix-kind-regression", ItemAffixes = [normal, tempered] };
            manager.AffixPresets.Add(preset);
            settings.Settings.SelectedAffixPreset = preset.Name;

            Assert.That(manager.GetAffix("shared", "normal", "ring"), Is.SameAs(normal));
            Assert.That(manager.GetAffix("shared", "tempered", "ring"), Is.SameAs(tempered));
            Assert.That(manager.GetAffix("shared", "implicit", "ring"), Is.Not.SameAs(normal));
            Assert.That(manager.GetAffix("shared", "implicit", "ring"), Is.Not.SameAs(tempered));

            var temperedLine = new ComparedAffixLine("shared", "", 0, false, false, true);
            var implicitLine = new ComparedAffixLine("shared", "", 0, false, false, false, true);
            var normalOnly = new AffixPreset { ItemAffixes = [normal] };
            Assert.That(ItemComparisonService.IsAffixMatchingPreset(temperedLine, "ring", normalOnly), Is.False);
            Assert.That(ItemComparisonService.IsAffixMatchingPreset(implicitLine, "ring", normalOnly), Is.False);
            Assert.That(ItemComparisonService.IsAffixMatchingPreset(temperedLine, "ring", preset), Is.True);
        }

        [Test]
        public void EnchantDecisionAndRunewordCraftAnalyzer_ProduceAccurateGuidance()
        {
            string invPath = Path.Combine(_tempDir, "RuneInv.json");
            var analyzer = new RunewordCraftAnalyzer(invPath);
            analyzer.SetOwnedCount("Rune_Ritual_Bac", 2);
            analyzer.SetOwnedCount("Rune_Surplus_Junk", 7);

            var settings = new SettingsManager();
            var am = new AffixManager(null!, settings);
            var preset = new AffixPreset
            {
                Name = "Test",
                ItemRunes =
                [
                    new ItemAffix { Id = "Rune_Ritual_Bac", Type = "rune" },
                    new ItemAffix { Id = "Rune_Invocation_Kry", Type = "rune" }
                ]
            };

            // Verify EnchantDecisionEvaluator on 2/3 hit legendary item
            var tip = new ItemTooltipDescriptor
            {
                ItemType = "amulet",
                ItemAffixes = [Tuple.Create(0, new ItemAffix()), Tuple.Create(1, new ItemAffix()), Tuple.Create(2, new ItemAffix())],
                TrackedAffixIndices = [0, 1],
                ItemAffixLocations =
                [
                    new ItemAffixLocationDescriptor { Name = "affix" },
                    new ItemAffixLocationDescriptor { Name = "affix" },
                    new ItemAffixLocationDescriptor { Name = "affix" }
                ],
                OcrResultAffixes =
                [
                    new() { AreaIndex = 0, OcrResult = new() { AffixId = "CooldownReductionCDR" } },
                    new() { AreaIndex = 1, OcrResult = new() { AffixId = "CritChance" } },
                    new() { AreaIndex = 2, OcrResult = new() { AffixId = "RandomResist" } }
                ]
            };

            var advice = EnchantDecisionEvaluator.Evaluate(tip, am, preset, isChinese: true);
            Assert.That(advice.ShouldShow, Is.True);
            Assert.That(advice.IsReadyKeep, Is.False);
            Assert.That(advice.TargetLineIndex, Is.EqualTo(2));
            Assert.That(advice.OverlayBanner, Does.Contain("洗第 3 条"));

            var withImplicit = new ItemTooltipDescriptor
            {
                ItemType = "amulet",
                ItemAffixAreas =
                [
                    new() { AffixType = D4Companion.Constants.AffixTypeConstants.Implicit },
                    new(),
                    new()
                ],
                OcrResultAffixes =
                [
                    new() { AreaIndex = 0 },
                    new() { AreaIndex = 1 },
                    new() { AreaIndex = 2 }
                ],
                TrackedAffixIndices = [1, 2]
            };
            var implicitAdvice = EnchantDecisionEvaluator.Evaluate(withImplicit, am, preset, isChinese: true);
            Assert.That(implicitAdvice.IsReadyKeep, Is.True);

            // Verify RunewordCraftAnalyzer flags Bac kept & Kry missing
            var fakeRunes = new List<RuneInfo>
            {
                new() { IdName = "Rune_Ritual_Bac", Name = "巴克", RuneType = "condition" },
                new() { IdName = "Rune_Invocation_Kry", Name = "克里", RuneType = "effect" },
                new() { IdName = "Rune_Surplus_Junk", Name = "杂符文", RuneType = "effect" }
            };
            am.Runes.Clear();
            am.Runes.AddRange(fakeRunes);

            var report = analyzer.Analyze(am, preset, isChinese: true);
            Assert.That(report.OwnedTrackedRunes, Is.EqualTo(1));
            Assert.That(report.MissingTrackedRunes, Is.EqualTo(1));
            Assert.That(report.ThreeToOneBatches, Is.EqualTo(2)); // 7 / 3 = 2 batches
        }
    }
}
