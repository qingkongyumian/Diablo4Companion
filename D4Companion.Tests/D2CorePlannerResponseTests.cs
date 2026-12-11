using System.Text.Json;
using D4Companion.Services;

namespace D4Companion.Tests;

public class D2CorePlannerResponseTests
{
    [Test]
    public void RecognizesPlannerPayloadIndependentlyOfJsonPropertyOrder()
    {
        const string plan = """
            {
              "data": {
                "title": "中文配装",
                "variants": [{ "name": "终局" }],
                "_id": "1MWy"
              }
            }
            """;
        string response = JsonSerializer.Serialize(new { data = new { response_data = plan } });

        Assert.That(BuildsManagerD2Core.TryReadPlannerResponse(response, "1MWy", out var payload), Is.True);
        Assert.That(payload, Is.EqualTo(plan));
        Assert.That(BuildsManagerD2Core.TryReadPlannerResponse(response, "2MWy", out _), Is.False);
    }

    [Test]
    public void IgnoresResponsesWithoutAnImportablePlan()
    {
        string response = JsonSerializer.Serialize(new { data = new { response_data = "{\"data\":null}" } });

        Assert.That(BuildsManagerD2Core.TryReadPlannerResponse(response, "1MWy", out _), Is.False);
    }
    [Test]
    public void KeepsBuildAndSelectedVariantNotesInSavedPreset()
    {
        const string json = """
            {
              "desc": "<p>通用打法</p>",
              "buildGuide": { "sections": [
                { "id": "intro", "title": "介绍", "scope": "build", "content": "<p>保持屏障</p>" },
                { "id": "gear", "title": "装备", "scope": "variant" }
              ] },
              "variants": [
                { "guideSections": [{ "id": "gear", "content": "<p>优先攻速</p><p>其次冷却</p>" }] },
                { "guideSections": [{ "id": "gear", "content": "优先护甲" }] }
              ]
            }
            """;
        var build = JsonSerializer.Deserialize<D4Companion.Entities.D2CoreBuildDataJson>(json)!;
        var preset = new D4Companion.Entities.AffixPreset
        {
            BuildNotes = BuildsManagerD2Core.ReadBuildNotes(build, build.Variants[0])
        };
        var restored = JsonSerializer.Deserialize<D4Companion.Entities.AffixPreset>(JsonSerializer.Serialize(preset));

        Assert.That(restored!.BuildNotes, Is.EqualTo("通用打法\n\n介绍\n保持屏障\n\n装备\n优先攻速\n其次冷却"));
    }
}
