using DeskBox.Models;
using DeskBox.Services;
using System.Text.Json;

namespace DeskBox.Tests;

public sealed class FeatherWorkspaceTests
{
    private static AdaptiveWorkspace.Card Card(string id, int x, int y, int w, int h) =>
        new(id, new WidgetSurfaceLayoutReference
        {
            FrameWidth = 1600, FrameHeight = 952,
            PositionAnchor = WidgetPositionAnchors.LeftTop,
            PositionMarginX = x, PositionMarginY = y,
            Width = w, Height = h
        });

    [Theory]
    [InlineData(3200, 1904, 2)]
    [InlineData(1920, 1032, 1)]
    [InlineData(2560, 1380, 1.25)]
    [InlineData(1080, 1872, 1.25)]
    [InlineData(1366, 720, 1.5)]
    public void ProjectKeepsCardsInBounds(int w, int h, double dpi)
    {
        var cards = new[] { Card("a",1021,67,250,273), Card("b",1279,67,309,130),
            Card("c",1279,121,309,526), Card("d",1021,348,250,300), Card("e",1022,10,565,640),
            Card("f",1279,654,312,289), Card("g",1021,654,250,289) };
        var boxes = AdaptiveWorkspace.Arrange(cards, w, h, dpi, AdaptiveWorkspace.Options.Default);
        Assert.Equal(cards.Length, boxes.Count);
        foreach (var c in cards)
        {
            var b = boxes[c.Id];
            Assert.InRange(b.X,0,w - b.Width);
            Assert.InRange(b.Y,0,h - b.Height);
            Assert.DoesNotContain(boxes, pair => pair.Key != c.Id && b.Intersects(pair.Value));
            Assert.InRange(Math.Abs(b.Width * c.Source.Height - b.Height * c.Source.Width),
                0, c.Source.Width + c.Source.Height);
        }
    }

    [Fact]
    public void UniformScaleKeepsAlignedEdgesAndOrder()
    {
        var a = Card("a", 1100, 24, 200, 140);
        var b = Card("b", 1310, 24, 280, 140);
        b.Source.PositionAnchor = WidgetPositionAnchors.RightTop;
        b.Source.PositionMarginX = 10;
        var boxes = AdaptiveWorkspace.Arrange([a, b], 2560, 1380, 1.25, AdaptiveWorkspace.Options.Default);
        double k = 1380d / 952;
        Assert.Equal(Math.Round(200 * k), boxes["a"].Width);
        Assert.Equal(Math.Round(280 * k), boxes["b"].Width);
        Assert.Equal(boxes["a"].Y, boxes["b"].Y);
        Assert.InRange(boxes["b"].X - boxes["a"].Right, 13, 16);
        Assert.InRange(2560 - boxes["b"].Right, 13, 16);
    }

    [Fact]
    public void BorrowedSurfaceYieldsToSizeLockedResident()
    {
        var a = Card("resident", 0, 0, 330, 300) with { SizeLocked = true };
        var b = Card("borrowed", 0, 0, 330, 300) with { Borrowed = true };
        var plan = AdaptiveWorkspace.Arrange([b, a], 2400, 1500, 1, AdaptiveWorkspace.Options.Default);
        Assert.Equal(new AdaptiveWorkspace.Box(0, 0, 330, 300), plan["resident"]);
        Assert.False(plan["resident"].Intersects(plan["borrowed"], 8));
    }

    [Fact]
    public void RepeatedCollisionsAreDeterministicAndBounded()
    {
        var cards = Enumerable.Range(0, 24).Select(i => Card(i.ToString(), 0, 0, 360, 300)).ToArray();
        var a = AdaptiveWorkspace.Arrange(cards, 850, 600, 1, AdaptiveWorkspace.Options.Default);
        var b = AdaptiveWorkspace.Arrange(cards.Reverse().ToArray(), 850, 600, 1, AdaptiveWorkspace.Options.Default);
        Assert.Equal(a.Count, cards.Length);
        foreach (var (key, rect) in a)
        {
            Assert.Equal(b[key], rect);
            Assert.InRange(rect.X, 0, 850 - rect.Width);
            Assert.InRange(rect.Y, 0, 600 - rect.Height);
            Assert.DoesNotContain(a, p => p.Key != key && rect.Intersects(p.Value));
        }
    }

