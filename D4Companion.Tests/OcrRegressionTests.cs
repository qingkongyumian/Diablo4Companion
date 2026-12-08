using D4Companion.Helpers;

namespace D4Companion.Tests
{
    public class OcrRegressionTests
    {
        [Test]
        public void EvaluatesZhCnDatasetMissMismatchNumericAndConfidenceMetrics()
        {
            var dataset = new OcrRegressionDataset(
                Name: "zhCN-S16-Baseline",
                Locale: "zhCN",
                Samples:
                [
                    new OcrRegressionSample(
                        SampleId: "1440p-hdr-sorc-ring-01",
                        Resolution: "2560x1440",
                        Font: "Microsoft YaHei",
                        IsHdr: true,
                        RawAffixLines:
                        [
                            "+12.5% 暴击几率",
                            "+8.0% 冷却时间缩短",
                            "+625 最大生命值",
                            "+45.0% 易伤伤害"
                        ],
                        ExpectedAffixes:
                        [
                            new("Crit_Percent_Bonus", 12.5),
                            new("Power_Cooldown_Reduction_Percent_All", 8.0),
                            new("Hitpoints_Max_Bonus", 625.0),
                            new("Damage_Bonus_Percent_On_Vulnerable", 45.0)
                        ])
                ]);

            // Simulate: 1 exact high-conf match, 1 low-conf match with numeric error, 1 mismatch, 1 miss
            var report = OcrRegressionEvaluator.Evaluate(dataset, _ =>
            [
                new OcrObservedAffix("Crit_Percent_Bonus", 12.5, Similarity: 96, IsLowConfidence: false),
                new OcrObservedAffix("Power_Cooldown_Reduction_Percent_All", 3.0, Similarity: 79, IsLowConfidence: true),
                new OcrObservedAffix("Wrong_Affix_Id", 625.0, Similarity: 77, IsLowConfidence: true),
                new OcrObservedAffix(string.Empty, 0.0, Similarity: 0, IsLowConfidence: false)
            ]);

            Assert.Multiple(() =>
            {
                Assert.That(report.SampleCount, Is.EqualTo(1));
                Assert.That(report.TotalExpectedAffixes, Is.EqualTo(4));
                Assert.That(report.MatchedAffixes, Is.EqualTo(2));
                Assert.That(report.MissedAffixes, Is.EqualTo(1));
                Assert.That(report.MismatchedAffixes, Is.EqualTo(1));
                Assert.That(report.NumericErrors, Is.EqualTo(1));
                Assert.That(report.LowConfidenceCount, Is.EqualTo(2));
                Assert.That(report.AccuracyRate, Is.EqualTo(0.5).Within(0.001));
                Assert.That(report.MissRate, Is.EqualTo(0.25).Within(0.001));
                Assert.That(report.MismatchRate, Is.EqualTo(0.25).Within(0.001));
                Assert.That(report.NumericErrorRate, Is.EqualTo(0.5).Within(0.001));
            });
        }
    }
}
