using System.Globalization;

namespace AG2.Core;

/// <summary>Applies requested graph layouts and tracks initial graph visits.</summary>
public sealed class GraphLayoutSession
{
    private readonly HashSet<string> visitedGraphs = [];

    public bool ApplyInitialLayout(Kv graph, bool arrange, Action? beforeEdit = null)
    {
        if (!visitedGraphs.Add(graph.S("m_ID")) || !arrange) return false;
        return ApplyLayout(graph, beforeEdit);
    }

    public bool ApplyLayout(Kv graph, Action? beforeEdit = null)
    {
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
    }
}
