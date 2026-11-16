using P = AG2.Core.GraphLayout.Position;

namespace AG2.Core;

/// <summary>Transient orthogonal routes through transition cards, never serialized.</summary>
public static class StateMachineRoutes
{
    public sealed record Route(Kv Transition, IReadOnlyList<P> Points);
    private readonly record struct Box(double Left, double Top, double Right, double Bottom);

    public static List<Route> Build(Kv graph)
    {
        var nodes = graph.A("m_nodes");
        var boxes = nodes.ToDictionary(n => n, n => new Box(Graph.Coord(n, 0), Graph.Coord(n, 1),
            Graph.Coord(n, 0) + GraphLayout.NodeWidth, Graph.Coord(n, 1) + GraphLayout.Height(n)));
        var byId = nodes.Where(StateMachineLayout.IsState).Where(n => n.S("m_ID") != "")
            .GroupBy(n => n.S("m_ID")).ToDictionary(g => g.Key, g => g.First());
        var result = new List<Route>();
        var used = new List<(P A, P B)>();
        foreach (var n in nodes.Where(StateMachineLayout.IsTransition))
        {
            if (!byId.TryGetValue(n.S("m_startStateID"), out var from) || !byId.TryGetValue(n.S("m_endStateID"), out var to)) continue;
            AddLeg(from, n); AddLeg(n, to);
            void AddLeg(Kv a, Kv b)
            {
                var ra = boxes[a]; var rb = boxes[b];
                bool right = (ra.Left + ra.Right) <= (rb.Left + rb.Right);
                // Different arrival/departure heights keep reciprocal routes distinct.
                P start = new(right ? ra.Right : ra.Left, ra.Top + (ra.Bottom - ra.Top) * .35);
                P end = new(right ? rb.Left : rb.Right, rb.Top + (rb.Bottom - rb.Top) * .65);
                P startStub = new(start.X + (right ? 20 : -20), start.Y);
                P endStub = new(end.X + (right ? -20 : 20), end.Y);
                var path = FindPath(startStub, endStub, boxes.Values.ToArray(), used);
                // Overlapping, manually positioned cards may have no clear exit.
                // Do not draw a misleading line through another card in that case.
                if (path.Count == 0 || !Clear(start, startStub, boxes.Where(p => p.Key != a).Select(p => p.Value)) ||
                    !Clear(endStub, end, boxes.Where(p => p.Key != b).Select(p => p.Value))) return;
                var points = Simplify(new[] { start }.Concat(path).Append(end));
                result.Add(new(n, points));
                for (int i = 1; i < points.Count; i++) used.Add((points[i - 1], points[i]));
            }
        }
        return result;
    }

    private static bool Clear(P a, P b, IEnumerable<Box> boxes) => !boxes.Any(r =>
        a.X == b.X ? a.X > r.Left && a.X < r.Right && Math.Max(a.Y, b.Y) > r.Top && Math.Min(a.Y, b.Y) < r.Bottom :
        a.Y > r.Top && a.Y < r.Bottom && Math.Max(a.X, b.X) > r.Left && Math.Min(a.X, b.X) < r.Right);

    private static List<P> FindPath(P start, P end, Box[] boxes, List<(P A, P B)> used)
    {
        var xs = boxes.SelectMany(r => new[] { r.Left - 20, r.Right + 20 }).Append(start.X).Append(end.X).Distinct().Order().ToArray();
        var ys = boxes.SelectMany(r => new[] { r.Top - 20, r.Bottom + 20 }).Append(start.Y).Append(end.Y).Distinct().Order().ToArray();
        int width = xs.Length, count = width * ys.Length;
        int Index(P p) => Array.BinarySearch(ys, p.Y) * width + Array.BinarySearch(xs, p.X);
        P Point(int id) => new(xs[id % width], ys[id / width]);
        int first = Index(start), last = Index(end);
        // Include incoming direction in the search state so turns carry a cost.
        var cost = Enumerable.Repeat(double.PositiveInfinity, count * 2).ToArray();
        var previous = Enumerable.Repeat(-1, count * 2).ToArray();
        var open = new PriorityQueue<int, (double Cost, int Tie)>();
        int serial = 0;
        for (int d = 0; d < 2; d++) { cost[first * 2 + d] = 0; open.Enqueue(first * 2 + d, (0, serial++)); }
        int finish = -1;
        while (open.TryDequeue(out int current, out var priority))
        {
            int id = current / 2; var a = Point(id);
            double heuristic = Math.Abs(a.X - end.X) + Math.Abs(a.Y - end.Y);
            if (priority.Cost > cost[current] + heuristic) continue;
            if (id == last) { finish = current; break; }
            foreach (int next in new[] { id % width > 0 ? id - 1 : -1, id % width + 1 < width ? id + 1 : -1,
                id >= width ? id - width : -1, id + width < count ? id + width : -1 })
            {
                if (next < 0) continue;
                var b = Point(next); if (!Clear(a, b, boxes)) continue;
                int direction = a.X == b.X ? 1 : 0, state = next * 2 + direction;
                double length = Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
                bool shared = used.Any(s => direction == 1
                    ? s.A.X == s.B.X && a.X == s.A.X && Math.Min(Math.Max(a.Y, b.Y), Math.Max(s.A.Y, s.B.Y)) > Math.Max(Math.Min(a.Y, b.Y), Math.Min(s.A.Y, s.B.Y))
                    : s.A.Y == s.B.Y && a.Y == s.A.Y && Math.Min(Math.Max(a.X, b.X), Math.Max(s.A.X, s.B.X)) > Math.Max(Math.Min(a.X, b.X), Math.Min(s.A.X, s.B.X)));
                double candidate = cost[current] + length * (shared ? 3 : 1) + (direction == current % 2 ? 0 : 35);
                if (candidate >= cost[state]) continue;
                cost[state] = candidate; previous[state] = current;
                open.Enqueue(state, (candidate + Math.Abs(b.X - end.X) + Math.Abs(b.Y - end.Y), serial++));
            }
        }
        if (finish < 0) return [];
        var path = new List<P>();
        for (int i = finish; i >= 0; i = previous[i]) path.Add(Point(i / 2));
        path.Reverse(); return path;
    }

    private static List<P> Simplify(IEnumerable<P> path)
    {
        var result = new List<P>();
        foreach (var p in path)
        {
            if (result.Count > 0 && result[^1] == p) continue;
            if (result.Count > 1 && ((result[^2].X == result[^1].X && result[^1].X == p.X) ||
                (result[^2].Y == result[^1].Y && result[^1].Y == p.Y))) result.RemoveAt(result.Count - 1);
            result.Add(p);
        }
        return result;
    }
}
