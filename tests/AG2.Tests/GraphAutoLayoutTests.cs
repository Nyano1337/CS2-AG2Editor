using AG2.Core;

internal static class GraphAutoLayoutTests
{
    public static void Run(Action<bool, string> assert)
    {
        Kv Node(string id, string[] inputs, string[] outputs)
        {
            var n = Kv.Obj(); n["m_ID"] = Kv.Str(id); n["_class"] = Kv.Str("CNmGraphDoc" + id + "Node");
            Kv Pin(string type, string suffix) => Kv3.ParseValue($"{{m_ID=\"{id}-{suffix}\" m_type=\"{type}\"}}");
            n["m_inputPins"] = Kv.Arr(inputs.Select((type, i) => Pin(type, "in" + i)));
            n["m_outputPins"] = Kv.Arr(outputs.Select((type, i) => Pin(type, "out" + i)));
            return n;
        }
        var clip = Node("Clip", [], ["Pose"]);
        var blend = Node("Blend", ["Float", "Pose", "Bool"], ["Pose"]);
        var result = Node("Result", ["Pose"], []);
        var parameter = Node("Parameter", [], ["Float"]);
        var math = Node("Math", ["Float"], ["Float"]);
        var condition = Node("Condition", [], ["Bool"]);
        var graph = Kv.Obj(); graph["m_nodes"] = Kv.Arr([result, condition, blend, parameter, clip, math]); graph["m_connections"] = Kv.Arr([]);
        void Connect(Kv a, int output, Kv b, int input) => Graph.Connect(graph, a, a.A("m_outputPins")[output], b, b.A("m_inputPins")[input]);
        Connect(clip, 0, blend, 1); Connect(blend, 0, result, 0);
        Connect(parameter, 0, math, 0); Connect(math, 0, blend, 0); Connect(condition, 0, blend, 2);
        var layout = GraphLayout.Arrange(graph);
        assert(layout[clip].Y + GraphLayout.PinOffset(clip, 0) == layout[blend].Y + GraphLayout.PinOffset(blend, 1), "Pose chain aligns actual input and output pin offsets");
        assert(layout[blend].Y + GraphLayout.PinOffset(blend, 0) == layout[result].Y + GraphLayout.PinOffset(result, 0), "Pose result remains on the main horizontal chain");
        assert(layout[condition].X == layout[blend].X - (layout[result].X - layout[blend].X), "Short parameter branch sits beside its consumer rather than at the leftmost rank");
        assert(layout[math].Y < layout[clip].Y && layout[clip].Y < layout[condition].Y, "Parameter branches respect destination pin order around Pose chain");
        GraphLayoutTests.Verify(graph, assert);
        var session = new GraphLayoutSession();
        session.ApplyLayout(graph);
        assert(!session.ApplyLayout(graph), "Rounded optimized positions are idempotent when written to KV3");

        var otherSource = Node("OtherSource", [], ["Float"]); var otherSink = Node("OtherSink", ["Float"], []);
        var island = Node("Unconnected", [], []);
        var mainNodes = graph.A("m_nodes").ToArray();
        graph.A("m_nodes").AddRange([otherSource, island, otherSink]);
        Connect(otherSource, 0, otherSink, 0);
        layout = GraphLayout.Arrange(graph);
        (double Left, double Top, double Right, double Bottom) Bounds(IEnumerable<Kv> members) =>
            (members.Min(n => layout[n].X), members.Min(n => layout[n].Y), members.Max(n => layout[n].X + GraphLayout.NodeWidth), members.Max(n => layout[n].Y + GraphLayout.Height(n)));
        bool Separate((double Left, double Top, double Right, double Bottom) a, (double Left, double Top, double Right, double Bottom) b) =>
            a.Right < b.Left || b.Right < a.Left || a.Bottom < b.Top || b.Bottom < a.Top;
        assert(Separate(Bounds(mainNodes), Bounds([otherSource, otherSink])) && Separate(Bounds(mainNodes), Bounds([island])), "Independent regions occupy disjoint blocks");
        GraphLayoutTests.Verify(graph, assert);

        var cycleA = Node("CycleA", ["Bool"], ["Bool"]); var cycleB = Node("CycleB", ["Bool"], ["Bool"]);
        graph.A("m_nodes").AddRange([cycleA, cycleB]); Connect(cycleA, 0, cycleB, 0);
        graph.A("m_connections").Add(Kv3.ParseValue("{m_fromNodeID=\"CycleB\" m_toNodeID=\"CycleA\" m_outputPinID=\"CycleB-out0\" m_inputPinID=\"CycleA-in0\"}"));
        layout = GraphLayout.Arrange(graph);
        assert(layout[clip].X < layout[blend].X && layout[blend].X < layout[result].X, "A separate cycle does not force valid flow components into a grid");
        GraphLayoutTests.Verify(graph, assert);

        // An ordinary chain with different output/input indices should also straighten.
        var left = Node("Left", [], ["Float", "Float", "Float"]); var right = Node("Right", ["Float"], []);
        graph["m_nodes"] = Kv.Arr([right, left]); graph["m_connections"] = Kv.Arr([]); Connect(left, 2, right, 0);
        layout = GraphLayout.Arrange(graph);
        assert(layout[left].Y + GraphLayout.PinOffset(left, 2) == layout[right].Y + GraphLayout.PinOffset(right, 0), "Non-Pose single chains align pin heights too");

        // Multiple ordered ports on both ends; shuffled serialization must not cross the lanes.
        var source = Node("Source", [], ["Float", "Float", "Float", "Float"]);
        var sink = Node("Sink", ["Float", "Float", "Float", "Float"], []);
        var lanes = Enumerable.Range(0, 4).Select(i => Node("Lane" + i, ["Float"], ["Float"])).ToArray();
        graph["m_nodes"] = Kv.Arr(new[] { sink, lanes[2], lanes[0], source, lanes[3], lanes[1] }); graph["m_connections"] = Kv.Arr([]);
        for (int i = 0; i < lanes.Length; i++) { Connect(source, i, lanes[i], 0); Connect(lanes[i], 0, sink, i); }
        layout = GraphLayout.Arrange(graph);
        assert(lanes.Zip(lanes.Skip(1)).All(pair => layout[pair.First].Y < layout[pair.Second].Y), "Repeated sweeps remove avoidable crossings while preserving port order");
        GraphLayoutTests.Verify(graph, assert);

        var poseBranches = Enumerable.Range(0, 7).Select(i => Node("PoseBranch" + i, [], ["Pose"])).ToArray();
        var manyBlend = Node("ManyBlend", Enumerable.Repeat("Pose", 7).ToArray(), ["Pose"]);
        var poseResult = Node("PoseResult", ["Pose"], []);
        graph["m_nodes"] = Kv.Arr(poseBranches.Reverse().Append(manyBlend).Append(poseResult)); graph["m_connections"] = Kv.Arr([]);
        for (int i = 0; i < poseBranches.Length; i++) Connect(poseBranches[i], 0, manyBlend, i);
        Connect(manyBlend, 0, poseResult, 0);
        layout = GraphLayout.Arrange(graph);
        assert(layout[poseBranches[3]].Y + GraphLayout.PinOffset(poseBranches[3], 0) == layout[manyBlend].Y + GraphLayout.PinOffset(manyBlend, 3),
            "Equivalent Pose branches anchor around the middle rather than the first branch");
        assert(layout[manyBlend].Y > layout[poseBranches[0]].Y && layout[manyBlend].Y < layout[poseBranches[^1]].Y,
            "Wide blend fan-in remains vertically centered among its branches");
        GraphLayoutTests.Verify(graph, assert);
    }
}
