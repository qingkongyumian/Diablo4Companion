using D4Companion.Entities;
using D4Companion.WebBridge;
using System.Text.Json;

namespace D4Companion.Tests;

public class CommunityBuildReaderTests
{
    private static readonly CommunityBuildReader.Revision Current = new("doc", "version", "site");

    private static CommunityBuildReader.Snapshot Example() => new(Current, true, new D4BuildsBuild
    {
        Id = "test-build",
        Variants = [new D4BuildsBuildVariant
        {
            Name = "Starter",
            AffixPreset = new AffixPreset { ImportedEquipment = new() { ["helm"] = new() { OriginalName = "Unknown" } } }
        }]
    });

    [Test]
    public void SnapshotRoundTripPreservesSourceAndRequiresOnlineConfirmation()
    {
        var saved = JsonSerializer.Deserialize<CommunityBuildReader.Snapshot>(JsonSerializer.Serialize(Example()));
        var build = CommunityBuildReader.Match(saved, "test-build", Current, true);
        Assert.That(build!.Variants[0].AffixPreset.ImportedEquipment!["helm"].OriginalName, Is.EqualTo("Unknown"));
        Assert.That(CommunityBuildReader.Match(saved, "test-build", null, true), Is.Null);
        Assert.That(CommunityBuildReader.Match(saved, "test-build", Current, false), Is.Null);
        Assert.That(CommunityBuildReader.Match(saved, "other", Current, true), Is.Null);
    }

    [TestCase("new", "version", "site")]
    [TestCase("doc", "new", "site")]
    [TestCase("doc", "version", "new")]
    public void SnapshotInvalidatesOnChangedDocumentOrSite(string document, string updated, string site) =>
        Assert.That(CommunityBuildReader.Match(Example(), "test-build", new(document, updated, site), true), Is.Null);

    [Test]
    public void RejectsIncompleteSnapshotEvenWhenRemoteVersionMatches()
    {
        var snapshot = Example();
        snapshot.Build.Variants.Add(new D4BuildsBuildVariant { Name = "Empty" });
        Assert.That(CommunityBuildReader.Match(snapshot, "test-build", Current, true), Is.Null);
        snapshot.Build.Variants.Clear();
        Assert.That(CommunityBuildReader.Match(snapshot, "test-build", Current, true), Is.Null);
    }
}
