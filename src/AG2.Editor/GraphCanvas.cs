using AG2.Core;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AG2.Editor;

public sealed class GraphCanvas : FrameworkElement
{
    private Kv? graphData;
    private readonly Dictionary<Kv, Point> displayPositions = [];
    public Kv? GraphData
    {
        get => graphData;
        set
        {
            graphData = value; displayPositions.Clear();
            var nodes = value?.A("m_nodes") ?? [];
            if (nodes.Count > 1 && nodes.GroupBy(n => (Graph.Coord(n, 0), Graph.Coord(n, 1))).Any(g => g.Count() > 1))
            {
                int columns = Math.Max(2, (int)Math.Ceiling(Math.Sqrt(nodes.Count)));
                double rowHeight = nodes.Max(n => 76 + Math.Max(n.A("m_inputPins").Count, n.A("m_outputPins").Count) * 25) + 90;
                for (int i = 0; i < nodes.Count; i++) displayPositions[nodes[i]] = new(i % columns * 350, i / columns * rowHeight);
            }
        }
    }
    public Kv? Selected { get; set; }
    public Action? BeforeEdit;
    public Action? Edited;
    public Action<Kv?>? SelectionChanged;
    public Action<Kv>? EnterNode;
    public Action<string>? Message;
    private double zoom = 0.8;
    private Vector pan = new(60, 60);
    private Point previous;
    private bool dragging, panning;
    private (Kv Node, Kv Pin, bool Output)? wiring;
    private Point cursor;
    private static Brush B(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    private static Brush TypeColor(string t) => B(t switch { "Pose" => "#77c7ff", "Bool" => "#e97886", "Float" => "#7adba3", "Vector" => "#e5c36e", "ID" => "#c299e8", _ => "#b7c4d2" });
    public GraphCanvas() { Focusable = true; ClipToBounds = true; }
    private Point World(Point p) => new((p.X - pan.X) / zoom, (p.Y - pan.Y) / zoom);
    private Rect Bounds(Kv n) { var p = displayPositions.GetValueOrDefault(n, new Point(Graph.Coord(n, 0), Graph.Coord(n, 1))); return new(p.X, p.Y, 250, 76 + Math.Max(n.A("m_inputPins").Count, n.A("m_outputPins").Count) * 25); }
    private Point PinPoint(Kv n, Kv pin, bool output) { var r = Bounds(n); return new(r.X + (output ? r.Width : 0), r.Y + 68 + n.A(output ? "m_outputPins" : "m_inputPins").IndexOf(pin) * 25); }
    private void Text(DrawingContext dc, string text, Point p, Brush color, double size = 12, double width = 230)
    {
        var f = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, color, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = width, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        dc.DrawText(f, p);
    }
    private static void Wire(DrawingContext dc, Point a, Point b, Brush color, bool dashed = false)
    {
        var g = new StreamGeometry(); using (var ctx = g.Open()) { ctx.BeginFigure(a, false, false); var d = Math.Max(60, Math.Abs(b.X - a.X) * 0.5); ctx.BezierTo(new(a.X + d, a.Y), new(b.X - d, b.Y), b, true, false); }
        var pen = new Pen(color, 2); if (dashed) pen.DashStyle = DashStyles.Dash; dc.DrawGeometry(null, pen, g);
    }
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(B("#141820"), null, new Rect(RenderSize));
        double step = 32 * zoom; var grid = new Pen(B("#202632"), 1);
        for (double x = pan.X % step; x < ActualWidth; x += step) dc.DrawLine(grid, new(x, 0), new(x, ActualHeight));
        for (double y = pan.Y % step; y < ActualHeight; y += step) dc.DrawLine(grid, new(0, y), new(ActualWidth, y));
        if (GraphData == null) { Text(dc, "打开 .vnmgraph，或从 CS2 VPK 导入", new(50, 70), B("#adbbd0"), 22, 600); return; }
        dc.PushTransform(new MatrixTransform(zoom, 0, 0, zoom, pan.X, pan.Y));
        var nodes = GraphData.A("m_nodes");
        var byId = nodes.GroupBy(n => n.S("m_ID")).ToDictionary(g => g.Key, g => g.First());
        foreach (var c in GraphData.A("m_connections"))
        {
            if (!byId.TryGetValue(c.S("m_fromNodeID"), out var a) || !byId.TryGetValue(c.S("m_toNodeID"), out var b)) continue;
            var op = a.A("m_outputPins").FirstOrDefault(p => p.S("m_ID") == c.S("m_outputPinID")); var ip = b.A("m_inputPins").FirstOrDefault(p => p.S("m_ID") == c.S("m_inputPinID"));
            if (op != null && ip != null) Wire(dc, PinPoint(a, op, true), PinPoint(b, ip, false), TypeColor(op.S("m_type")));
        }
        // State-machine transitions are nodes with a condition subgraph, not data-flow pins.
        foreach (var n in nodes)
            if (byId.TryGetValue(n.S("m_startStateID"), out var a) && byId.TryGetValue(n.S("m_endStateID"), out var b))
                Wire(dc, new(Bounds(a).Right, Bounds(a).Top + 35), new(Bounds(b).Left, Bounds(b).Top + 35), B("#e5b96d"), true);
        foreach (var n in nodes)
        {
            var r = Bounds(n); var title = n.S("_class");
            dc.DrawRoundedRectangle(B("#242b38"), new Pen(n == Selected ? B("#ffb454") : B("#394455"), n == Selected ? 2.5 : 1), r, 7, 7);
            dc.DrawRoundedRectangle(B(title.Contains("State") ? "#544331" : title.Contains("Parameter") ? "#393854" : "#25495c"), null, new(r.X + 1, r.Y + 1, r.Width - 2, 34), 6, 6);
            Text(dc, Graph.Label(n), new(r.X + 12, r.Y + 8), Brushes.White, 13);
            Text(dc, title.Replace("CNmGraphDoc", ""), new(r.X + 12, r.Y + 39), B("#8fa0b6"), 10);
            foreach (var output in new[] { false, true }) foreach (var pin in n.A(output ? "m_outputPins" : "m_inputPins"))
            {
                var p = PinPoint(n, pin, output); dc.DrawEllipse(TypeColor(pin.S("m_type")), new Pen(B("#131820"), 2), p, 5, 5);
                Text(dc, pin.S("m_name"), new(p.X + (output ? -116 : 12), p.Y - 8), B("#dae1eb"), 11, 104);
            }
            if (n["m_pChildGraph"]?.Fields != null) Text(dc, "↳ double-click to enter", new(r.X + 12, r.Bottom - 17), B("#8fa0b6"), 10);
        }
        if (wiring is { } w) Wire(dc, w.Output ? PinPoint(w.Node, w.Pin, true) : cursor, w.Output ? cursor : PinPoint(w.Node, w.Pin, false), TypeColor(w.Pin.S("m_type")));
        dc.Pop(); Text(dc, $"{nodes.Count} nodes   •   {zoom:P0}   |   中键平移 · 滚轮缩放 · F 适应" + (displayPositions.Count > 0 ? " · 重叠节点已自动展开（仅视图）" : ""), new(16, Math.Max(0, ActualHeight - 30)), B("#7f90a7"), 11, 850);
    }
    private (Kv Node, Kv Pin, bool Output)? HitPin(Point p)
    {
        foreach (var n in GraphData?.A("m_nodes") ?? []) foreach (var output in new[] { false, true }) foreach (var pin in n.A(output ? "m_outputPins" : "m_inputPins")) if ((PinPoint(n, pin, output) - p).Length < 12) return (n, pin, output);
        return null;
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus(); previous = e.GetPosition(this); cursor = World(previous);
        if (e.ChangedButton is MouseButton.Middle or MouseButton.Right) { panning = true; CaptureMouse(); return; }
        if (e.ChangedButton != MouseButton.Left) return;
        var pin = HitPin(cursor);
        if (pin != null)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) { BeforeEdit?.Invoke(); GraphData?.A("m_connections").RemoveAll(c => c.S("m_outputPinID") == pin.Value.Pin.S("m_ID") || c.S("m_inputPinID") == pin.Value.Pin.S("m_ID")); Edited?.Invoke(); }
            else { wiring = pin; CaptureMouse(); }
            InvalidateVisual(); return;
        }
        Selected = GraphData?.A("m_nodes").LastOrDefault(n => Bounds(n).Contains(cursor)); SelectionChanged?.Invoke(Selected);
        if (Selected != null && e.ClickCount == 2) { EnterNode?.Invoke(Selected); return; }
        if (Selected != null) { BeforeEdit?.Invoke(); dragging = true; CaptureMouse(); }
        InvalidateVisual();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this); cursor = World(p);
        if (panning) pan += p - previous;
        if (dragging && Selected != null && p != previous) { var d = (p - previous) / zoom; var r = Bounds(Selected); Graph.Position(Selected, r.X + d.X, r.Y + d.Y); displayPositions.Remove(Selected); }
        previous = p; if (panning || dragging || wiring != null) InvalidateVisual();
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (wiring is { } w && HitPin(World(e.GetPosition(this))) is { } target && w.Output != target.Output)
        {
            try { BeforeEdit?.Invoke(); var a = w.Output ? w : target; var b = w.Output ? target : w; Graph.Connect(GraphData!, a.Node, a.Pin, b.Node, b.Pin); Edited?.Invoke(); } catch (Exception ex) { Message?.Invoke(ex.Message); }
        }
        if (dragging) Edited?.Invoke(); wiring = null; dragging = panning = false; ReleaseMouseCapture(); InvalidateVisual();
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
        if (!dragging && !panning && wiring == null) return false;
        bool wasDragging = dragging;
        wiring = null; dragging = panning = false; ReleaseMouseCapture();
        if (wasDragging) Edited?.Invoke();
        InvalidateVisual(); return true;
    }
    public void Fit()
    {
        var nodes = GraphData?.A("m_nodes"); if (nodes == null || nodes.Count == 0) return;
        var r = Bounds(nodes[0]); foreach (var n in nodes.Skip(1)) r.Union(Bounds(n));
        zoom = Math.Clamp(Math.Min(Math.Max(100, ActualWidth - 90) / r.Width, Math.Max(100, ActualHeight - 90) / r.Height), 0.08, 1.2);
        pan = new(45 - r.X * zoom, 45 - r.Y * zoom); InvalidateVisual();
    }
}
