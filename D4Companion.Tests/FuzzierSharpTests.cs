using D4Companion.Entities;
using D4Companion.Helpers;
using FuzzierSharp;
using FuzzierSharp.SimilarityRatio;
using FuzzierSharp.SimilarityRatio.Scorer.StrategySensitive;
using System.Text.Json;

namespace D4Companion.Tests
{
    public class FuzzierSharpTests
    {
        // enUS
        private List<AffixInfo> _affixes = new List<AffixInfo>();
        private List<SigilInfo> _sigils = new List<SigilInfo>();
        private List<string> _affixDescriptions = new List<string>();
        private List<string> _sigilNames = new List<string>();
        private Dictionary<string, string> _affixMapDescriptionToId = new Dictionary<string, string>();
        private Dictionary<string, string> _sigilMapNameToId = new Dictionary<string, string>();
        private Dictionary<string, string> _affixTestMappings = new Dictionary<string, string>();
        private Dictionary<string, string> _sigilTestMappings = new Dictionary<string, string>();

        // zhCN
        private List<AffixInfo> _affixeszhCN = new List<AffixInfo>();
        private List<string> _affixDescriptionszhCN = new List<string>();
        private Dictionary<string, string> _affixMapDescriptionToIdzhCN = new Dictionary<string, string>();
        private Dictionary<string, string> _affixTestMappingszhCN = new Dictionary<string, string>();

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            InitAffixData();
            InitAffixDatazhCN();
            InitSigilData();
            InitTestData();
        }

        [Test]
        public void DefaultRatioScorerTest()
        {
            // DefaultRatioScorer is used by OcrHandler for affixes.
            Assert.Multiple(() =>
            {
                foreach (var affixTest in _affixTestMappings)
                {
                    var textFiltered = string.Concat(affixTest.Key.Where(c =>
                        (c < '0' || c > '9') &&
                        c != '[' &&
                        c != ']' &&
                        c != '(' &&
                        c != ')' &&
                        c != '+' &&
                        c != '-' &&
                        c != '.' &&
                        c != ',' &&
                        c != '%'
                        )).Trim();

                    var result = Process.ExtractOne(textFiltered, _affixDescriptions, scorer: ScorerCache.Get<DefaultRatioScorer>());
                    var affixId = _affixMapDescriptionToId[result.Value];

                    Assert.That(
                        ContainsAffixId(affixId, affixTest.Value),
                        Is.True,
                        $"Original Input: {affixTest.Key}{Environment.NewLine}Input: {textFiltered}{Environment.NewLine}Matched: {result.Value} ({affixId})");
                }

                foreach (var sigilTest in _sigilTestMappings)
                {
                    var result = Process.ExtractOne(sigilTest.Key, _sigilNames, scorer: ScorerCache.Get<DefaultRatioScorer>());
                    var sigilId = _sigilMapNameToId[result.Value];

                    Assert.That(sigilId, Is.EqualTo(sigilTest.Value), $"Input: {sigilTest.Key}");
                }
            });
        }

        [Test]
        public void DefaultRatioScorerTestzhCN()
        {
            Assert.Multiple(() =>
            {
                foreach (var affixTest in _affixTestMappingszhCN)
                {
                    var result = Process.ExtractOne(
                        affixTest.Key,
                        _affixDescriptionszhCN,
                        processor: s => s,
                        scorer: ScorerCache.Get<DefaultRatioScorer>());
                    var affixId = _affixMapDescriptionToIdzhCN[result.Value];

                    Assert.That(
                        ContainsAffixId(affixId, affixTest.Value),
                        Is.True,
                        $"Input: {affixTest.Key}{Environment.NewLine}Matched: {result.Value} ({affixId})");
                }
            });
        }

        [Test]
        public void TokenSetScorerSigilTest()
        {
            // TokenSetScorer is used by OcrHandler for nightmare sigil matching.
            Assert.Multiple(() =>
            {
                foreach (var sigilTest in _sigilTestMappings)
                {
                    var result = Process.ExtractOne(sigilTest.Key, _sigilNames, scorer: ScorerCache.Get<TokenSetScorer>());
                    var sigilId = _sigilMapNameToId[result.Value];

                    Assert.That(sigilId, Is.EqualTo(sigilTest.Value), $"Input: {sigilTest.Key}");
                }
            });
        }

