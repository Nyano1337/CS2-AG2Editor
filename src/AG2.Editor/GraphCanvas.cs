using AG2.Core;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AG2.Editor;

public sealed partial class GraphCanvas : FrameworkElement
{
    private readonly GraphLayoutSession layouts = new();
    private Kv? graphData, selected, selectedConnection;
    public Kv? GraphData
    {
        get => graphData;
        set { if (!ReferenceEquals(graphData, value)) selectedConnection = null; graphData = value; }
    }
    public Kv? Selected
    {
        get => selected;
        set { selected = value; selectedConnection = null; }
    }
    public Kv? SelectedConnection => selectedConnection != null && GraphData?.A("m_connections").Contains(selectedConnection) == true ? selectedConnection : null;
    public Action? BeforeEdit;
    public Action? Edited;
    public Action<Kv?>? SelectionChanged;
    public Action<Kv>? EnterNode;
    public Action<Kv>? EnterGraph;
    public Action<Kv>? ViewReferences;
    public Func<Kv, string, Action?>? ResolveNodeTarget;
    public Action? DuplicateRequested;
    public Action? DeleteRequested;
    public Func<string, string?>? PinNameRequested;
    public Action<string>? Message;
    private const double DefaultZoom = 0.8;
    private double zoom = DefaultZoom;
    private Vector pan = new(60, 60);
    private Point previous;
    private bool dragging, dragChanged, panning, rightPanning, rightDragged;
    private Point rightDown;
    private Kv? rightTarget;
    private (Kv Node, Kv Pin, bool Output)? rightPinTarget;
    private (Kv Node, Kv Pin, bool Output)? wiring;
    private Point cursor;
    private CatalogEntry? previewEntry;
    private Kv? templatePreview;

    // The preview is transient: only Drop adds a node to the document and its undo history.
    public Point UpdateTemplatePreview(CatalogEntry entry, Point canvasPoint)
    {
        if (!ReferenceEquals(previewEntry, entry) || templatePreview == null)
        {
            templatePreview = NodeCatalog.Create(entry);
            previewEntry = entry;
        }
        var position = World(canvasPoint);
        Graph.Position(templatePreview, position.X, position.Y);
        InvalidateVisual();
        return new(Graph.Coord(templatePreview, 0), Graph.Coord(templatePreview, 1));
    }

