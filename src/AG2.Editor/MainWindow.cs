using AG2.Core;
using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace AG2.Editor;

public sealed partial class MainWindow : Window
{
    private const string TemplateDragFormat = "AG2.Editor.NodeTemplate";
    private static readonly Style PropertyExpanderStyle = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
               xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Expander">
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Expander">
                        <StackPanel>
                            <ToggleButton x:Name="HeaderToggle" Content="{TemplateBinding Header}"
                                          Foreground="{TemplateBinding Foreground}"
                                          ToolTip="{Binding Header.ToolTip, RelativeSource={RelativeSource TemplatedParent}}"
                                          ToolTipService.InitialShowDelay="1000" ToolTipService.BetweenShowDelay="0" ToolTipService.ShowDuration="30000"
                                          IsChecked="{Binding IsExpanded, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
                                <ToggleButton.Template>
                                    <ControlTemplate TargetType="ToggleButton">
                                        <Border x:Name="Row" Background="Transparent" BorderBrush="#303743" BorderThickness="0,0,0,1">
                                            <Grid MinHeight="25">
                                                <Grid.ColumnDefinitions>
                                                    <ColumnDefinition Width="18"/>
                                                    <ColumnDefinition Width="*"/>
                                                </Grid.ColumnDefinitions>
                                                <Path x:Name="Arrow" Data="M 5,3 L 9,7 L 5,11" Width="14" Height="14"
                                                      VerticalAlignment="Center" Stroke="{TemplateBinding Foreground}"
                                                      StrokeThickness="1.2" StrokeStartLineCap="Round" StrokeEndLineCap="Round"/>
                                                <ContentPresenter Grid.Column="1" VerticalAlignment="Center" Margin="0,1,0,1"/>
                                            </Grid>
                                        </Border>
                                        <ControlTemplate.Triggers>
                                            <Trigger Property="IsChecked" Value="True">
                                                <Setter TargetName="Arrow" Property="Data" Value="M 3,5 L 7,9 L 11,5"/>
                                            </Trigger>
                                            <Trigger Property="IsMouseOver" Value="True">
                                                <Setter TargetName="Row" Property="Background" Value="#28313d"/>
                                            </Trigger>
                                            <Trigger Property="IsKeyboardFocused" Value="True">
                                                <Setter TargetName="Row" Property="Background" Value="#344356"/>
                                            </Trigger>
                                        </ControlTemplate.Triggers>
                                    </ControlTemplate>
                                </ToggleButton.Template>
                            </ToggleButton>
                            <ContentPresenter x:Name="Body" ContentSource="Content" Visibility="Collapsed" Margin="14,0,0,0"/>
                        </StackPanel>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsExpanded" Value="True">
                                <Setter TargetName="Body" Property="Visibility" Value="Visible"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
        """);
    private static readonly Style ArrayActionStyle = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
               xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
            <Setter Property="Width" Value="20"/>
            <Setter Property="Height" Value="20"/>
            <Setter Property="Margin" Value="6,0,0,0"/>
            <Setter Property="Foreground" Value="#aebbc9"/>
            <Setter Property="Background" Value="Transparent"/>
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <Border Background="{TemplateBinding Background}" CornerRadius="2">
                            <Path x:Name="Icon" Data="M 7,3 L 7,11 M 3,7 L 11,7" Width="14" Height="14"
                                  HorizontalAlignment="Center" VerticalAlignment="Center"
                                  Stroke="{TemplateBinding Foreground}" StrokeThickness="1.2"
                                  StrokeStartLineCap="Round" StrokeEndLineCap="Round"/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="Content" Value="×">
                                <Setter TargetName="Icon" Property="Data" Value="M 4,4 L 10,10 M 10,4 L 4,10"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
            <Style.Triggers>
                <Trigger Property="IsMouseOver" Value="True">
                    <Setter Property="Background" Value="#344356"/>
                    <Setter Property="Foreground" Value="#edf2f7"/>
                </Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter Property="Background" Value="#344356"/></Trigger>
                <Trigger Property="IsPressed" Value="True"><Setter Property="Background" Value="#455973"/></Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.35"/></Trigger>
            </Style.Triggers>
        </Style>
        """);
    private readonly GraphCanvas canvas = new();
    private readonly TreeView tree = new();
    private readonly StackPanel properties = new();
    private readonly ListBox palette = new();
    private readonly TextBox search = new() { ToolTip = "搜索节点类名、分类或资源路径", Margin = new(8) };
    private readonly ComboBox templateCategory = new() { Margin = new(8, 0, 8, 6), Foreground = Brushes.Black };
    private readonly TextBlock templateCount = new() { Margin = new(8), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock templateDetails = new() { Margin = new(8), TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly NodeCatalog catalog = NodeCatalog.LoadBuiltIn();
    private readonly ArrayFields arrayFields = ArrayFields.LoadBuiltIn();
    private readonly EnumFields enumFields = EnumFields.LoadBuiltIn();
    private readonly PropertyLayouts propertyLayouts = PropertyLayouts.LoadBuiltIn();
    private readonly TextBox log = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new("Consolas"), FontSize = 11 };
    private readonly TextBlock breadcrumb = new()
    {
        Margin = new(14, 10, 8, 10),
        Foreground = Brushes.LightSteelBlue,
        TextWrapping = TextWrapping.Wrap,
        ToolTip = "点击路径中的上级图；Esc 返回上次查看的图"
    };
    private readonly TextBlock status = new() { Margin = new(12, 6, 12, 6) };
    private Kv3? document;
    private string? file;
    private string saved = "";
    private readonly Stack<string> undo = new(), redo = new();
    private sealed record NavigationEntry(string GraphId, string? SelectedNodeId, GraphCanvas.ViewState View);
    private readonly Stack<NavigationEntry> navigation = new();
    private volatile Settings settings = Settings.Load();
    private readonly DockPanel logPanel = new() { Height = 170 };
    private CancellationTokenSource? operation;
    private readonly IReadOnlyList<CatalogEntry> schemaTemplates;
    private (CatalogEntry Entry, Point Start)? pendingTemplateDrag;
    private static Brush Color(string hex) => new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(hex));
    private bool Dirty => document != null && document.ToString() != saved;

    public MainWindow(string? initial)
    {
        Title = "CS2 • AnimGraph 2 Editor"; Width = 1560; Height = 950; MinWidth = 1050; MinHeight = 650;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/AG2.Editor;component/Assets/app.png"));
        Background = Color("#1c222d"); Foreground = Color("#dbe4f0"); FontFamily = new("Segoe UI"); FontSize = 12;
        foreach (var t in new[] { typeof(TextBox), typeof(ListBox), typeof(TreeView) })
        {
            var style = new Style(t); style.Setters.Add(new Setter(Control.BackgroundProperty, Color("#181e28"))); style.Setters.Add(new Setter(Control.ForegroundProperty, Foreground)); style.Setters.Add(new Setter(Control.BorderBrushProperty, Color("#354151"))); Resources.Add(t, style);
        }
        var buttonStyle = new Style(typeof(Button)); buttonStyle.Setters.Add(new Setter(Control.BackgroundProperty, Color("#344356"))); buttonStyle.Setters.Add(new Setter(Control.ForegroundProperty, Foreground)); buttonStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 6, 10, 6))); buttonStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(3))); Resources.Add(typeof(Button), buttonStyle);
        var shell = new DockPanel(); Content = shell;
        var bar = new WrapPanel { Margin = new(8) }; DockPanel.SetDock(bar, Dock.Top); shell.Children.Add(bar);
        AddButton(bar, "新建", New); AddButton(bar, "打开", Open); AddButton(bar, "保存", () => Save(false)); AddButton(bar, "另存为", () => Save(true));
        AddButton(bar, "撤销", () => History(false)); AddButton(bar, "重做", () => History(true)); AddButton(bar, "自动布局", canvas.ArrangeGraph); AddButton(bar, "适应画布", canvas.Fit); AddButton(bar, "KV3编辑", PreviewDocument); AddButton(bar, "动画预览", OpenModelPreview); AddButton(bar, "编译", () => _ = Compile()); AddButton(bar, "设置", Configure);
        DockPanel.SetDock(status, Dock.Bottom); shell.Children.Add(status);
        var grid = new Grid(); shell.Children.Add(grid);
        grid.ColumnDefinitions.Add(new() { Width = new(260) }); grid.ColumnDefinitions.Add(new() { Width = new(5) }); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new() { Width = new(5) }); grid.ColumnDefinitions.Add(new() { Width = new(330) });
        var left = new DockPanel(); grid.Children.Add(left);
        var tabs = new TabControl(); left.Children.Add(tabs); tabs.Items.Add(new TabItem { Header = "图层级", Content = tree });
        var library = new DockPanel { Background = Background };
        templateCount.Foreground = Foreground; templateDetails.Foreground = Foreground;
        foreach (var control in new UIElement[] { search, templateCategory, templateCount }) { DockPanel.SetDock(control, Dock.Top); library.Children.Add(control); }
        DockPanel.SetDock(templateDetails, Dock.Bottom); library.Children.Add(templateDetails);
        library.Children.Add(palette); tabs.Items.Add(new TabItem { Header = "节点模板", Content = library });
        schemaTemplates = catalog.Entries.Where(entry => entry.Origin == "Schema defaults" && entry.Creatable).ToArray();
        templateCategory.Items.Add("全部分类");
        foreach (var category in schemaTemplates.Select(t => t.Category).Distinct().Order())
            templateCategory.Items.Add(category);
        templateCategory.SelectedIndex = 0;
        templateCategory.SelectionChanged += (_, _) => RefreshPalette();
        palette.SelectionChanged += (_, _) => PreviewSelectedTemplate();
        palette.PreviewMouseLeftButtonDown += BeginTemplateDrag;
        PreviewMouseMove += StartTemplateDrag;
        PreviewMouseLeftButtonUp += (_, _) => pendingTemplateDrag = null;
        var center = new DockPanel(); Grid.SetColumn(center, 2); grid.Children.Add(center); DockPanel.SetDock(breadcrumb, Dock.Top); center.Children.Add(breadcrumb);
        var logTitle = new TextBlock { Text = "日志", Margin = new(8) };
        DockPanel.SetDock(logTitle, Dock.Top); logPanel.Children.Add(logTitle); logPanel.Children.Add(log);
        ApplyLogVisibility(); DockPanel.SetDock(logPanel, Dock.Bottom); center.Children.Add(logPanel); center.Children.Add(canvas);
        var right = new DockPanel(); Grid.SetColumn(right, 4); grid.Children.Add(right);
        right.Children.Add(new ScrollViewer { Content = properties, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        foreach (var col in new[] { 1, 3 }) { var split = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Color("#323c4b") }; Grid.SetColumn(split, col); grid.Children.Add(split); }
        tree.PreviewMouseLeftButtonDown += ClickGraphTreeHeader;
        tree.PreviewMouseMove += StartGraphTreeDrag;
        tree.PreviewMouseLeftButtonUp += (_, _) => pendingGraphDrag = null;
        tree.AllowDrop = true;
        tree.PreviewDragOver += HandleGraphTreeDrag;
        tree.PreviewDrop += HandleGraphTreeDrag;
        tree.DragLeave += (_, _) => ClearGraphDropMark();
        search.TextChanged += (_, _) => RefreshPalette();
        canvas.BeforeEdit = Checkpoint; canvas.Edited = () => { Changed(); Inspect(canvas.Selected); }; canvas.SelectionChanged = Inspect; canvas.Message = Log;
        canvas.DuplicateRequested = Duplicate; canvas.DeleteRequested = Delete;
        canvas.PinNameRequested = EditPinName;
        canvas.ViewReferences = ShowNodeReferences;
        canvas.ResolveNodeTarget = ResolveNodeTarget;
        canvas.EnterGraph = graph =>
        {
            var full = document == null ? null : Graph.All(document.Root).FirstOrDefault(g => ReferenceEquals(g.Data, graph));
            if (full != null) SetGraph(full);
        };
        canvas.EnterNode = node =>
        {
            // Prefer the direct primary graph, independent of KV3 member order.
            var child = new[] { node["m_pChildGraph"], node["m_pSecondaryGraph"] }.FirstOrDefault(g => g?["m_nodes"]?.Items != null);
            if (child != null) canvas.EnterGraph?.Invoke(child);
        };
        AllowDrop = true;
        PreviewDragEnter += PreviewFileDrag;
        PreviewDragOver += PreviewFileDrag;
        PreviewDrop += DropFile;
        PreviewDragEnter += HandleTemplateDrag;
        PreviewDragOver += HandleTemplateDrag;
        PreviewDrop += HandleTemplateDrag;
        PreviewDragLeave += (_, _) => canvas.ClearTemplatePreview();
        PreviewKeyDown += Keys;
        previewDebounce.Tick += (_, _) => { try { WriteModelPreviewSnapshot(); } catch (Exception ex) { Log("预览同步失败：" + ex.Message); } };
        InitializeFileSync();
        Closed += (_, _) => CloseModelPreview();
        Closing += (_, e) => { if (!ConfirmDiscard()) e.Cancel = true; else operation?.Cancel(); };
        Loaded += (_, _) => { RefreshPalette(); if (initial != null) LoadFile(initial); else UpdateGraphStatistics(); };
    }
    private static void AddButton(Panel p, string label, Action action) { var b = new Button { Content = label }; b.Click += (_, _) => action(); p.Children.Add(b); }
    private void Log(string text)
    {
        if (!settings.LogEnabled) return;
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        using var reader = new StringReader(text);
        var lines = new System.Text.StringBuilder();
        while (reader.ReadLine() is { } line)
            lines.Append('[').Append(timestamp).Append("] ").AppendLine(line);
        var message = lines.ToString();
        void Append() { if (settings.LogEnabled) { log.AppendText(message); log.ScrollToEnd(); } }
        if (Dispatcher.CheckAccess()) Append();
        else Dispatcher.BeginInvoke(Append);
    }
    private bool ConfirmDiscard() => !Dirty || MessageBox.Show(this, "有未保存的修改。放弃这些修改？", "AnimGraph 2", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    private void Checkpoint()
    {
        if (document == null) return;
        if (undo.Count >= 40) { var recent = undo.Take(39).Reverse().ToArray(); undo.Clear(); foreach (var state in recent) undo.Push(state); }
        undo.Push(document.ToString()); redo.Clear();
    }
    private void UpdateGraphStatistics() => status.Text = GraphStatistics.Measure(canvas.GraphData).ToString();
    private void Changed() { WatchDocumentFile(); canvas.InvalidateVisual(); Title = $"{(Dirty ? "● " : "")}{Path.GetFileName(file) ?? "Untitled"} — CS2 AnimGraph 2"; UpdateGraphStatistics(); QueueModelPreview(); }
    private void Refresh(string? graphId = null, bool arrange = false)
    {
        if (document == null) return;
        var previousGraphId = canvas.GraphData?.S("m_ID");
        var previousSelectionId = canvas.Selected?.S("m_ID");
        var previousView = canvas.CaptureView();
        var expansion = CaptureGraphTreeExpansion();
        tree.Items.Clear();
        var graphs = Graph.All(document.Root);
        var branches = new Dictionary<Kv, TreeViewItem>();
        foreach (var g in graphs)
        {
            var item = new TreeViewItem
            {
                Style = GraphTreeItemStyle,
                IsExpanded = expansion.TryGetValue(GraphTreeKey(g), out var expanded) ? expanded : g.Parent == null
            };
            SetGraphTreeLabel(item, g);
            if (g.Parent is { } parent) branches[parent.Data].Items.Add(item); else tree.Items.Add(item);
            branches.Add(g.Data, item);
        }
        var selected = graphs.FirstOrDefault(g => g.Data.S("m_ID") == graphId) ?? graphs.FirstOrDefault();
        if (selected != null)
        {
            SetGraph(selected, remember: false, arrange: arrange);
            // Editing reconstructs the document, but the camera belongs to the current view.
            // Resolve selection by ID because undo/redo replaces all node instances.
            if (graphId != null && graphId == previousGraphId && selected.Data.S("m_ID") == previousGraphId)
            {
                canvas.RestoreView(previousView);
                canvas.Selected = selected.Data.A("m_nodes").FirstOrDefault(n => n.S("m_ID") == previousSelectionId);
                Inspect(canvas.Selected);
            }
        }
        Changed();
    }
    private void RefreshPalette()
    {
        var selected = (palette.SelectedItem as ListBoxItem)?.Tag as CatalogEntry;
        palette.Items.Clear();
        var category = templateCategory.SelectedItem as string;
        var shown = schemaTemplates
            .Where(t => category == null || category == "全部分类" || t.Category == category)
            .Where(t => (t.ClassName + " " + t.Variant + " " + t.Category + " " + string.Join(" ", t.Sources))
                .Contains(search.Text, StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => t.Category).ThenBy(t => t.ClassName).ThenBy(t => t.Variant).ToList();
        foreach (var entry in shown) palette.Items.Add(new ListBoxItem { Content = entry.Label, Tag = entry, Foreground = Foreground });
        UpdateTemplateAvailability();
        templateCount.Text = $"{shown.Count} 条结果";
        if (selected != null) palette.SelectedItem = palette.Items.Cast<ListBoxItem>().FirstOrDefault(i => ReferenceEquals(i.Tag, selected));
    }

    private void UpdateTemplateAvailability()
    {
        foreach (var item in palette.Items.Cast<ListBoxItem>())
        {
            var entry = (CatalogEntry)item.Tag;
            var available = canvas.GraphData is { } graph && NodeCatalog.CanInsert(entry, graph);
            // Unavailable templates remain selectable so their description and preview can be inspected.
            item.Foreground = available ? Foreground : Color("#77808e");
        }
    }

    private static string TemplateGraphTypes(CatalogEntry entry)
    {
        if (entry.GraphKinds.Length > 0) return string.Join(", ", entry.GraphKinds);
        var template = Kv3.ParseValue(entry.Template);
        return template.A("m_inputPins").Concat(template.A("m_outputPins")).Any(p => p.S("m_type") == "Pose")
            ? "BlendTree" : "流程图（FlowGraph）";
    }

    private void PreviewSelectedTemplate()
    {
        var entry = (palette.SelectedItem as ListBoxItem)?.Tag as CatalogEntry;
        templateDetails.Text = entry == null ? "" : $"分类: {entry.Category}\n图类型: {TemplateGraphTypes(entry)}\n作用：{NodeDescriptions.Purpose(entry)}";
        if (entry == null)
        {
            if (canvas.Selected == null) ShowProperties(null, readOnly: true);
            return;
        }

        canvas.Selected = null;
        canvas.InvalidateVisual();
        ShowProperties(Kv3.ParseValue(entry.Template), readOnly: true);
    }

    private void BeginTemplateDrag(object sender, MouseButtonEventArgs e)
    {
        var item = ItemsControl.ContainerFromElement(palette, (DependencyObject)e.OriginalSource) as ListBoxItem;
        pendingTemplateDrag = item?.Tag is CatalogEntry entry && canvas.GraphData is { } graph && NodeCatalog.CanInsert(entry, graph)
            ? (entry, e.GetPosition(this)) : null;
    }

    private void StartTemplateDrag(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            pendingTemplateDrag = null;
            return;
        }
        if (pendingTemplateDrag is not { } drag) return;
        var distance = e.GetPosition(this) - drag.Start;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        pendingTemplateDrag = null;
        e.Handled = true;
        try
        {
            DragDrop.DoDragDrop(palette, new DataObject(TemplateDragFormat, drag.Entry, autoConvert: false), DragDropEffects.Copy);
        }
        finally { canvas.ClearTemplatePreview(); }
    }

    private void HandleTemplateDrag(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(TemplateDragFormat, autoConvert: false)) return;

        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (e.OriginalSource != canvas || (e.AllowedEffects & DragDropEffects.Copy) == 0 ||
            canvas.GraphData is not { } graph ||
            e.Data.GetData(TemplateDragFormat, autoConvert: false) is not CatalogEntry entry ||
            !schemaTemplates.Contains(entry))
        {
            canvas.ClearTemplatePreview();
            return;
        }

        var isDrop = e.RoutedEvent == DragDrop.PreviewDropEvent;
        if (!NodeCatalog.CanInsert(entry, graph))
        {
            canvas.ClearTemplatePreview();
            if (isDrop) Log("此模板不可插入当前图。适用图类型: " + string.Join(", ", entry.GraphKinds));
            return;
        }
        if (entry.ClassName.EndsWith("ResultNode", StringComparison.Ordinal) &&
            graph.A("m_nodes").Any(n => n.S("_class").EndsWith("ResultNode", StringComparison.Ordinal)))
        {
            canvas.ClearTemplatePreview();
            if (isDrop) Log("当前图已有 Result 节点，请编辑现有节点。");
            return;
        }

        var position = canvas.UpdateTemplatePreview(entry, e.GetPosition(canvas));
        if (isDrop)
        {
            canvas.ClearTemplatePreview();
            InsertTemplate(entry, graph, position);
        }
        e.Effects = DragDropEffects.Copy;
    }

    private void SetGraph(GraphRef g, bool remember = true, bool arrange = false)
    {
        if (remember && ReferenceEquals(canvas.GraphData, g.Data)) return;
        canvas.EndInteraction();
        if (remember && canvas.GraphData is { } current)
            navigation.Push(new(current.S("m_ID"), canvas.Selected?.S("m_ID"), canvas.CaptureView()));
        var layoutChanged = canvas.ApplyInitialLayout(g.Data, arrange);
        canvas.GraphData = g.Data; canvas.Selected = null;
        UpdateGraphStatistics();
        UpdateTemplateAvailability();
        UpdateBreadcrumb(g);
        Inspect(null); canvas.Fit(); canvas.InvalidateVisual();
        SelectGraphInTree(tree.Items, g.Data);
        if (layoutChanged) Changed();
    }

    private Action? ResolveNodeTarget(Kv source, string field)
    {
        var id = source.S(field);
        if (document == null || string.IsNullOrWhiteSpace(id) || id == Guid.Empty.ToString()) return null;
        bool Matches(Kv n) => string.Equals(n.S("m_ID"), id, StringComparison.OrdinalIgnoreCase);
        var graphs = Graph.All(document.Root);
        if (field == "m_parameterUUID")
        {
            foreach (var owner in graphs)
            {
                var parameter = owner.Data.A("m_nodes").FirstOrDefault(n => Matches(n) &&
                    (n.S("_class").EndsWith("ControlParameterNode", StringComparison.Ordinal) ||
                     n.S("_class").EndsWith("VirtualParameterNode", StringComparison.Ordinal)));
                if (parameter != null) return () => { SetGraph(owner); canvas.FocusNode(parameter); };
            }
            return null;
        }
        var graph = graphs.FirstOrDefault(g => g.Data == canvas.GraphData);
        while (graph != null && graph.Data.S("m_graphType") != "StateMachine") graph = graph.Parent;
        if (graph == null) return null;
        var state = graph.Data.A("m_nodes").FirstOrDefault(n => StateMachineLayout.IsState(n) && Matches(n));
        if (state == null) return null;
        return () => { SetGraph(graph); canvas.FocusNode(state); };
    }

    private void UpdateBreadcrumb(GraphRef graph)
    {
        breadcrumb.Inlines.Clear();
        var ancestors = new Stack<GraphRef>();
        for (var ancestor = graph.Parent; ancestor != null; ancestor = ancestor.Parent)
            ancestors.Push(ancestor);

        foreach (var ancestor in ancestors)
        {
            var link = new Hyperlink(new Run(ancestor.Label)) { Foreground = Brushes.LightSteelBlue };
            link.Click += (_, _) =>
            {
                canvas.Focus();
                SetGraph(ancestor);
            };
            breadcrumb.Inlines.Add(link);
            breadcrumb.Inlines.Add(new Run(" / "));
        }
        breadcrumb.Inlines.Add(new Run(graph.Label) { Foreground = Foreground });
        breadcrumb.Inlines.Add(new Run("  /  " + graph.Data.S("m_graphType")));
    }

    private static bool SelectGraphInTree(ItemCollection items, Kv graph)
    {
        foreach (TreeViewItem item in items)
        {
            if (item.Tag is GraphRef g && ReferenceEquals(g.Data, graph))
            {
                item.IsSelected = true; item.BringIntoView(); return true;
            }
            if (SelectGraphInTree(item.Items, graph)) { item.IsExpanded = true; return true; }
        }
        return false;
    }
    private bool NavigateBack()
    {
        if (document == null) return false;
        // Undo/redo reconstructs the KV3 tree, so resolve IDs against the current document.
        var graphs = Graph.All(document.Root);
        while (navigation.TryPop(out var entry))
        {
            var graph = graphs.FirstOrDefault(g => g.Data.S("m_ID") == entry.GraphId);
            if (graph == null || ReferenceEquals(graph.Data, canvas.GraphData)) continue;
            canvas.Focus(); // Apply any pending property edit before replacing the inspector.
            SetGraph(graph, remember: false);
            canvas.Selected = graph.Data.A("m_nodes").FirstOrDefault(n => n.S("m_ID") == entry.SelectedNodeId);
            canvas.RestoreView(entry.View); Inspect(canvas.Selected);
            return true;
        }
        return false;
    }
    private void Inspect(Kv? node)
    {
        palette.SelectedItem = null;
        ShowProperties(node, readOnly: false);
    }

    private void ShowProperties(Kv? node, bool readOnly)
    {
        properties.Children.Clear(); if (node?.Fields == null) return;
        var className = node.S("_class");
        var title = className.Length > 0 ? className : Graph.Label(node);
        if (readOnly) title += "（预览）";
        properties.Children.Add(new TextBlock { Text = title, Margin = new(10), FontSize = 18, TextWrapping = TextWrapping.Wrap });
        var owner = propertyLayouts.ResolveClass(className);
        foreach (var key in propertyLayouts.OrderedKeys(node, owner))
        {
            if (key is "_class" or "m_pChildGraph" or "m_pSecondaryGraph" or "m_inputPins" or "m_outputPins") continue;
            AddProperty(properties, key, () => node[key]!, v =>
            {
                node[key] = v;
                if (key == "m_name") RefreshGraphTreeLabels();
            }, node, readOnly,
                structured: key is "m_pDefaultVariationData" or "m_overrides", owner: owner,
                displayName: key == "m_name" ? "别名" : key);
        }
    }

    private static Button ArrayAction(bool add, bool enabled, Action action)
    {
        var button = new Button
        {
            Content = add ? "+" : "×", Style = ArrayActionStyle, IsEnabled = enabled,
            ToolTip = add ? "添加元素" : "删除此元素"
        };
        System.Windows.Automation.AutomationProperties.SetName(button, add ? "添加元素" : "删除此元素");
        button.Click += (_, e) => { e.Handled = true; action(); };
        return button;
    }

    private void AddProperty(Panel panel, string key, Func<Kv> getValue, Action<Kv> setValue,
        Kv node, bool readOnly, bool structured, string owner, Action? remove = null, string? displayName = null,
        string? declaredObjectClass = null, string? declaredValueType = null)
    {
        var value = getValue();
        var fieldLayout = propertyLayouts.Find(owner, key);
        declaredValueType ??= fieldLayout?.ValueType;
        if (string.IsNullOrEmpty(declaredObjectClass)) declaredObjectClass = fieldLayout?.ObjectClass;
        readOnly |= key == "_class" || key == "m_ID" && ReferenceEquals(value, node["m_ID"]);
        var arrayField = arrayFields.Find(owner, key);
        var enumField = enumFields.Find(owner, key);
        var typeLabel = new TextBlock
        {
            Foreground = Color("#8492a6"), Margin = new(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent
        };
        ToolTipService.SetInitialShowDelay(typeLabel, 1000);
        ToolTipService.SetBetweenShowDelay(typeLabel, 0);
        ToolTipService.SetShowDuration(typeLabel, 30000);
        void RefreshType()
        {
            var current = getValue();
            var defaultElement = current.Items is { Count: 0 } ? arrayField?.CreateElement(node) : null;
            typeLabel.Text = $"<{(enumField != null ? "Enum" : PropertyValueType.Describe(current, defaultElement, declaredValueType))}>";
            var className = current.Fields != null ? current.S("_class") : "";
            if (current.Fields != null && string.IsNullOrWhiteSpace(className) && declaredObjectClass != null)
                className = declaredObjectClass.Contains(':') ? declaredObjectClass[(declaredObjectClass.IndexOf(':') + 1)..] : declaredObjectClass;
            typeLabel.ToolTip = current.Fields == null ? null : string.IsNullOrWhiteSpace(className) ? "Object" : className;
        }
        RefreshType();
        var vectorDimensions = PropertyValueType.VectorDimensions(declaredValueType);
        structured |= value.Fields != null || arrayField != null || vectorDimensions > 0;
        if (structured && (value.Fields != null || value.Items != null))
        {
            var fields = new StackPanel { Margin = new(0, 0, 0, 4) };
            var header = value.Items != null && vectorDimensions == 0 ? $"{key} ({value.Items.Count})" : key;
            var title = new TextBlock { Text = header, VerticalAlignment = VerticalAlignment.Center };
            var heading = new StackPanel { Orientation = Orientation.Horizontal };
            heading.SetBinding(FrameworkElement.ToolTipProperty,
                new System.Windows.Data.Binding(nameof(FrameworkElement.ToolTip)) { Source = typeLabel });
            ToolTipService.SetInitialShowDelay(heading, 1000);
            ToolTipService.SetBetweenShowDelay(heading, 0);
            ToolTipService.SetShowDuration(heading, 30000);
            heading.Children.Add(title);
            heading.Children.Add(typeLabel);
            if (remove != null) heading.Children.Add(ArrayAction(false, !readOnly, remove));
            var expander = new Expander
            {
                Header = heading, Content = fields, IsExpanded = vectorDimensions > 0 || key == "m_pDefaultVariationData" || key.StartsWith('['),
                Style = PropertyExpanderStyle, Margin = new(4, 2, 6, 0), Foreground = Color("#c6d0dd")
            };
            panel.Children.Add(expander);
            void RefreshItems()
            {
                fields.Children.Clear();
                for (var i = 0; i < value.Items!.Count; i++) AddItem(i);
                title.Text = $"{key} ({value.Items.Count})";
                RefreshType();
            }
            void AddItem(int index)
            {
                var element = value.Items![index];
                void RemoveItem()
                {
                    if (readOnly || canvas.GraphData?.A("m_nodes").Contains(node) != true || !value.Items.Contains(element)) return;
                    Checkpoint();
                    value.Items.Remove(element);
                    RefreshItems();
                    Changed();
                }
                void SetItem(Kv updated)
                {
                    var currentIndex = value.Items.IndexOf(element);
                    if (currentIndex < 0) return;
                    value.Items[currentIndex] = updated;
                    element = updated;
                    RefreshType();
                }
                var componentName = index < vectorDimensions ? "xyzw"[index].ToString() : $"[{index}]";
                AddProperty(fields, componentName, () => element, SetItem,
                    node, readOnly, structured: true, owner: "",
                    remove: arrayField != null && vectorDimensions == 0 ? RemoveItem : null,
                    declaredObjectClass: !string.IsNullOrEmpty(arrayField?.ElementClass) ? arrayField.ElementClass : fieldLayout?.ElementClass,
                    declaredValueType: PropertyValueType.ElementType(declaredValueType));
            }
            if (arrayField != null && value.Items != null && vectorDimensions == 0)
            {
                heading.Children.Add(ArrayAction(true, !readOnly, () =>
                {
                    if (readOnly || canvas.GraphData?.A("m_nodes").Contains(node) != true) return;
                    var element = arrayField.CreateElement(node);
                    Checkpoint();
                    value.Items.Add(element);
                    AddItem(value.Items.Count - 1);
                    title.Text = $"{key} ({value.Items.Count})";
                    RefreshType();
                    expander.IsExpanded = true;
                    Changed();
                }));
            }
            if (value.Fields != null)
            {
                var objectType = value.S("_class");
                var fieldOwner = propertyLayouts.ResolveClass(objectType, declaredObjectClass);
                foreach (var name in propertyLayouts.OrderedKeys(value, fieldOwner).Where(name => name != "_class"))
                    AddProperty(fields, name, () => value[name]!, v => value[name] = v, node, readOnly,
                        structured: true, owner: fieldOwner);
            }
            else
                for (var i = 0; i < value.Items!.Count; i++)
                    AddItem(i);
            return;
        }

        void Apply(Kv updated)
        {
            if (readOnly || canvas.GraphData?.A("m_nodes").Contains(node) != true ||
                Kv3.WriteValue(updated) == Kv3.WriteValue(getValue())) return;
            Checkpoint();
            setValue(updated);
            RefreshType();
            Changed();
        }

        var label = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(10, 9, 10, 3) };
        label.Children.Add(new TextBlock { Text = displayName ?? key, Foreground = Brushes.LightSteelBlue, VerticalAlignment = VerticalAlignment.Center });
        label.Children.Add(typeLabel);
        if (remove != null) label.Children.Add(ArrayAction(false, !readOnly, remove));
        panel.Children.Add(label);
        if (enumField != null && value.Fields == null && value.Items == null)
        {
            var (options, selected) = enumField.Choices(value);
            var selector = PropertyChoiceEditor.Create(options, selected, readOnly,
                option => Apply(option.Value.Clone()), nameof(EnumOption.Label));
            System.Windows.Automation.AutomationProperties.SetName(selector, displayName ?? key);
            panel.Children.Add(selector);
            return;
        }
        if (value.Raw is "true" or "false")
        {
            var selector = PropertyChoiceEditor.Create(new[] { "false", "true" }, value.Raw, readOnly, selected => Apply(new Kv { Raw = selected }));
            System.Windows.Automation.AutomationProperties.SetName(selector, displayName ?? key);
            panel.Children.Add(selector);
            return;
        }

        var plainString = value.Raw.StartsWith('"');
        string Display() => plainString ? getValue().Text : Kv3.WriteValue(getValue());
        var box = new TextBox
        {
            Text = Display(), Margin = new(10, 0, 10, 0),
            AcceptsReturn = value.Fields != null || value.Items != null, TextWrapping = TextWrapping.Wrap,
            MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsReadOnly = readOnly
        };
        panel.Children.Add(box);
        if (readOnly) return;
        box.LostKeyboardFocus += (_, _) =>
        {
            if (box.Text == Display()) return;
            try
            {
                var updated = plainString ? Kv.Str(box.Text) : Kv3.ParseValue(box.Text);
                if (structured && double.TryParse(value.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                {
                    if (!double.TryParse(updated.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number))
                        throw new FormatException("请输入有效数值。");
                }
                Apply(updated);
            }
            catch (Exception ex) { Log("属性未应用: " + ex.Message); box.Text = Display(); }
        };
    }
    private void New()
    {
        if (!ConfirmDiscard()) return;
        var root = Kv.Obj(); root["_class"] = Kv.Str("CNmGraphDocument"); root["m_nVersion"] = new() { Raw = "0" };
        var graph = Kv.Obj(); graph["_class"] = Kv.Str("CNmGraphDocFlowGraph"); graph["m_ID"] = Kv.Str(Graph.Id()); graph["m_graphType"] = Kv.Str("BlendTree"); graph["m_nodes"] = Kv.Arr([]); graph["m_connections"] = Kv.Arr([]); graph["m_viewOffset"] = Kv3.ParseValue("[0.0,0.0]"); graph["m_flViewZoom"] = new() { Raw = "1.0" }; root["m_pRootGraph"] = graph;
        root["m_variationHierarchy"] = Kv3.ParseValue("{m_variations=[{m_ID=\"Default\" m_parentID=\"\" m_skeleton=\"\"}]}"); root["m_debugParameterSets"] = Kv.Arr([]); root["m_dictionaryIDSetIDs"] = Kv.Arr([]);
        document = new() { Root = root }; saved = ""; file = null; undo.Clear(); redo.Clear(); navigation.Clear(); canvas.ResetDocumentLayout(); Refresh(); Log("新建空文档。");
    }
    private void Open()
    {
        if (!ConfirmDiscard()) return;
        var dialog = new OpenFileDialog { Filter = "AnimGraph 2|*.vnmgraph;*.vnmgraph_c|All files|*.*" };
        if (dialog.ShowDialog(this) != true) return;

        if (dialog.FileName.EndsWith(".vnmgraph_c", StringComparison.OrdinalIgnoreCase))
            _ = OpenCompiledGraph(dialog.FileName);
        else
            LoadFile(dialog.FileName);
    }

    private static string? DroppedGraphPath(DragEventArgs e)
    {
        if ((e.AllowedEffects & DragDropEffects.Copy) == 0 ||
            e.Data.GetData(DataFormats.FileDrop, autoConvert: false) is not string[] { Length: 1 } paths ||
            !string.Equals(Path.GetExtension(paths[0]), ".vnmgraph", StringComparison.OrdinalIgnoreCase))
            return null;

        return paths[0];
    }

    private void PreviewFileDrag(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop, autoConvert: false)) return;

        e.Effects = DroppedGraphPath(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void DropFile(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop, autoConvert: false)) return;

        e.Handled = true;
        e.Effects = DragDropEffects.None;
        var path = DroppedGraphPath(e);
        if (path == null || !File.Exists(path)) return;

        // Apply inspector edits on lost focus before checking whether the document is dirty.
        Keyboard.Focus(canvas);
        if (ConfirmDiscard() && LoadFile(path))
            e.Effects = DragDropEffects.Copy;
    }

    private bool LoadFile(string path)
    {
        try
        {
            var sourceText = File.ReadAllText(path);
            var parsed = Kv3.Parse(sourceText);
            if (parsed.Root.S("_class") != "CNmGraphDocument" || Graph.All(parsed.Root).Count == 0)
                throw new FormatException("不是可编辑的 CNmGraphDocument。请先使用 Source2Viewer 反编译。");

            document = parsed;
            file = path;
            saved = parsed.ToString();
            WatchDocumentFile(); observedFileText = sourceText;
            undo.Clear();
            redo.Clear();
            navigation.Clear();
            canvas.ResetDocumentLayout();
            Refresh();
            Log("Opened: " + path);
            return true;
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
            return false;
        }
    }
    private void RepairCompatibility()
    {
        if (document == null) return;
        try
        {
            var repaired = document.Root.Clone(); var count = GraphCompatibility.Repair(repaired);
            if (count == 0) { Log("没有需要迁移的已知旧字段。"); return; }
            var graphId = canvas.GraphData?.S("m_ID"); Checkpoint(); document.Root = repaired; Refresh(graphId);
            Log($"已修复 {count} 处已知兼容问题（旧字段名或无效默认值）；保存后生效，可撤销。");
        }
        catch (InvalidOperationException ex) { Log(ex.Message); }
    }
    private bool Save(bool saveAs, Action<string>? onError = null)
    {
        Keyboard.Focus(canvas);
        if (document == null) return false;
        if (!saveAs && file != null && File.Exists(file) && !SynchronizeExternalFile(onError)) return false;
        if (saveAs || file == null) { var d = new SaveFileDialog { Filter = "AnimGraph 2|*.vnmgraph", FileName = Path.GetFileName(file) ?? "graph.vnmgraph" }; if (d.ShowDialog(this) != true) return false; file = d.FileName; }
        try { var text = document.ToString(); var temp = file + ".tmp"; File.WriteAllText(temp, text); File.Move(temp, file!, true); saved = text; Changed(); observedFileText = text; Log("Saved: " + file); return true; } catch (Exception ex) { (onError ?? Log)(ex.Message); return false; }
    }
    private void History(bool forward)
    {
        if (document == null) return; var source = forward ? redo : undo; var target = forward ? undo : redo; if (source.Count == 0) return;
        canvas.EndInteraction();
        var id = canvas.GraphData?.S("m_ID"); target.Push(document.ToString()); document = Kv3.Parse(source.Pop()); Refresh(id, arrange: false);
    }
    private void Duplicate()
    {
        if (canvas.Selected is not { } node || canvas.GraphData is not { } graph) return;
        var copy = Graph.Duplicate(node);
        Checkpoint();
        graph.A("m_nodes").Add(copy);
        Refresh(graph.S("m_ID"));
        canvas.Selected = copy;
        Inspect(copy);
    }
    private void InsertTemplate(CatalogEntry entry, Kv graph, Point position)
    {
        var copy = NodeCatalog.Create(entry);
        Graph.Position(copy, position.X, position.Y);
        Checkpoint();
        graph.A("m_nodes").Add(copy);
        if (copy.S("_class") == "CNmGraphDocStateNode" && (graph.S("m_entryStateID").Length == 0 || graph.S("m_entryStateID") == Guid.Empty.ToString())) graph["m_entryStateID"] = Kv.Str(copy.S("m_ID"));
        Refresh(graph.S("m_ID"), arrange: false);
        canvas.Selected = copy;
        Inspect(copy);
        Log("已添加 " + entry.Label);
    }
    private void Delete()
    {
        if (canvas.DeleteSelectedConnection()) return;
        if (canvas.Selected is not { } n || canvas.GraphData == null) return;
        Checkpoint(); var id = n.S("m_ID"); canvas.GraphData.A("m_nodes").Remove(n); canvas.GraphData.A("m_connections").RemoveAll(c => c.S("m_fromNodeID") == id || c.S("m_toNodeID") == id);
        canvas.GraphData.A("m_nodes").RemoveAll(c => c.S("m_startStateID") == id || c.S("m_endStateID") == id);
        Refresh(canvas.GraphData.S("m_ID"));
    }
    private void DeleteSelectedGraph()
    {
        if (document == null || tree.SelectedItem is not TreeViewItem { Tag: GraphRef selectedGraph }) return;
        var current = Graph.All(document.Root).FirstOrDefault(g => ReferenceEquals(g.Data, selectedGraph.Data));
        if (current == null) return;
        if (current.Parent == null) { Log("根图不能删除。"); return; }
        foreach (var owner in document.Root.Walk())
        {
            foreach (var key in new[] { "m_pChildGraph", "m_pSecondaryGraph" })
            {
                if (!ReferenceEquals(owner[key], current.Data)) continue;
                canvas.EndInteraction();
                Checkpoint();
                owner[key] = new Kv(); // Preserve the graph pointer field as KV3 null.
                Refresh(current.Parent.Data.S("m_ID"), arrange: false);
                if (tree.SelectedItem is TreeViewItem parentItem) parentItem.Focus();
                Log("已删除子图：" + current.Label + "（可撤销）");
                return;
            }
        }
    }
    private string? PreparePreviewPath()
    {
        if (document == null) return null;
        if (file == null)
        {
            Log("请先保存文件，再进行 KV3编辑。");
            return null;
        }
        // Edit the actual source file; a failed save must not open stale content.
        if ((Dirty || !File.Exists(file)) && !Save(false)) return null;
        return file;
    }
    private void PreviewDocument()
    {
        if (document == null) { Log("请先新建或打开文档。"); return; }
        Keyboard.Focus(canvas);
        try
        {
            var path = PreparePreviewPath();
            if (path == null) return;
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" });
            Log("KV3编辑: " + path);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1155)
        {
            Log("请在 Windows 中为 .vnmgraph 设置默认打开程序后重试。");
        }
        catch (Exception ex) { Log("无法打开 KV3编辑: " + ex.Message); }
    }
    private string? EditPinName(string value)
    {
        var dialog = new Window
        {
            Owner = this, Title = "重命名引脚", Width = 420, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Background, Foreground = Foreground, FontFamily = FontFamily, FontSize = FontSize,
            ShowInTaskbar = false
        };
        dialog.Resources[typeof(TextBox)] = Resources[typeof(TextBox)];
        dialog.Resources[typeof(Button)] = Resources[typeof(Button)];
        var panel = new StackPanel { Margin = new(16) };
        panel.Children.Add(new TextBlock { Text = "引脚名称", Margin = new(0, 0, 0, 8) });
        var box = new TextBox { Text = value, Padding = new(4, 3, 4, 3) };
        System.Windows.Automation.AutomationProperties.SetName(box, "引脚名称");
        panel.Children.Add(box);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 12, 0, 0) };
        var apply = new Button { Content = "确定", IsDefault = true, MinWidth = 72 };
        var cancel = new Button { Content = "取消", IsCancel = true, MinWidth = 72 };
        apply.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(apply); buttons.Children.Add(cancel); panel.Children.Add(buttons);
        dialog.Content = panel;
        dialog.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return dialog.ShowDialog() == true ? box.Text : null;
    }
    private async Task OpenCompiledGraph(string path)
    {
        if (operation != null) { Log("已有工具任务正在运行。"); return; }
        var output = Path.Combine(Settings.DirectoryPath, "imports", Guid.NewGuid().ToString("N"));
        operation = new();
        try
        {
            Directory.CreateDirectory(output);
            var exit = await ToolRunner.Run(settings.Viewer, ["-i", path, "-d", "-o", output], Log, operation.Token);
            var files = Directory.GetFiles(output, "*.vnmgraph", SearchOption.AllDirectories);
            if (exit != 0 || files.Length != 1) throw new InvalidOperationException("反编译未生成唯一可编辑文档，详见日志。");
            // Edits made while the external process was running must not be discarded silently.
            if (ConfirmDiscard() && LoadFile(files[0]))
            {
                RepairCompatibility();
                file = null;
                saved = "";
                Changed();
            }
        }
        catch (Exception ex) { Log(ex is OperationCanceledException ? "任务已取消" : ex.Message); }
        finally { operation.Dispose(); operation = null; }
    }
    private void Keys(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            e.Handled = true;
            if (!e.IsRepeat) FindNode();
            return;
        }
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            // Let an open dropdown consume Escape before handling graph navigation.
            if (Keyboard.FocusedElement is ComboBox { IsDropDownOpen: true } or ComboBoxItem) return;
            e.Handled = canvas.EndInteraction() || NavigateBack(); return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S) { Save(false); e.Handled = true; return; }
        if (Keyboard.FocusedElement is TextBox) return;
        if (Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement is ComboBox or ComboBoxItem) return;
        if (tree.IsKeyboardFocusWithin && Keyboard.Modifiers == ModifierKeys.None && e.Key is Key.Delete or Key.Back)
        {
            DeleteSelectedGraph(); e.Handled = true; return;
        }
        if (tree.IsKeyboardFocusWithin && Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Enter &&
            tree.SelectedItem is TreeViewItem { Tag: GraphRef graph })
        {
            SetGraph(graph); canvas.Focus(); e.Handled = true; return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control) { if (e.Key == Key.Z) History(false); else if (e.Key == Key.Y) History(true); else if (e.Key == Key.D) Duplicate(); else if (e.Key == Key.O) Open(); else return; e.Handled = true; }
        else if (e.Key == Key.F) { canvas.Fit(); e.Handled = true; }
        else if (e.Key == Key.Delete || e.Key == Key.Back && canvas.SelectedConnection != null) { Delete(); e.Handled = true; }
    }
}
