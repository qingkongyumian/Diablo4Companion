using D4Companion.Services;
using NUnit.Framework;
using System;
using System.Drawing;

namespace D4Companion.Tests;

[TestFixture]
public class TooltipReusePolicyTests
{
    [Test]
    public void ReusesScrolledTitleOnlyForSameMouseHoverAndTooltipAnchor()
    {
        var cursor = new Point(400, 500);
        var before = new Rectangle(700, 0, 750, 1200);
        var scrolled = new Rectangle(700, 0, 750, 1000);

        Assert.That(TooltipReusePolicy.CanCarryType(cursor, cursor, false, before, scrolled), Is.True);
        Assert.That(TooltipReusePolicy.CanCarryType(new Point(401, 500), cursor, false, before, scrolled), Is.False);
        Assert.That(TooltipReusePolicy.CanCarryType(cursor, cursor, false, before, new Rectangle(710, 0, 750, 1000)), Is.False);
        Assert.That(TooltipReusePolicy.CanCarryType(cursor, cursor, true, before, scrolled), Is.False);
        Assert.That(TooltipReusePolicy.CanCarryType(cursor, null, false, before, scrolled), Is.False);
    }

    [Test]
    public void CannotDeduplicateNewMousePositionOrUnknownControllerSelection()
    {
        var previous = new Point(100, 100);
        Assert.That(TooltipReusePolicy.IsSameHover(previous, previous, false), Is.True);
        Assert.That(TooltipReusePolicy.IsSameHover(new Point(100, 101), previous, false), Is.False);
        Assert.That(TooltipReusePolicy.IsSameHover(previous, previous, true), Is.False);
    }

    [Test]
    public void CachedFrameExpiresEvenWhenMouseHasNotMoved()
    {
        Assert.That(TooltipReusePolicy.IsCacheFresh(TimeSpan.FromMilliseconds(499)), Is.True);
        Assert.That(TooltipReusePolicy.IsCacheFresh(TimeSpan.FromMilliseconds(500)), Is.False);
        Assert.That(TooltipReusePolicy.IsCacheFresh(TimeSpan.FromSeconds(8)), Is.False);
    }

    [Test]
    public void InvalidLargeOcrNumberDoesNotPreventReadingOtherPowerLines()
    {
        var result = OcrHandler.ParsePower("825 item power\n999999999999999999999999 corrupted line");
        Assert.That(result.TextClean, Is.EqualTo("825"));
        Assert.That(OcrHandler.ParsePower("999999999999999999999999").TextClean, Is.Empty);
        Assert.That(OcrHandler.ParsePower("99").TextClean, Is.Empty);
    }
}
