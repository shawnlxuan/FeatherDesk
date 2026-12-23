using DeskBox.Models;

namespace DeskBox.Services;

internal sealed partial class WidgetTopologyLayoutService
{
    private static void ApplyAdaptiveWorkspace(AppSettings settings, WidgetTopologyLayoutProfile profile,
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
                if (WorkspaceCard(settings, id, config, group, source, borrowed) is not { } card) continue;
                cards.Add(card);
                layouts[id] = layout;
            }
            double dpi = NormalizeScale(monitor.DpiScale);
            var positions = AdaptiveWorkspace.Arrange(cards, monitor.WorkAreaWidth, monitor.WorkAreaHeight, dpi, state.Options);
            foreach (var card in cards)
            {
                if (!positions.TryGetValue(card.Id, out var visible)) continue;
                var box = AdaptiveWorkspace.ExpandedBounds(card, visible, monitor.WorkAreaWidth,
                    monitor.WorkAreaHeight, dpi, state.Options);
                var layout = layouts[card.Id];
                var source = card.Source;
                layout.PositionAnchor = source.PositionAnchor;
                layout.Width = box.Width / dpi;
                layout.Height = box.Height / dpi;
                layout.PositionMarginX = (IsFarAnchorX(source.PositionAnchor) ? monitor.WorkAreaWidth - box.Right : box.X) / dpi;
                layout.PositionMarginY = (IsFarAnchorY(source.PositionAnchor) ? monitor.WorkAreaHeight - box.Bottom : box.Y) / dpi;
                layout.X = monitor.WorkAreaX + box.X;
                layout.Y = monitor.WorkAreaY + box.Y;
                if (card.Compact is { } capsule)
                {
                    var placement = layout.CompactPlacement ??= new WidgetCompactPlacement();
                    placement.PositionAnchor = capsule.Anchor;
                    placement.PositionMarginX = (IsFarAnchorX(capsule.Anchor)
                        ? monitor.WorkAreaWidth - visible.Right : visible.X) / dpi;
                    placement.PositionMarginY = (IsFarAnchorY(capsule.Anchor)
                        ? monitor.WorkAreaHeight - visible.Bottom : visible.Y) / dpi;
                    placement.X = monitor.WorkAreaX + visible.X;
                    placement.Y = monitor.WorkAreaY + visible.Y;
                    placement.PositionMonitorKey = layout.PositionMonitorKey;
                    placement.PositionMonitorDeviceName = layout.PositionMonitorDeviceName;
                    placement.PositionMonitorStableId = layout.PositionMonitorStableId;
                    placement.PositionMonitorWasPrimary = layout.PositionMonitorWasPrimary;
                    continue;
                }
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

    private static AdaptiveWorkspace.Card? WorkspaceCard(AppSettings settings, string id,
        WidgetConfig config, WidgetGroupConfig? group, WidgetSurfaceLayoutReference source, bool borrowed)
    {
        var shell = settings.WidgetShell;
        if (group is not null)
        {
            config = settings.WidgetLayout.Widgets.FirstOrDefault(w => w.Id == group.ActiveMemberId) ?? config;
        }
        var behavior = group == null
            ? WidgetCollapseBehaviorNames.Resolve(config, shell.WidgetCollapseBehavior)
            : WidgetCollapseBehaviorNames.Normalize(group.CollapseBehavior,
                WidgetCollapseBehaviorNames.Normalize(shell.WidgetCollapseBehavior));
        bool collapsed = behavior == WidgetCollapseBehavior.Smart ||
            (behavior == WidgetCollapseBehavior.Click && (group?.IsCollapsed ?? config.IsCollapsed));
        AdaptiveWorkspace.Capsule? capsule = null;
        if (collapsed)
        {
            // Docked capsules already have a single owner for their placement.
            if (SettingsService.NormalizeWidgetCapsuleArrangementMode(shell.WidgetCapsuleArrangementMode)
                != SettingsService.WidgetCapsuleArrangementFree) return null;
            var direction = WidgetCompactExpansionDirectionPolicy.NormalizeOverride(group?.CompactExpansionDirection)
                ?? WidgetCompactExpansionDirectionPolicy.ResolveEffective(config, shell.WidgetCompactExpansionDirection);
            var anchor = source.CompactPositionAnchor ??
                WidgetCompactExpansionDirectionPolicy.ResolveDerivedPositionAnchor(source.PositionAnchor, direction);
            var mode = WidgetCompactPrivacyPolicy.ResolveContentMode(shell.WidgetCompactContentMode,
                shell.WidgetCompactHideSensitiveContent, config.WidgetKind);
            double? width = SettingsService.NormalizeWidgetCompactWidthMode(shell.WidgetCompactWidthMode)
                == SettingsService.WidgetCompactWidthModeAligned ? null :
                WidgetCompactBoundsCalculator.ResolveLogicalWidth(mode, config.WidgetKind, config.CompactWidth);
            capsule = new(anchor, width, WidgetCompactBoundsCalculator.EffectiveHeight(shell));
        }
        return new AdaptiveWorkspace.Card(id, source, IsSizeLockedSurface(config, group),
            group?.IsPositionLocked ?? config.IsPositionLocked, borrowed, capsule,
            FlexibleHeight: config.WidgetKind == WidgetKind.File);
    }

    internal static List<AdaptiveWorkspace.Card> PreviewWorkspace(AppSettings settings, WorkspacePreferences state)
    {
        List<AdaptiveWorkspace.Card> cards = [];
        if (!settings.WidgetTopologyLayouts.TryGetValue(settings.ActiveWidgetTopologyKey ?? "", out var profile))
            return cards;
        foreach (var (id, config, group) in EnumerateSurfaces(settings))
        {
            if (group == null && config.IsDisabled) continue;
            var entry = profile.Surfaces.GetValueOrDefault(id) ?? (group == null
                ? CaptureWidgetLayout(config, profile.Monitors) : CaptureGroupLayout(group, profile.Monitors));
            if (ResolveRealizationMonitor(entry, profile.Monitors) is not { } monitor ||
                SelectWorkspaceSource(id, entry, monitor, state) is not { } source) continue;
            if (WorkspaceCard(settings, id, config, group, source, false) is { } card) cards.Add(card);
        }
        return cards;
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
