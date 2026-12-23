using DeskBox.Contracts;
using DeskBox.Controls;
using DeskBox.Models;
using DeskBox.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace DeskBox.Views.SettingsSections;

public sealed partial class WorkspaceSettingsSection : UserControl
{
    private IWorkspaceSettingsActions? _actions;
    private SettingsService _settings = null!;
    private LocalizationService _localization = null!;
    private WorkspaceReply? _current;
    private bool _busy;
    private int _screen;
    private string L(string zh, string en) => _localization.IsChinese ? zh : en;
    private AppSettings Settings => _settings.Settings;

    public WorkspaceSettingsSection() => InitializeComponent();

    internal void Configure(ISettingsWidgetActions actions, SettingsService settings, LocalizationService localization)
    {
        _actions = actions as IWorkspaceSettingsActions;
        _settings = settings;
        _localization = localization;
        DesktopCard.Description = L("将个人桌面和公用桌面上的新文件及快捷方式同步显示在桌面格子中。",
            "Show new files and shortcuts from your Windows desktop in one widget.");
        IncludeShared.Content = L("包含公用桌面", "Include the public desktop");
        AutoSort.Content = L("按文件类型自动分类，其余进入收件箱", "Classify by type and send other files to Inbox");
        HideIcons.Content = L("隐藏系统桌面图标，退出时恢复", "Hide desktop icons and restore on exit");
        FileNotice.Text = L("应用后生效。接管期间暂停自动整理和快捷方式清理。分类只改标签，删除或移动会影响原文件。停用后保留格子和标签。",
            "Apply to save. Automatic moves and shortcut cleanup pause during integration. Categories only change tags. Moving and deleting affect original files. Disabling keeps the widget and tags.");
        Categories.Description = L("按标签整理桌面文件，无需移动原文件。", "Group desktop files by tag without moving them.");
        Layouts.Description = L("跨屏自动避让、缩放比例、基准布局与撤销。", "Preview scaling and placement, save a baseline or undo changes.");
        ApplyDesktop.Content = L("应用桌面设置", "Apply desktop settings");
        ShowWidget.Content = L("显示桌面格子", "Show desktop widget");
        EnabledSwitch.Toggled += (_, _) => SyncOptions();
        ApplyDesktop.Click += async (_, _) => await RunAsync(new(WorkspaceOperation.ApplyDesktop,
            Desktop: new(EnabledSwitch.IsOn, HideIcons.IsChecked == true,
                IncludeShared.IsChecked == true, AutoSort.IsChecked == true)), DesktopStatus);
        ShowWidget.Click += async (_, _) => await RunAsync(new(WorkspaceOperation.ShowDesktop), DesktopStatus);
        Categories.Expanded += async (_, _) => await RunAsync(new(WorkspaceOperation.Read), CategoryStatus);
        Categories.Collapsed += (_, _) => CategoryPanel.Children.Clear();
        Layouts.Expanded += (_, _) =>
        {
            if (_current != null && LayoutPanel.Children.Count == 0) RenderLayout(_current);
        };
    }

    internal void Refresh() => _ = RunAsync(new(WorkspaceOperation.Read), DesktopStatus);

    private void SyncOptions()
    {
        foreach (var option in new[] { IncludeShared, AutoSort, HideIcons })
            option.IsEnabled = EnabledSwitch.IsOn;
    }

