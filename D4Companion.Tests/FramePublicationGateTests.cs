using D4Companion.Services;
using NUnit.Framework;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace D4Companion.Tests;

[TestFixture]
public class FramePublicationGateTests
{
    [Test]
    public async Task CaptureLossClearsOverlayAndRejectsInFlightResult()
    {
        var gate = new FramePublicationGate();
        var displayed = new List<string>();
        gate.SetEnabled(true, () => displayed.Add("empty"));
        Assert.That(gate.TryGetGeneration(out long generation), Is.True);
        using var finishOcr = new ManualResetEventSlim();
        var pending = Task.Run(() =>
        {
            finishOcr.Wait();
            return gate.TryPublish(generation, () => displayed.Add("old item"));
        });

        gate.Invalidate(() => displayed.Add("empty"));
        finishOcr.Set();

        Assert.That(await pending, Is.False);
        Assert.That(displayed, Is.EqualTo(new[] { "empty" }));
        Assert.That(gate.TryGetGeneration(out long freshGeneration), Is.True);
        Assert.That(gate.TryPublish(freshGeneration, () => displayed.Add("new item")), Is.True);
        Assert.That(displayed, Is.EqualTo(new[] { "empty", "new item" }));
    }

    [Test]
    public void DisableAndReenableRejectsResultsFromPreviousSession()
    {
        var gate = new FramePublicationGate();
        var displayed = new List<string>();
        gate.SetEnabled(true, () => displayed.Add("empty"));
        Assert.That(gate.TryGetGeneration(out long generation), Is.True);

        gate.SetEnabled(false, () => displayed.Add("empty"));
        Assert.That(gate.TryGetGeneration(out _), Is.False);
        gate.SetEnabled(true, () => displayed.Add("unexpected clear"));

        Assert.That(gate.TryPublish(generation, () => displayed.Add("old item")), Is.False);
        Assert.That(displayed, Is.EqualTo(new[] { "empty" }));
    }
}
