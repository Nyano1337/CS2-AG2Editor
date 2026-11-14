namespace AG2.Core;

/// <summary>Deterministic view geometry and data-flow layout; never mutates graph data.</summary>
public static class GraphLayout
{
    public readonly record struct Position(double X, double Y);
    public const double NodeWidth = 250;
    public static bool IsCompact(Kv node) => node.S("_class").EndsWith("ComparisonNode", StringComparison.Ordinal)
        && node.A("m_inputPins").Count == 1 && node.A("m_outputPins").Count == 1
        && node["m_pChildGraph"]?.Fields == null && node["m_pSecondaryGraph"]?.Fields == null;
    public static double Height(Kv node) => IsCompact(node) ? 56 : 76 + Math.Max(node.A("m_inputPins").Count, node.A("m_outputPins").Count) * 25;
    public static double PinOffset(Kv node, int index) => IsCompact(node) ? 40 : 68 + index * 25;

    public static Dictionary<Kv, Position> Arrange(Kv graph)
    {
        var nodes = graph.A("m_nodes");
        var result = new Dictionary<Kv, Position>();
        if (nodes.Count == 0) return result;
        var byId = nodes.GroupBy(n => n.S("m_ID")).ToDictionary(g => g.Key, g => g.First());
        var incoming = nodes.ToDictionary(n => n, _ => 0);
        var outgoing = nodes.ToDictionary(n => n, _ => new List<(Kv Target, int Pin)>());
        foreach (var edge in graph.A("m_connections"))
        {
            if (!byId.TryGetValue(edge.S("m_fromNodeID"), out var from) || !byId.TryGetValue(edge.S("m_toNodeID"), out var to)) continue;
            var pin = to.A("m_inputPins").FindIndex(p => p.S("m_ID") == edge.S("m_inputPinID"));
            if (pin < 0 || !from.A("m_outputPins").Any(p => p.S("m_ID") == edge.S("m_outputPinID"))) continue;
            outgoing[from].Add((to, pin)); incoming[to]++;
        }
        var ranks = nodes.ToDictionary(n => n, _ => 0);
        var ready = new Queue<Kv>(nodes.Where(n => incoming[n] == 0));
        int visited = 0;
        while (ready.TryDequeue(out var node))
        {
            visited++;
            foreach (var edge in outgoing[node])
            {
                ranks[edge.Target] = Math.Max(ranks[edge.Target], ranks[node] + 1);
                if (--incoming[edge.Target] == 0) ready.Enqueue(edge.Target);
            }
        }
        // State-machine transitions and cyclic/incomplete graphs still need a bounded layout.
        if (visited != nodes.Count || outgoing.Values.All(edges => edges.Count == 0))
        {
            int columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(nodes.Count)));
            double rowHeight = nodes.Max(Height) + 45;
            for (int i = 0; i < nodes.Count; i++) result[nodes[i]] = new(i % columns * 370, i / columns * rowHeight);
            return result;
        }
        var layers = nodes.GroupBy(n => ranks[n]).OrderBy(g => g.Key).Select(g => g.ToList()).ToArray();
        var order = nodes.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => (double)x.i);
        // Work back from the sinks. Parallel branches follow destination pin order,
        // instead of their (often unrelated) order in the serialized node array.
        for (int i = layers.Length - 1; i >= 0; i--)
        {
            foreach (var node in layers[i])
                if (outgoing[node].Count > 0)
                    order[node] = outgoing[node].Average(e => order[e.Target] + (e.Pin + 1.0) / (e.Target.A("m_inputPins").Count + 1));
            layers[i] = layers[i].OrderBy(n => order[n]).ToList();
            for (int j = 0; j < layers[i].Count; j++) order[layers[i][j]] = j;
        }
        const double gap = 18;
        var heights = layers.Select(layer => layer.Sum(Height) + gap * (layer.Count - 1)).ToArray();
        double totalHeight = heights.Max();
        for (int i = 0; i < layers.Length; i++)
        {
            double y = (totalHeight - heights[i]) / 2;
            foreach (var node in layers[i])
            {
                result[node] = new(i * (NodeWidth + 180), y);
                y += Height(node) + gap;
            }
        }
        return result;
    }
}
