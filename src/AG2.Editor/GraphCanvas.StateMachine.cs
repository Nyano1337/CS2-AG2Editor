using AG2.Core;
using System.Windows;
using System.Windows.Media;

namespace AG2.Editor;

public sealed partial class GraphCanvas
{
    private Kv? routedGraph;
    private (Kv Node, Rect Bounds, string Id, string Class, string Start, string End)[] routeSnapshot = [];
    private List<StateMachineRoutes.Route> stateRoutes = [];

    private IReadOnlyList<StateMachineRoutes.Route> StateRoutes()
    {
        if (GraphData == null || GraphData.S("m_graphType") != "StateMachine") return [];
        var snapshot = GraphData.A("m_nodes").Select(n => (n, Bounds(n), n.S("m_ID"), n.S("_class"), n.S("m_startStateID"), n.S("m_endStateID"))).ToArray();
        if (!ReferenceEquals(routedGraph, GraphData) || !routeSnapshot.SequenceEqual(snapshot))
        {
            stateRoutes = StateMachineRoutes.Build(GraphData);
            routeSnapshot = snapshot; routedGraph = GraphData;
        }
        return stateRoutes;
    }

    private void DrawStateTransitions(DrawingContext dc)
    {
        foreach (var route in StateRoutes().OrderBy(r => r.Transition == Selected))
        {
            if (route.Points.Count < 2) continue;
            var points = route.Points.Select(p => new Point(p.X, p.Y)).ToArray();
            var color = B(route.Transition == Selected ? "#ffb454" : "#e5b96d");
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open()) { ctx.BeginFigure(points[0], false, false); ctx.PolyLineTo(points.Skip(1).ToArray(), true, false); }
            geometry.Freeze();
            dc.DrawGeometry(null, new Pen(color, route.Transition == Selected ? 3 : 1.8) { LineJoin = PenLineJoin.Round }, geometry);
            var tip = points[^1]; var direction = tip - points[^2]; direction.Normalize();
            var side = new Vector(-direction.Y, direction.X);
            var arrow = new StreamGeometry();
            using (var ctx = arrow.Open())
            {
                ctx.BeginFigure(tip, true, true);
                ctx.LineTo(tip - direction * 11 + side * 5, true, false);
                ctx.LineTo(tip - direction * 11 - side * 5, true, false);
            }
            arrow.Freeze(); dc.DrawGeometry(color, null, arrow);
        }
    }
}
