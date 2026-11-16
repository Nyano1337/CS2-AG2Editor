using AG2.Core;

internal static class GraphStatisticsTests
{
    public static void Run(Action<bool, string> assert)
    {
        Kv Node(string id) => Kv3.ParseValue($"{{m_ID=\"{id}\"}}");
        Kv Edge(string a, string b) => Kv3.ParseValue($"{{m_fromNodeID=\"{a}\" m_toNodeID=\"{b}\"}}");
        var graph = Kv.Obj();
        assert(GraphStatistics.Measure(null) == default && GraphStatistics.Measure(graph) == default, "Empty graph statistics");
        graph["m_nodes"] = Kv.Arr(new[] { "a", "b", "c", "d", "e" }.Select(Node));
        graph["m_connections"] = Kv.Arr([Edge("a", "b"), Edge("c", "b"), Edge("d", "e")]);
        var before = Kv3.WriteValue(graph);
        assert(GraphStatistics.Measure(graph) == new GraphStatistics(5, 3, 0, 2), "Islands use undirected connectivity");
        assert(Kv3.WriteValue(graph) == before, "Statistics do not mutate the document");
        graph.A("m_connections").Add(Edge("c", "a"));
        assert(GraphStatistics.Measure(graph) == new GraphStatistics(5, 4, 0, 2), "Cycles terminate without extra islands");
        graph["m_connections"] = Kv.Arr([Edge("a", "b"), Edge("a", "b"), Edge("missing", "c")]);
        assert(GraphStatistics.Measure(graph) == new GraphStatistics(5, 2, 3, 4), "Parallel edges count separately; dangling endpoints do not connect nodes");
        graph["m_connections"] = Kv.Arr([]);
        assert(GraphStatistics.Measure(graph) == new GraphStatistics(5, 0, 5, 5), "Isolated nodes count as islands");
        var conduit = Node("transition"); conduit["m_startStateID"] = Kv.Str("a"); conduit["m_endStateID"] = Kv.Str("b");
        conduit["m_pChildGraph"] = graph.Clone();
        graph["m_nodes"] = Kv.Arr([Node("a"), Node("b"), conduit]);
        assert(GraphStatistics.Measure(graph) == new GraphStatistics(3, 1, 0, 1), "State transitions connect their conduit; nested graph excluded");
        assert(new GraphStatistics(3, 1, 0, 1).ToString() == "3 个节点，1 条连线，0 个未连接节点，1 个独立区域", "Status format");
    }
}
