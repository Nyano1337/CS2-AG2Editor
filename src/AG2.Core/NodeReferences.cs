namespace AG2.Core;

public sealed record NodeReference(GraphRef? Graph, Kv? Node, Kv? Connection, string FieldPath)
{
    public override string ToString()
    {
        var owner = Node != null ? AG2.Core.Graph.Label(Node) : Connection != null ? "连线" : Graph != null ? "图" : "文档";
        return $"{owner}   ·   {FieldPath}   ·   {Graph?.Path ?? "文档"}";
    }
}

public static class NodeReferences
{
    public static List<NodeReference> Find(Kv document, Kv target)
    {
        var id = target.S("m_ID");
        var hits = new List<NodeReference>();
        if (string.IsNullOrWhiteSpace(id) || Guid.TryParse(id, out var guid) && guid == Guid.Empty) return hits;
        var graphs = Graph.All(document).ToDictionary(g => g.Data);
        Visit(document, null, null, null, "");
        return hits;

        void Visit(Kv value, GraphRef? graph, Kv? node, Kv? connection, string path)
        {
            if (value.Fields != null)
            {
                if (graphs.TryGetValue(value, out var nested))
                    (graph, node, connection, path) = (nested, null, null, "");
                foreach (var (key, member) in value.Fields)
                {
                    if (value == target && key == "m_ID") continue;
                    if (graph?.Data == value && member.Items is { } items && key is "m_nodes" or "m_connections")
                    {
                        for (int i = 0; i < items.Count; i++)
                            if (key == "m_nodes") Visit(items[i], graph, items[i], null, "");
                            else Visit(items[i], graph, null, items[i], $"m_connections[{i}]");
                    }
                    else Visit(member, graph, node, connection, path.Length == 0 ? key : path + "." + key);
                }
            }
            else if (value.Items is { } array)
            {
                for (int i = 0; i < array.Count; i++) Visit(array[i], graph, node, connection, $"{path}[{i}]");
            }
            else if (value.Raw.StartsWith('"') && value.Text.Equals(id, StringComparison.OrdinalIgnoreCase))
                hits.Add(new(graph, node, connection, path));
        }
    }
}
