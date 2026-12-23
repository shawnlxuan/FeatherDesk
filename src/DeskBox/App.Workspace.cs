using DeskBox.Models;
using DeskBox.Platform;
using DeskBox.Services;
using System.Runtime.CompilerServices;

namespace DeskBox;

public partial class App
{
    private bool _changingWorkspace;
    private sealed record FileHandle(Guid Key);
    private readonly ConditionalWeakTable<WidgetItem, FileHandle> _workspaceItems = new();

    private async Task<WorkspaceReply> ExecuteWorkspaceAsync(WorkspaceRequest request)
    {
        if (IsShuttingDown || WidgetManager is not { } manager)
            throw new InvalidOperationException("Workspace unavailable");
        var state = WorkspacePreferences.Current;
        string L(string zh, string en) => LocalizationService.IsChinese ? zh : en;
        switch (request.Operation)
        {
            case WorkspaceOperation.Read:
                break;
            case WorkspaceOperation.ApplyDesktop when request.Desktop is { } options:
                await ApplyDesktopWorkspaceAsync(options.Enabled, options.HideIcons, options.IncludeShared, options.AutoSort);
                break;
            case WorkspaceOperation.ShowDesktop when DesktopMapping() is { } map:
                if (!await manager.ShowWidgetAsync(map.Id))
                    throw new InvalidOperationException(L("无法显示桌面格子", "Desktop widget unavailable"));
                break;
            case WorkspaceOperation.ApplyLayout:
            case WorkspaceOperation.RestoreBaseline:
            case WorkspaceOperation.SaveBaseline:
            {
                var draft = (request.Layout ?? throw new InvalidDataException()).Apply(state);
                if (request.Operation == WorkspaceOperation.SaveBaseline)
                {
                    var current = WidgetTopologyLayoutService.SnapshotWorkspace(SettingsService.Settings);
                    if (current.Count == 0)
                        throw new InvalidOperationException(L("没有可保存的卡片", "No active cards"));
                    (draft with { Baseline = current, UseBaseline = true, Saved = DateTimeOffset.UtcNow }).Save();
                    break;
                }
                if (request.Operation == WorkspaceOperation.RestoreBaseline)
                {
                    if (state.Baseline.Count == 0) throw new InvalidOperationException("No baseline");
                    draft = draft with { UseBaseline = true, Saved = DateTimeOffset.UtcNow };
                }
                await manager.ApplyWorkspaceLayoutAsync(draft);
                break;
            }
            case WorkspaceOperation.UndoLayout:
                if (!manager.HasWorkspaceUndo) throw new InvalidOperationException("No layout to undo");
                manager.UndoWorkspaceLayout();
                break;
            case WorkspaceOperation.RefreshFiles when state.Takeover && state.DesktopId is { } id:
                await manager.RefreshFileWidgetAsync(id);
                break;
            case WorkspaceOperation.CreateCategory:
            case WorkspaceOperation.AssignCategory:
            {
                if (!state.Takeover || state.DesktopId is not { } root ||
                    manager.WorkspaceFiles(root) is not { IsWorkspaceDesktop: true } files)
                    throw new InvalidOperationException(L("请先回到桌面根目录", "Return to the desktop root first"));
                if (request.Operation == WorkspaceOperation.CreateCategory)
                {
                    if (request.Category is not { Length: > 0 and <= 32 } name ||
                        !files.EditTags(book => book.Save(null, name, book.Tags.Count % FileTagCatalog.ColorCount, true)))
                        throw new InvalidOperationException(L("分类名称为空或重复", "Empty or duplicate name"));
                    break;
                }

                // Resolve only the exact live item objects previously listed to Settings.
                // A deleted/replaced file with the same path must never inherit a stale drop.
                var keys = request.Items?.ToHashSet();
                if (keys == null || keys.Count == 0 || request.Category is not { } tag)
                    throw new InvalidOperationException(L("请先选择文件", "Select files first"));
                var selected = files.Items.Where(i => _workspaceItems.TryGetValue(i, out var handle)
                    && keys.Contains(handle.Key)).ToArray();
                if (selected.Length != keys.Count || !await files.MoveToDesktopCategoryAsync(selected, tag))
                    throw new InvalidOperationException(L("文件已变更或无法确认身份，请刷新。", "File identity changed. Refresh and retry."));
                break;
            }
            default:
                throw new InvalidOperationException(L("工作区已变更，请刷新。", "Workspace changed. Refresh and retry."));
        }

        state = WorkspacePreferences.Current;
        var reply = new WorkspaceReply(state, DesktopMapping() != null, manager.HasWorkspaceUndo);
        if (!request.IncludeCategories || !state.Takeover || state.DesktopId is not { } desktop ||
            manager.WorkspaceFiles(desktop) is not { IsWorkspaceDesktop: true } vm) return reply;

        var tags = vm.Tags;
        var sections = DesktopCategories.Project(vm.Items, tags,
            item => FileTagCatalog.Resolve(vm.Config, item.TagIdentity), state.AutoSort, LocalizationService.IsChinese);
        var names = new Dictionary<WidgetItem, List<string>>();
        foreach (var section in sections)
        foreach (var member in section.Members)
        {
            if (!names.TryGetValue(member, out var labels)) names[member] = labels = [];
            labels.Add(section.Title);
        }
        return reply with
        {
            Files = vm.Items.Select(file => new WorkspaceFile(
                _workspaceItems.GetValue(file, static _ => new FileHandle(Guid.NewGuid())).Key,
                file.Name + "  ·  " + string.Join(", ", names.GetValueOrDefault(file) ?? []), file.Path)).ToArray(),
            Tags = tags.Tags.Select(t => new WorkspaceTag(t.Id, t.Name)).ToArray()
        };
    }

    private WidgetConfig? DesktopMapping()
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
