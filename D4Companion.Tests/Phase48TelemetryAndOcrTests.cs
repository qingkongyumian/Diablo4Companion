using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Constants;
using D4Companion.Messages;
using D4Companion.Entities;
using D4Companion.Services;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Windows.Media;

namespace D4Companion.Tests
{
    [TestFixture]
    public class Phase48TelemetryAndOcrTests
    {
        private string _tempDir = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "d4c_p48_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); } catch { }
        }

        [Test]
        public void DefaultOcrEngineRemainsTesseract_AndCjkNormalizerCleansSpuriousSpaces()
        {
            var settings = new SettingsD4();
            Assert.That(settings.OcrEngineType, Is.EqualTo("Tesseract"));
            Assert.That(settings.KeyBindingConfigRecordOcrFeedback.IsEnabled, Is.True);

            string rawZh = "＋１２.５％  冷 却 时 间 缩 短 【8.0 - 12.5】%";
            string cleaned = OcrTextNormalizer.CleanForAffixMatch(rawZh);
            Assert.That(cleaned, Is.EqualTo("冷却时间缩短"));

            string rawEn = "+12.5% Cooldown Reduction [8.0 - 12.5%]";
            Assert.That(OcrTextNormalizer.CleanForAffixMatch(rawEn), Is.EqualTo("Cooldown Reduction"));
        }

        [TestCase(375, false)]
        [TestCase(750, false)]
        [TestCase(375, true)]
        [TestCase(750, true)]
        public void ChineseTextRowsDistinguishGemIconsFromCompactAffixMarkers(int width, bool socket)
        {
            int scale = width / 375;
            var pixels = new byte[70 * scale, width, 1];
            int radius = (socket ? 11 : 5) * scale;
            int centerX = 22 * scale;
            int centerY = 30 * scale;
            for (int y = centerY - radius; y <= centerY + radius; y++)
            for (int x = centerX - radius; x <= centerX + radius; x++)
            {
                if ((x - centerX) * (x - centerX) + (y - centerY) * (y - centerY) <= radius * radius)
                    pixels[y, x, 0] = 190;
            }

            Assert.That(ScreenProcessHandler.HasWideTooltipGutterIcon(pixels, 10 * scale, 19 * scale), Is.EqualTo(socket));
        }

