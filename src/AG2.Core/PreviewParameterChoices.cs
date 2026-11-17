namespace AG2.Core;

public static class PreviewParameterChoices
{
    // Expected values belong to the source document; the compiled graph only retains parameter types.
    public static Dictionary<string, string[]> Collect(Kv document)
    {
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var node in document["m_pRootGraph"]?.A("m_nodes") ?? [])
        {
            if (node.S("_class") != "CNmGraphDocIDControlParameterNode") continue;
            var values = node.A("m_expectedValues")
                .Where(v => v.Fields == null && v.Items == null && v.Raw.StartsWith('"'))
                .Select(v => v.Text).Distinct(StringComparer.Ordinal).ToArray();
            if (values.Length > 0) result[node.S("m_name")] = values;
        }
        return result;
    }

    // Opening a control must not silently replace an unset or previously selected value.
    public static string[] WithCurrent(string[] expected, string current) =>
        expected.Contains(current, StringComparer.Ordinal) ? expected : [current, .. expected];
}
