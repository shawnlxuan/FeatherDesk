using DeskBox.Models;

namespace DeskBox.Services;

internal sealed partial class WidgetTopologyLayoutService
{
    private static void ApplyAdaptiveWorkspace(WidgetTopologyLayoutProfile profile,
        List<(string SurfaceId, WidgetConfig Config, WidgetGroupConfig? Group,
            WidgetSurfaceLayoutProfile Layout, bool IsBorrowedFallback)> realized)
    {
        var state = WorkspacePreferences.Current;
        foreach (var monitor in profile.Monitors)
        {
            List<AdaptiveWorkspace.Card> cards = [];
            Dictionary<string, WidgetSurfaceLayoutProfile> layouts = new(StringComparer.Ordinal);
            foreach (var (id, config, group, layout, borrowed) in realized)
            {
                if (group is null && config.IsDisabled ||
                    ResolveRealizationMonitor(layout, profile.Monitors) != monitor) continue;
                var original = profile.Surfaces[id];
                var source = SelectWorkspaceSource(id, original, monitor, state);
                if (source is null) continue;
                // Keep authored coordinates intact across round trips and passive captures.
                layout.Reference ??= UsableAuthoredReference(original, monitor)?.Clone();
                cards.Add(new(id, source, IsSizeLockedSurface(config, group),
                    group?.IsPositionLocked ?? config.IsPositionLocked, borrowed));
                layouts[id] = layout;
            }
            double dpi = NormalizeScale(monitor.DpiScale);
            var positions = AdaptiveWorkspace.Arrange(cards, monitor.WorkAreaWidth, monitor.WorkAreaHeight, dpi, state.Options);
            foreach (var card in cards)
            {
                if (!positions.TryGetValue(card.Id, out var box)) continue;
                var layout = layouts[card.Id];
                var source = card.Source;
                layout.PositionAnchor = source.PositionAnchor;
                layout.Width = box.Width / dpi;
                layout.Height = box.Height / dpi;
                layout.PositionMarginX = (IsFarAnchorX(source.PositionAnchor) ? monitor.WorkAreaWidth - box.Right : box.X) / dpi;
                layout.PositionMarginY = (IsFarAnchorY(source.PositionAnchor) ? monitor.WorkAreaHeight - box.Bottom : box.Y) / dpi;
                layout.X = monitor.WorkAreaX + box.X;
                layout.Y = monitor.WorkAreaY + box.Y;
                if (layout.CompactPlacement is not { } compact ||
                    source.CompactPositionAnchor is not { } anchor ||
                    source.CompactPositionMarginX is not double cx ||
                    source.CompactPositionMarginY is not double cy) continue;
                var old = PlaceRect(source, source.FrameWidth, source.FrameHeight);
                var (w, h) = EffectiveWorkArea(monitor);
                // Preserve a deliberately offset capsule relative to its card's anchored edge.
                double x = IsFarAnchorX(anchor)
                    ? w - box.Right / dpi + (cx - (source.FrameWidth - old.Right)) * layout.Width / Math.Max(1, source.Width)
                    : box.X / dpi + (cx - old.Left) * layout.Width / Math.Max(1, source.Width);
                double y = IsFarAnchorY(anchor)
                    ? h - box.Bottom / dpi + (cy - (source.FrameHeight - old.Bottom)) * layout.Height / Math.Max(1, source.Height)
                    : box.Y / dpi + (cy - old.Top) * layout.Height / Math.Max(1, source.Height);
                compact.PositionAnchor = anchor;
                compact.PositionMarginX = Math.Clamp(x, 0, Math.Max(0, w - 20));
                compact.PositionMarginY = Math.Clamp(y, 0, Math.Max(0, h - 20));
            }
        }
    }

    private static WidgetSurfaceLayoutReference? SelectWorkspaceSource(string id,
        WidgetSurfaceLayoutProfile entry, WidgetTopologyMonitorProfile monitor, WorkspacePreferences state)
    {
        var tuned = FrameTuningFor(entry, monitor);
        if (state.Baseline.TryGetValue(id, out var source) && state.UseBaseline &&
            (!state.RememberEdits || (tuned?.AuthoredAtUtc ?? entry.AuthoredAtUtc ?? DateTimeOffset.MinValue) <= state.Saved))
            return source;
        return tuned ?? UsableAuthoredReference(entry, monitor);
    }

    internal static Dictionary<string, WidgetSurfaceLayoutReference> SnapshotWorkspace(AppSettings settings)
    {
        Dictionary<string, WidgetSurfaceLayoutReference> result = new(StringComparer.Ordinal);
        if (!settings.WidgetTopologyLayouts.TryGetValue(settings.ActiveWidgetTopologyKey ?? "", out var profile))
            return result;
        foreach (var (id, config, group) in EnumerateSurfaces(settings))
        {
            if (group is null && config.IsDisabled) continue;
            var captured = group is null ? CaptureWidgetLayout(config, profile.Monitors) : CaptureGroupLayout(group, profile.Monitors);
            if (ResolveRealizationMonitor(captured, profile.Monitors) is { } monitor &&
                DeriveReference(captured, monitor) is { } reference) result[id] = reference;
        }
        return result;
    }
}
