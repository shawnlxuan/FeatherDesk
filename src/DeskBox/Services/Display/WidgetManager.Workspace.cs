using DeskBox.Models;
using DeskBox.ViewModels;

namespace DeskBox.Services;

public sealed partial class WidgetManager
{
    private Action<AppSettings>? _workspaceUndo;
    internal bool HasWorkspaceUndo => _workspaceUndo != null;
    internal WidgetViewModel? WorkspaceFiles(string id) => FindLoadedFileWidgetAdapter(id)?.ViewModel;

    internal async Task ApplyWorkspaceLayoutAsync(WorkspacePreferences preferences)
    {
        var settings = _settingsService.Settings;
        var undo = WidgetTopologyLayoutService.CreateWorkspaceUndo(settings);
        preferences.Save();
        _workspaceUndo = undo;
        settings.WidgetLayout.WidgetDisplayScalingMode = SettingsService.WidgetDisplayScalingAdaptive;
        await RecalibrateDisplayLayoutAsync();
    }

    internal void UndoWorkspaceLayout()
    {
        if (_workspaceUndo is not { } undo) return;
        _settingsService.MutateGraphUnderLock(() => undo(_settingsService.Settings));
        _workspaceUndo = null;
        RepositionAllLoadedWindows();
        ScheduleCapsuleArrangementConsistencyCheck("workspace-undo");
        _settingsService.SaveDebounced(notifySubscribers: false);
        NotifyScreenHomeChangedAction?.Invoke();
    }
}

internal sealed partial class WidgetTopologyLayoutService
{
    internal static Action<AppSettings> CreateWorkspaceUndo(AppSettings settings)
    {
        var prefs = WorkspacePreferences.Current;
        string mode = settings.WidgetLayout.WidgetDisplayScalingMode;
        var key = settings.ActiveWidgetTopologyKey;
        if (string.IsNullOrWhiteSpace(key) || !settings.WidgetTopologyLayouts.TryGetValue(key, out var profile))
            throw new InvalidOperationException("No active display layout");
        var original = profile.Surfaces.ToDictionary(p => p.Key, p => CloneLayout(p.Value), StringComparer.Ordinal);
        var monitors = CloneMonitors(profile.Monitors);
        var positions = EnumerateSurfaces(settings).ToDictionary(s => s.SurfaceId,
            s => s.Group is null ? CaptureWidgetLayout(s.Config, monitors) : CaptureGroupLayout(s.Group, monitors));
        return current =>
        {
            if (current.ActiveWidgetTopologyKey != key || !current.WidgetTopologyLayouts.TryGetValue(key, out var active) ||
                !HaveSameProjectionMetadata(monitors, active.Monitors))
                throw new InvalidOperationException("Return to the previous display configuration before undoing");
            (WorkspacePreferences.Current with { Baseline = prefs.Baseline, Saved = prefs.Saved, UseBaseline = prefs.UseBaseline,
                RememberEdits = prefs.RememberEdits, MinPercent = prefs.MinPercent, MaxPercent = prefs.MaxPercent, Gap = prefs.Gap }).Save();
            current.WidgetLayout.WidgetDisplayScalingMode = mode;
            foreach (var (id, config, group) in EnumerateSurfaces(current))
            {
                if (!positions.TryGetValue(id, out var saved)) continue;
                if (original.TryGetValue(id, out var entry)) active.Surfaces[id] = entry;
                else active.Surfaces.Remove(id);
                if (group == null) ApplyToWidget(config, saved);
                else
                {
                    ApplyToGroup(group, saved);
                    foreach (var member in current.WidgetLayout.Widgets.Where(w => group.MemberIds.Contains(w.Id)))
                        ApplyToWidget(member, saved);
                }
            }
        };
    }
}
