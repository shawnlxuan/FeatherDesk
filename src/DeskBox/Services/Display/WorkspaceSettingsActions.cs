namespace DeskBox.Services;

// The settings host has no access to live widgets or Explorer state. Only the main
// process may mutate these, regardless of which process renders Settings.
internal interface IWorkspaceSettingsActions
{
    Task<WorkspaceReply> ExecuteWorkspaceAsync(WorkspaceRequest request);
}

internal enum WorkspaceOperation
{
    Read, ApplyDesktop, ShowDesktop, RefreshFiles, CreateCategory, AssignCategory,
    ApplyLayout, SaveBaseline, RestoreBaseline, UndoLayout
}

internal sealed record DesktopOptions(bool Enabled, bool HideIcons, bool IncludeShared, bool AutoSort);
internal sealed record LayoutOptions(int MinPercent, int MaxPercent, int Gap, bool RememberEdits)
{
    internal WorkspacePreferences Apply(WorkspacePreferences current)
    {
        if (MinPercent is < 50 or > 100 || MaxPercent is < 100 or > 175 || Gap is < 0 or > 32)
            throw new ArgumentOutOfRangeException(nameof(LayoutOptions));
        return current with { MinPercent = MinPercent, MaxPercent = MaxPercent, Gap = Gap, RememberEdits = RememberEdits };
    }
}

internal sealed record WorkspaceRequest(WorkspaceOperation Operation, bool IncludeCategories = false,
    DesktopOptions? Desktop = null, LayoutOptions? Layout = null, string? Category = null, Guid[]? Items = null);

public sealed record WorkspaceFile(Guid Key, string Label, string Path);
internal sealed record WorkspaceTag(string Id, string Name);
internal sealed record WorkspaceReply(WorkspacePreferences State, bool Mapped, bool CanUndo,
    WorkspaceFile[]? Files = null, WorkspaceTag[]? Tags = null, string? LayoutJson = null);
