using DeskBox.Models;
using DeskBox.Platform;
using DeskBox.Services;
using DeskBox.Views;

namespace DeskBox;

public partial class App
{
    private FeatherWorkspaceWindow? _workspaceWindow;
    private bool _changingWorkspace;

    private void OpenFeatherWorkspace()
    {
        if (_workspaceWindow is null)
        {
            _workspaceWindow = new FeatherWorkspaceWindow(this);
            _workspaceWindow.Closed += (_, _) => _workspaceWindow = null;
        }
        _workspaceWindow.Activate();
    }

    internal WidgetConfig? DesktopMapping()
    {
        string desktop = global::DeskBox.Services.FileService.GetDesktopPaths().UserDesktop;
        return SettingsService.Settings.WidgetLayout.Widgets.FirstOrDefault(w =>
            w.WidgetKind == WidgetKind.File && !w.FollowsDefaultStoragePath &&
            !string.IsNullOrWhiteSpace(w.MappedFolderPath) &&
            string.Equals(Path.TrimEndingDirectorySeparator(w.MappedFolderPath),
                Path.TrimEndingDirectorySeparator(desktop), StringComparison.OrdinalIgnoreCase));
    }

    private void RestoreDesktopWorkspace()
    {
        if (IsShuttingDown) return;
        SettingsService.SettingsChanged += CheckWorkspaceMapping;
        var current = WorkspacePreferences.Current;
        try
        {
            // A persisted claim means the last session did not restore Explorer.
            // Recover first and require explicit reactivation after an abnormal exit.
            if (current.OwnsIconChange)
            {
                ReleaseWorkspaceIcons();
                (WorkspacePreferences.Current with { Takeover = false }).Save();
                return;
            }
            if (!current.Takeover) return;
            if (DesktopMapping() is not { IsDisabled: false } map || map.Id != current.DesktopId)
            {
                (current with { Takeover = false }).Save();
                return;
            }
            ClaimWorkspaceIcons();
        }
        catch (Exception e) { Log($"[Workspace] Startup: {e.Message}"); }
    }

    private void CheckWorkspaceMapping()
    {
        if (IsShuttingDown || _changingWorkspace || !WorkspacePreferences.Current.Takeover) return;
        UiDispatcherQueue.TryEnqueue(() =>
        {
            if (IsShuttingDown || _changingWorkspace || !WorkspacePreferences.Current.Takeover) return;
            if (DesktopMapping() is { IsDisabled: false } map && map.Id == WorkspacePreferences.Current.DesktopId) return;
            try
            {
                ReleaseWorkspaceIcons();
                (WorkspacePreferences.Current with { Takeover = false }).Save();
                DesktopAutoOrganizationWatcher?.RefreshWorkspacePolicy();
            }
            catch (Exception e) { Log($"[Workspace] Missing mapping: {e.Message}"); }
        });
    }

    private static void ClaimWorkspaceIcons()
    {
        var state = WorkspacePreferences.Current;
        if (!state.Takeover || !state.HideIcons || DesktopIconPositionInterop.ReadOrSetHidden(null)) return;
        (state with { OwnsIconChange = true }).Save();
        try { DesktopIconPositionInterop.ReadOrSetHidden(true); }
        catch
        {
            ReleaseWorkspaceIcons();
            throw;
        }
    }

    private static void ReleaseWorkspaceIcons()
    {
        var state = WorkspacePreferences.Current;
        if (!state.OwnsIconChange) return;
        try
        {
            DesktopIconPositionInterop.ReadOrSetHidden(false);
            (state with { OwnsIconChange = false }).Save();
        }
        catch (Exception e) { Log($"[Workspace] Explorer restore pending: {e.Message}"); }
    }

    internal async Task ApplyDesktopWorkspaceAsync(bool enabled, bool hide, bool shared, bool automatic)
    {
        if (_changingWorkspace || IsShuttingDown || WidgetManager is not { } manager)
            throw new InvalidOperationException("Workspace unavailable");
        _changingWorkspace = true;
        var previous = WorkspacePreferences.Current;
        try
        {
            var map = DesktopMapping();
            if (enabled)
            {
                var (desktop, common) = global::DeskBox.Services.FileService.GetDesktopPaths();
                if (!await Task.Run(() => Directory.Exists(desktop) && (!shared || Directory.Exists(common))))
                    throw new DirectoryNotFoundException("Desktop location unavailable");
                if (map == null)
                {
                    await manager.CreateFolderWidgetAsync(desktop);
                    map = DesktopMapping();
                }
                if (map == null || map.IsDisabled || !await manager.ShowWidgetAsync(map.Id))
                    throw new InvalidOperationException("Desktop mapping unavailable");
                DesktopCategories.Seed(map, LocalizationService.IsChinese);
                map.Metadata.Remove("FeatherDesk.ManualGrouping");
                await SettingsService.SaveAsync();
            }
            if (IsShuttingDown) return;
            if (!enabled || !hide)
            {
                ReleaseWorkspaceIcons();
                if (WorkspacePreferences.Current.OwnsIconChange)
                    throw new InvalidOperationException("Explorer is unavailable. Restore icons from the desktop View menu.");
            }
            (WorkspacePreferences.Current with { Takeover = enabled, HideIcons = hide,
                DesktopId = map?.Id, IncludeShared = shared, AutoSort = automatic }).Save();
            DesktopAutoOrganizationWatcher?.RefreshWorkspacePolicy();
            if (map != null) await manager.RefreshFileWidgetAsync(map.Id);
            if (!IsShuttingDown && enabled) ClaimWorkspaceIcons();
        }
        catch
        {
            if (!IsShuttingDown)
            {
                (previous with { OwnsIconChange = WorkspacePreferences.Current.OwnsIconChange }).Save();
                DesktopAutoOrganizationWatcher?.RefreshWorkspacePolicy();
            }
            throw;
        }
        finally { _changingWorkspace = false; }
    }
}