        private static bool ContainsAffixId(string mergedIdName, string expectedId) =>
            mergedIdName
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(id => string.Equals(id, expectedId, StringComparison.OrdinalIgnoreCase));

        private void InitAffixData()
        {
            _affixes.Clear();
            const string resourcePath = @".\Data\Affixes.enUS.json";
            using (FileStream? stream = File.OpenRead(resourcePath))
            {
                if (stream != null)
                {
                    var options = new JsonSerializerOptions { WriteIndented = true };
                    options.Converters.Add(new BoolConverter());
                    options.Converters.Add(new IntConverter());

                    _affixes = JsonSerializer.Deserialize<List<AffixInfo>>(stream, options) ?? new List<AffixInfo>();
                }
            }

            _affixDescriptions = _affixes.Select(affix => affix.DescriptionClean).ToList();
            _affixMapDescriptionToId = _affixes.ToDictionary(affix => affix.DescriptionClean, affix => affix.IdName);
        }

        private void InitAffixDatazhCN()
        {
            _affixeszhCN.Clear();
            const string resourcePath = @".\Data\Affixes.zhCN.json";
            using (FileStream? stream = File.OpenRead(resourcePath))
            {
                if (stream != null)
                {
                    var options = new JsonSerializerOptions { WriteIndented = true };
                    options.Converters.Add(new BoolConverter());
                    options.Converters.Add(new IntConverter());

                    _affixeszhCN = JsonSerializer.Deserialize<List<AffixInfo>>(stream, options) ?? new List<AffixInfo>();
                }
            }

            _affixDescriptionszhCN = _affixeszhCN.Select(affix => affix.DescriptionClean).ToList();
            _affixMapDescriptionToIdzhCN = _affixeszhCN.ToDictionary(affix => affix.DescriptionClean, affix => affix.IdName);
        }

        private void InitSigilData()
        {
            _sigils.Clear();
            const string resourcePath = @".\Data\Sigils.enUS.json";
            using (FileStream? stream = File.OpenRead(resourcePath))
            {
                if (stream != null)
                {
                    var options = new JsonSerializerOptions { WriteIndented = true };
                    options.Converters.Add(new BoolConverter());
                    options.Converters.Add(new IntConverter());

                    _sigils = JsonSerializer.Deserialize<List<SigilInfo>>(stream, options) ?? new List<SigilInfo>();
                }
            }

            _sigilNames = _sigils.Select(sigil => sigil.Name).ToList();
            _sigilMapNameToId = _sigils.ToDictionary(sigil => sigil.Name, sigil => sigil.IdName);
        }

        private void InitTestData()
        {
            InitTestDataenUS();
            InitTestDatazhCN();
        }

        private void InitTestDataenUS()
        {
            _affixTestMappings = new Dictionary<string, string>
            {
                { "+715 Thorns", "Tempered_Generic_Thorns_Tier3" },
                { "+715 Thoms", "Tempered_Generic_Thorns_Tier3" },
                { "18 All Stats", "S04_CoreStats_All" },
                { "+10% Damage", "Tempered_Damage_Generic_All_Tier3" },
                { "+19.5% Corrupting Damage", "Tempered_Damage_Necro_DoT_Shadow_Tier3" },
                { "+19.5% Burning Damage", "Tempered_Damage_Sorc_DoT_Burn_Tier3" },
                { "4.5% Damage Reduction [3.1 - 7.6]%", "S04_DamageReduction" },
                { "+3 to Bone Spirit [2-3] (Necromancer Only)", "S04_SkillRankBonus_Necro_Special_BoneSpirit" },
                { "+1,380 Armor [1,350 - 1,500] (+1,380)", "S04_Armor" }
            };
            _sigilTestMappings = new Dictionary<string, string>
            {
                { "monster cold resist", "DungeonAffix_Minor_Monster_LessCold" }
            };
        }

        private void InitTestDatazhCN()
        {
            _affixTestMappingszhCN = new Dictionary<string, string>
            {
                { "# 点全属性", "S04_CoreStats_All" },
                { "+79 点智力", "S04_CoreStat_Intelligence" },
                { "幸运一击：最多有 +#% 几率冻结，持续 2 秒", "Tempered_Generic_LuckyHit_Freeze_Tier3" }
            };
        }
    }
}
