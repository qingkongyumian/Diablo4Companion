using D4Companion.Entities;
using D4Companion.Services;
using NUnit.Framework;
using System.Drawing;

namespace D4Companion.Tests;

[TestFixture]
public class BuildCaptureTests
{
    private sealed class TestFrame(int id) : IDisposable
    {
        public int Id => id;
        public int Disposals;
        public void Dispose() => Interlocked.Increment(ref Disposals);
    }

    [Test]
    public void OnlyNewestPendingFrameSurvivesAndEveryFrameHasOneOwner()
    {
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var frames = Enumerable.Range(1, 4).Select(i => new TestFrame(i)).ToArray();
        var seen = new List<int>();
        var worker = new LatestFrameWorker<TestFrame>(f =>
        {
            seen.Add(f.Id);
            started.Set();
            release.Wait(5000);
        }, _ => { });
        worker.Post(frames[0]);
        Assert.That(started.Wait(2000), Is.True);
        worker.Post(frames[1]);
        worker.Clear();
        worker.Post(frames[2]);
        worker.Post(frames[3]);
        release.Set();
        Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref frames[3].Disposals) == 1, 2000), Is.True);
        Assert.That(seen, Is.EqualTo(new[] { 1, 4 }));
        Assert.That(frames.All(f => f.Disposals == 1), Is.True);
    }

    [Test]
    public void AllTreesHaveConsistentEdgesAndUsablePaths()
    {
        foreach (var tree in WarPlanGuide.Trees)
        {
            var path = new WarPlanPath(tree.Key, null);
            foreach (var n in path.Nodes.Where(n => n.Max > 0))
            {
                var route = path.RouteTo(n.Id, []);
                Assert.That(route.Last(), Is.EqualTo(n.Id));
                Assert.That(path.IsValid(route), Is.True);
                foreach (var link in n.Links)
                    Assert.That(path.Nodes.Single(m => m.Id == link).Links, Contains.Item(n.Id));
            }
        }
    }

    [Test]
    public void PlannerRespectsOrderExclusivityVersionAndBudget()
    {
        const string pit = "Warplans_Pit";
        var path = new WarPlanPath(pit, "Warplans_Pit · 730 ×1 · 729 ×1");
        Assert.That(path.Next([]), Is.EqualTo(729));
        Assert.That(path.Next([729]), Is.EqualTo(730));
        Assert.That(path.Next([729, 730]), Is.Null);
        Assert.That(path.RouteTo(735, [732, 739, 733, 734]), Is.Empty);
        Assert.That(new WarPlanPath(pit, "Warplans_Pit · 730 ×1").Error, Is.Not.Null);
        Assert.That(new WarPlanPath(pit, "Warplans_Pit · 729 ×2").Error, Is.Not.Null);
        Assert.That(new WarPlanPath(pit, "Warplans_Pit · 999 ×1").Error, Is.Not.Null);
        Assert.That(new WarPlanPath("Warplans_General", "Warplans_General · 562 ×3 · 748 ×3 · 749 ×3 · 750 ×3 · 751 ×1").Error, Is.Not.Null);

        // Partial missing prerequisite (741 omitted from 742/743): preserves reachable steps and reports blocked nodes
        var partial = new WarPlanPath(pit, "Warplans_Pit · 729 ×1 · 732 ×1 · 742 ×1");
        Assert.That(partial.Error, Does.Contain("742"));
        Assert.That(partial.Steps, Is.EqualTo(new[] { 729, 732 }));
        Assert.That(WarPlanPath.GetNodeDisplayName(pit, 729), Does.Contain("Choron's Haste"));

        // Cyclic 29-node Tyrael tree BFS must finish fast (< 50ms) and handle branch routing & blocked exclusive nodes
        var tyrael = new WarPlanPath("Warplans_Seasonal_General", null);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var branchRoute = tyrael.RouteTo(799, [774, 816]);
        var farRoute = tyrael.RouteTo(tyrael.Nodes.Last(n => n.Max > 0).Id, []);
        sw.Stop();
        Assert.That(sw.ElapsedMilliseconds, Is.LessThan(50));
        Assert.That(branchRoute, Is.Not.Empty);
        Assert.That(tyrael.Nodes.Where(n => n.Max > 0).All(n => !string.IsNullOrWhiteSpace(n.Name)), Is.True);
    }

    [TestCase(0, "护身符套装")]
    [TestCase(1, "技能树")]
    [TestCase(2, "巅峰盘")]
    [TestCase(3, "战争计划")]
    public void RapidOcrV6ReadsRenderedPageAndStagesItForReview(int page, string title)
    {
        using var sample = new Bitmap(960, 600);
        using var g = Graphics.FromImage(sample);
        g.Clear(Color.Black);
        using var font = new Font("Microsoft YaHei UI", 32, GraphicsUnit.Pixel);
        g.DrawString(title, font, Brushes.White, 120, 100);
        g.DrawString("等级 15", font, Brushes.White, 120, 175);
        var scanner = new BuildPageScanner();
        string text = scanner.ReadPage(sample);
        Assert.That(scanner.Collect(text), Is.EqualTo(page), text);
        Assert.That(scanner.Draft(page), Does.Contain("15"));
    }

    [Test]
    public void AmbiguousPagesAndChatAreExcludedAndManualNotesSurvive()
    {
        var scanner = new BuildPageScanner();
        Assert.That(scanner.Collect("技能树\n战争计划"), Is.EqualTo(-1));
        // Header title weight beats a single body mention of another page keyword
        Assert.That(scanner.Collect("技能树\n可用技能点 12\nline3\nline4\nline5\n装备护身符可强化此技能"), Is.EqualTo(1));
        scanner.Discard(1);
        Assert.That(scanner.Collect("技能树\n世界频道：消息\n技能树\n火球"), Is.EqualTo(1));
        Assert.That(scanner.Draft(1), Is.EqualTo("技能树\n火球"));
        Assert.That(BuildPageScanner.Append(new(Skills:"手填"), 1, scanner.Draft(1)).Skills,
            Is.EqualTo("手填\n技能树\n火球"));
    }
}
