using System.Text.Json;
using System.Text.Json.Serialization;
using DeskBox.Models;

namespace DeskBox.Services;

internal sealed record WorkspacePreferences
{
    internal static WorkspacePreferences Current { get; private set; } = new();
    private static string Storage => Path.Combine(DeskBoxDataPathService.Current.DataDirectory, "featherdesk-workspace.json");
    public bool Takeover { get; init; }
    public bool HideIcons { get; init; } = true;
    public bool AutoSort { get; init; } = true;
    public bool IncludeShared { get; init; } = true;
    public bool RememberEdits { get; init; } = true;
    public bool UseBaseline { get; init; } = true;
    public string? DesktopId { get; init; }
    public bool OwnsIconChange { get; init; }
    public int MinPercent { get; init; } = 75;
    public int MaxPercent { get; init; } = 130;
    public int Gap { get; init; } = 8;
    public DateTimeOffset Saved { get; init; }
    public Dictionary<string, WidgetSurfaceLayoutReference> Baseline { get; init; } = [];
    internal AdaptiveWorkspace.Options Options => new(Math.Clamp(MinPercent, 50, 100) / 100d,
        Math.Clamp(MaxPercent, 100, 175) / 100d, Math.Clamp(Gap, 0, 32));

    internal static void Load()
    {
        try
        {
            if (File.Exists(Storage))
                Current = Decode(File.ReadAllBytes(Storage));
        }
        catch (Exception e)
        {
            App.Log($"[Workspace] Could not read preferences: {e.Message}");
        }
    }

    internal static WorkspacePreferences Decode(byte[] bytes)
    {
        var state = JsonSerializer.Deserialize(bytes, WorkspaceJson.Default.WorkspacePreferences)
            ?? throw new InvalidDataException("Missing workspace settings");
        if (state.Baseline == null || state.Baseline.Values.Any(r => r == null ||
            r.FrameWidth <= 0 || r.FrameHeight <= 0 || r.Width <= 0 || r.Height <= 0))
            throw new InvalidDataException("Invalid workspace reference");
        return state;
    }

    internal void Save()
    {
        string path = Storage;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this, WorkspaceJson.Default.WorkspacePreferences));
            File.Move(temp, path, true);
            Current = this;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

[JsonSerializable(typeof(WorkspaceRequest))]
[JsonSerializable(typeof(WorkspaceReply))]
[JsonSerializable(typeof(WorkspacePreferences))]
internal sealed partial class WorkspaceJson : JsonSerializerContext { }
