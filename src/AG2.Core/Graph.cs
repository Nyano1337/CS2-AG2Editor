using System.Globalization;

namespace AG2.Core;

public sealed record GraphRef(string Path, Kv Data)
{
    public string Label { get; init; } = Path;
    public GraphRef? Parent { get; init; }
    public Kv? OwnerNode { get; init; }
}

public static class Graph
{
    public static string Id() => Guid.NewGuid().ToString();
    public static string TypeLabel(string className)
    {
        var name = className.StartsWith("CNmGraphDoc", StringComparison.OrdinalIgnoreCase) ? className[11..] : className;
        return name.EndsWith("Node", StringComparison.Ordinal) ? name[..^4] : name;
    }
    public static string Label(Kv n) => string.IsNullOrWhiteSpace(n.S("m_name")) ? TypeLabel(n.S("_class")) : n.S("m_name");
    public static List<GraphRef> All(Kv root)
    {
        var list = new List<GraphRef>();
        void Visit(Kv value, string path, string label, GraphRef? parent, Kv? owner)
        {
            if (value["m_nodes"]?.Items != null)
            {
                parent = new(path, value) { Label = label, Parent = parent, OwnerNode = owner };
                list.Add(parent);
            }
            if (value.Fields != null) foreach (var pair in value.Fields)
            {
                if (pair.Key == "m_nodes")
                {
                    foreach (var node in pair.Value.Items ?? [])
                    {
                        var name = Label(node);
                        Visit(node, path + " / " + name, name, parent, node);
                    }
                }
                else if (pair.Value.Fields != null)
                {
                    var suffix = pair.Key == "m_pSecondaryGraph" ? " [secondary]" : "";
                    Visit(pair.Value, path + suffix, label + suffix, parent, owner);
                }
                else foreach (var n in pair.Value.Items ?? []) Visit(n, path, label, parent, owner);
            }
        }
        Visit(root, "Root", "Root", null, null);
        return list;
    }
    public static double Coord(Kv n, int i) => n.A("m_position").Count > i && double.TryParse(n.A("m_position")[i].Raw, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : 0;
    public static void Position(Kv n, double x, double y) => n["m_position"] = Kv.Arr(new[] { x, y }.Select(v => new Kv { Raw = v.ToString("0.###", CultureInfo.InvariantCulture) }));
    public static Kv Duplicate(Kv node)
    {
        var clone = node.Clone();
        var ids = clone.Walk().Where(v => Guid.TryParse(v.S("m_ID"), out var g) && g != Guid.Empty).Select(v => v.S("m_ID")).Distinct().ToDictionary(v => v, _ => Id());
        foreach (var v in clone.Walk()) if (v.Fields == null && v.Items == null && ids.TryGetValue(v.Text, out var id)) v.Raw = Kv.Str(id).Raw;
        Position(clone, Coord(node, 0) + 60, Coord(node, 1) + 60); return clone;
    }
    public static void Connect(Kv graph, Kv from, Kv output, Kv to, Kv input)
    {
        if (from == to) throw new InvalidOperationException("不能连接到同一节点。");
        if (output.S("m_type") != input.S("m_type")) throw new InvalidOperationException("引脚类型不匹配。");
        if (!graph.A("m_nodes").Contains(from) || !graph.A("m_nodes").Contains(to)) throw new InvalidOperationException("节点不属于当前图。");
        var connections = graph.A("m_connections");
        var seen = new HashSet<string>();
        bool Reaches(string id) => id == from.S("m_ID") || seen.Add(id) && connections.Where(c => c.S("m_fromNodeID") == id).Any(c => Reaches(c.S("m_toNodeID")));
        if (Reaches(to.S("m_ID"))) throw new InvalidOperationException("数据流连接不能形成环。");
        if (graph["m_connections"]?.Items == null) graph["m_connections"] = Kv.Arr([]);
        connections = graph.A("m_connections");
        connections.RemoveAll(c => c.S("m_inputPinID") == input.S("m_ID") || (output.S("m_bAllowMultipleOutConnections") == "false" && c.S("m_outputPinID") == output.S("m_ID")));
        var edge = Kv.Obj(); edge["m_ID"] = Kv.Str(Id()); edge["m_fromNodeID"] = Kv.Str(from.S("m_ID")); edge["m_toNodeID"] = Kv.Str(to.S("m_ID")); edge["m_outputPinID"] = Kv.Str(output.S("m_ID")); edge["m_inputPinID"] = Kv.Str(input.S("m_ID")); connections.Add(edge);
    }
    public static List<string> Validate(Kv root)
    {
        var errors = new List<string>();
        foreach (var duplicate in root.Walk().Where(v => Guid.TryParse(v.S("m_ID"), out var g) && g != Guid.Empty).GroupBy(v => v.S("m_ID")).Where(g => g.Count() > 1)) errors.Add("Duplicate ID: " + duplicate.Key);
        foreach (var graph in All(root))
        {
            var nodes = graph.Data.A("m_nodes");
            foreach (var c in graph.Data.A("m_connections"))
            {
                var a = nodes.FirstOrDefault(n => n.S("m_ID") == c.S("m_fromNodeID")); var b = nodes.FirstOrDefault(n => n.S("m_ID") == c.S("m_toNodeID"));
                var op = a?.A("m_outputPins").FirstOrDefault(p => p.S("m_ID") == c.S("m_outputPinID")); var ip = b?.A("m_inputPins").FirstOrDefault(p => p.S("m_ID") == c.S("m_inputPinID"));
                if (a == null || b == null || op == null || ip == null) errors.Add(graph.Path + ": dangling connection " + c.S("m_ID"));
                else if (op.S("m_type") != ip.S("m_type")) errors.Add(graph.Path + ": pin type mismatch");
            }
        }
        return errors;
    }
}
