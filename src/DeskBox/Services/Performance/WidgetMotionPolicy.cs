using System.Numerics;

namespace DeskBox.Services.Performance;

internal static class WidgetMotionPolicy
{
    // Opt in while validating native shadows, Mica and edge clipping on real
    // displays. A Visual can move inside its HWND but cannot move its shadow.
    private static readonly bool UseVisualSlides =
        Environment.GetEnvironmentVariable("FEATHERDESK_COMPOSITION_SLIDE") == "1";

    internal static Vector2 ShortSlide(double x, double y, double scale) =>
        ResolveVisualOffset(UseVisualSlides, x, y, scale);

    internal static Vector2 ResolveVisualOffset(bool enabled, double x, double y, double scale)
    {
        if (!enabled || !double.IsFinite(scale) || scale <= 0 ||
            !double.IsFinite(x) || !double.IsFinite(y) ||
            Math.Max(Math.Abs(x), Math.Abs(y)) > WidgetAnimationSettings.ShortSlideDistanceDip * scale + 0.5)
            return Vector2.Zero;

        return new((float)(x / scale), (float)(y / scale));
    }

    // Give input, layout and native position commits part of the same frame.
    internal static double PrimeBudgetMs(double frameMs, bool urgent)
    {
        if (!double.IsFinite(frameMs) || frameMs <= 0) frameMs = 1000d / 60;
        return urgent
            ? Math.Clamp(frameMs * 0.60, 1, 10)
            : Math.Clamp(frameMs * 0.25, 0.5, 4);
    }
}
