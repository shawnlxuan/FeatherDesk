namespace DeskBox.Services.ShellIntegration;

public static class ShellContextMenuConstants
{
    // Direct Sparse MSIX (`shawnlxuan.FeatherDesk.Shell`) CLSIDs
    public const string DirectItemMenuClsid = "3465C710-5B92-4D3E-9A11-2F6C8B40E101";
    public const string DirectBackgroundMenuClsid = "3465C711-5B92-4D3E-9A11-2F6C8B40E102";

    // Microsoft Store MSIX (`shawnlxuan.FeatherDesk`) CLSIDs
    public const string StoreItemMenuClsid = "3465C720-5B92-4D3E-9A11-2F6C8B40E201";
    public const string StoreBackgroundMenuClsid = "3465C721-5B92-4D3E-9A11-2F6C8B40E202";

    public const string DirectSparsePackageIdentityName = "shawnlxuan.FeatherDesk.Shell";
    public const string DirectSparsePackagePublisher = "CN=shawnlxuan";
    public const string DirectSparseMsixFileName = "DeskBox.Shell.msix";
    public const string ShellExtensionDllFileName = "deskbox_shell_ext.dll";

    public const string StateFileName = "shell-menu-state.json";
    public const string PendingImportsSubdirectoryName = "pending-shell-imports";
    public const string ShellQueueArgument = "--shell-queue";
    public const string ShellQueueProtocolUri = "featherdesk://shell-queue";
    public const string UnregisterSparseMsixArgument = "--unregister-shell-sparse-msix";

    public const string ActionSendToWidget = "send_to_widget";
    public const string ActionMoreWidgets = "more_widgets";
    public const string ActionCreateWidgetAndImport = "create_widget_and_import";
    public const string ActionMapFolders = "map_folders";
    public const string ActionOrganizeDesktop = "organize_desktop";
    public const string ActionCreateManagedWidget = "create_managed_widget";
    public const string ActionToggleWidgets = "toggle_widgets";
    public const string ActionOpenSettings = "open_settings";
}
