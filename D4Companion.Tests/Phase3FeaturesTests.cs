using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Helpers;
using System.Windows.Media;

namespace D4Companion.Tests
{
    public class Phase3FeaturesTests
    {
        [Test]
        public void WorldEventScheduleComputesHelltideActiveAndCooldownAccurately()
        {
            var activeTime = new DateTimeOffset(2026, 12, 9, 12, 30, 0, TimeSpan.Zero);
            var activeState = WorldEventSchedule.GetState(activeTime);

            var cooldownTime = new DateTimeOffset(2026, 12, 9, 12, 57, 15, TimeSpan.Zero);
            var cooldownState = WorldEventSchedule.GetState(cooldownTime);

            Assert.Multiple(() =>
            {
                Assert.That(activeState.Helltide.IsActive, Is.True);
                Assert.That(activeState.Helltide.Remaining, Is.EqualTo(TimeSpan.FromMinutes(25)));
                Assert.That(activeState.Helltide.FormatCountdown(), Is.EqualTo("25:00"));

                Assert.That(cooldownState.Helltide.IsActive, Is.False);
                Assert.That(cooldownState.Helltide.IsSoon, Is.True);
                Assert.That(cooldownState.Helltide.Remaining, Is.EqualTo(TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(45)));
                Assert.That(cooldownState.Helltide.FormatCountdown(), Is.EqualTo("02:45"));
            });
        }

        [Test]
        public void WorldEventScheduleComputesPositiveIntervalsAndRotatingBossNames()
        {
            var t0 = new DateTimeOffset(2026, 12, 9, 5, 10, 0, TimeSpan.Zero);
            var s0 = WorldEventSchedule.GetState(t0);
            var sNextBoss = WorldEventSchedule.GetState(s0.WorldBoss.NextBoundaryUtc.AddSeconds(1));

            Assert.Multiple(() =>
            {
                Assert.That(s0.Legion.Remaining, Is.GreaterThan(TimeSpan.Zero).And.LessThanOrEqualTo(TimeSpan.FromMinutes(25)));
                Assert.That(s0.WorldBoss.Remaining, Is.GreaterThan(TimeSpan.Zero).And.LessThanOrEqualTo(TimeSpan.FromMinutes(210)));
                Assert.That(s0.WorldBoss.DetailZh, Is.Not.Empty);
                Assert.That(s0.WorldBoss.DetailEn, Is.Not.Empty);
                Assert.That(sNextBoss.WorldBoss.DetailEn, Is.Not.EqualTo(s0.WorldBoss.DetailEn));
                Assert.That(sNextBoss.WorldBoss.CycleKey, Is.Not.EqualTo(s0.WorldBoss.CycleKey));
            });
        }

        [Test]
        public void PresetShareCodeRoundTripsAffixesFlagsAspectsUniquesSigilsAndRunes()
        {
            var original = new AffixPreset
            {
                Name = "S16 闪电矛冲层",
                ItemAffixes =
                [
                    new ItemAffix
                    {
                        Id = "CritChance",
                        Type = ItemTypeConstants.Gloves,
                        IsGreater = true,
                        IsImplicit = false,
                        IsTempered = false,
                        IsAnyType = false,
                        Color = Colors.Gold
                    },
                    new ItemAffix
                    {
                        Id = "AttackSpeed",
                        Type = ItemTypeConstants.Ring,
                        IsTempered = true,
                        IsAnyType = true,
                        Color = Colors.Green
                    }
                ],
                ItemAspects = [new ItemAffix { Id = "legendary_sorc_121_x2", Type = ItemTypeConstants.Amulet }],
                ItemUniques = [new ItemAffix { Id = "1HFocus_Unique_Sorc_100" }, new ItemAffix { Id = "Ring_Unique_Sorc_102" }],
                ItemSigils = [new ItemAffix { Id = "Sigil_Test_01", Type = ItemTypeConstants.Sigil }],
                ItemRunes = [new ItemAffix { Id = "Item_Rune_Condition_StandStill" }]
            };

            string code = PresetShareCode.Encode(original);
            // Simulate pasting from WeChat with line breaks & surrounding spaces
            string pasted = $"  \n {code[..24]}\r\n{code[24..]} \t ";

            bool ok = PresetShareCode.TryDecode(pasted, new SettingsD4(), out var decoded, out string error);

            Assert.Multiple(() =>
            {
                Assert.That(code, Does.StartWith(PresetShareCode.Prefix));
                Assert.That(ok, Is.True, $"Decode failed: {error}");
                Assert.That(decoded, Is.Not.Null);
                Assert.That(decoded!.Name, Is.EqualTo("S16 闪电矛冲层"));
                Assert.That(decoded.ItemAffixes, Has.Count.EqualTo(2));
                Assert.That(decoded.ItemAffixes[0].IsGreater, Is.True);
                Assert.That(decoded.ItemAffixes[0].Color, Is.EqualTo(Colors.Gold));
                Assert.That(decoded.ItemAffixes[1].IsTempered, Is.True);
                Assert.That(decoded.ItemAffixes[1].IsAnyType, Is.True);
                Assert.That(decoded.ItemAspects.Select(a => a.Id), Is.EqualTo(new[] { "legendary_sorc_121_x2" }));
                Assert.That(decoded.ItemUniques.Select(u => u.Id), Is.EqualTo(new[] { "1HFocus_Unique_Sorc_100", "Ring_Unique_Sorc_102" }));
                Assert.That(decoded.ItemSigils.Select(s => s.Id), Is.EqualTo(new[] { "Sigil_Test_01" }));
                Assert.That(decoded.ItemRunes.Select(r => r.Id), Is.EqualTo(new[] { "Item_Rune_Condition_StandStill" }));
            });
        }

        [TestCase("")]
        [TestCase("INVALID_PREFIX:abc")]
        [TestCase("D4C1:!!!not-base64!!!")]
        [TestCase("D4C1:AAAA")]
        public void PresetShareCodeRejectsInvalidCodesSafely(string badCode)
        {
            bool ok = PresetShareCode.TryDecode(badCode, new SettingsD4(), out var decoded, out string error);

            Assert.Multiple(() =>
            {
                Assert.That(ok, Is.False);
                Assert.That(decoded, Is.Null);
                Assert.That(error, Is.Not.Empty);
            });
        }
    }
}
