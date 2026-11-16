namespace AG2.Core;

public readonly record struct GraphStatistics(int Nodes, int Connections, int UnconnectedNodes, int Islands)
{
    public override string ToString() => $"{Nodes} 个节点，{Connections} 条连线，{UnconnectedNodes} 个未连接节点，{Islands} 个独立区域";

    public static GraphStatistics Measure(Kv? graph)
    {
        if (graph == null) return default;
        var nodes = graph.A("m_nodes");
        var byId = nodes.Select((node, index) => (Id: node.S("m_ID"), Index: index))
            .Where(n => n.Id.Length > 0).GroupBy(n => n.Id).ToDictionary(g => g.Key, g => g.First().Index);
        var neighbors = Enumerable.Range(0, nodes.Count).Select(_ => new HashSet<int>()).ToArray();
        void Link(int a, int b) { neighbors[a].Add(b); neighbors[b].Add(a); }
        int connections = 0;
        foreach (var edge in graph.A("m_connections"))
        {
            if (!byId.TryGetValue(edge.S("m_fromNodeID"), out var a) ||
                !byId.TryGetValue(edge.S("m_toNodeID"), out var b)) continue;
            Link(a, b);
            connections++;
        }
        // A state-machine conduit is itself a node, but draws one connection between two states.
        for (int i = 0; i < nodes.Count; i++)
        {
            if (!byId.TryGetValue(nodes[i].S("m_startStateID"), out var a) ||
                !byId.TryGetValue(nodes[i].S("m_endStateID"), out var b)) continue;
            Link(a, i); Link(i, b);
            connections++;
        }
        var visited = new bool[nodes.Count];
        var pending = new Stack<int>();
        int islands = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            if (visited[i]) continue;
            islands++; visited[i] = true; pending.Push(i);
            while (pending.TryPop(out var current))
                foreach (var next in neighbors[current])
                    if (!visited[next]) { visited[next] = true; pending.Push(next); }
        }
        return new(nodes.Count, connections, neighbors.Count(n => n.Count == 0), islands);
    }
}
