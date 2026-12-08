using System;
using System.Collections.Generic;
using System.Linq;

namespace D4Companion.Helpers
{
    public sealed record OcrExpectedAffix(string AffixId, double? ExpectedValue = null, double ValueTolerance = 0.15);

    public sealed record OcrObservedAffix(
        string AffixId,
        double ObservedValue,
        int Similarity,
        bool IsLowConfidence,
        string RawText = "");

    public sealed record OcrRegressionSample(
        string SampleId,
        string Resolution,
        string Font,
        bool IsHdr,
        IReadOnlyList<string> RawAffixLines,
        IReadOnlyList<OcrExpectedAffix> ExpectedAffixes);

    public sealed record OcrRegressionDataset(
        string Name,
        string Locale,
        IReadOnlyList<OcrRegressionSample> Samples);

    public sealed record OcrSampleEvaluation(
        string SampleId,
        int ExpectedCount,
        int MatchedCount,
        int MissedCount,
        int MismatchedCount,
        int NumericErrorCount,
        int LowConfidenceCount);

    public sealed record OcrRegressionReport(
        string DatasetName,
        string Locale,
        int SampleCount,
        int TotalExpectedAffixes,
        int MatchedAffixes,
        int MissedAffixes,
        int MismatchedAffixes,
        int NumericErrors,
        int LowConfidenceCount,
        IReadOnlyList<OcrSampleEvaluation> SampleEvaluations)
    {
        public double MissRate => TotalExpectedAffixes == 0 ? 0.0 : (double)MissedAffixes / TotalExpectedAffixes;
        public double MismatchRate => TotalExpectedAffixes == 0 ? 0.0 : (double)MismatchedAffixes / TotalExpectedAffixes;
        public double NumericErrorRate => MatchedAffixes == 0 ? 0.0 : (double)NumericErrors / MatchedAffixes;
        public double AccuracyRate => TotalExpectedAffixes == 0 ? 1.0 : (double)MatchedAffixes / TotalExpectedAffixes;
    }

    /// <summary>
    /// Offline regression evaluator for zh-CN OCR affix datasets.
    /// Computes miss rate, mismatch rate, numeric error rate, and low-confidence counts deterministically.
    /// </summary>
    public static class OcrRegressionEvaluator
    {
        public static OcrRegressionReport Evaluate(
            OcrRegressionDataset dataset,
            Func<OcrRegressionSample, IReadOnlyList<OcrObservedAffix>> recognizeSample)
        {
            if (dataset == null) throw new ArgumentNullException(nameof(dataset));
            if (recognizeSample == null) throw new ArgumentNullException(nameof(recognizeSample));

            var sampleResults = new List<OcrSampleEvaluation>(dataset.Samples.Count);
            int totalExpected = 0;
            int totalMatched = 0;
            int totalMissed = 0;
            int totalMismatched = 0;
            int totalNumericErrors = 0;
            int totalLowConfidence = 0;

            foreach (var sample in dataset.Samples)
            {
                var observed = recognizeSample(sample) ?? Array.Empty<OcrObservedAffix>();
                int matched = 0;
                int missed = 0;
                int mismatched = 0;
                int numericErrors = 0;
                int lowConfidence = observed.Count(o => o.IsLowConfidence);

                for (int i = 0; i < sample.ExpectedAffixes.Count; i++)
                {
                    var expected = sample.ExpectedAffixes[i];
                    if (i >= observed.Count || string.IsNullOrWhiteSpace(observed[i].AffixId))
                    {
                        missed++;
                        continue;
                    }

                    var actual = observed[i];
                    if (!string.Equals(expected.AffixId, actual.AffixId, StringComparison.OrdinalIgnoreCase))
                    {
                        mismatched++;
                        continue;
                    }

                    matched++;
                    if (expected.ExpectedValue.HasValue &&
                        Math.Abs(expected.ExpectedValue.Value - actual.ObservedValue) > expected.ValueTolerance)
                    {
                        numericErrors++;
                    }
                }

                totalExpected += sample.ExpectedAffixes.Count;
                totalMatched += matched;
                totalMissed += missed;
                totalMismatched += mismatched;
                totalNumericErrors += numericErrors;
                totalLowConfidence += lowConfidence;

                sampleResults.Add(new OcrSampleEvaluation(
                    sample.SampleId,
                    sample.ExpectedAffixes.Count,
                    matched,
                    missed,
                    mismatched,
                    numericErrors,
                    lowConfidence));
            }

            return new OcrRegressionReport(
                dataset.Name,
                dataset.Locale,
                dataset.Samples.Count,
                totalExpected,
                totalMatched,
                totalMissed,
                totalMismatched,
                totalNumericErrors,
                totalLowConfidence,
                sampleResults);
        }
    }
}
