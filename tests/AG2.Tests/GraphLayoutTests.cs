using AG2.Core;

internal static class GraphLayoutTests
{
    public static void Run(Action<bool, string> assert)
    {
        Kv Pin(string id) => Kv3.ParseValue($"{{m_ID=\"{id}\" m_type=\"Bool\"}}");
        Kv Node(string id, int inputs, int outputs, bool compact = false)
        {
            var node = Kv.Obj(); node["m_ID"] = Kv.Str(id);
            node["_class"] = Kv.Str(compact ? "CNmGraphDocIDComparisonNode" : "CNmGraphDocTestNode");
            node["m_inputPins"] = Kv.Arr(Enumerable.Range(0, inputs).Select(i => Pin(id + "-in-" + i)));
            node["m_outputPins"] = Kv.Arr(Enumerable.Range(0, outputs).Select(i => Pin(id + "-out-" + i)));
            return node;
        }
        var source = Node("source", 0, 1); var sink = Node("sink", 17, 0);
        var branches = Enumerable.Range(0, 17).Select(i => Node("branch-" + i, 1, 1, true)).ToArray();
        var graph = Kv.Obj(); graph["m_nodes"] = Kv.Arr(new[] { sink }.Concat(branches.Reverse()).Append(source));
        graph["m_connections"] = Kv.Arr([]);
        foreach (var (node, i) in branches.Select((n, i) => (n, i)))
        {
            // Keep all fan-out edges from the shared parameter.
            source.A("m_outputPins")[0]["m_bAllowMultipleOutConnections"] = new() { Raw = "true" };
            Graph.Connect(graph, source, source.A("m_outputPins")[0], node, node.A("m_inputPins")[0]);
            Graph.Connect(graph, node, node.A("m_outputPins")[0], sink, sink.A("m_inputPins")[i]);
        }
        var original = Kv3.WriteValue(graph); var layout = GraphLayout.Arrange(graph);
        assert(Kv3.WriteValue(graph) == original, "Layout calculation does not mutate source data");
        assert(branches.Select(n => layout[n].X).Distinct().Count() == 1, "Parallel comparisons share one column");
        assert(branches.All(n => layout[source].X < layout[n].X && layout[n].X < layout[sink].X), "Source, comparisons and sink follow data-flow direction");
        assert(branches.Zip(branches.Skip(1)).All(p => layout[p.First].Y < layout[p.Second].Y), "Branches follow destination pin order even when serialized backwards");
        assert(layout[sink].Y > 0 && layout[source].Y > 0, "Tall branch column centers source and sink");
        assert(branches.All(n => GraphLayout.IsCompact(n) && GraphLayout.PinOffset(n, 0) < GraphLayout.Height(n)), "Compact comparison pins remain inside node bounds");
        var nested = branches[0].Clone(); nested["m_pChildGraph"] = Kv.Obj();
        assert(!GraphLayout.IsCompact(nested), "Nodes with child graphs retain full cards");
        Verify(graph, assert);

        GraphLayout.Position Position(Kv node) => new(Graph.Coord(node, 0), Graph.Coord(node, 1));
        var session = new GraphLayoutSession();
        var checkpoints = new List<string>();
        void Capture() => checkpoints.Add(Kv3.WriteValue(graph));
        assert(session.ApplyInitialLayout(graph, arrange: true, Capture), "First visit writes automatic layout");
        assert(checkpoints.SequenceEqual([original]), "All automatic positions share one undo checkpoint");
        assert(layout.All(p => p.Key.A("m_position").Count == 2 && Position(p.Key) == p.Value), "Automatic positions are written to every node");
        var arranged = graph.Clone();
        assert(arranged.A("m_nodes").Zip(graph.A("m_nodes")).All(pair => Position(pair.First) == Position(pair.Second)),
            "Automatic positions survive KV3 serialization");
        assert(!new GraphLayoutSession().ApplyInitialLayout(arranged, arrange: true, Capture) && checkpoints.Count == 1,
            "Opening an already arranged graph does not add a checkpoint");
        assert(branches.All(n => !session.IsManual(graph, n)), "Nodes default to automatic mode");
        session.SetManual(graph, branches[3], true);
        assert(session.IsManual(graph, branches[3]) && !session.IsManual(graph, branches[4]), "Manual movement is enabled per node");
        Graph.Position(branches[3], -777, 123);
        assert(!session.ApplyInitialLayout(graph, arrange: true) && Position(branches[3]) == new GraphLayout.Position(-777, 123),
            "Manual move survives view refresh");
        var edited = graph.Clone();
        var moved = edited.A("m_nodes").Single(n => n.S("m_ID") == branches[3].S("m_ID"));
        assert(session.IsManual(edited, moved), "Manual mode survives node instance replacement");
        var restored = Kv3.ParseValue(original);
        assert(!session.ApplyInitialLayout(restored, arrange: true) && Kv3.WriteValue(restored) == original,
            "Undo restores original positions without arranging again");
        assert(!session.ApplyInitialLayout(arranged, arrange: false) && arranged.A("m_nodes").All(n => n.A("m_position").Count == 2),
            "Redo can restore recorded automatic positions");
        var historySession = new GraphLayoutSession();
        assert(!historySession.ApplyInitialLayout(restored, arrange: false) &&
            !historySession.ApplyInitialLayout(restored, arrange: true) && Kv3.WriteValue(restored) == original,
            "Visiting graph from history preserves stored positions");
        var beforeDisconnect = edited.A("m_nodes").ToDictionary(n => n, Position);
        edited["m_connections"] = Kv.Arr([]);
        assert(!session.ApplyInitialLayout(edited, arrange: true) && beforeDisconnect.All(p => Position(p.Key) == p.Value),
            "Disconnecting edges does not shuffle existing nodes");
        var other = Kv.Obj(); other["m_ID"] = Kv.Str("other"); other["m_nodes"] = Kv.Arr([Node("other-node", 0, 0)]);
        session.ApplyInitialLayout(other, arrange: true);
        assert(!session.ApplyInitialLayout(edited, arrange: true) && Position(moved) == new GraphLayout.Position(-777, 123),
            "Switching graphs retains manual arrangement");
        var beforeDisable = Kv3.WriteValue(edited);
        assert(session.SetManual(edited, moved, false, () => checkpoints.Add(Kv3.WriteValue(edited))),
            "Disable manual movement writes the automatic position");
        assert(!session.IsManual(edited, moved) && Position(moved) == GraphLayout.Arrange(edited)[moved],
            "Returned node has its automatic position");
        assert(beforeDisconnect.Where(p => p.Key != moved).All(p => Position(p.Key) == p.Value),
            "Disabling manual movement leaves other nodes in place");
        assert(checkpoints.SequenceEqual([original, beforeDisable]), "Returning to automatic position creates an undo checkpoint");
        session.SetManual(edited, moved, true);
        session.Clear();
        assert(!session.IsManual(edited, moved), "New document resets manual modes");
        assert(session.ApplyInitialLayout(restored, arrange: true), "Opening a new document arranges graphs even if IDs are reused");
        assert(GraphLayout.Arrange(restored).All(p => Position(p.Key) == p.Value), "Reopened graph has expected persisted positions");
        Graph.Position(branches[3], 0, 0);
        graph.A("m_connections").Add(Kv3.ParseValue("{m_fromNodeID=\"missing\" m_toNodeID=\"source\"}"));
        Verify(graph, assert);
        // A malformed cyclic graph must terminate with every node visible.
        var a = Node("a", 1, 1); var b = Node("b", 1, 1);
        graph["m_nodes"] = Kv.Arr([a, b]);
        graph["m_connections"] = Kv3.ParseValue("[{m_fromNodeID=\"a\" m_toNodeID=\"b\" m_outputPinID=\"a-out-0\" m_inputPinID=\"b-in-0\"},{m_fromNodeID=\"b\" m_toNodeID=\"a\" m_outputPinID=\"b-out-0\" m_inputPinID=\"a-in-0\"}]");
        Verify(graph, assert);
        graph["m_connections"] = Kv.Arr([]); Verify(graph, assert);
        graph["m_nodes"] = Kv.Arr([]); Verify(graph, assert);

        var newNode = Node("new", 0, 1);
        assert(GraphLayout.FindInsertionPosition(graph, newNode) == default,
            "First inserted node uses graph origin");

        var tall = Node("tall", 8, 0);
        var right = Node("right", 0, 1);
        graph["m_nodes"] = Kv.Arr([tall, right]);
        foreach (var (node, position) in GraphLayout.Arrange(graph))
            Graph.Position(node, position.X, position.Y);
        var preview = Kv.Obj();
        preview["m_nodes"] = Kv.Arr([tall, right, newNode]);
        var preferred = GraphLayout.Arrange(preview)[newNode];
        assert(GraphLayout.FindInsertionPosition(graph, newNode) == preferred,
            "Insertion uses the graph layout when its slot is free");

        Graph.Position(tall, preferred.X - 30, preferred.Y - 10);
        Graph.Position(right, Graph.Coord(right, 0), preferred.Y + GraphLayout.Height(tall));
        var existingNodes = Kv3.WriteValue(graph);
        var insertion = GraphLayout.FindInsertionPosition(graph, newNode);
        assert(insertion.X == preferred.X && insertion.Y > Graph.Coord(tall, 1) + GraphLayout.Height(tall) &&
            insertion.Y < Graph.Coord(right, 1) + GraphLayout.Height(right),
            "Insertion keeps the arranged column and clears actual overlapping nodes");
        assert(Kv3.WriteValue(graph) == existingNodes, "Calculating insertion layout preserves the graph");
    }

    public static void Verify(Kv graph, Action<bool, string> assert)
    {
        var layout = GraphLayout.Arrange(graph);
        assert(layout.Count == graph.A("m_nodes").Count, "Layout covers all nodes");
        assert(layout.Values.All(p => double.IsFinite(p.X) && double.IsFinite(p.Y)), "Layout positions are finite");
        var again = GraphLayout.Arrange(graph);
        assert(layout.All(p => again[p.Key] == p.Value), "Layout is deterministic");
        var entries = layout.ToArray();
        for (int i = 0; i < entries.Length; i++)
            for (int j = i + 1; j < entries.Length; j++)
            {
                var a = entries[i]; var b = entries[j];
                bool separated = a.Value.X + GraphLayout.NodeWidth <= b.Value.X || b.Value.X + GraphLayout.NodeWidth <= a.Value.X
                    || a.Value.Y + GraphLayout.Height(a.Key) <= b.Value.Y || b.Value.Y + GraphLayout.Height(b.Key) <= a.Value.Y;
                assert(separated, "Arranged node rectangles do not overlap");
            }
    }
}
