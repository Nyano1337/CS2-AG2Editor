using AG2.Core;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AG2.Editor;

public sealed class MainWindow : Window
{
    private readonly GraphCanvas canvas = new();
    private readonly TreeView tree = new();
    private readonly StackPanel properties = new();
    private readonly ListBox palette = new();
    private readonly TextBox search = new() { ToolTip = "搜索当前文档里的节点模板", Margin = new(8) };
    private readonly TextBox log = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new("Consolas"), FontSize = 11 };
    private readonly TextBlock breadcrumb = new() { Margin = new(14, 10, 8, 10), Foreground = Brushes.LightSteelBlue };
    private readonly TextBlock status = new() { Margin = new(12, 6, 12, 6) };
    private Kv3? document;
    private string? file;
    private string saved = "";
    private readonly Stack<string> undo = new(), redo = new();
    private Settings settings = Settings.Load();
    private CancellationTokenSource? operation;
    private bool refreshing;
    private List<Kv> templates = [];
    private static Brush Color(string hex) => new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(hex));
    private bool Dirty => document != null && document.ToString() != saved;

    public MainWindow(string? initial)
    {
        Title = "CS2 • AnimGraph 2 Editor"; Width = 1560; Height = 950; MinWidth = 1050; MinHeight = 650;
        Background = Color("#1c222d"); Foreground = Color("#dbe4f0"); FontFamily = new("Segoe UI"); FontSize = 12;
        foreach (var t in new[] { typeof(TextBox), typeof(ListBox), typeof(TreeView) })
        {
            var style = new Style(t); style.Setters.Add(new Setter(Control.BackgroundProperty, Color("#181e28"))); style.Setters.Add(new Setter(Control.ForegroundProperty, Foreground)); style.Setters.Add(new Setter(Control.BorderBrushProperty, Color("#354151"))); Resources.Add(t, style);
        }
        var buttonStyle = new Style(typeof(Button)); buttonStyle.Setters.Add(new Setter(Control.BackgroundProperty, Color("#344356"))); buttonStyle.Setters.Add(new Setter(Control.ForegroundProperty, Foreground)); buttonStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 6, 10, 6))); buttonStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(3))); Resources.Add(typeof(Button), buttonStyle);
        var shell = new DockPanel(); Content = shell;
        var bar = new WrapPanel { Margin = new(8) }; DockPanel.SetDock(bar, Dock.Top); shell.Children.Add(bar);
        AddButton(bar, "新建", New); AddButton(bar, "打开…", Open); AddButton(bar, "VPK 导入…", () => _ = Import()); AddButton(bar, "保存", () => Save(false)); AddButton(bar, "另存为…", () => Save(true));
        AddButton(bar, "撤销", () => History(false)); AddButton(bar, "重做", () => History(true)); AddButton(bar, "适应画布", canvas.Fit); AddButton(bar, "校验", Validate); AddButton(bar, "编译", () => _ = Compile()); AddButton(bar, "取消任务", () => operation?.Cancel()); AddButton(bar, "工具设置", Configure);
        DockPanel.SetDock(status, Dock.Bottom); shell.Children.Add(status);
        var grid = new Grid(); shell.Children.Add(grid);
        grid.ColumnDefinitions.Add(new() { Width = new(260) }); grid.ColumnDefinitions.Add(new() { Width = new(5) }); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new() { Width = new(5) }); grid.ColumnDefinitions.Add(new() { Width = new(330) });
        var left = new DockPanel(); grid.Children.Add(left);
        var leftTitle = new TextBlock { Text = "GRAPH EXPLORER / 子图", Margin = new(12), FontWeight = FontWeights.SemiBold }; DockPanel.SetDock(leftTitle, Dock.Top); left.Children.Add(leftTitle);
        var tabs = new TabControl(); left.Children.Add(tabs); tabs.Items.Add(new TabItem { Header = "图层级", Content = tree });
        var library = new DockPanel(); DockPanel.SetDock(search, Dock.Top); library.Children.Add(search); var insert = new Button { Content = "从选中模板添加节点" }; insert.Click += (_, _) => InsertTemplate(); DockPanel.SetDock(insert, Dock.Bottom); library.Children.Add(insert); library.Children.Add(palette); tabs.Items.Add(new TabItem { Header = "节点模板", Content = library });
        var center = new DockPanel(); Grid.SetColumn(center, 2); grid.Children.Add(center); DockPanel.SetDock(breadcrumb, Dock.Top); center.Children.Add(breadcrumb);
        var bottom = new DockPanel { Height = 170 }; var logTitle = new TextBlock { Text = "OUTPUT / 导入与编译日志", Margin = new(8) }; DockPanel.SetDock(logTitle, Dock.Top); bottom.Children.Add(logTitle); bottom.Children.Add(log); DockPanel.SetDock(bottom, Dock.Bottom); center.Children.Add(bottom); center.Children.Add(canvas);
        var right = new DockPanel(); Grid.SetColumn(right, 4); grid.Children.Add(right); var inspectorTitle = new TextBlock { Text = "DETAILS / 属性", Margin = new(12), FontWeight = FontWeights.SemiBold }; DockPanel.SetDock(inspectorTitle, Dock.Top); right.Children.Add(inspectorTitle);
        var actions = new WrapPanel(); DockPanel.SetDock(actions, Dock.Bottom); right.Children.Add(actions); AddButton(actions, "复制节点", Duplicate); AddButton(actions, "删除节点", Delete); AddButton(actions, "文档 KV3…", EditDocument); right.Children.Add(new ScrollViewer { Content = properties, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        foreach (var col in new[] { 1, 3 }) { var split = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Color("#323c4b") }; Grid.SetColumn(split, col); grid.Children.Add(split); }
        tree.SelectedItemChanged += (_, e) => { if (!refreshing && e.NewValue is TreeViewItem { Tag: GraphRef g }) SetGraph(g); };
        search.TextChanged += (_, _) => RefreshPalette(); palette.MouseDoubleClick += (_, _) => InsertTemplate();
        canvas.BeforeEdit = Checkpoint; canvas.Edited = () => { Changed(); Inspect(canvas.Selected); }; canvas.SelectionChanged = Inspect; canvas.Message = Log;
        canvas.EnterNode = n => { var g = Graph.All(n).FirstOrDefault(); if (g != null) { var full = Graph.All(document!.Root).First(x => x.Data == g.Data); SetGraph(full); } };
        PreviewKeyDown += Keys;
        Closing += (_, e) => { if (!ConfirmDiscard()) e.Cancel = true; else operation?.Cancel(); };
        Loaded += (_, _) => { if (initial != null) LoadFile(initial); else status.Text = "打开源文档，或导入 chicken / worldmodel。Ctrl+S 保存 · Ctrl+Z 撤销"; };
    }
    private static void AddButton(Panel p, string label, Action action) { var b = new Button { Content = label }; b.Click += (_, _) => action(); p.Children.Add(b); }
    private void Log(string text) { if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => Log(text)); return; } log.AppendText(text + Environment.NewLine); log.ScrollToEnd(); }
    private bool ConfirmDiscard() => !Dirty || MessageBox.Show(this, "有未保存的修改。放弃这些修改？", "AnimGraph 2", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    private void Checkpoint()
    {
        if (document == null) return;
        if (undo.Count >= 40) { var recent = undo.Take(39).Reverse().ToArray(); undo.Clear(); foreach (var state in recent) undo.Push(state); }
        undo.Push(document.ToString()); redo.Clear();
    }
    private void Changed() { canvas.InvalidateVisual(); Title = $"{(Dirty ? "● " : "")}{Path.GetFileName(file) ?? "Untitled"} — CS2 AnimGraph 2"; status.Text = $"{Graph.All(document!.Root).Count} graphs · {file ?? "未保存"}"; }
    private void Refresh(string? graphId = null)
    {
        if (document == null) return; refreshing = true; tree.Items.Clear();
        var graphs = Graph.All(document.Root);
        var branches = new List<(string Path, TreeViewItem Item)>();
        foreach (var g in graphs)
        {
            var item = new TreeViewItem { Header = g.Path.Split(" / ").Last(), Tag = g, ToolTip = g.Path + "\n" + g.Data.S("_class"), Foreground = Foreground, IsExpanded = g.Path == "Root" };
            var parent = branches.LastOrDefault(b => g.Path.StartsWith(b.Path + " / ", StringComparison.Ordinal));
            if (parent.Item != null) parent.Item.Items.Add(item); else tree.Items.Add(item);
            branches.Add((g.Path, item));
        }
        templates = graphs.SelectMany(g => g.Data.A("m_nodes")).Where(n => n["m_pChildGraph"] == null && n["m_pSecondaryGraph"] == null && !n.S("_class").Contains("Transition")).Concat(templates).Concat(NodeTemplates.Basic()).GroupBy(n => n.S("_class")).Select(g => g.First().Clone()).ToList();
        RefreshPalette(); refreshing = false;
        var selected = graphs.FirstOrDefault(g => g.Data.S("m_ID") == graphId) ?? graphs.FirstOrDefault(); if (selected != null) SetGraph(selected); Changed();
    }
    private void RefreshPalette() { palette.Items.Clear(); foreach (var n in templates.Where(n => n.S("_class").Contains(search.Text, StringComparison.OrdinalIgnoreCase))) palette.Items.Add(new ListBoxItem { Content = n.S("_class").Replace("CNmGraphDoc", ""), Tag = n, Foreground = Foreground }); }
    private void SetGraph(GraphRef g) { canvas.GraphData = g.Data; canvas.Selected = null; breadcrumb.Text = g.Path + "  /  " + g.Data.S("m_graphType"); Inspect(null); canvas.Fit(); }
    private void Inspect(Kv? node)
    {
        properties.Children.Clear(); if (node?.Fields == null) return;
        properties.Children.Add(new TextBlock { Text = Graph.Label(node), Margin = new(10), FontSize = 18, TextWrapping = TextWrapping.Wrap });
        foreach (var (key, value) in node.Fields)
        {
            if (key is "m_pChildGraph" or "m_pSecondaryGraph" or "m_inputPins" or "m_outputPins") continue;
            var label = new TextBlock { Text = key, Margin = new(10, 9, 10, 3), Foreground = Brushes.LightSteelBlue }; properties.Children.Add(label);
            var box = new TextBox { Text = Kv3.WriteValue(value), Margin = new(10, 0, 10, 0), AcceptsReturn = value.Fields != null || value.Items != null, TextWrapping = TextWrapping.Wrap, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsReadOnly = key is "m_ID" or "_class" };
            properties.Children.Add(box);
            box.LostKeyboardFocus += (_, _) => { if (box.IsReadOnly || box.Text == Kv3.WriteValue(node[key]!)) return; try { var v = Kv3.ParseValue(box.Text); Checkpoint(); node[key] = v; Changed(); } catch (Exception ex) { Log("属性未应用: " + ex.Message); box.Text = Kv3.WriteValue(node[key]!); } };
        }
        properties.Children.Add(new TextBlock { Text = "KV3 值：字符串保留双引号；属性在离开输入框时应用。Alt+单击引脚可断开连线。", TextWrapping = TextWrapping.Wrap, Margin = new(10), Foreground = Brushes.Gray });
    }
    private void New()
    {
        if (!ConfirmDiscard()) return;
        var root = Kv.Obj(); root["_class"] = Kv.Str("CNmGraphDocument"); root["m_nVersion"] = new() { Raw = "0" };
        var graph = Kv.Obj(); graph["_class"] = Kv.Str("CNmGraphDocFlowGraph"); graph["m_ID"] = Kv.Str(Graph.Id()); graph["m_graphType"] = Kv.Str("BlendTree"); graph["m_nodes"] = Kv.Arr([]); graph["m_connections"] = Kv.Arr([]); graph["m_viewOffset"] = Kv3.ParseValue("[0.0,0.0]"); graph["m_flViewZoom"] = new() { Raw = "1.0" }; root["m_pRootGraph"] = graph;
        root["m_variationHierarchy"] = Kv3.ParseValue("{m_variations=[{m_ID=\"Default\" m_parentID=\"\" m_skeleton=\"\"}]}"); root["m_debugParameterSets"] = Kv.Arr([]); root["m_dictionaryIDSetIDs"] = Kv.Arr([]);
        document = new() { Root = root }; saved = ""; file = null; undo.Clear(); redo.Clear(); Refresh(); Log("新建空文档。请从已导入文档的节点模板或文档 KV3 添加节点，并配置骨架和 Result 后编译。");
    }
    private void Open() { if (!ConfirmDiscard()) return; var d = new OpenFileDialog { Filter = "AnimGraph 2|*.vnmgraph;*.vnmgraph_c|All files|*.*" }; if (d.ShowDialog(this) == true) { if (d.FileName.EndsWith("_c")) _ = Import(d.FileName); else LoadFile(d.FileName); } }
    private void LoadFile(string path)
    {
        try { var parsed = Kv3.Parse(File.ReadAllText(path)); if (parsed.Root.S("_class") != "CNmGraphDocument" || Graph.All(parsed.Root).Count == 0) throw new FormatException("不是可编辑的 CNmGraphDocument。请先使用 Source2Viewer 反编译。"); document = parsed; file = path; saved = parsed.ToString(); undo.Clear(); redo.Clear(); Refresh(); Log("Opened: " + path); } catch (Exception ex) { Log(ex.ToString()); }
    }
    private bool Save(bool saveAs)
    {
        Keyboard.Focus(canvas);
        if (document == null) return false;
        if (saveAs || file == null) { var d = new SaveFileDialog { Filter = "AnimGraph 2|*.vnmgraph", FileName = Path.GetFileName(file) ?? "graph.vnmgraph" }; if (d.ShowDialog(this) != true) return false; file = d.FileName; }
        try { var text = document.ToString(); var temp = file + ".tmp"; File.WriteAllText(temp, text); File.Move(temp, file!, true); saved = text; Changed(); Log("Saved: " + file); return true; } catch (Exception ex) { Log(ex.Message); return false; }
    }
    private void History(bool forward)
    {
        if (document == null) return; var source = forward ? redo : undo; var target = forward ? undo : redo; if (source.Count == 0) return;
        var id = canvas.GraphData?.S("m_ID"); target.Push(document.ToString()); document = Kv3.Parse(source.Pop()); Refresh(id);
    }
    private void Duplicate() { if (canvas.Selected is not { } n || canvas.GraphData == null) return; Checkpoint(); var copy = Graph.Duplicate(n); canvas.GraphData.A("m_nodes").Add(copy); canvas.Selected = copy; Inspect(copy); Changed(); }
    private void InsertTemplate()
    {
        if (palette.SelectedItem is not ListBoxItem { Tag: Kv n } || canvas.GraphData == null) return;
        if (canvas.GraphData.S("_class") != "CNmGraphDocFlowGraph") { Log("节点模板只能插入 FlowGraph；状态机请复制现有状态节点。"); return; }
        Checkpoint(); var copy = Graph.Duplicate(n); canvas.GraphData.A("m_nodes").Add(copy); canvas.Selected = copy; Inspect(copy); Changed();
    }
    private void Delete()
    {
        if (canvas.Selected is not { } n || canvas.GraphData == null) return;
        Checkpoint(); var id = n.S("m_ID"); canvas.GraphData.A("m_nodes").Remove(n); canvas.GraphData.A("m_connections").RemoveAll(c => c.S("m_fromNodeID") == id || c.S("m_toNodeID") == id);
        canvas.GraphData.A("m_nodes").RemoveAll(c => c.S("m_startStateID") == id || c.S("m_endStateID") == id);
        Refresh(canvas.GraphData.S("m_ID"));
    }
    private void Validate() { if (document == null) return; var errors = Graph.Validate(document.Root); Log(errors.Count == 0 ? "结构校验通过（ID、连线端点、引脚类型）；最终语义以官方编译器为准。" : string.Join("\n", errors)); }
    private void EditDocument()
    {
        if (document == null) return; var text = EditText("文档 KV3（包含骨架、变体、引脚和状态转换）", document.ToString()); if (text == null) return;
        try { var parsed = Kv3.Parse(text); if (parsed.Root.S("_class") != "CNmGraphDocument" || Graph.All(parsed.Root).Count == 0) throw new FormatException("需要 CNmGraphDocument 和根图"); Checkpoint(); document = parsed; Refresh(); } catch (Exception ex) { Log("未应用: " + ex.Message); }
    }
    private string? EditText(string title, string value)
    {
        var dialog = new Window { Owner = this, Title = title, Width = 900, Height = 650, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Background, Foreground = Foreground };
        var panel = new DockPanel(); var apply = new Button { Content = "应用", Margin = new(8) }; DockPanel.SetDock(apply, Dock.Bottom); panel.Children.Add(apply); var box = new TextBox { Text = value, AcceptsReturn = true, AcceptsTab = true, FontFamily = new("Consolas"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }; panel.Children.Add(box); dialog.Content = panel; apply.Click += (_, _) => dialog.DialogResult = true; return dialog.ShowDialog() == true ? box.Text : null;
    }
    private void Configure()
    {
        var text = EditText("工具设置（保存在 LocalAppData）", System.Text.Json.JsonSerializer.Serialize(settings, new System.Text.Json.JsonSerializerOptions { WriteIndented = true })); if (text == null) return;
        try { settings = System.Text.Json.JsonSerializer.Deserialize<Settings>(text) ?? new(); settings.Save(); } catch (Exception ex) { Log(ex.Message); }
    }
    private async Task Import(string? compiled = null)
    {
        if (operation != null) { Log("已有工具任务正在运行。"); return; }
        if (!ConfirmDiscard()) return;
        var asset = compiled == null ? EditText("VPK 中的资源路径（可改成 worldmodel/worldmodel）", "animation/graphs/chicken/chicken.vnmgraph_c")?.Trim() : null;
        if (compiled == null && string.IsNullOrEmpty(asset)) return;
        if (asset != null && (!asset.EndsWith(".vnmgraph_c", StringComparison.OrdinalIgnoreCase) || asset.Contains("..") || Path.IsPathRooted(asset) || asset.IndexOfAny(['*', '?', ',']) >= 0)) { Log("请输入单个 VPK 内 .vnmgraph_c 路径。"); return; }
        var output = Path.Combine(Settings.DirectoryPath, "imports", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(output);
        operation = new();
        try
        {
            var args = new List<string> { "-i", compiled ?? settings.Vpk, "-d", "-o", output }; if (asset != null) args.AddRange(["-f", asset]);
            var exit = await ToolRunner.Run(settings.Viewer, args, Log, operation.Token);
            var files = Directory.GetFiles(output, "*.vnmgraph", SearchOption.AllDirectories);
            if (exit != 0 || files.Length != 1) throw new InvalidOperationException("导入未生成唯一可编辑文档，详见日志。");
            // Edits made while the external process was running must not be discarded silently.
            if (ConfirmDiscard()) { LoadFile(files[0]); file = null; saved = ""; Changed(); }
        }
        catch (Exception ex) { Log(ex is OperationCanceledException ? "任务已取消" : ex.Message); }
        finally { operation.Dispose(); operation = null; }
    }
    private async Task Compile()
    {
        if (document == null || operation != null) return;
        var errors = Graph.Validate(document.Root); if (errors.Count != 0) { Log(string.Join("\n", errors)); return; }
        if (!Save(false)) return;
        operation = new(); try { var exit = await ToolRunner.Run(settings.Compiler, ["-i", file!, "-game", settings.Game, "-nop4"], Log, operation.Token); Log(exit == 0 ? "编译器退出成功，请检查日志中的输出路径和资源诊断。" : "编译失败，查看日志。源文件需位于对应 content 工程，依赖资源须可解析。"); }
        catch (Exception ex) { Log(ex is OperationCanceledException ? "编译已取消" : ex.Message); } finally { operation.Dispose(); operation = null; }
    }
    private void Keys(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S) { Save(false); e.Handled = true; return; }
        if (Keyboard.FocusedElement is TextBox) return;
        if (Keyboard.Modifiers == ModifierKeys.Control) { if (e.Key == Key.Z) History(false); else if (e.Key == Key.Y) History(true); else if (e.Key == Key.D) Duplicate(); else if (e.Key == Key.O) Open(); else return; e.Handled = true; }
        else if (e.Key == Key.F) { canvas.Fit(); e.Handled = true; } else if (e.Key == Key.Delete) { Delete(); e.Handled = true; }
    }
}