        [Test]
        public void RapidOcrLiteV6Engine_InitializesAndRecognizesRenderedChineseText()
        {
            string modelsDir = Path.Combine(AppContext.BaseDirectory, "Data", "OcrModels");
            if (!File.Exists(Path.Combine(modelsDir, "PP-OCRv6_det_tiny.onnx")))
            {
                modelsDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "D4Companion", "Data", "OcrModels"));
            }
            Assert.That(File.Exists(Path.Combine(modelsDir, "PP-OCRv6_det_tiny.onnx")), Is.True, $"Missing PP-OCRv6 det model under {modelsDir}");
            Assert.That(File.Exists(Path.Combine(modelsDir, "PP-OCRv6_rec_tiny.onnx")), Is.True, $"Missing PP-OCRv6 rec model under {modelsDir}");
            Assert.That(File.Exists(Path.Combine(modelsDir, "ppocrv6_tiny_dict.txt")), Is.True, $"Missing PP-OCRv6 dict under {modelsDir}");

            using var engine = new RapidOcrLiteEngine(null, modelsDir);
            Assert.That(engine.EnsureInitialized(), Is.True);

            using var bmp = new Bitmap(360, 48);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(System.Drawing.Color.FromArgb(18, 16, 14));
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using var font = new Font("Microsoft YaHei UI", 18, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel);
                using var brush = new SolidBrush(System.Drawing.Color.FromArgb(235, 230, 215));
                g.DrawString("冷却时间缩短", font, brush, new PointF(16, 10));
            }

            string text = engine.RecognizeText(bmp, preserveNewLines: false);
            Assert.That(text, Does.Contain("冷却"));
            Assert.That(text, Does.Contain("缩短"));
            Assert.That(engine.RecognizeText(bmp, false), Is.EqualTo(text));
            using (var graphics = Graphics.FromImage(bmp))
                graphics.Clear(System.Drawing.Color.White);
            Assert.That(engine.RecognizeText(bmp, false), Is.Not.EqualTo(text));
        }

        [TestCase("sigil", "不可阻挡怪物", "DungeonAffix_Minor_Monster_Unstoppable")]
        [TestCase("aspect", "你的带有冷却时间的爆焰技能每经过一秒冷却，造成的伤害提高20%。", "legendary_sorc_101_x2")]
        [TestCase("unique", "幸运一击：风暴技能最多有20%几率产生3点灵力。本身属于风暴类的技能现在也将被视作狼人技能。", "Helm_Unique_Druid_100")]
        [TestCase("rune", "你的仆从或同伴消灭一名敌人或死亡。", "Item_Rune_Condition_OnPetKillOrDie")]
        public void RapidOcrV6ReadsRenderedSimplifiedChineseAndMatchesItsDictionary(string category, string sample, string expectedId)
        {
            var settings = new SettingsManager { Settings = new SettingsD4
            {
                SelectedAffixLanguage = "zhCN",
                OcrEngineType = "RapidOcrV6"
            } };
            var ocr = new OcrHandler(Microsoft.Extensions.Logging.Abstractions.NullLogger<OcrHandler>.Instance, settings);
            using var image = new Bitmap(sample.Length * 21 + 32, 52);
            using (var graphics = Graphics.FromImage(image))
            {
                graphics.Clear(System.Drawing.Color.White);
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using var font = new Font("Microsoft YaHei UI", 20, GraphicsUnit.Pixel);
                graphics.DrawString(sample, font, System.Drawing.Brushes.Black, new PointF(12, 10));
            }

            string text = ocr.ConvertToText(image);
            var result = category switch
            {
                "sigil" => ocr.ConvertToSigil(text),
                "aspect" => ocr.ConvertToAspect(text),
                "unique" => ocr.ConvertToUnique(text),
                _ => ocr.ConvertToRune(text)
            };
            Assert.That(result.AffixId.Split(';'), Does.Contain(expectedId), text);
        }

        [Test]
        public void LegacyOcrEngineConfigsMigrateToRapidOcrV6_WhileTesseractRemainsDefault()
        {
            Assert.That(OcrHandler.UseRapidOcr(new SettingsD4().OcrEngineType), Is.False);
            Assert.That(OcrHandler.UseRapidOcr("Tesseract"), Is.False);
            Assert.That(OcrHandler.UseRapidOcr("RapidOcrV6"), Is.True);
            Assert.That(OcrHandler.UseRapidOcr("PaddleOcrV5"), Is.True);
            Assert.That(OcrHandler.UseRapidOcr("PaddleOcrV6Tiny"), Is.True);
            Assert.That(OcrHandler.UseRapidOcr("WindowsOcr"), Is.True);
            Assert.That(OcrHandler.UseRapidOcr("HybridOcr"), Is.True);
        }

        [Test]
        public void PerformanceMonitor_RecordsOcrLatenciesAndSamplesCpuRamCsv()
        {
            string csvPath = Path.Combine(_tempDir, "perf_ingame.csv");
            using var mon = new PerformanceMonitorService(csvPath);
            mon.Start();
            mon.RecordOcrLatencyMs(28);
            mon.RecordOcrLatencyMs(42);
            mon.RecordOcrLatencyMs(95);
            System.Threading.Thread.Sleep(120);
            mon.SampleNow();
            mon.Stop();

            var summary = mon.GetSummary();
            Assert.That(summary.OcrSampleCount, Is.EqualTo(3));
            Assert.That(summary.OcrP50Ms, Is.EqualTo(42));
            Assert.That(summary.OcrP95Ms, Is.EqualTo(95));
            Assert.That(summary.CurrentRamMb, Is.GreaterThan(0));
            Assert.That(File.Exists(csvPath), Is.True);
        }

        [Test]
        public void OcrFeedbackRecorder_SavesFullBundleWithScreenshotsAndJson()
        {
            string feedbackDir = Path.Combine(_tempDir, "OcrFeedback");
            using var recorder = new OcrFeedbackRecorder(null, feedbackDir);

            using var fakeScreen = new Bitmap(300, 200);
            using (var g = Graphics.FromImage(fakeScreen)) { g.Clear(System.Drawing.Color.Black); }

            var tooltip = new ItemTooltipDescriptor
            {
                ItemType = ItemTypeConstants.Helm,
                ItemPower = 800,
                Location = new Rectangle(20, 20, 120, 100),
                OcrResultAffixes = new()
                {
                    new() { AreaIndex = 0, OcrResult = new() { Text = "冷 却", TextClean = "冷却", AffixId = "cdr_1", Similarity = 72, IsLowConfidence = true } }
                }
            };
            recorder.InjectSnapshotForTest(tooltip, fakeScreen);

            var res = recorder.RecordCurrentSample("测试错字样本", sendOverlayNotification: false);
            Assert.That(res.Success, Is.True);
            Assert.That(res.TotalRecordedCount, Is.EqualTo(1));
            Assert.That(File.Exists(Path.Combine(res.BundleDirectory, "screen.png")), Is.True);
            Assert.That(File.Exists(Path.Combine(res.BundleDirectory, "tooltip.png")), Is.True);
            string json = File.ReadAllText(Path.Combine(res.BundleDirectory, "ocr_result.json"));
            Assert.That(json, Does.Contain("cdr_1"));
            Assert.That(json, Does.Contain("测试错字样本"));
        }

        [Test]
        public void OcrFeedbackRecorder_ClearsStaleTooltipAndMarksLiveCaptureUnpaired()
        {
            string feedbackDir = Path.Combine(_tempDir, "live");
            using var recorder = new OcrFeedbackRecorder(null, feedbackDir, () => new Bitmap(300, 200));
            var oldTooltip = new ItemTooltipDescriptor { ItemType = "old item", Location = new Rectangle(10, 10, 120, 100) };
            WeakReferenceMessenger.Default.Send(new TooltipDataReadyMessage(new TooltipDataReadyMessageParams { Tooltip = oldTooltip }));
            WeakReferenceMessenger.Default.Send(new TooltipDataReadyMessage(new TooltipDataReadyMessageParams { Tooltip = new ItemTooltipDescriptor() }));

            var result = recorder.RecordCurrentSample(sendOverlayNotification: false);

            Assert.That(result.Success, Is.True);
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(result.BundleDirectory, "ocr_result.json")));
            Assert.That(json.RootElement.GetProperty("itemType").GetString(), Is.Empty);
            Assert.That(json.RootElement.GetProperty("screenshotAndOcrSameFrame").GetBoolean(), Is.False);
            Assert.That(File.Exists(Path.Combine(result.BundleDirectory, "tooltip.png")), Is.False);
        }

        [Test]
        public void OcrFeedbackRecorder_DoesNotReportSuccessWithoutGameScreenshot()
        {
            string feedbackDir = Path.Combine(_tempDir, "missing");
            using var recorder = new OcrFeedbackRecorder(null, feedbackDir, () => null);
            recorder.InjectSnapshotForTest(new ItemTooltipDescriptor { ItemType = "old item" }, null);

            var result = recorder.RecordCurrentSample(sendOverlayNotification: false);

            Assert.That(result.Success, Is.False);
            Assert.That(result.TotalRecordedCount, Is.Zero);
            Assert.That(Directory.Exists(feedbackDir), Is.False);
        }

        [Test]
        public void SimplifiedChineseOcrResultFeedsComparisonSnapshotAndTelemetry()
        {
            var settings = new SettingsManager
            {
                Settings = new SettingsD4 { SelectedAffixLanguage = "zhCN" }
            };
            var ocr = new OcrHandler(Microsoft.Extensions.Logging.Abstractions.NullLogger<OcrHandler>.Instance, settings);
            var type = ocr.ConvertToItemType("先祖稀有裤子\n782物品强度");
            var affix = ocr.ConvertToAffix("+63点智力");
            Assert.That(type.TypeId, Is.EqualTo("pants"));
            Assert.That(affix.AffixId, Does.Contain("Intelligence"));
            Assert.That(affix.TextValue, Is.EqualTo(63));
            Assert.That(ocr.ConvertToAffix("+ 1 1 · 3 % 对冻结敌人的伤害").TextValue, Is.EqualTo(11.3));
            Assert.That(ocr.ConvertToAffix("+ 1 2 . 5 % 攻击速度").TextValue, Is.EqualTo(12.5));
            Assert.That(ocr.ConvertToAffix("+3,722 生命上限").TextValue, Is.EqualTo(3722));
            var multiplier = ocr.ConvertToAffix("× １ ８ . ５ ％ 火焰伤害增倍");
            Assert.That(multiplier.TextValue, Is.EqualTo(18.5));
            Assert.That(multiplier.TextClean, Is.EqualTo("x 火焰伤害增倍"));
            Assert.That(multiplier.Similarity, Is.EqualTo(100));
            var crit = ocr.ConvertToAffix("+35.0% 暴击几率");
            var cnCrit = ocr.ConvertToAffix("+35.0% 会心一击几率");
            Assert.That(cnCrit.AffixId, Is.EqualTo(crit.AffixId).And.Not.Empty);
            Assert.That(cnCrit.Similarity, Is.EqualTo(100));
            Assert.That(ocr.ConvertToAffix("+442 腐液点抗性").AffixId,
                Is.EqualTo(ocr.ConvertToAffix("+442 点毒素抗性").AffixId).And.Not.Empty);

            using var comparison = new ItemComparisonService();
            using var snapshot = new CharacterSnapshotService(null, Path.Combine(_tempDir, "snapshot.json"));
            using var telemetry = new FarmingTelemetryService(settings, Path.Combine(_tempDir, "telemetry.json"));
            comparison.SetCaptureMode(CompareCaptureMode.CaptureA);
            snapshot.IsCapturing = true;
            var tooltip = new ItemTooltipDescriptor
            {
                ItemType = type.TypeId,
                ItemPower = 782,
                IsEquipped = true,
                ItemRarity = type.Rarity,
                TrackedAffixIndices = [0],
                OcrResultAffixes = [new() { AreaIndex = 0, OcrResult = affix }]
            };

            WeakReferenceMessenger.Default.Send(new TooltipDataReadyMessage(new TooltipDataReadyMessageParams { Tooltip = tooltip }));

            Assert.That(comparison.SlotA?.Affixes[0].IsTargetMatch, Is.True);
            var equipped = snapshot.GetSnapshotCopy().Slots["pants"];
            Assert.That(equipped.ItemPower, Is.EqualTo(782));
            Assert.That(equipped.Affixes[0].Value, Is.EqualTo(63));
            Assert.That(telemetry.GetSnapshot().InspectedItems, Is.EqualTo(1));
        }

        [Test]
        public void FarmingTelemetryService_CountsDistinctItemsAndPersistsSessionHistory()
        {
            string histPath = Path.Combine(_tempDir, "FarmingSessions.json");
            using var telemetry = new FarmingTelemetryService(null, histPath);

            var keeper = new ItemTooltipDescriptor
            {
                ItemType = ItemTypeConstants.Gloves,
                ItemPower = 800,
                ItemAffixLocations = [new(), new(), new()],
                TrackedAffixIndices = [0, 1],
                ItemAffixes =
                [
                    Tuple.Create(0, new ItemAffix { Id = "A1", Color = Colors.Green }),
                    Tuple.Create(1, new ItemAffix { Id = "A2", Color = Colors.Green })
                ],
                OcrResultAffixes =
                [
                    new() { OcrResult = new() { AffixId = "A1" } },
                    new() { OcrResult = new() { AffixId = "A2" } }
                ]
            };

            // Same item twice -> counted once
            telemetry.ProcessTooltip(keeper);
            telemetry.ProcessTooltip(keeper);

            var uniqueItem = new ItemTooltipDescriptor
            {
                ItemType = ItemTypeConstants.Ring,
                ItemPower = 800,
                IsUniqueItem = true,
                ItemAspect = new ItemAffix { Id = "Ring_Unique_Sorc_102", Color = Colors.Gold },
                ItemAffixLocations = [new()],
                OcrResultAffixes = [new() { OcrResult = new() { AffixId = "U1" } }]
            };
            telemetry.ProcessTooltip(uniqueItem);
            telemetry.RecordLap();

            var snap = telemetry.GetSnapshot();
            Assert.That(snap.InspectedItems, Is.EqualTo(2));
            Assert.That(snap.KeeperItems, Is.EqualTo(2));
            Assert.That(snap.UniqueItems, Is.EqualTo(1));
            Assert.That(snap.LapCount, Is.EqualTo(1));

            var saved = telemetry.FinishAndSaveSession();
            Assert.That(saved, Is.Not.Null);
            Assert.That(File.Exists(histPath), Is.True);
        }
    }
}
