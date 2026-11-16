using AG2.Core;

internal static class StateMachineLayoutTests
{
    public static void Run(Action<bool, string> assert)
    {
        Kv State(string id) => Kv3.ParseValue($"{{_class=\"CNmGraphDocStateNode\" m_ID=\"{id}\" m_position=[-5,12]}}");
        Kv Edge(string id, string from, string to) => Kv3.ParseValue($"{{_class=\"CNmGraphDocTransitionConduitNode\" m_ID=\"{id}\" m_startStateID=\"{from}\" m_endStateID=\"{to}\" m_pSecondaryGraph={{m_ID=\"{id}-condition\" m_graphType=\"TransitionConduit\" m_nodes=[]}}}}");
        var a = State("a"); var b = State("b"); var c = State("c"); var isolated = State("isolated");
        var ab = Edge("ab", "a", "b"); var ba = Edge("ba", "b", "a"); var self = Edge("self", "b", "b");
        var graph = Kv3.ParseValue("{m_ID=\"sm\" m_graphType=\"StateMachine\" m_entryStateID=\"a\"}");
        graph["m_nodes"] = Kv.Arr([c, b, isolated, a, ba, self, ab, Edge("bc", "b", "c"), Edge("ab2", "a", "b"),
            Kv3.ParseValue("{_class=\"CNmGraphDocGlobalTransitionConduitNode\" m_ID=\"global\"}"),
            Kv3.ParseValue("{_class=\"CNmGraphDocEntryStateOverrideConduitNode\" m_ID=\"override\"}")]);
        var original = Kv3.WriteValue(graph);
        var layout = GraphLayout.Arrange(graph);
        assert(layout[a].X < layout[b].X && layout[b].X < layout[c].X, "State columns follow entry distances, ignoring serialized order");
        assert(layout[ab].X > layout[a].X && layout[ab].X < layout[b].X, "Transition card between its states");
        assert(layout[ba].Y < layout[a].Y && layout[ba].Y < layout[b].Y, "Backward transition in outer band");
        assert(layout[self].X > layout[b].X, "Self transition outside state card");
        assert(layout[isolated].Y > layout[a].Y, "Unreachable state separated");
        assert(Kv3.WriteValue(graph) == original, "State layout is read only");
        GraphLayoutTests.Verify(graph, assert);
        var history = new List<string>(); var session = new GraphLayoutSession();
        assert(session.ApplyLayout(graph, () => history.Add(Kv3.WriteValue(graph))) && history.SequenceEqual([original]), "State layout one checkpoint");
        assert(!session.ApplyLayout(graph, () => history.Add("unexpected")), "State layout idempotent");
        var originalNodes = Kv3.ParseValue(original).A("m_nodes");
        foreach (var (node, index) in graph.A("m_nodes").Select((n, i) => (n, i)))
        {
            var copy = node.Clone(); copy.Fields!.Remove("m_position");
            var old = originalNodes[index].Clone(); old.Fields!.Remove("m_position");
            assert(Kv3.WriteValue(copy) == Kv3.WriteValue(old), "Only positions change, including condition graphs");
        }
        VerifyRoutes(graph, assert);
        assert(StateMachineRoutes.Build(graph).Count == 10, "Two routed legs for every valid transition, including parallel and self edges");
        // Moving a blocker into a previous path must produce a new obstacle-free route.
        Graph.Position(isolated, 300, layout[a].Y);
        VerifyRoutes(graph, assert);
        graph.A("m_nodes").Add(Edge("broken", "missing", "a"));
        GraphLayoutTests.Verify(graph, assert);
        graph["m_entryStateID"] = Kv.Str("missing"); GraphLayoutTests.Verify(graph, assert);
        graph["m_nodes"] = Kv.Arr([]); GraphLayoutTests.Verify(graph, assert);
    }

    public static void VerifyRoutes(Kv graph, Action<bool, string> assert)
    {
        var before = Kv3.WriteValue(graph); var routes = StateMachineRoutes.Build(graph);
        var again = StateMachineRoutes.Build(graph);
        assert(Kv3.WriteValue(graph) == before, "Routing does not change document");
        assert(routes.Count == again.Count && routes.Zip(again).All(p => p.First.Points.SequenceEqual(p.Second.Points)), "Routing deterministic");
        foreach (var route in routes)
        {
            assert(route.Points.Count >= 2, "Route has arrow direction");
            for (int i = 1; i < route.Points.Count; i++)
            {
                var a = route.Points[i - 1]; var b = route.Points[i];
                assert(a != b && (a.X == b.X || a.Y == b.Y), "Orthogonal nonzero route segments");
                foreach (var n in graph.A("m_nodes"))
                {
                    double x = Graph.Coord(n, 0), y = Graph.Coord(n, 1), right = x + GraphLayout.NodeWidth, bottom = y + GraphLayout.Height(n);
                    bool hit = a.X == b.X ? a.X > x && a.X < right && Math.Max(a.Y, b.Y) > y && Math.Min(a.Y, b.Y) < bottom :
                        a.Y > y && a.Y < bottom && Math.Max(a.X, b.X) > x && Math.Min(a.X, b.X) < right;
                    assert(!hit, "Transition route avoids all node interiors");
                }
            }
        }
    }
}
