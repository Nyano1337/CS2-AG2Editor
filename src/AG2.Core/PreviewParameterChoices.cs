namespace AG2.Core;

public sealed record PreviewIdChoices(string[] Values, bool AllowCustom);

public static class PreviewParameterChoices
{
    public static Dictionary<string, PreviewIdChoices> Collect(Kv document)
    {
        var result = new Dictionary<string, PreviewIdChoices>(StringComparer.Ordinal);
        if (document["m_pRootGraph"] is not { } root) return result;
        var undeclared = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var inferred = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var node in root.A("m_nodes"))
        {
            if (node.S("_class") != "CNmGraphDocIDControlParameterNode") continue;
            var name = node.S("m_name");
            var values = Strings(node, "m_expectedValues").Distinct(StringComparer.Ordinal).ToArray();
            if (values.Length > 0) result[name] = new(values, false);
            else if (node.S("m_ID") is { Length: > 0 } id) undeclared[id] = name;
        }
        if (undeclared.Count > 0) Visit(root);
        foreach (var (name, values) in inferred) result.TryAdd(name, new(values.ToArray(), true));
        return result;

        void Visit(Kv graph)
        {
            var sources = new Dictionary<(string Node, string Pin), string>();
            var consumers = new Dictionary<(string Node, string Pin), string[]>();
            foreach (var node in graph.A("m_nodes"))
            {
                if (node["m_pChildGraph"] is { Fields: not null } child) Visit(child);
                if (node["m_pSecondaryGraph"] is { Fields: not null } secondary) Visit(secondary);
                var id = node.S("m_ID");
                if (id.Length == 0) continue;
                var type = node.S("_class");
                var parameterId = type switch
                {
                    "CNmGraphDocIDControlParameterNode" when ReferenceEquals(graph, root) => id,
                    "CNmGraphDocIDParameterReferenceNode" => node.S("m_parameterUUID"),
                    _ => ""
                };
                if (undeclared.TryGetValue(parameterId, out var name))
                    foreach (var pin in node.A("m_outputPins"))
                        if (pin.S("m_type") == "ID" && pin.S("m_ID") is { Length: > 0 } key) sources[(id, key)] = name;
                var field = type switch
                {
                    "CNmGraphDocIDComparisonNode" => "m_values",
                    "CNmGraphDocBoneMaskSelectorNode" => "m_options",
                    _ => null
                };
                if (field == null) continue;
                foreach (var pin in node.A("m_inputPins"))
                    if (pin.S("m_type") == "ID" && pin.S("m_name") == "ID" && pin.S("m_ID") is { Length: > 0 } key)
                        consumers[(id, key)] = Strings(node, field).ToArray();
            }
            foreach (var edge in graph.A("m_connections"))
            {
                if (!sources.TryGetValue((edge.S("m_fromNodeID"), edge.S("m_outputPinID")), out var name) ||
                    !consumers.TryGetValue((edge.S("m_toNodeID"), edge.S("m_inputPinID")), out var values) || values.Length == 0) continue;
                if (!inferred.TryGetValue(name, out var options)) inferred[name] = options = new(StringComparer.Ordinal);
                options.UnionWith(values);
            }
        }
    }

    private static IEnumerable<string> Strings(Kv node, string field) =>
        node.A(field).Where(v => v.Raw.StartsWith('"')).Select(v => v.Text);

    public static string[] WithCurrent(string[] expected, string current)
    {
        var values = expected.AsEnumerable();
        if (!expected.Contains(current, StringComparer.Ordinal)) values = values.Prepend(current);
        return ["", .. values.Where(value => value.Length != 0)];
    }
}