    private static WidgetDisplayTopologySnapshot Screen(int w, int h, double scale, int x = 0) =>
        WidgetTopologyLayoutService.CreateSnapshotForTest(new WidgetTopologyMonitorProfile
        {
            StableId = "workspace-panel", DeviceName = @"\\.\DISPLAY1", IsPrimary = true,
            MonitorX = x, WorkAreaX = x, MonitorWidth = w, WorkAreaWidth = w,
            MonitorHeight = h + 48, WorkAreaHeight = h, DpiScale = scale
        });

    private static WidgetConfig Widget(string id, int x) => new()
    {
        Id = id, Width = 300, Height = 240, PositionAnchor = WidgetPositionAnchors.RightTop,
        PositionMarginX = x, PositionMarginY = 18,
        PositionMonitorDeviceName = @"\\.\DISPLAY1", PositionMonitorWasPrimary = true,
        BoundsCoordinateVersion = WidgetConfig.CurrentBoundsCoordinateVersion,
        CompactPlacement = new WidgetCompactPlacement
        {
            PositionAnchor = WidgetPositionAnchors.RightTop, PositionMarginX = x, PositionMarginY = 18,
            PositionMonitorDeviceName = @"\\.\DISPLAY1", PositionMonitorWasPrimary = true
        }
    };

    [Fact]
    public void MultipleDpiChangesKeepTheOriginalPositionsAndCapsuleOffsets()
    {
        var a = Widget("a", 12);
        var b = Widget("b", 324);
        var settings = new AppSettings { Widgets = [a, b], WidgetDisplayScalingMode = SettingsService.WidgetDisplayScalingAdaptive };
        var service = new WidgetTopologyLayoutService();
        var laptop = Screen(3200, 1904, 2);
        var external = Screen(2560, 1380, 1.25, -2560);
        service.Activate(settings, laptop);
        for (int i = 0; i < 6; i++)
        {
            service.Activate(settings, external);
            Assert.InRange(a.Width, 347, 349);
            Assert.InRange(a.PositionMarginX, 13, 15);
            Assert.InRange(a.X, -2560, -1);
            Assert.NotNull(a.CompactPlacement);
            Assert.Equal(a.PositionMarginX, a.CompactPlacement.PositionMarginX, 1);
            Assert.True(b.X + Math.Round(b.Width * 1.25) <= a.X);
            service.Activate(settings, laptop);
            Assert.Equal(300, a.Width, 3);
            Assert.Equal(240, a.Height, 3);
            Assert.Equal(12, a.PositionMarginX, 3);
            Assert.Equal(324, b.PositionMarginX, 3);
        }
    }

    [Fact]
    public void GroupMovesAsOneAndDisabledWidgetsReserveNoSpace()
    {
        var a = Widget("a", 12);
        var b = Widget("b", 12);
        var hidden = Widget("hidden", 12);
        hidden.IsDisabled = true;
        var group = new WidgetGroupConfig
        {
            Id = "group", SurfaceId = "both", ActiveMemberId = a.Id, MemberIds = [a.Id, b.Id],
            Width = 300, Height = 240, PositionMarginX = 12, PositionMarginY = 18,
            PositionAnchor = WidgetPositionAnchors.RightTop,
            PositionMonitorDeviceName = @"\\.\DISPLAY1", PositionMonitorWasPrimary = true
        };
        var settings = new AppSettings { Widgets = [a,b,hidden], WidgetGroups = [group],
            WidgetDisplayScalingMode = SettingsService.WidgetDisplayScalingAdaptive };
        var service = new WidgetTopologyLayoutService();
        var laptop = Screen(3200, 1904, 2);
        service.Activate(settings, laptop);
        service.Recalibrate(settings, laptop);
        Assert.Equal(12, group.PositionMarginX, 3);
        Assert.Equal(group.X, a.X);
        Assert.Equal(a.X, b.X);
        Assert.Equal(group.Width, b.Width);
        Assert.Single(WidgetTopologyLayoutService.SnapshotWorkspace(settings));
    }

