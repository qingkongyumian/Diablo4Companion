using System;
using System.Drawing;

namespace D4Companion.Helpers
{
    public static class TooltipScanGeometry
    {
        public static Rectangle GetScanRectangle(int width, int height, int mouseX, int tooltipWidth, int scanHeightPercent, bool controllerMode)
        {
            if (width <= 0 || height <= 0)
                return Rectangle.Empty;

            if (controllerMode)
                return new Rectangle(0, 0, width, height);

            int scanWidth = (int)Math.Min(width, Math.Max(1.0, tooltipWidth * 2.5));
            int scanHeight = (int)Math.Min(height, Math.Max(1.0, height * (scanHeightPercent / 100.0)));
            int scanX = (int)Math.Clamp((long)mouseX - scanWidth / 2, 0, width - scanWidth);
            return new Rectangle(scanX, height - scanHeight, scanWidth, scanHeight);
        }
    }
}
