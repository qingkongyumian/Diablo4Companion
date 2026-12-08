using D4Companion.Services;
using System.Text.Json;

namespace D4Companion.Tests
{
    public class BossLootTablesTests
    {
        [Test]
        public void AllBossLootTableIdsExistInZhCnUniquesAndCoverAllMythics()
        {
            string dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
            string bossTablePath = Path.Combine(dataDir, "BossLootTables.json");
            Assert.That(File.Exists(bossTablePath), Is.True, "BossLootTables.json must be copied to output Data folder.");

            using var uniquesDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dataDir, "Uniques.zhCN.json")));
            var validUniqueIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var mythicIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var elem in uniquesDoc.RootElement.EnumerateArray())
            {
                string? id = elem.GetProperty("IdName").GetString();
                int magicType = elem.GetProperty("MagicType").GetInt32();
                if (!string.IsNullOrWhiteSpace(id))
                {
                    validUniqueIds.Add(id);
                    if (magicType == 4)
                    {
                        mythicIds.Add(id);
                    }
                }
            }

            using var bossDoc = JsonDocument.Parse(File.ReadAllText(bossTablePath));
            var mappedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var boss in bossDoc.RootElement.GetProperty("bosses").EnumerateArray())
            {
                foreach (var item in boss.GetProperty("items").EnumerateArray())
                {
                    string id = item.GetString()!;
                    Assert.That(validUniqueIds.Contains(id), Is.True, $"BossLootTables.json contains unknown Unique ID: {id}");
                    mappedIds.Add(id);
                }
            }

            // Every Mythic Unique in Uniques.zhCN.json should be mapped
            var missingMythics = mythicIds.Except(mappedIds, StringComparer.OrdinalIgnoreCase).ToList();
            Assert.That(missingMythics, Is.Empty, $"Unmapped Mythic Uniques: {string.Join(", ", missingMythics)}");

            // Verify catalog search finds Mythics by zh-CN keyword and colloquial alias ("军帽")
            var entries = LootGuideCatalog.Load(dataDir, chineseFirst: true).ToList();
            var shakoResults = LootGuideCatalog.Search(entries, "军帽", null).ToList();
            var mythicResults = LootGuideCatalog.Search(entries, "神话", null).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(shakoResults.Any(e => e.Id.Equals("Uniques:Helm_Unique_Generic_002", StringComparison.OrdinalIgnoreCase)), Is.True);
                Assert.That(mythicResults.Count(e => e.IsMythic), Is.GreaterThanOrEqualTo(mythicIds.Count));
            });
        }
    }
}