    [Theory]
    [InlineData("setup.LNK", false, DesktopCategories.Apps)]
    [InlineData("example.url", false, DesktopCategories.Apps)]
    [InlineData("report.PDF", false, DesktopCategories.Docs)]
    [InlineData("a.jpg", false, DesktopCategories.Photos)]
    [InlineData("a.jpg", true, DesktopCategories.Folders)]
    [InlineData("new.unknown", false, DesktopCategories.Inbox)]
    public void AutoCategoryUsesOnlyTypeAndExtension(string path, bool folder, string expected) =>
        Assert.Equal(expected, DesktopCategories.Category(path, folder));

    [Fact]
    public void ManualTagWinsWithoutMovingOrRenamingTheFile()
    {
        var config = new WidgetConfig();
        DesktopCategories.Seed(config, true);
        DesktopCategories.Seed(config, true);
        var book = FileTagCatalog.Decode(config.Metadata[FileTagCatalog.MetadataKey])!;
        Assert.Equal(5, book.Tags.Count);
        string key = new string('a', 64);
        var file = new WidgetItem { Path = @"Z:\Test\app.lnk", Name = "app", TagIdentity = key };
        book.Save(null, "Tools", 0, true);
        book.Tags[^1].Members.Add(key);
        var projected = DesktopCategories.Project([file], book, i => i.TagIdentity, true, true);
        Assert.Equal("Tools", Assert.Single(projected.Where(s => s.Members.Length != 0)).Title);
        Assert.Equal(@"Z:\Test\app.lnk", file.Path);
        Assert.Equal("app", file.Name);
        var inbox = DesktopCategories.Project([file], book, _ => null, false, true);
        Assert.Same(file, Assert.Single(inbox.Single(s => s.Key == DesktopCategories.Inbox).Members));
        var apps = DesktopCategories.Project([file], book, _ => null, true, true);
        Assert.Same(file, Assert.Single(apps.Single(s => s.Key == DesktopCategories.Apps).Members));
    }

    [Fact]
    public void SettingsAndBaselineRoundTripWithoutEnablingTakeover()
    {
        var state = new WorkspacePreferences { Baseline = new() { ["a"] = Card("a", 1, 2, 120, 84).Source } };
        var result = WorkspacePreferences.Decode(JsonSerializer.SerializeToUtf8Bytes(state, WorkspaceJson.Default.WorkspacePreferences));
        Assert.False(result.Takeover);
        Assert.False(result.OwnsIconChange);
        Assert.Equal(120, result.Baseline["a"].Width);
        Assert.Equal(AdaptiveWorkspace.Options.Default, result.Options);
        Assert.Equal("FixedSize", SettingsService.NormalizeWidgetDisplayScalingMode("Unrecognized"));
        Assert.Equal("Adaptive", SettingsService.NormalizeWidgetDisplayScalingMode("Adaptive"));
    }

    [Theory]
    [InlineData(72)]
    [InlineData(140)]
    [InlineData(256)]
    [InlineData(480)]
    public void FileTilesFitNarrowViewportsAndKeepReadableFonts(double width)
    {
        var layout = FileWidgetIconLayout.Calculate(new AppSettings());
        var fitted = layout.FitToViewport(width);
        Assert.InRange(fitted.CellWidth, 16, width);
        Assert.Equal(layout.LabelFontSize, fitted.LabelFontSize);
        Assert.True(fitted.TileWidth >= fitted.ImageSize);
        Assert.True(fitted.TileWidth >= fitted.LabelMaxWidth);
    }

