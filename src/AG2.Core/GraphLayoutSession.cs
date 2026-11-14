namespace AG2.Core;

/// <summary>Keeps automatic positions stable during navigation and document undo/redo.</summary>
public sealed class GraphLayoutSession
{
    // A node can have several source positions in the undo history. Remember the
    // initial automatic position separately so undoing its first drag restores it.
    private readonly Dictionary<string, Dictionary<(string Id, GraphLayout.Position Source), GraphLayout.Position>> graphs = [];

    private readonly HashSet<(string GraphId, string NodeId)> manualNodes = [];
    public bool IsManual(Kv graph, Kv node) => manualNodes.Contains((graph.S("m_ID"), node.S("m_ID")));
    public void SetManual(Kv graph, Kv node, bool enabled)
    {
        var key = (graph.S("m_ID"), node.S("m_ID"));
        if (enabled) { manualNodes.Add(key); return; }
        if (!manualNodes.Remove(key)) return;
        Resolve(graph);
        var automatic = GraphLayout.Arrange(graph)[node];
        var positions = graphs[graph.S("m_ID")];
        foreach (var entry in positions.Keys.Where(k => k.Id == node.S("m_ID")).ToArray())
            positions[entry] = automatic;
    }

    public Dictionary<Kv, GraphLayout.Position> Resolve(Kv graph)
    {
        var graphId = graph.S("m_ID");
        if (!graphs.TryGetValue(graphId, out var positions))
        {
            positions = []; graphs[graphId] = positions;
            var automatic = GraphLayout.Arrange(graph);
            foreach (var (node, position) in automatic)
                positions[(node.S("m_ID"), SourcePosition(node))] = position;
            return automatic;
        }
        var result = new Dictionary<Kv, GraphLayout.Position>();
        foreach (var node in graph.A("m_nodes"))
        {
            var source = SourcePosition(node);
            var key = (node.S("m_ID"), source);
            // New coordinates are explicit edits. Existing coordinates, including
            // those restored by undo, retain their displayed positions.
            if (!positions.TryGetValue(key, out var position)) positions[key] = position = source;
            result[node] = position;
        }
        return result;
    }

    private static GraphLayout.Position SourcePosition(Kv node) => new(Graph.Coord(node, 0), Graph.Coord(node, 1));
    public void Clear() { graphs.Clear(); manualNodes.Clear(); }
}
