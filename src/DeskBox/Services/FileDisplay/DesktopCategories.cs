using DeskBox.Models;

namespace DeskBox.Services;

internal static class DesktopCategories
{
    // Stable keys allow automatic and manual classifications to share the normal tag editor.
    internal const string Inbox = "7de31ba16dd34e55b61ea2202100f001";
    internal const string Apps = "7de31ba16dd34e55b61ea2202100f002";
    internal const string Docs = "7de31ba16dd34e55b61ea2202100f003";
    internal const string Photos = "7de31ba16dd34e55b61ea2202100f004";
    internal const string Folders = "7de31ba16dd34e55b61ea2202100f005";

    internal static void Seed(WidgetConfig config, bool zh)
    {
        if (config.Metadata.ContainsKey("FeatherDesk.Categories")) return;
        var catalog = FileTagCatalog.Decode(config.Metadata.GetValueOrDefault(FileTagCatalog.MetadataKey))
            ?? throw new InvalidDataException("Cannot safely edit the widget tag catalog");
        Add(Inbox, zh ? "收件箱" : "Inbox", 0);
        Add(Apps, zh ? "应用" : "Apps", 1);
        Add(Docs, zh ? "文档" : "Documents", 2);
        Add(Photos, zh ? "图片" : "Images", 3);
        Add(Folders, zh ? "文件夹" : "Folders", 4);
        FileTagCatalog.Store(config, catalog.Encode());
        config.Metadata["FeatherDesk.Categories"] = "1";

        void Add(string id, string title, int color)
        {
            if (catalog.Find(id) != null) return;
            if (catalog.Tags.Any(t => t.Name == title)) title += " · Desktop";
            catalog.Tags.Add(new FileTag { Id = id, Name = title, Color = color });
        }
    }

    internal static string Category(string path, bool folder)
    {
        if (folder) return Folders;
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".lnk" or ".url" or ".exe" or ".appref-ms" or ".msc" => Apps,
            ".doc" or ".docx" or ".pdf" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or
            ".txt" or ".rtf" or ".csv" or ".md" or ".odt" => Docs,
            ".jpg" or ".png" or ".gif" or ".jpeg" or ".webp" or ".heic" or ".bmp" or
            ".tif" or ".tiff" or ".svg" or ".avif" => Photos,
            _ => Inbox
        };
    }

    internal static IReadOnlyList<FileSectionData> Project(IEnumerable<WidgetItem> items,
        FileTagCatalog catalog, Func<WidgetItem, string?> identity, bool automatic, bool zh)
    {
        var buckets = catalog.Tags.ToDictionary(t => t.Id, _ => new List<WidgetItem>(), StringComparer.Ordinal);
        buckets.TryAdd(Inbox, []);
        bool hasManual = catalog.Tags.Any(t => t.Members.Count != 0);
        foreach (WidgetItem item in items)
        {
            bool tagged = false;
            if (hasManual && identity(item) is { Length: > 0 } key)
            {
                foreach (var tag in catalog.Tags)
                {
                    if (!tag.Members.Contains(key)) continue;
                    buckets[tag.Id].Add(item);
                    tagged = true;
                }
            }
            if (tagged) continue;
            string id = automatic ? Category(item.Path, item.IsFolder) : Inbox;
            (buckets.GetValueOrDefault(id) ?? buckets[Inbox]).Add(item);
        }
        var result = catalog.Tags.Select(t =>
            new FileSectionData(t.Id, t.Name, [.. buckets[t.Id]], t.Color, t.Pinned)).ToList();
        if (catalog.Find(Inbox) == null)
            result.Insert(0, new FileSectionData(Inbox, zh ? "收件箱" : "Inbox", [.. buckets[Inbox]]));
        return result;
    }
}
