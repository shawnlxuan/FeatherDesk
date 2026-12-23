using DeskBox.Helpers;
using DeskBox.Models;
using DeskBox.Services;
using DeskBox.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace DeskBox.Views;

internal sealed partial class FeatherWorkspaceWindow : Window
{
    private readonly App _app;
    private readonly StackPanel _page = new() { Spacing = 12, MaxWidth = 690, Padding = new Thickness(20) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 8, 20, 14) };
    private readonly ComboBox _tabs = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private bool _busy;
    private bool _closed;
    private string L(string zh, string en) => _app.LocalizationService.IsChinese ? zh : en;
    private WidgetManager Manager => _app.WidgetManager!;
    private AppSettings Settings => _app.SettingsService.Settings;

    internal FeatherWorkspaceWindow(App app)
    {
        _app = app;
        Title = "FeatherDesk · " + L("工作区", "Workspace");
        AppBranding.ApplyWindowIcon(AppWindow);
        var work = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(AppWindow.Id,
            Microsoft.UI.Windowing.DisplayAreaFallback.Primary).WorkArea;
        double dpi = Math.Clamp(work.Height / 950d, 1, 2);
        AppWindow.Resize(new((int)Math.Min(720 * dpi, work.Width * .94), (int)Math.Min(810 * dpi, work.Height * .94)));
        var root = new Grid();
        if (Application.Current.Resources.TryGetValue("ApplicationPageBackgroundThemeBrush", out var background) && background is Brush brush)
            root.Background = brush;
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        _tabs.Margin = new Thickness(20, 16, 20, 0);
        _tabs.Items.Add(L("布局与预览", "Layout and preview"));
        _tabs.Items.Add(L("桌面接管", "Desktop integration"));
        _tabs.Items.Add(L("虚拟分类", "Virtual categories"));
        root.Children.Add(_tabs);
        var scroll = new ScrollViewer { Content = _page, HorizontalScrollMode = ScrollMode.Disabled };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        Grid.SetRow(_status, 2);
        root.Children.Add(_status);
        Content = root;
        Closed += (_, _) => _closed = true;
        _tabs.SelectionChanged += (_, _) => { _status.Text = ""; Render(); scroll.ChangeView(null, 0, null, true); };
        _tabs.SelectedIndex = 0;
        if (_page.Children.Count == 0) Render();
    }

    private void Render()
    {
        if (_closed) return;
        _page.Children.Clear();
        if (_tabs.SelectedIndex == 1) Desktop();
        else if (_tabs.SelectedIndex == 2) Categories();
        else Layout();
    }

    private void Note(string text, double size = 14) =>
        _page.Children.Add(new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap });
    private CheckBox Toggle(string title, bool value)
    {
        var toggle = new CheckBox { Content = title, IsChecked = value };
        _page.Children.Add(toggle);
        return toggle;
    }
    private Button ActionButton(string label, Func<Task> action, bool enabled = true)
    {
        var button = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = enabled };
        button.Click += async (_, _) => await Run(action);
        _page.Children.Add(button);
        return button;
    }

    private async Task Run(Func<Task> action)
    {
        if (_busy || _closed) return;
        _busy = true;
        _tabs.IsEnabled = false;
        _page.IsHitTestVisible = false;
        _status.Text = L("正在应用…", "Applying…");
        try
        {
            await action();
            if (_closed) return;
            Render();
            _status.Text = L("已完成。", "Done.");
        }
        catch (Exception e) { _status.Text = e.Message; }
        finally
        {
            _busy = false;
            _tabs.IsEnabled = true;
            _page.IsHitTestVisible = true;
        }
    }

    private void Desktop()
    {
        var state = WorkspacePreferences.Current;
        Note(L("一个格子，两个桌面", "One widget for both desktop folders"), 22);
        Note(L("自动映射当前 Windows 桌面。分类只改标签，格子中的删除和文件操作仍然作用于原文件。接管期间暂停原有自动整理和快捷方式清理。",
            "Use the Windows desktop folder. Categories change tags only. File actions still affect the originals. Automatic moves and shortcut cleanup are paused during integration."));
        var enabled = Toggle(L("启用桌面接管", "Enable desktop integration"), state.Takeover);
        var hide = Toggle(L("隐藏系统桌面图标，退出时恢复", "Hide desktop icons and restore on exit"), state.HideIcons);
        var shared = Toggle(L("包含公用桌面", "Include the public desktop"), state.IncludeShared);
        var auto = Toggle(L("按文件类型自动分类，其余进入收件箱", "Classify by type and send other files to Inbox"), state.AutoSort);
        ActionButton(L("应用桌面设置", "Apply desktop settings"), () => _app.ApplyDesktopWorkspaceAsync(
            enabled.IsChecked == true, hide.IsChecked == true, shared.IsChecked == true, auto.IsChecked == true));
        Note(L("停用后保留映射格子和分类记录。若异常退出，可在桌面右键菜单的“查看”中恢复显示桌面图标。",
            "Disabling keeps the mapping and tags. You can always restore desktop icons in the desktop View menu."));
        if (_app.DesktopMapping() is { } map)
            ActionButton(L("显示桌面格子", "Show desktop widget"), () => Manager.ShowWidgetAsync(map.Id));
    }

    private void Layout()
    {
        var state = WorkspacePreferences.Current;
        var live = WidgetTopologyLayoutService.SnapshotWorkspace(Settings);
        Note(L("保持比例，自动避让", "Keep proportions and avoid overlap"), 22);
        Note(Settings.WidgetLayout.WidgetDisplayScalingMode == SettingsService.WidgetDisplayScalingAdaptive
            ? L("智能自适应已开启。", "Adaptive layout is active.")
            : L("应用后启用智能自适应，原有模式仍可在显示器设置中选择。", "Apply to enable adaptive layout. The original modes remain in Display settings."));
        var screens = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        var frames = new (int w, int h, double dpi, string label)[] {
            (3200,1904,2,"3200 × 2000   ·   200%"), (2560,1380,1.25,"2560 × 1440   ·   125%"),
            (1920,1032,1,"1920 × 1080   ·   100%"), (1080,1872,1,"1080 × 1920   ·   100%"),
            (1366,720,1,"1366 × 768   ·   100%"), (3840,2088,1.5,"3840 × 2160   ·   150%") };
        foreach (var screen in frames) screens.Items.Add(screen.label);
        _page.Children.Add(screens);
        var _canvas = new Canvas { Width = 600, Height = 300, Background = new SolidColorBrush(Colors.Transparent) };
        _page.Children.Add(new Viewbox { Child = _canvas, Stretch = Stretch.Uniform, MaxHeight = 300 });
        Note(L("单屏预览按当前收起状态排列。组合栏由系统单独排列。", "Preview uses current collapsed states. Docked capsules are arranged separately."));
        var remember = Toggle(L("优先使用各屏幕后来手动调整的布局", "Prefer newer manual edits on each display"), state.RememberEdits);
        var limits = new Grid { ColumnSpacing = 10 };
        _page.Children.Add(limits);
        NumberBox Number(string title, int min, int max, int value)
        {
            limits.ColumnDefinitions.Add(new());
            var box = new NumberBox { Header = title, Minimum = min, Maximum = max, Value = value,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
            Grid.SetColumn(box, limits.ColumnDefinitions.Count - 1);
            limits.Children.Add(box);
            return box;
        }
        var lower = Number(L("最小比例 %","Min %"), 50, 100, state.MinPercent);
        var upper = Number(L("最大比例 %","Max %"), 100, 175, state.MaxPercent);
        var gap = Number(L("避让间距","Gap"), 0, 32, state.Gap);
        int Read(NumberBox n, int fallback) => double.IsFinite(n.Value) ? (int)Math.Round(n.Value) : fallback;
        WorkspacePreferences Draft() => WorkspacePreferences.Current with
        {
            MinPercent = Read(lower, 75), MaxPercent = Read(upper,130), Gap = Read(gap,8),
            RememberEdits = remember.IsChecked == true
        };
        void Preview()
        {
            if (screens.SelectedIndex < 0) return;
            var frame = frames[screens.SelectedIndex];
            var draft = Draft();
            var source = WidgetTopologyLayoutService.PreviewWorkspace(Settings, draft);
            var positions = AdaptiveWorkspace.Arrange(source, frame.w, frame.h, frame.dpi, draft.Options);
            _canvas.Children.Clear();
            double k = Math.Min(596d / frame.w, 296d / frame.h);
            double left = (600 - frame.w * k) / 2, top = (300 - frame.h * k) / 2;
            int count = 0;
            Draw(0,0,frame.w,frame.h,"",true);
            foreach (var pair in positions)
            {
                var box = pair.Value;
                var label = Settings.WidgetLayout.Widgets.FirstOrDefault(w => w.Id == pair.Key)?.Name
                    ?? L("组合", "Group");
                Draw(box.X,box.Y,box.Width,box.Height, label, false);
            }
            void Draw(int x, int y, int w, int h, string label, bool backdrop)
            {
                var color = backdrop ? Windows.UI.Color.FromArgb(255,29,40,60) :
                    ++count % 2 == 0 ? Windows.UI.Color.FromArgb(255,30,112,142) : Windows.UI.Color.FromArgb(255,52,87,158);
                var b = new Border { Width = Math.Max(1, w * k - 1), Height = Math.Max(1,h * k - 1),
                    Background = new SolidColorBrush(color), CornerRadius = new CornerRadius(4) };
                if (!backdrop && w * k > 32 && h * k > 17)
                    b.Child = new TextBlock { Text = label, Foreground = new SolidColorBrush(Colors.White),
                        FontSize = 12, Margin = new Thickness(4,0,4,0), TextTrimming = TextTrimming.CharacterEllipsis,
                        TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Canvas.SetLeft(b, left + x * k); Canvas.SetTop(b, top + y * k);
                _canvas.Children.Add(b);
            }
        }
        screens.SelectionChanged += (_, _) => Preview();
        foreach (var number in new[] { lower, upper, gap }) number.ValueChanged += (_, _) => Preview();
        remember.Checked += (_, _) => Preview();
        remember.Unchecked += (_, _) => Preview();
        screens.SelectedIndex = 0;
        ActionButton(L("应用智能自适应", "Apply adaptive layout"), () => Manager.ApplyWorkspaceLayoutAsync(Draft()));
        ActionButton(L("将当前布局设为基准", "Save current layout as baseline"), () =>
        {
            var current = WidgetTopologyLayoutService.SnapshotWorkspace(Settings);
            if (current.Count == 0) throw new InvalidOperationException(L("没有可保存的卡片", "No active cards"));
            (Draft() with { Baseline = current, UseBaseline = true, Saved = DateTimeOffset.UtcNow }).Save();
            return Task.CompletedTask;
        }, live.Count > 0);
        ActionButton(L("恢复基准布局", "Restore baseline"), () => Manager.ApplyWorkspaceLayoutAsync(
            Draft() with { UseBaseline = true, Saved = DateTimeOffset.UtcNow }), state.Baseline.Count > 0);
        ActionButton(L("撤销上一次布局调整", "Undo last layout change"), () =>
        {
            Manager.UndoWorkspaceLayout();
            return Task.CompletedTask;
        }, Manager.HasWorkspaceUndo);
    }

    private void Categories()
    {
        Note(L("拖动分类", "Drag to categorize"), 22);
        var state = WorkspacePreferences.Current;
        if (!state.Takeover || state.DesktopId is not { } id)
        {
            Note(L("先在桌面接管页开启映射。", "Enable desktop integration first."));
            return;
        }
        if (Manager.WorkspaceFiles(id) is not { IsWorkspaceDesktop: true } vm)
        {
            Note(L("请显示桌面格子并回到根目录后刷新。", "Show the desktop widget at its root, then refresh."));
            ActionButton(L("显示并刷新", "Show and refresh"), () => Manager.ShowWidgetAsync(id));
            return;
        }
        Note(L("将文件拖到右侧分类，或选中后点击分类。仅修改标签。多标签和重命名可从格子的标签菜单操作。",
            "Drag to the right or select files and click a category. Only tags change. Use the widget tag menu for multiple tags or renaming."));
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(3, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(2, GridUnitType.Star) });
        var list = new ListView { Height = 335, SelectionMode = ListViewSelectionMode.Multiple,
            CanDragItems = true, AllowDrop = false };
        var tags = new StackPanel { Spacing = 6 };
        var pane = new ScrollViewer { Content = tags, MaxHeight = 335 };
        Grid.SetColumn(pane,1);
        grid.Children.Add(list);
        grid.Children.Add(pane);
        _page.Children.Add(grid);
        var sections = DesktopCategories.Project(vm.Items, vm.Tags, item => FileTagCatalog.Resolve(vm.Config, item.TagIdentity),
            state.AutoSort, _app.LocalizationService.IsChinese);
        var names = new Dictionary<WidgetItem, List<string>>();
        foreach (var section in sections)
        foreach (var member in section.Members)
        {
            if (!names.TryGetValue(member, out var labels)) names[member] = labels = [];
            labels.Add(section.Title);
        }
        var entries = new Dictionary<ListViewItem,WidgetItem>();
        foreach (var file in vm.Items)
        {
            var row = new ListViewItem { Content = new TextBlock { Text = file.Name + "  ·  " +
                string.Join(", ", names.GetValueOrDefault(file) ?? []), TextTrimming = TextTrimming.CharacterEllipsis } };
            ToolTipService.SetToolTip(row, file.Path);
            entries.Add(row, file);
            list.Items.Add(row);
        }
        WidgetItem[] dragged = [];
        list.DragItemsStarting += (_, e) =>
        {
            dragged = e.Items.OfType<ListViewItem>().Select(row => entries[row]).ToArray();
            if (dragged.Length == 0) { e.Cancel = true; return; }
            e.Data.RequestedOperation = DataPackageOperation.Copy;
            e.Data.SetText("FeatherDesk");
        };
        list.DragItemsCompleted += (_, _) => dragged = [];
        foreach (var tag in vm.Tags.Tags)
        {
            var target = new Button { Content = tag.Name, AllowDrop = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            target.Click += async (_, _) => await MoveAsync(list.SelectedItems.OfType<ListViewItem>()
                .Select(row => entries[row]).ToArray(), tag.Id);
            target.DragOver += (_, e) =>
            {
                e.Handled = true;
                e.AcceptedOperation = dragged.Length > 0 ? DataPackageOperation.Copy : DataPackageOperation.None;
                e.DragUIOverride.Caption = tag.Name;
            };
            target.Drop += async (_, e) =>
            {
                e.Handled = true;
                if (dragged.Length == 0) return;
                e.AcceptedOperation = DataPackageOperation.Copy;
                await MoveAsync(dragged, tag.Id);
            };
            tags.Children.Add(target);
        }
        Task MoveAsync(WidgetItem[] items, string tag) => Run(async () =>
        {
            if (items.Length == 0) throw new InvalidOperationException(L("请先选择文件", "Select files first"));
            if (!await vm.MoveToDesktopCategoryAsync(items, tag))
                throw new InvalidOperationException(L("文件已变更或无法确认身份，请刷新。", "File identity changed. Refresh and retry."));
        });
        var title = new TextBox { PlaceholderText = L("新分类名称", "New category"), MaxLength = 32 };
        _page.Children.Add(title);
        ActionButton(L("添加分类", "Add category"), () =>
        {
            if (!vm.EditTags(book => book.Save(null, title.Text, book.Tags.Count % FileTagCatalog.ColorCount, true)))
                throw new InvalidOperationException(L("名称为空或重复", "Empty or duplicate name"));
            return Task.CompletedTask;
        });
        ActionButton(L("刷新", "Refresh"), () => Manager.RefreshFileWidgetAsync(id));
    }
}
