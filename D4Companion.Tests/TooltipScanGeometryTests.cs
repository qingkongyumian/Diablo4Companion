using System.Drawing;
using D4Companion.Helpers;

namespace D4Companion.Tests
{
    public class TooltipScanGeometryTests
    {
        [TestCase(800, 600, 400, 750, 50, false, 0, 300, 800, 300)]
        [TestCase(3840, 2160, 0, 750, 50, false, 0, 1080, 1875, 1080)]
        [TestCase(3840, 2160, 4000, 750, 50, false, 1965, 1080, 1875, 1080)]
        [TestCase(800, 600, -100, 750, 150, false, 0, 0, 800, 600)]
        [TestCase(800, 600, 0, 750, 50, true, 0, 0, 800, 600)]
        [TestCase(0, 600, 0, 750, 50, false, 0, 0, 0, 0)]
        public void ScanRectangleStaysInsideCapture(int width, int height, int mouseX, int tooltipWidth,
            int scanHeightPercent, bool controllerMode, int x, int y, int expectedWidth, int expectedHeight)
        {
            Assert.That(TooltipScanGeometry.GetScanRectangle(width, height, mouseX, tooltipWidth, scanHeightPercent, controllerMode),
                Is.EqualTo(new Rectangle(x, y, expectedWidth, expectedHeight)));
        }
    }
}