    [Fact]
    public void DeterministicMixedWorkspacesHaveNoOffScreenOrOverlappingCards()
    {
        var random = new Random(1124);
        for (int run = 0; run < 250; run++)
        {
            int w = random.Next(800,4096), h = random.Next(600,2500);
            var source = Enumerable.Range(0, random.Next(1, 28)).Select(i =>
                Card("card" + i, random.Next(1600), random.Next(950),
                    random.Next(80,750), random.Next(80,760))).ToArray();
            var result = AdaptiveWorkspace.Arrange(source, w, h, random.Next(4,11)/4d, AdaptiveWorkspace.Options.Default);
            Assert.Equal(source.Length, result.Count);
            foreach (var (id, box) in result)
            {
                Assert.InRange(box.X, 0, w - box.Width);
                Assert.InRange(box.Y, 0, h - box.Height);
                Assert.DoesNotContain(result, p => p.Key != id && box.Intersects(p.Value));
            }
        }
    }

    [Fact]
    public void PresetDoesNotMutateUserAuthoredFrames()
    {
        var a = Widget("a", 12);
        var settings = new AppSettings { Widgets = [a], WidgetDisplayScalingMode = "Adaptive" };
        var service = new WidgetTopologyLayoutService();
        var panel = Screen(3200,1904,2);
        service.Activate(settings, panel);
        var captured = WidgetTopologyLayoutService.SnapshotWorkspace(settings);
        var before = captured["a"].Width;
        a.Width = 380;
        Assert.Equal(before, captured["a"].Width);
        Assert.True(service.CaptureSurface(settings, a, panel));
        service.Recalibrate(settings, panel);
        Assert.Equal(380, a.Width);
    }

    private static AdaptiveWorkspace.Card[] TwoColumns() =>
    [
        Card("weather", 1021, 67, 250, 273),
        Card("search", 1278, 67, 309, 130),
        Card("files", 1278, 121, 309, 527) with { FlexibleHeight = true },
        Card("group", 1021, 348, 250, 300) with { FlexibleHeight = true },
        Card("notes", 1021, 10, 566, 640) with
        {
            Compact = new AdaptiveWorkspace.Capsule(WidgetPositionAnchors.RightTop, null, 52)
        },
        Card("desktop", 1278, 654, 312, 289) with { FlexibleHeight = true },
        Card("games", 1021, 654, 250, 289) with { FlexibleHeight = true }
    ];

    [Theory]
    [InlineData(3200, 1904, 2)]
    [InlineData(2560, 1380, 1.25)]
    [InlineData(1920, 1032, 1)]
    [InlineData(1080, 1872, 1.25)]
    public void WideCapsulePreservesBothColumnsAndBottomRow(int w, int h, double dpi)
    {
        var cards = TwoColumns();
        var b = AdaptiveWorkspace.Arrange(cards, w, h, dpi, AdaptiveWorkspace.Options.Default);
        Assert.Equal((int)Math.Round(52 * dpi), b["notes"].Height);
        Assert.True(b["notes"].Bottom <= b["weather"].Y);
        Assert.Equal(b["weather"].Y, b["search"].Y);
        Assert.Equal(b["weather"].X, b["group"].X);
        Assert.Equal(b["games"].X, b["weather"].X);
        Assert.Equal(b["search"].X, b["files"].X);
        Assert.Equal(b["desktop"].X, b["search"].X);
        Assert.Equal(b["games"].Y, b["desktop"].Y);
        Assert.True(b["files"].Bottom <= b["desktop"].Y);
        Assert.True(b["files"].Y >= b["search"].Bottom);
        Assert.InRange(b["notes"].X - b["weather"].X, -1, 1);
        foreach (var (id, box) in b)
            Assert.DoesNotContain(b, p => p.Key != id && box.Intersects(p.Value));
        var expanded = AdaptiveWorkspace.ExpandedBounds(cards[4], b["notes"], w, h, dpi, AdaptiveWorkspace.Options.Default);
        Assert.True(expanded.Height > b["notes"].Height * 5);
        if (w == 3200) Assert.Equal(1280, expanded.Height);
    }