    private async Task RunAsync(WorkspaceRequest request, TextBlock status)
    {
        if (_busy) return;
        _busy = true;
        bool reading = request.Operation == WorkspaceOperation.Read;
        WorkspaceError.IsOpen = false;
        IsEnabled = false;
        status.Text = L("正在加载…", "Loading…");
        status.Visibility = Visibility.Visible;
        try
        {
            if (_actions == null) throw new InvalidOperationException(L("主程序不可用", "Main process unavailable"));
            var response = await _actions.ExecuteWorkspaceAsync(request with
            {
                IncludeCategories = Categories.IsExpanded && status != LayoutStatus
            });
            _current = response with { Files = null, Tags = null };
            var state = response.State;
            if (request.Operation == WorkspaceOperation.ApplyDesktop || (reading && status == DesktopStatus))
            {
                EnabledSwitch.IsOn = state.Takeover;
                EnabledSwitch.IsEnabled = true;
                HideIcons.IsChecked = state.HideIcons;
                IncludeShared.IsChecked = state.IncludeShared;
                AutoSort.IsChecked = state.AutoSort;
                SyncOptions();
                LayoutPanel.Children.Clear();
                LayoutStatus.Visibility = CategoryStatus.Visibility = Visibility.Collapsed;
            }
            ShowWidget.Visibility = response.Mapped ? Visibility.Visible : Visibility.Collapsed;
            if (Categories.IsExpanded && status != LayoutStatus) RenderCategories(response);
            if (Layouts.IsExpanded && (LayoutPanel.Children.Count == 0 || status == LayoutStatus)) RenderLayout(response);
            status.Text = L("已完成。", "Done.");
            if (reading) status.Visibility = Visibility.Collapsed;
        }
        catch (Exception e)
        {
            status.Text = e.Message;
            if (_current == null)
            {
                WorkspaceError.Message = e.Message;
                WorkspaceError.IsOpen = true;
            }
        }
        finally
        {
            IsEnabled = _current != null;
            _busy = false;
        }
    }