    public void ClearTemplatePreview()
    {
        if (templatePreview == null) return;
        templatePreview = null;
        previewEntry = null;
        InvalidateVisual();
    }
    private static Brush B(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    private static Brush TypeColor(string t) => B(t switch { "Pose" => "#77c7ff", "Bool" => "#e97886", "Float" => "#7adba3", "Vector" => "#e5c36e", "ID" => "#c299e8", _ => "#b7c4d2" });
    public GraphCanvas() { Focusable = true; ClipToBounds = true; }
    private Point World(Point p) => new((p.X - pan.X) / zoom, (p.Y - pan.Y) / zoom);
    private Point ViewCenter => new(ActualWidth / 2, ActualHeight / 2);
    private static Rect Bounds(Kv n) => new(Graph.Coord(n, 0), Graph.Coord(n, 1), GraphLayout.NodeWidth, GraphLayout.Height(n));
    private Point PinPoint(Kv n, Kv pin, bool output) { var r = Bounds(n); return new(r.X + (output ? r.Width : 0), r.Y + GraphLayout.PinOffset(n, n.A(output ? "m_outputPins" : "m_inputPins").IndexOf(pin))); }
    private void Text(DrawingContext dc, string text, Point p, Brush color, double size = 12, double width = 230)
    {
        var f = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, color, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = width, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        dc.DrawText(f, p);
    }
    private static StreamGeometry WireGeometry(Point a, Point b)
    {
        var g = new StreamGeometry(); using (var ctx = g.Open()) { ctx.BeginFigure(a, false, false); var d = Math.Max(60, Math.Abs(b.X - a.X) * 0.5); ctx.BezierTo(new(a.X + d, a.Y), new(b.X - d, b.Y), b, true, false); }
        g.Freeze(); return g;
    }
    private static void Wire(DrawingContext dc, Point a, Point b, Brush color, bool dashed = false, double width = 2)
    {
        var pen = new Pen(color, width); if (dashed) pen.DashStyle = DashStyles.Dash;
        dc.DrawGeometry(null, pen, WireGeometry(a, b));
    }
    private bool ConnectionEndpoints(Kv connection, IReadOnlyDictionary<string, Kv> nodes, out Point start, out Point end, out string type)
    {
        start = end = default; type = "";
        if (!nodes.TryGetValue(connection.S("m_fromNodeID"), out var from) || !nodes.TryGetValue(connection.S("m_toNodeID"), out var to)) return false;
        var output = from.A("m_outputPins").FirstOrDefault(p => p.S("m_ID") == connection.S("m_outputPinID"));
        var input = to.A("m_inputPins").FirstOrDefault(p => p.S("m_ID") == connection.S("m_inputPinID"));
        if (output == null || input == null) return false;
        start = PinPoint(from, output, true); end = PinPoint(to, input, false); type = output.S("m_type");
        return true;
    }
    private Kv? HitConnection(Point point)
    {
        if (GraphData == null) return null;
        var nodes = GraphData.A("m_nodes").GroupBy(n => n.S("m_ID")).ToDictionary(g => g.Key, g => g.First());
        // A six-pixel hit radius remains usable at any canvas zoom.
        var hitPen = new Pen(Brushes.Transparent, 12 / zoom);
        var highlighted = SelectedConnection;
        foreach (var connection in GraphData.A("m_connections").OrderBy(c => ReferenceEquals(c, highlighted)).Reverse())
            if (ConnectionEndpoints(connection, nodes, out var start, out var end, out _) &&
                WireGeometry(start, end).StrokeContains(hitPen, point)) return connection;
        return null;
    }
    private void SelectAt(Point point)
    {
        // Nodes cover wires visually, so clicking a node must not select a wire underneath it.
        Selected = GraphData?.A("m_nodes").LastOrDefault(n => Bounds(n).Contains(point));
        if (Selected == null) selectedConnection = HitConnection(point);
        SelectionChanged?.Invoke(Selected);
        InvalidateVisual();
    }
    public bool DeleteSelectedConnection()
    {
        if (SelectedConnection is not { } connection || GraphData == null) return false;
        EndInteraction();
        BeforeEdit?.Invoke();
        GraphData.A("m_connections").Remove(connection);
        selectedConnection = null;
        Edited?.Invoke(); InvalidateVisual();
        return true;
    }
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(B("#141820"), null, new Rect(RenderSize));
        double step = 32 * zoom; var grid = new Pen(B("#202632"), 1);
        for (double x = pan.X % step; x < ActualWidth; x += step) dc.DrawLine(grid, new(x, 0), new(x, ActualHeight));
        for (double y = pan.Y % step; y < ActualHeight; y += step) dc.DrawLine(grid, new(0, y), new(ActualWidth, y));
        if (GraphData == null) { Text(dc, "打开或拖入 .vnmgraph", new(50, 70), B("#adbbd0"), 22, 600); return; }
        dc.PushTransform(new MatrixTransform(zoom, 0, 0, zoom, pan.X, pan.Y));
        var nodes = GraphData.A("m_nodes");
        var byId = nodes.GroupBy(n => n.S("m_ID")).ToDictionary(g => g.Key, g => g.First());
        var selectedWire = SelectedConnection;
        foreach (var c in GraphData.A("m_connections").OrderBy(c => ReferenceEquals(c, selectedWire)))
        {
            if (!ConnectionEndpoints(c, byId, out var start, out var end, out var type)) continue;
            bool highlighted = ReferenceEquals(c, selectedWire);
            Wire(dc, start, end, highlighted ? B("#ffb454") : TypeColor(type), width: highlighted ? Math.Max(3, 3 / zoom) : 2);
        }
        DrawStateTransitions(dc);
        foreach (var n in nodes) DrawNode(dc, n, n == Selected);
        if (wiring is { } w) Wire(dc, w.Output ? PinPoint(w.Node, w.Pin, true) : cursor, w.Output ? cursor : PinPoint(w.Node, w.Pin, false), TypeColor(w.Pin.S("m_type")));
        if (templatePreview is { } preview)
        {
            dc.PushOpacity(0.5);
            DrawNode(dc, preview, selected: false);
            dc.Pop();
        }
        dc.Pop(); Text(dc, $"{nodes.Count} nodes   •   {zoom:P0}   |   中键平移 · 滚轮缩放 · F 适应", new(16, Math.Max(0, ActualHeight - 30)), B("#7f90a7"), 11, 850);
    }
    private void DrawNode(DrawingContext dc, Kv n, bool selected)
    {
        var r = Bounds(n); var title = n.S("_class");
        dc.DrawRoundedRectangle(B("#242b38"), new Pen(selected ? B("#ffb454") : B("#394455"), selected ? 2.5 : 1), r, 7, 7);
        dc.DrawRoundedRectangle(B(title.Contains("State") ? "#544331" : title.Contains("Parameter") ? "#393854" : "#25495c"), null, new(r.X + 1, r.Y + 1, r.Width - 2, GraphLayout.IsCompact(n) ? 26 : 34), 6, 6);
        Text(dc, Graph.Label(n), new(r.X + 12, r.Y + 8), Brushes.White, 13, 230);
        if (!GraphLayout.IsCompact(n)) Text(dc, Graph.TypeLabel(title) +
            (StateMachineLayout.IsState(n) && n.S("m_ID") == GraphData?.S("m_entryStateID") ? "  ·  Entry" : ""),
            new(r.X + 12, r.Y + 39), B("#8fa0b6"), 10);
        foreach (var output in new[] { false, true }) foreach (var pin in n.A(output ? "m_outputPins" : "m_inputPins"))
        {
            var p = PinPoint(n, pin, output); dc.DrawEllipse(TypeColor(pin.S("m_type")), new Pen(B("#131820"), 2), p, 5, 5);
            Text(dc, pin.S("m_name"), new(p.X + (output ? -116 : 12), p.Y - 8), B("#dae1eb"), 11, 104);
        }
        if (n["m_pChildGraph"]?.Fields != null || n["m_pSecondaryGraph"]?.Fields != null)
            Text(dc, "↳ double-click to enter", new(r.X + 12, r.Bottom - 17), B("#8fa0b6"), 10);
    }
    private (Kv Node, Kv Pin, bool Output)? HitPin(Point p)
    {
        foreach (var n in (GraphData?.A("m_nodes") ?? []).AsEnumerable().Reverse()) foreach (var output in new[] { false, true }) foreach (var pin in n.A(output ? "m_outputPins" : "m_inputPins")) if ((PinPoint(n, pin, output) - p).Length < 12) return (n, pin, output);
        return null;
    }
    private ContextMenu CreateNodeMenu(Kv node)
    {
        var graph = GraphData!;
        var menu = new ContextMenu { PlacementTarget = this };
        var targetField = node.S("_class") switch
        {
            "CNmGraphDocGlobalTransitionNode" or "CNmGraphDocEntryOverrideNode" => "m_stateID",
            var type when type.EndsWith("ParameterReferenceNode", StringComparison.Ordinal) => "m_parameterUUID",
            _ => null
        };
        if (targetField != null)
        {
            var locate = ResolveNodeTarget?.Invoke(node, targetField);
            var target = new MenuItem { Header = "查看目标", IsEnabled = locate != null };
            target.Click += (_, _) =>
            {
                if (ReferenceEquals(GraphData, graph) && graph.A("m_nodes").Contains(node)) locate?.Invoke();
            };
            menu.Items.Add(target);
        }
        foreach (var (key, label) in new[] { ("m_pChildGraph", "进入主子图"), ("m_pSecondaryGraph", "进入次级子图") })
        {
            if (node[key] is not { } child || child["m_nodes"]?.Items == null) continue;
            var item = new MenuItem { Header = label, IsEnabled = EnterGraph != null };
            item.Click += (_, _) =>
            {
                if (!ReferenceEquals(GraphData, graph) || !graph.A("m_nodes").Contains(node) || !ReferenceEquals(node[key], child)) return;
                Selected = node;
                SelectionChanged?.Invoke(node);
                EnterGraph?.Invoke(child);
            };
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        var references = new MenuItem { Header = "查看引用", IsEnabled = ViewReferences != null && !string.IsNullOrWhiteSpace(node.S("m_ID")) };
        references.Click += (_, _) =>
        {
            if (ReferenceEquals(GraphData, graph) && graph.A("m_nodes").Contains(node)) ViewReferences?.Invoke(node);
        };
        menu.Items.Add(references);
        foreach (var (label, shortcut, action) in new[]
        {
            ("复制", "Ctrl+D", DuplicateRequested), ("删除", "Delete", DeleteRequested)
        })
        {
            var item = new MenuItem { Header = label, InputGestureText = shortcut, IsEnabled = action != null };
            item.Click += (_, _) =>
            {
                if (!ReferenceEquals(GraphData, graph) || !graph.A("m_nodes").Contains(node)) return;
                Selected = node;
                SelectionChanged?.Invoke(node);
                action?.Invoke();
            };
            menu.Items.Add(item);
        }
        if (GraphPins.IsFlowNode(node))
        {
            menu.Items.Add(new Separator());
            foreach (var output in new[] { false, true })
            {
                var add = new MenuItem { Header = output ? "添加输出" : "添加输入" };
                foreach (var type in GraphPins.Types)
                {
                    var item = new MenuItem { Header = type };
                    item.Click += (_, _) =>
                    {
                        if (!ReferenceEquals(GraphData, graph) || !graph.A("m_nodes").Contains(node)) return;
                        // Validate the array before creating an undo checkpoint.
                        if (node[GraphPins.ArrayKey(output)] is { Items: null }) { Message?.Invoke("引脚字段不是数组。"); return; }
                        Selected = node;
                        BeforeEdit?.Invoke();
                        GraphPins.Add(graph, node, output, type);
                        Edited?.Invoke(); InvalidateVisual();
                    };
                    add.Items.Add(item);
                }
                menu.Items.Add(add);
            }
        }
        return menu;
    }
    private ContextMenu CreatePinMenu(Kv node, Kv pin, bool output)
    {
        var graph = GraphData!;
        var menu = new ContextMenu { PlacementTarget = this };
        bool IsCurrent() => ReferenceEquals(GraphData, graph) && graph.A("m_nodes").Contains(node) &&
            node.A(GraphPins.ArrayKey(output)).Contains(pin);
        var rename = new MenuItem { Header = "重命名", IsEnabled = PinNameRequested != null };
        rename.Click += (_, _) =>
        {
            if (!IsCurrent()) return;
            var name = PinNameRequested?.Invoke(pin.S("m_name"));
            if (name == null || !IsCurrent() || name == pin.S("m_name")) return;
            Selected = node;
            BeforeEdit?.Invoke();
            pin["m_name"] = Kv.Str(name);
            Edited?.Invoke(); InvalidateVisual();
        };
        menu.Items.Add(rename);
        var setType = new MenuItem { Header = "设置类型" };
        if (!GraphPins.Types.Contains(pin.S("m_type")))
            setType.Items.Add(new MenuItem { Header = pin.S("m_type") + "（当前）", IsChecked = true, IsCheckable = true, IsEnabled = false });
        foreach (var type in GraphPins.Types)
        {
            var item = new MenuItem
            {
                Header = type, IsCheckable = true, IsChecked = pin.S("m_type") == type,
                IsEnabled = pin.S("m_type") != type
            };
            item.Click += (_, _) =>
            {
                if (!IsCurrent() || pin.S("m_type") == type) return;
                Selected = node;
                BeforeEdit?.Invoke();
                GraphPins.SetType(graph, node, pin, output, type);
                Edited?.Invoke(); InvalidateVisual();
            };
            setType.Items.Add(item);
        }
        menu.Items.Add(setType);
        var remove = new MenuItem { Header = "删除引脚" };
        remove.Click += (_, _) =>
        {
            if (!IsCurrent()) return;
            Selected = node;
            BeforeEdit?.Invoke();
            GraphPins.Remove(graph, node, pin, output);
            Edited?.Invoke(); InvalidateVisual();
        };
        menu.Items.Add(remove);
        return menu;
    }
    private void BeginNodeDrag(Kv node)
    {
        if (GraphData == null || !GraphData.A("m_nodes").Contains(node)) return;
        dragging = true; dragChanged = false; CaptureMouse();
    }
    private void MoveSelectedNode(Vector delta)
    {
        if (!dragging || Selected == null || delta.LengthSquared == 0) return;
        if (!dragChanged) { BeforeEdit?.Invoke(); dragChanged = true; }
        var r = Bounds(Selected); Graph.Position(Selected, r.X + delta.X, r.Y + delta.Y);
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus(); previous = e.GetPosition(this); cursor = World(previous);
        if (e.ChangedButton is MouseButton.Middle or MouseButton.Right)
        {
            panning = true; rightPanning = e.ChangedButton == MouseButton.Right;
            rightDown = previous; rightDragged = false;
            rightPinTarget = rightPanning ? HitPin(cursor) : null;
            rightTarget = rightPanning ? rightPinTarget?.Node ?? GraphData?.A("m_nodes").LastOrDefault(n => Bounds(n).Contains(cursor)) : null;
            CaptureMouse(); e.Handled = true; return;
        }
        if (e.ChangedButton != MouseButton.Left) return;
        var pin = HitPin(cursor);
        if (pin != null)
        {
            Selected = pin.Value.Node; SelectionChanged?.Invoke(Selected);
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) { BeforeEdit?.Invoke(); GraphData?.A("m_connections").RemoveAll(c => c.S("m_outputPinID") == pin.Value.Pin.S("m_ID") || c.S("m_inputPinID") == pin.Value.Pin.S("m_ID")); Edited?.Invoke(); }
            else { wiring = pin; CaptureMouse(); }
            InvalidateVisual(); return;
        }
        SelectAt(cursor);
        if (Selected != null && e.ClickCount == 2) { EnterNode?.Invoke(Selected); return; }
        if (Selected != null) BeginNodeDrag(Selected);
        InvalidateVisual();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this); cursor = World(p);
        if (panning)
        {
            if (!rightPanning || rightDragged) pan += p - previous;
            else if (Math.Abs(p.X - rightDown.X) >= SystemParameters.MinimumHorizontalDragDistance || Math.Abs(p.Y - rightDown.Y) >= SystemParameters.MinimumVerticalDragDistance)
            { rightDragged = true; pan += p - rightDown; }
        }
        MoveSelectedNode((p - previous) / zoom);
        previous = p; if (panning || dragging || wiring != null) InvalidateVisual();
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && wiring is { } w && HitPin(World(e.GetPosition(this))) is { } target && w.Output != target.Output)
        {
            try { BeforeEdit?.Invoke(); var a = w.Output ? w : target; var b = w.Output ? target : w; Graph.Connect(GraphData!, a.Node, a.Pin, b.Node, b.Pin); Edited?.Invoke(); } catch (Exception ex) { Message?.Invoke(ex.Message); }
        }
        var menuNode = e.ChangedButton == MouseButton.Right && rightPanning && !rightDragged ? rightTarget : null;
        var menuPin = menuNode != null ? rightPinTarget : null;
        EndInteraction();
        if (menuNode != null && GraphData?.A("m_nodes").Contains(menuNode) == true)
        {
            Selected = menuNode; SelectionChanged?.Invoke(Selected);
            var menu = menuPin is { } pin ? CreatePinMenu(pin.Node, pin.Pin, pin.Output) : CreateNodeMenu(menuNode);
            menu.IsOpen = true; e.Handled = true;
        }
        InvalidateVisual();
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var p = e.GetPosition(this); var w = World(p); zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), 0.08, 2.5); pan = new(p.X - w.X * zoom, p.Y - w.Y * zoom); InvalidateVisual();
    }
    public readonly record struct ViewState(double Zoom, Vector Pan);
    public ViewState CaptureView() => new(zoom, pan);
    public void RestoreView(ViewState view)
    {
        zoom = view.Zoom; pan = view.Pan; InvalidateVisual();
    }
    // Finish an active drag or discard a pending wire before leaving the graph.
    public bool EndInteraction()
    {
        ClearTemplatePreview();
        if (!dragging && !panning && wiring == null) return false;
        bool wasDragging = dragChanged;
        wiring = null; dragging = dragChanged = panning = rightPanning = rightDragged = false; rightTarget = null; rightPinTarget = null; ReleaseMouseCapture();
        if (wasDragging) Edited?.Invoke();
        InvalidateVisual(); return true;
    }
    public void ResetDocumentLayout()
    {
        ClearTemplatePreview();
        layouts.Clear(); GraphData = null; Selected = null;
    }
    public bool ApplyInitialLayout(Kv graph, bool arrange) => layouts.ApplyInitialLayout(graph, arrange, BeforeEdit);

    public void ArrangeGraph()
    {
        if (GraphData == null) return;
        Focus();
        EndInteraction();
        if (layouts.ApplyLayout(GraphData, BeforeEdit)) Edited?.Invoke();
        Fit();
    }

    public void FocusNode(Kv node, bool focusCanvas = true)
    {
        var bounds = Bounds(node);
        var fit = Math.Min(Math.Max(1, ActualWidth - 48) / bounds.Width, Math.Max(1, ActualHeight - 48) / bounds.Height);
        zoom = Math.Clamp(Math.Min(Math.Max(zoom, DefaultZoom), fit), 0.08, 2.5);
        var center = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        pan = new(ViewCenter.X - center.X * zoom, ViewCenter.Y - center.Y * zoom);
        Selected = node;
        SelectionChanged?.Invoke(node);
        if (focusCanvas) Focus();
        InvalidateVisual();
    }

    public void FocusConnection(Kv edge)
    {
        if (GraphData == null || !GraphData.A("m_connections").Contains(edge)) return;
        var nodes = GraphData.A("m_nodes").GroupBy(n => n.S("m_ID")).ToDictionary(g => g.Key, g => g.First());
        if (ConnectionEndpoints(edge, nodes, out var start, out var end, out _))
        {
            var bounds = WireGeometry(start, end).Bounds;
            zoom = Math.Clamp(Math.Min((ActualWidth - 60) / Math.Max(1, bounds.Width),
                (ActualHeight - 60) / Math.Max(1, bounds.Height)), 0.08, DefaultZoom);
            pan = new(ViewCenter.X - (bounds.X + bounds.Width / 2) * zoom, ViewCenter.Y - (bounds.Y + bounds.Height / 2) * zoom);
        }
        Selected = null; selectedConnection = edge;
        SelectionChanged?.Invoke(null); Focus(); InvalidateVisual();
    }

    public void Fit()
    {
        var nodes = GraphData?.A("m_nodes"); if (nodes == null || nodes.Count == 0) return;
        var r = Bounds(nodes[0]); foreach (var n in nodes.Skip(1)) r.Union(Bounds(n));
        foreach (var route in StateRoutes()) foreach (var p in route.Points) r.Union(new Point(p.X, p.Y));
        zoom = Math.Clamp(Math.Min(Math.Max(100, ActualWidth - 90) / r.Width, Math.Max(100, ActualHeight - 90) / r.Height), 0.08, 1.2);
        pan = new(45 - r.X * zoom, 45 - r.Y * zoom); InvalidateVisual();
    }
}