    [Fact]
    public void ShortScreenMovesOnlyTheOverflowIntoAnAdjacentColumn()
    {
        var cards = TwoColumns();
        var b = AdaptiveWorkspace.Arrange(cards, 1366, 720, 1.5, AdaptiveWorkspace.Options.Default);
        Assert.Equal(78, b["notes"].Height);
        Assert.Equal(b["weather"].X, b["group"].X);
        Assert.Equal(b["search"].X, b["files"].X);
        Assert.Equal(b["weather"].Y, b["search"].Y);
        Assert.True(b["notes"].Bottom <= b["weather"].Y);
        Assert.Equal(b["games"].Right, b["desktop"].Right);
        Assert.True(b["games"].Right <= b["weather"].X);
        foreach (var (id, box) in b)
        {
            Assert.InRange(box.X, 0, 1366 - box.Width);
            Assert.InRange(box.Y, 0, 720 - box.Height);
            Assert.DoesNotContain(b, p => p.Key != id && box.Intersects(p.Value));
        }
    }

    [Fact]
    public void RecalibrationUsesVisibleCapsuleAndRetainsExpandedHeight()
    {
        var note = Widget("note", 12);
        note.WidgetKind = WidgetKind.QuickCapture;
        note.Height = 640;
        note.Width = 570;
        note.IsCollapsed = true;
        var below = Widget("below", 12);
        below.PositionMarginY = 100;
        var settings = new AppSettings { Widgets = [note, below],
            WidgetDisplayScalingMode = SettingsService.WidgetDisplayScalingAdaptive };
        settings.WidgetShell.WidgetCollapseBehavior = WidgetCollapseBehaviorNames.Click;
        settings.WidgetShell.WidgetCompactHeight = 52;
        var service = new WidgetTopologyLayoutService();
        var panel = Screen(3200, 1904, 2);
        service.Activate(settings, panel);
        for (int i = 0; i < 3; i++)
        {
            service.Recalibrate(settings, panel);
            Assert.Equal(640, note.Height);
            Assert.Equal(570, note.Width);
            Assert.Equal(12, below.PositionMarginX);
            Assert.Equal(100, below.PositionMarginY);
            Assert.Equal(18, note.CompactPlacement!.PositionMarginY);
            Assert.True(note.CompactPlacement.Y < below.Y);
        }
        var preview = WidgetTopologyLayoutService.PreviewWorkspace(settings, new());
        Assert.NotNull(preview.Single(c => c.Id == "note").Compact);
        Assert.Null(preview.Single(c => c.Id == "below").Compact);
        note.IsCollapsed = false;
        service.Recalibrate(settings, panel);
        Assert.True(note.X + note.Width * 2 <= below.X || below.X + below.Width * 2 <= note.X ||
            note.Y + note.Height * 2 <= below.Y || below.Y + below.Height * 2 <= note.Y);
        note.IsCollapsed = true;
        service.Recalibrate(settings, panel);
        Assert.Equal(12, below.PositionMarginX);
        Assert.Equal(640, note.Height);
    }

    [Fact]
    public void InvalidWorkspaceReferenceCannotBecomeAnActiveTemplate()
    {
        var value = new WorkspacePreferences { Baseline = new() { ["invalid"] = new WidgetSurfaceLayoutReference() } };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, WorkspaceJson.Default.WorkspacePreferences);
        Assert.Throws<InvalidDataException>(() => WorkspacePreferences.Decode(bytes));
    }
}
