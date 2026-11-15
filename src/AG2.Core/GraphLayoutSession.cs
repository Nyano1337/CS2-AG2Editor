using System.Globalization;

namespace AG2.Core;

/// <summary>Applies automatic layout once per graph and tracks per-node movement mode.</summary>
public sealed class GraphLayoutSession
{
    private readonly HashSet<string> visitedGraphs = [];
    private readonly HashSet<(string GraphId, string NodeId)> manualNodes = [];

    public bool IsManual(Kv graph, Kv node) => manualNodes.Contains((graph.S("m_ID"), node.S("m_ID")));

    public bool SetManual(Kv graph, Kv node, bool enabled, Action? beforeEdit = null)
    {
        var key = (graph.S("m_ID"), node.S("m_ID"));
        if (enabled)
        {
            manualNodes.Add(key);
            return false;
        }
        if (!manualNodes.Remove(key)) return false;

        var position = GraphLayout.Arrange(graph)[node];
        if (HasPosition(node, position)) return false;

        beforeEdit?.Invoke();
        Graph.Position(node, position.X, position.Y);
        return true;
    }

    public bool ApplyInitialLayout(Kv graph, bool arrange, Action? beforeEdit = null)
    {
        if (!visitedGraphs.Add(graph.S("m_ID")) || !arrange) return false;

        var changes = GraphLayout.Arrange(graph).Where(p => !HasPosition(p.Key, p.Value)).ToArray();
        if (changes.Length == 0) return false;

        beforeEdit?.Invoke();
        foreach (var (node, position) in changes)
            Graph.Position(node, position.X, position.Y);
        return true;
    }

    private static bool HasPosition(Kv node, GraphLayout.Position position) =>
        node.A("m_position") is [var x, var y] &&
        double.TryParse(x.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var currentX) && currentX == position.X &&
        double.TryParse(y.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var currentY) && currentY == position.Y;

    public void Clear()
    {
        visitedGraphs.Clear();
        manualNodes.Clear();
    }
}