    private static void Note(StackPanel panel, string text) =>
        panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });

    private static Button AddAction(Panel panel, string title, Func<Task> action, bool enabled = true)
    {
        var button = new Button { Content = title, IsEnabled = enabled };
        button.Click += async (_, _) => await action();
        panel.Children.Add(button);
        return button;
    }

    private void RenderLayout(WorkspaceReply reply)
    {
        LayoutPanel.Children.Clear();
        var state = reply.State;
        Note(LayoutPanel, Settings.WidgetLayout.WidgetDisplayScalingMode == SettingsService.WidgetDisplayScalingAdaptive
            ? L("智能自适应已开启。", "Adaptive layout is active.")
            : L("应用后启用智能自适应，原有模式仍可在显示器设置中选择。", "Apply to enable adaptive layout. Other modes remain in Display settings."));
        var screens = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        var frames = new (int w, int h, double dpi, string label)[] {
            (3200,1904,2,"3200 × 2000   ·   200%"), (2560,1380,1.25,"2560 × 1440   ·   125%"),
            (1920,1032,1,"1920 × 1080   ·   100%"), (1080,1872,1,"1080 × 1920   ·   100%"),
            (1366,720,1,"1366 × 768   ·   100%"), (3840,2088,1.5,"3840 × 2160   ·   150%") };
        foreach (var screen in frames) screens.Items.Add(screen.label);
        LayoutPanel.Children.Add(screens);
        var canvas = new Canvas { Width = 600, Height = 300, Background = new SolidColorBrush(Colors.Transparent) };
        LayoutPanel.Children.Add(new Viewbox { Child = canvas, Stretch = Stretch.Uniform, MaxHeight = 300 });
        Note(LayoutPanel, L("单屏预览按当前收起状态排列。组合栏由系统单独排列。", "Preview uses current collapsed states. Docked capsules are arranged separately."));
        var remember = new CheckBox { Content = L("优先使用各屏幕后来手动调整的布局",
            "Prefer newer manual edits on each display"), IsChecked = state.RememberEdits };
        LayoutPanel.Children.Add(remember);
        var limits = new Grid { ColumnSpacing = 10 };
        LayoutPanel.Children.Add(limits);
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
        int Read(NumberBox n, int fallback) => double.IsFinite(n.Value)
            ? (int)Math.Clamp(Math.Round(n.Value), n.Minimum, n.Maximum) : fallback;
        LayoutOptions Draft() => new(Read(lower, 75), Read(upper, 130), Read(gap, 8), remember.IsChecked == true);
        void Preview()
        {
            if (screens.SelectedIndex < 0) return;
            var frame = frames[screens.SelectedIndex];
            _screen = screens.SelectedIndex;
            var draft = Draft().Apply(state);
            var source = WidgetTopologyLayoutService.PreviewWorkspace(Settings, draft);
            var positions = AdaptiveWorkspace.Arrange(source, frame.w, frame.h, frame.dpi, draft.Options);
            canvas.Children.Clear();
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
                canvas.Children.Add(b);
            }
        }
        screens.SelectionChanged += (_, _) => Preview();
        foreach (var number in new[] { lower, upper, gap }) number.ValueChanged += (_, _) => Preview();
        remember.Checked += (_, _) => Preview();
        remember.Unchecked += (_, _) => Preview();
        screens.SelectedIndex = _screen;
        var buttons = new WrapFlowPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        LayoutPanel.Children.Add(buttons);
        Task ApplyAsync(WorkspaceOperation operation) => RunAsync(new(operation, Layout: Draft()), LayoutStatus);
        var apply = AddAction(buttons, L("应用智能自适应", "Apply adaptive layout"),
            () => ApplyAsync(WorkspaceOperation.ApplyLayout));
        if (Application.Current.Resources.TryGetValue("AccentButtonStyle", out var resource) && resource is Style style)
            apply.Style = style;
        AddAction(buttons, L("将当前布局设为基准", "Save current layout as baseline"),
            () => ApplyAsync(WorkspaceOperation.SaveBaseline), WidgetTopologyLayoutService.SnapshotWorkspace(Settings).Count > 0);
        AddAction(buttons, L("恢复基准布局", "Restore baseline"),
            () => ApplyAsync(WorkspaceOperation.RestoreBaseline), state.Baseline.Count > 0);
        AddAction(buttons, L("撤销上一次布局调整", "Undo last layout change"),
            () => ApplyAsync(WorkspaceOperation.UndoLayout), reply.CanUndo);
    }

    private void RenderCategories(WorkspaceReply reply)
    {
        CategoryPanel.Children.Clear();
        if (!reply.State.Takeover)
        {
            Note(CategoryPanel, L("先在上方启用桌面接管并应用设置。", "Enable desktop integration above and apply the settings first."));
            return;
        }
        if (reply.Files is not { } files)
        {
            Note(CategoryPanel, L("请显示桌面格子并回到根目录后刷新。", "Show the desktop widget and return to its root, then refresh."));
            AddAction(CategoryPanel, L("显示并刷新", "Show and refresh"),
                () => RunAsync(new(WorkspaceOperation.ShowDesktop), CategoryStatus));
            return;
        }
        Note(CategoryPanel, L("将文件拖到右侧分类，或选中后点击分类。归类会替换原标签。多标签和重命名可从格子的标签菜单操作。",
            "Drag to a category or select files and click a category. This replaces existing tags. Manage multiple tags and rename them from the widget."));
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(3, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(2, GridUnitType.Star) });
        var list = new ListView { Height = 335, SelectionMode = ListViewSelectionMode.Multiple,
            CanDragItems = true, AllowDrop = false, ItemsSource = files,
            ItemTemplate = (DataTemplate)Resources["WorkspaceFileTemplate"] };
        var tags = new StackPanel { Spacing = 6 };
        var pane = new ScrollViewer { Content = tags, MaxHeight = 335 };
        Grid.SetColumn(pane,1);
        grid.Children.Add(list);
        grid.Children.Add(pane);
        CategoryPanel.Children.Add(grid);
        WorkspaceFile[] dragged = [];
        list.DragItemsStarting += (_, e) =>
        {
            dragged = e.Items.OfType<WorkspaceFile>().ToArray();
            if (dragged.Length == 0) { e.Cancel = true; return; }
            e.Data.RequestedOperation = DataPackageOperation.Copy;
            e.Data.SetText("FeatherDesk");
        };
        list.DragItemsCompleted += (_, _) => dragged = [];
        foreach (var tag in reply.Tags ?? [])
        {
            var target = new Button { Content = tag.Name, AllowDrop = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            target.Click += async (_, _) => await MoveAsync(list.SelectedItems.OfType<WorkspaceFile>().ToArray(), tag.Id);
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
        Task MoveAsync(WorkspaceFile[] items, string tag) => RunAsync(
            new(WorkspaceOperation.AssignCategory, Category: tag, Items: items.Select(i => i.Key).ToArray()), CategoryStatus);
        var title = new TextBox { PlaceholderText = L("新分类名称", "New category"), MaxLength = 32 };
        CategoryPanel.Children.Add(title);
        var buttons = new WrapFlowPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        CategoryPanel.Children.Add(buttons);
        AddAction(buttons, L("添加分类", "Add category"), () =>
            RunAsync(new(WorkspaceOperation.CreateCategory, Category: title.Text.Trim()), CategoryStatus));
        AddAction(buttons, L("刷新", "Refresh"), () => RunAsync(new(WorkspaceOperation.RefreshFiles), CategoryStatus));
    }
}
