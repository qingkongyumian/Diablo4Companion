using System.Drawing;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Structure;

namespace D4Companion.Services;

internal static class TooltipBorderSearch
{
    // The first pass only proposes rectangles. The caller must confirm an item header with OCR.
    public static IReadOnlyList<Rectangle> Find(Image<Gray, byte> source, Rectangle search, int expectedWidth)
    {
        using var region = source.GetSubRect(search);
        double scale = Math.Min(1, 1050.0 / search.Width);
        using var small = region.Resize(scale, Inter.Area);
        using var edges = new Mat();
        CvInvoke.Canny(small, edges, 35, 95);

        int target = (int)(expectedWidth * scale);
        if (target < 35)
            return [];

        var lines = CvInvoke.HoughLinesP(edges, 1, Math.PI / 180, 38, target * 0.55, 12);
        var vertical = lines.Where(line => Math.Abs(line.P1.X - line.P2.X) <= 2)
            .Select(line => (X: (line.P1.X + line.P2.X) / 2, Top: Math.Min(line.P1.Y, line.P2.Y),
                Bottom: Math.Max(line.P1.Y, line.P2.Y)))
            .OrderByDescending(line => line.Bottom - line.Top).Take(75).OrderBy(line => line.X).ToArray();
        var horizontal = lines.Where(line => Math.Abs(line.P1.Y - line.P2.Y) <= 2)
            .Select(line => (Y: (line.P1.Y + line.P2.Y) / 2,
                Left: Math.Min(line.P1.X, line.P2.X), Right: Math.Max(line.P1.X, line.P2.X))).ToArray();

        var boxes = new List<(Rectangle Bounds, double Score)>();
        foreach (var left in vertical)
        foreach (var right in vertical)
        {
            int width = right.X - left.X;
            if (width < target * 0.65 || width > target * 1.25)
                continue;
            int bottom = Math.Min(left.Bottom, right.Bottom);
            int top = Math.Max(left.Top, right.Top);
            if (bottom - top < width * 0.65)
                continue;

            foreach (var edge in horizontal)
            {
                int tolerance = Math.Max(5, width / 9);
                if (Math.Abs(edge.Left - left.X) > tolerance || Math.Abs(edge.Right - right.X) > tolerance ||
                    edge.Y < top - tolerance || edge.Y > top + tolerance)
                    continue;

                int frameLeft = search.X + (int)(left.X / scale);
                int frameTop = search.Y + (int)(edge.Y / scale);
                int frameRight = search.X + (int)((right.X + 1) / scale);
                int frameBottom = search.Y + (int)((bottom + 1) / scale);
                var bounds = Rectangle.Intersect(search, Rectangle.FromLTRB(frameLeft, frameTop, frameRight, frameBottom));
                double score = (bottom - top) / (double)width
                    - Math.Abs(width - target) / (double)target
                    - (Math.Abs(edge.Left - left.X) + Math.Abs(edge.Right - right.X)) / (double)width;
                boxes.Add((bounds, score));
            }
        }

        var result = new List<Rectangle>();
        foreach (var box in boxes.OrderByDescending(box => box.Score))
        {
            if (result.Any(previous => Math.Abs(previous.X - box.Bounds.X) < expectedWidth / 8 &&
                    Math.Abs(previous.Y - box.Bounds.Y) < expectedWidth / 8))
                continue;

            result.Add(box.Bounds);
            if (result.Count == 4)
                break;
        }
        return result;
    }
}
