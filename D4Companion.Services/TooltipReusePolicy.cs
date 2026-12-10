using System.Drawing;

namespace D4Companion.Services;

internal static class TooltipReusePolicy
{
    // Controller selection can change without mouse movement, so it cannot establish continuity.
    public static bool IsSameHover(Point current, Point? previous, bool controllerMode) =>
        !controllerMode && previous.HasValue && previous.Value == current;

    public static bool IsCacheFresh(TimeSpan age) => age >= TimeSpan.Zero && age < TimeSpan.FromMilliseconds(500);

    public static bool CanCarryType(Point current, Point? previous, bool controllerMode,
        Rectangle previousTooltip, Rectangle currentTooltip) =>
        IsSameHover(current, previous, controllerMode) &&
        !previousTooltip.IsEmpty && !currentTooltip.IsEmpty &&
        previousTooltip.X == currentTooltip.X && previousTooltip.Width == currentTooltip.Width;
}
