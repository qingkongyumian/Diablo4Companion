using D4Companion.Converters;
using D4Companion.Entities;
using Icon = MahApps.Metro.IconPacks.PackIconMaterialKind;

namespace D4Companion.Tests
{
    public class TermIconTests
    {
        [TestCase("Crit_Percent_Bonus", Icon.Target)]
        [TestCase("Crit_Damage_Percent", Icon.StarShootingOutline)]
        [TestCase("Power_Cooldown_Reduction_Percent_All", Icon.TimerOutline)]
        [TestCase("damage_percent_reduction_from_dotted_enemy", Icon.ShieldOutline)]
        [TestCase("Future_Attribute", Icon.CardsDiamondOutline)]
        public void UsesAttributeIdAcrossDisplayLanguages(string id, Icon expected)
        {
            var affix = new AffixInfo { AffixAttributes = [new() { LocalisationId = id }] };
            affix.Description = "Example attribute";
            Assert.That(TermIconConverter.GetIcon(affix), Is.EqualTo(expected));

            affix.Description = "示例词缀";
            Assert.That(TermIconConverter.GetIcon(affix), Is.EqualTo(expected));
        }

        [Test]
        public void UsesEachCatalogsClassification()
        {
            Assert.Multiple(() =>
            {
                Assert.That(TermIconConverter.GetIcon(new AspectInfo { Category = "FILTER_Legendary_Defensive" }),
                    Is.EqualTo(Icon.ShieldOutline));
                Assert.That(TermIconConverter.GetIcon(new UniqueInfo { IdName = "x1_ring_unique_example" }),
                    Is.EqualTo(Icon.Ring));
                Assert.That(TermIconConverter.GetIcon(new SigilInfo { Type = "Dungeon" }),
                    Is.EqualTo(Icon.MapMarkerOutline));
                Assert.That(TermIconConverter.GetIcon(new RuneInfo { RuneType = "condition" }),
                    Is.EqualTo(Icon.LinkVariant));
                Assert.That(TermIconConverter.GetIcon(new RuneInfo { RuneType = "effect" }),
                    Is.EqualTo(Icon.LightningBoltCircle));
            });
        }
    }
}
