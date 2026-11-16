namespace AG2.Core;

// Layered flow layout. All working state is separate from the KV3 document.
internal static class GraphAutoLayout
{
    private const double Gap = 24, Column = GraphLayout.NodeWidth + 140, ComponentGap = 100;
    private sealed class Vertex(Kv node, int index)
    {
        public Kv Node { get; } = node;
        public int Index { get; } = index;
        public int Rank, Order;
        public double Y;
        public double Height => GraphLayout.Height(Node);
        public List<Edge> Inputs { get; } = [];
        public List<Edge> Outputs { get; } = [];
    }
    private sealed record Edge(Vertex From, Vertex To, int Output, int Input, bool Pose)
    {
        public double Weight => Pose ? 8 : 1;
        public double FromOffset => GraphLayout.PinOffset(From.Node, Output);
        public double ToOffset => GraphLayout.PinOffset(To.Node, Input);
        public double FromOrder => From.Order + (Output + 1.0) / (From.Node.A("m_outputPins").Count + 1);
        public double ToOrder => To.Order + (Input + 1.0) / (To.Node.A("m_inputPins").Count + 1);
    }

    public static Dictionary<Kv, GraphLayout.Position> Grid(IReadOnlyList<Kv> nodes)
    {
        var result = new Dictionary<Kv, GraphLayout.Position>();
        if (nodes.Count == 0) return result;
        int columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(nodes.Count)));
        double rowHeight = nodes.Max(GraphLayout.Height) + 45;
        for (int i = 0; i < nodes.Count; i++) result[nodes[i]] = new(i % columns * 370, i / columns * rowHeight);
        return result;
    }

    public static Dictionary<Kv, GraphLayout.Position> Arrange(IReadOnlyList<Kv> nodes, IReadOnlyList<Kv> connections)
    {
        var vertices = nodes.Select((node, index) => new Vertex(node, index)).ToArray();
        var byId = vertices.GroupBy(v => v.Node.S("m_ID")).ToDictionary(g => g.Key, g => g.First());
        var edges = new List<Edge>();
        foreach (var connection in connections)
        {
            if (!byId.TryGetValue(connection.S("m_fromNodeID"), out var from) || !byId.TryGetValue(connection.S("m_toNodeID"), out var to)) continue;
            int output = from.Node.A("m_outputPins").FindIndex(p => p.S("m_ID") == connection.S("m_outputPinID"));
            int input = to.Node.A("m_inputPins").FindIndex(p => p.S("m_ID") == connection.S("m_inputPinID"));
            if (output < 0 || input < 0) continue;
            var edge = new Edge(from, to, output, input, from.Node.A("m_outputPins")[output].S("m_type") == "Pose" && to.Node.A("m_inputPins")[input].S("m_type") == "Pose");
            edges.Add(edge); from.Outputs.Add(edge); to.Inputs.Add(edge);
        }
        if (edges.Count == 0) return Grid(nodes);

        var visited = new HashSet<Vertex>();
        var components = new List<Dictionary<Kv, GraphLayout.Position>>();
        foreach (var first in vertices)
        {
            if (first.Inputs.Count + first.Outputs.Count == 0 || !visited.Add(first)) continue;
            var members = new List<Vertex>();
            var pending = new Queue<Vertex>(); pending.Enqueue(first);
            while (pending.TryDequeue(out var current))
            {
                members.Add(current);
                foreach (var neighbor in current.Inputs.Select(e => e.From).Concat(current.Outputs.Select(e => e.To)))
                    if (visited.Add(neighbor)) pending.Enqueue(neighbor);
            }
            members.Sort((a, b) => a.Index.CompareTo(b.Index));
            components.Add(ArrangeComponent(members));
        }
        // Unconnected nodes have their own compact block, away from active flow chains.
        var isolated = vertices.Where(v => !visited.Contains(v)).Select(v => v.Node).ToArray();
        if (isolated.Length > 0) components.Add(Grid(isolated));
        return Pack(components);
    }

    private static Dictionary<Kv, GraphLayout.Position> ArrangeComponent(List<Vertex> nodes)
    {
        var indegree = nodes.ToDictionary(n => n, n => n.Inputs.Count);
        var ready = new Queue<Vertex>(nodes.Where(n => indegree[n] == 0));
        var sorted = new List<Vertex>();
        while (ready.TryDequeue(out var node))
        {
            sorted.Add(node);
            foreach (var edge in node.Outputs) if (--indegree[edge.To] == 0) ready.Enqueue(edge.To);
        }
        // A malformed cycle affects only its component, not every other flow chain.
        if (sorted.Count != nodes.Count) return Grid(nodes.Select(n => n.Node).ToArray());
        foreach (var node in sorted.AsEnumerable().Reverse())
            node.Rank = node.Outputs.Count == 0 ? 0 : node.Outputs.Max(e => e.To.Rank + 1);
        int depth = nodes.Max(n => n.Rank);
        foreach (var node in nodes) node.Rank = depth - node.Rank;
        var layers = nodes.GroupBy(n => n.Rank).OrderBy(g => g.Key).Select(g => g.ToList()).ToArray();
        void UpdateOrder() { foreach (var layer in layers) for (int i = 0; i < layer.Count; i++) layer[i].Order = i; }
        UpdateOrder();
        var edges = nodes.SelectMany(n => n.Outputs).ToArray();
        var best = layers.Select(layer => layer.ToArray()).ToArray();
        long bestCrossings = Crossings(edges, depth);
        // Alternate sweeps; keep the best ordering instead of accepting the final sweep blindly.
        for (int pass = 0; pass < 8; pass++)
        {
            bool backwards = pass % 2 == 0;
            foreach (int i in backwards ? Enumerable.Range(0, layers.Length).Reverse() : Enumerable.Range(0, layers.Length))
            {
                double Barycenter(Vertex node)
                {
                    var neighbors = backwards ? node.Outputs : node.Inputs;
                    return neighbors.Count == 0 ? node.Order + 0.5 : neighbors.Sum(e => e.Weight * (backwards ? e.ToOrder : e.FromOrder)) / neighbors.Sum(e => e.Weight);
                }
                layers[i] = layers[i].OrderBy(Barycenter).ThenBy(n => n.Order).ToList();
                for (int j = 0; j < layers[i].Count; j++) layers[i][j].Order = j;
            }
            long score = Crossings(edges, depth);
            if (score <= bestCrossings) { bestCrossings = score; best = layers.Select(layer => layer.ToArray()).ToArray(); }
        }
        layers = best.Select(layer => layer.ToList()).ToArray(); UpdateOrder();

        // Anchor the longest Pose chain (prefer a Result at equal depth) to matching pin heights.
        var poseDepth = new Dictionary<Vertex, int>();
        foreach (var node in sorted)
            poseDepth[node] = node.Inputs.Where(e => e.Pose).Select(e => poseDepth[e.From] + 1).DefaultIfEmpty(0).Max();
        var anchors = new Dictionary<Vertex, double>();
        var tail = nodes.OrderByDescending(n => poseDepth[n]).ThenByDescending(n => n.Node.S("_class").Contains("Result", StringComparison.Ordinal)).ThenBy(n => n.Index).First();
        if (poseDepth[tail] > 0)
        {
            anchors[tail] = 0;
            while (tail.Inputs.Any(e => e.Pose))
            {
                var candidates = tail.Inputs.Where(e => e.Pose).OrderBy(e => e.Input).ThenBy(e => e.From.Index).ToArray();
                int longest = candidates.Max(e => poseDepth[e.From]);
                candidates = candidates.Where(e => poseDepth[e.From] == longest).ToArray();
                // A blend with many equivalent branches should sit near their middle,
                // not pull every branch toward the first input at the top of the graph.
                var edge = candidates[candidates.Length / 2];
                anchors[edge.From] = anchors[tail] + edge.ToOffset - edge.FromOffset;
                tail = edge.From;
            }
        }
        foreach (var layer in layers)
        {
            double y = 0;
            foreach (var node in layer) { node.Y = y; y += node.Height + Gap; }
        }
        foreach (var (node, y) in anchors) node.Y = y;
        for (int pass = 0; pass < 16; pass++)
        {
            bool backwards = pass % 2 == 0;
            foreach (var layer in backwards ? layers.Reverse() : layers)
                PositionLayer(layer, anchors, backwards);
        }
        double top = nodes.Min(n => n.Y);
        return nodes.ToDictionary(n => n.Node, n => new GraphLayout.Position(n.Rank * Column, Math.Round(n.Y - top, 3)));
    }

    private static void PositionLayer(List<Vertex> layer, Dictionary<Vertex, double> anchors, bool backwards)
    {
        var targets = new double[layer.Count]; var weights = new double[layer.Count]; var prefix = new double[layer.Count];
        int anchor = -1;
        for (int i = 0; i < layer.Count; i++)
        {
            var node = layer[i];
            if (i > 0) prefix[i] = prefix[i - 1] + layer[i - 1].Height + Gap;
            var neighbors = backwards ? node.Outputs : node.Inputs;
            if (neighbors.Count == 0) neighbors = backwards ? node.Inputs : node.Outputs;
            weights[i] = Math.Max(1, neighbors.Sum(e => e.Weight));
            targets[i] = (neighbors.Count == 0 ? node.Y : neighbors.Sum(e => e.Weight *
                (e.From == node ? e.To.Y + e.ToOffset - e.FromOffset : e.From.Y + e.FromOffset - e.ToOffset)) / weights[i]) - prefix[i];
            if (anchors.ContainsKey(node)) anchor = i;
        }
        // Weighted isotonic projection preserves order and guarantees enough room for each card.
        void Project(int start, int end, double low, double high)
        {
            var blocks = new List<(int Start, int End, double Sum, double Weight)>();
            for (int i = start; i < end; i++)
            {
                blocks.Add((i, i + 1, targets[i] * weights[i], weights[i]));
                while (blocks.Count > 1)
                {
                    var a = blocks[^2]; var b = blocks[^1];
                    if (a.Sum / a.Weight <= b.Sum / b.Weight) break;
                    blocks.RemoveAt(blocks.Count - 1);
                    blocks[^1] = (a.Start, b.End, a.Sum + b.Sum, a.Weight + b.Weight);
                }
            }
            foreach (var block in blocks)
                for (int i = block.Start; i < block.End; i++) layer[i].Y = Math.Clamp(block.Sum / block.Weight, low, high) + prefix[i];
        }
        if (anchor < 0) Project(0, layer.Count, double.NegativeInfinity, double.PositiveInfinity);
        else
        {
            double bound = anchors[layer[anchor]] - prefix[anchor];
            Project(0, anchor, double.NegativeInfinity, bound);
            layer[anchor].Y = anchors[layer[anchor]];
            Project(anchor + 1, layer.Count, bound, double.PositiveInfinity);
        }
    }

    private static long Crossings(Edge[] edges, int depth)
    {
        long crossings = 0;
        for (int rank = 0; rank < depth; rank++)
        {
            var segments = edges.Where(e => e.From.Rank <= rank && e.To.Rank > rank).Select(e =>
            {
                double step = (e.ToOrder - e.FromOrder) / (e.To.Rank - e.From.Rank);
                return (Start: e.FromOrder + step * (rank - e.From.Rank), End: e.FromOrder + step * (rank + 1 - e.From.Rank));
            }).OrderBy(s => s.Start).ThenBy(s => s.End).ToArray();
            var ends = segments.Select(s => s.End).Distinct().Order().ToArray();
            var tree = new int[ends.Length + 1]; int seen = 0;
            foreach (var segment in segments)
            {
                int index = Array.BinarySearch(ends, segment.End) + 1;
                int lessOrEqual = 0;
                for (int j = index; j > 0; j -= j & -j) lessOrEqual += tree[j];
                crossings += seen++ - lessOrEqual;
                for (int j = index; j < tree.Length; j += j & -j) tree[j]++;
            }
        }
        return crossings;
    }

    private static Dictionary<Kv, GraphLayout.Position> Pack(List<Dictionary<Kv, GraphLayout.Position>> components)
    {
        var boxes = components.Select(layout => (Layout: layout, Width: layout.Values.Max(p => p.X) + GraphLayout.NodeWidth,
            Height: layout.Max(p => p.Value.Y + GraphLayout.Height(p.Key)))).ToArray();
        double limit = Math.Max(boxes.Max(b => b.Width), Math.Sqrt(boxes.Sum(b => (b.Width + ComponentGap) * (b.Height + ComponentGap))) * 1.5);
        var result = new Dictionary<Kv, GraphLayout.Position>();
        double x = 0, y = 0, rowHeight = 0;
        foreach (var box in boxes)
        {
            if (x > 0 && x + box.Width > limit) { x = 0; y += rowHeight + ComponentGap; rowHeight = 0; }
            foreach (var (node, p) in box.Layout) result[node] = new(Math.Round(p.X + x, 3), Math.Round(p.Y + y, 3));
            x += box.Width + ComponentGap; rowHeight = Math.Max(rowHeight, box.Height);
        }
        return result;
    }
}
