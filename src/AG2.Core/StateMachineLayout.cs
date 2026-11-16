namespace AG2.Core;

/// <summary>State distances, rather than data-flow pins, determine the main columns.</summary>
public static class StateMachineLayout
{
    public static bool IsState(Kv node) => node.S("_class") == "CNmGraphDocStateNode";
    public static bool IsTransition(Kv node) => node.S("_class") == "CNmGraphDocTransitionConduitNode";

    public static Dictionary<Kv, GraphLayout.Position> Arrange(Kv graph)
    {
        var nodes = graph.A("m_nodes");
        var states = nodes.Where(IsState).ToList();
        if (states.Count == 0) return GraphAutoLayout.Grid(nodes);
        var byId = states.Where(n => n.S("m_ID") != "").GroupBy(n => n.S("m_ID")).ToDictionary(g => g.Key, g => g.First());
        var edges = nodes.Where(IsTransition)
            .Where(n => byId.ContainsKey(n.S("m_startStateID")) && byId.ContainsKey(n.S("m_endStateID")))
            .Select(n => (Node: n, From: byId[n.S("m_startStateID")], To: byId[n.S("m_endStateID")])).ToList();
        var result = new Dictionary<Kv, GraphLayout.Position>();
        var ranks = new Dictionary<Kv, int>();
        var entry = byId.GetValueOrDefault(graph.S("m_entryStateID")) ?? states[0];
        var queue = new Queue<Kv>(); ranks[entry] = 0; queue.Enqueue(entry);
        while (queue.TryDequeue(out var state))
            foreach (var e in edges.Where(e => e.From == state))
                if (ranks.TryAdd(e.To, ranks[state] + 1)) queue.Enqueue(e.To);

        // Reserve an outer band for backward transitions, including parallel edges.
        var backwards = edges.Where(e => ranks.ContainsKey(e.From) && ranks.ContainsKey(e.To) && ranks[e.To] < ranks[e.From]).ToList();
        double top = backwards.Sum(e => GraphLayout.Height(e.Node) + 50) + 60;
        foreach (var layer in states.Where(ranks.ContainsKey).GroupBy(n => ranks[n]).OrderBy(g => g.Key))
        {
            double y = top;
            foreach (var state in layer)
            {
                result[state] = new(layer.Key * 700, y);
                y += GraphLayout.Height(state) + 150;
            }
        }

        bool Overlaps(Kv node, double x, double y) => result.Any(p =>
            x < p.Value.X + GraphLayout.NodeWidth + 40 && x + GraphLayout.NodeWidth + 40 > p.Value.X &&
            y < p.Value.Y + GraphLayout.Height(p.Key) + 40 && y + GraphLayout.Height(node) + 40 > p.Value.Y);
        void Place(Kv node, double x, double y)
        {
            while (Overlaps(node, x, y)) y += 50;
            result[node] = new(Math.Round(x, 3), Math.Round(y, 3));
        }
        void PlaceTransitions(IEnumerable<(Kv Node, Kv From, Kv To)> transitions)
        {
            foreach (var e in transitions)
            {
                var a = result[e.From]; var b = result[e.To];
                // Equal-column and self transitions get their own card to the right.
                var x = a.X == b.X ? a.X + 350 : (a.X + b.X) / 2;
                Place(e.Node, x, (a.Y + b.Y) / 2);
            }
        }
        double backY = 0;
        foreach (var e in backwards)
        {
            result[e.Node] = new((result[e.From].X + result[e.To].X) / 2, backY);
            backY += GraphLayout.Height(e.Node) + 50;
        }
        PlaceTransitions(edges.Where(e => ranks.ContainsKey(e.From) && ranks.ContainsKey(e.To) && !result.ContainsKey(e.Node)));

        // Unreachable weak components are separate from the entry's reachable states.
        var pending = states.Where(n => !ranks.ContainsKey(n)).ToHashSet();
        while (pending.Count > 0)
        {
            var first = states.First(pending.Contains);
            var component = new List<Kv>(); queue.Enqueue(first); pending.Remove(first);
            while (queue.TryDequeue(out var n))
            {
                component.Add(n);
                foreach (var e in edges.Where(e => e.From == n || e.To == n))
                {
                    var other = e.From == n ? e.To : e.From;
                    if (pending.Remove(other)) queue.Enqueue(other);
                }
            }
            // Pack isolated states together rather than making a tall single column.
            if (component.Count == 1 && !edges.Any(e => e.From == first || e.To == first))
            {
                component.AddRange(states.Where(n => pending.Contains(n) && !edges.Any(e => e.From == n || e.To == n)));
                foreach (var n in component) pending.Remove(n);
            }
            var y = result.Max(p => p.Value.Y + GraphLayout.Height(p.Key)) + 150;
            var localEdges = edges.Where(e => component.Contains(e.From) && component.Contains(e.To)).ToList();
            if (localEdges.Count == 0)
            {
                int columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(component.Count)));
                double rowHeight = component.Max(GraphLayout.Height) + 70;
                for (int i = 0; i < component.Count; i++) result[component[i]] = new(i % columns * 350, y + i / columns * rowHeight);
            }
            else
            {
                var localRanks = new Dictionary<Kv, int>();
                while (localRanks.Count < component.Count)
                {
                    var seed = component.Where(n => !localRanks.ContainsKey(n))
                        .OrderBy(n => localEdges.Count(e => e.To == n)).First();
                    localRanks[seed] = localRanks.Count == 0 ? 0 : localRanks.Values.Max() + 1;
                    queue.Enqueue(seed);
                    while (queue.TryDequeue(out var n))
                        foreach (var e in localEdges.Where(e => e.From == n))
                            if (localRanks.TryAdd(e.To, localRanks[n] + 1)) queue.Enqueue(e.To);
                }
                var localBack = localEdges.Where(e => localRanks[e.To] < localRanks[e.From]).ToList();
                var localTop = y + localBack.Sum(e => GraphLayout.Height(e.Node) + 50);
                foreach (var layer in component.GroupBy(n => localRanks[n]))
                {
                    double rowY = localTop;
                    foreach (var n in layer) { result[n] = new(layer.Key * 700, rowY); rowY += GraphLayout.Height(n) + 150; }
                }
                foreach (var e in localBack)
                {
                    result[e.Node] = new((result[e.From].X + result[e.To].X) / 2, y);
                    y += GraphLayout.Height(e.Node) + 50;
                }
            }
            PlaceTransitions(edges.Where(e => !result.ContainsKey(e.Node) && result.ContainsKey(e.From) && result.ContainsKey(e.To)));
        }

        // Entry overrides sit beside the entry; global rules and unknown/dangling
        // nodes remain visible in a separate helper area. No graph fields change.
        foreach (var n in nodes.Where(n => n.S("_class") == "CNmGraphDocEntryStateOverrideConduitNode"))
            Place(n, -350, result[entry].Y);
        var remaining = nodes.Where(n => !result.ContainsKey(n)).ToList();
        double helperY = result.Max(p => p.Value.Y + GraphLayout.Height(p.Key)) + 150;
        foreach (var n in remaining) { Place(n, -350, helperY); helperY = result[n].Y + GraphLayout.Height(n) + 50; }
        return result;
    }
}
