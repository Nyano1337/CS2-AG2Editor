namespace AG2.Core;

/// <summary>Deterministic view geometry and data-flow layout; never mutates graph data.</summary>
public static class GraphLayout
{
    public readonly record struct Position(double X, double Y);
    public const double NodeWidth = 250;
    private const double NodeGap = 18;
    public static bool IsCompact(Kv node) => node.S("_class").EndsWith("ComparisonNode", StringComparison.Ordinal)
        && node.A("m_inputPins").Count == 1 && node.A("m_outputPins").Count == 1
        && node["m_pChildGraph"]?.Fields == null && node["m_pSecondaryGraph"]?.Fields == null;
    public static double Height(Kv node) => IsCompact(node) ? 56 : 76 + Math.Max(node.A("m_inputPins").Count, node.A("m_outputPins").Count) * 25;
    public static double PinOffset(Kv node, int index) => IsCompact(node) ? 40 : 68 + index * 25;

    public static Position FindInsertionPosition(Kv graph, Kv node)
    {
        var nodes = graph.A("m_nodes");
        var preferred = Arrange([.. nodes, node], graph.A("m_connections"))[node];

        // Keep the arranged column. Existing positions can differ from the
        // calculated layout, so check the actual card bounds for a free slot.
        var occupied = nodes
            .Where(n => Math.Abs(Graph.Coord(n, 0) - preferred.X) < NodeWidth + NodeGap)
            .Select(n => (Y: Graph.Coord(n, 1), Height: Height(n)))
            .OrderBy(n => n.Y);

        var y = preferred.Y;
        var height = Height(node);
        foreach (var other in occupied)
        {
            if (y + height + NodeGap <= other.Y) break;
            y = Math.Max(y, other.Y + other.Height + NodeGap);
        }
        return new(preferred.X, y);
    }

    public static Dictionary<Kv, Position> Arrange(Kv graph) => graph.S("m_graphType") == "StateMachine"
        ? GraphAutoLayout.Grid(graph.A("m_nodes"))
        : Arrange(graph.A("m_nodes"), graph.A("m_connections"));

    private static Dictionary<Kv, Position> Arrange(IReadOnlyList<Kv> nodes, IReadOnlyList<Kv> connections) =>
        GraphAutoLayout.Arrange(nodes, connections);
}
