using System.Text.Json;

namespace AG2.Core;

public static class GraphPins
{
    private sealed class Metadata
    {
        public string[] FlowNodeClasses { get; set; } = [];
        public string[] Types { get; set; } = [];
        public JsonElement DefaultPin { get; set; }
    }
    private static readonly Metadata Data = Load();
    private static readonly HashSet<string> FlowClasses = new(Data.FlowNodeClasses, StringComparer.Ordinal);
    public static IReadOnlyList<string> Types { get; } = Array.AsReadOnly(Data.Types.Where(type => type != "Unknown").ToArray());
    private static Metadata Load()
    {
        using var stream = typeof(GraphPins).Assembly.GetManifestResourceStream("AG2.Core.pin-metadata.json")
            ?? throw new InvalidOperationException("Missing pin metadata.");
        return JsonSerializer.Deserialize<Metadata>(stream)!;
    }
    public static bool IsFlowNode(Kv node) => FlowClasses.Contains(node.S("_class"));
    public static string ArrayKey(bool output) => output ? "m_outputPins" : "m_inputPins";

    public static Kv Add(Kv graph, Kv node, bool output, string type)
    {
        if (!graph.A("m_nodes").Contains(node) || !IsFlowNode(node))
            throw new InvalidOperationException("只能为当前图中的 FlowNode 添加引脚。");
        if (!Types.Contains(type)) throw new ArgumentException("未知引脚类型。", nameof(type));
        var key = ArrayKey(output);
        if (node[key] != null && node[key]!.Items == null) throw new InvalidOperationException("引脚字段不是数组。");
        var pin = Kv.Obj();
        foreach (var field in Data.DefaultPin.EnumerateObject())
            pin[field.Name] = field.Value.ValueKind == JsonValueKind.String ? Kv.Str(field.Value.GetString()!) : Kv3.ParseValue(field.Value.GetRawText());
        pin["m_ID"] = Kv.Str(Graph.Id());
        pin["m_type"] = Kv.Str(type);
        pin["m_bIsDynamicPin"] = new() { Raw = "true" };
        var prefix = output ? "Output" : "Input";
        int index = 1;
        while (node.A(key).Any(existing => existing.S("m_name") == $"{prefix} {index}")) index++;
        pin["m_name"] = Kv.Str($"{prefix} {index}");
        node[key] ??= Kv.Arr([]);
        node.A(key).Add(pin);
        return pin;
    }

    public static bool SetType(Kv graph, Kv node, Kv pin, bool output, string type)
    {
        if (!Types.Contains(type)) throw new ArgumentException("未知引脚类型。", nameof(type));
        if (!graph.A("m_nodes").Contains(node) || !node.A(ArrayKey(output)).Contains(pin) || pin.S("m_type") == type) return false;
        var id = pin.S("m_ID");
        var nodes = graph.A("m_nodes").GroupBy(n => n.S("m_ID")).ToDictionary(g => g.Key, g => g.First());
        pin["m_type"] = Kv.Str(type);
        graph.A("m_connections").RemoveAll(edge =>
        {
            bool attached = output
                ? edge.S("m_fromNodeID") == node.S("m_ID") && edge.S("m_outputPinID") == id
                : edge.S("m_toNodeID") == node.S("m_ID") && edge.S("m_inputPinID") == id;
            if (!attached) return false;
            nodes.TryGetValue(edge.S(output ? "m_toNodeID" : "m_fromNodeID"), out var otherNode);
            var otherPin = otherNode?.A(ArrayKey(!output)).FirstOrDefault(p => p.S("m_ID") == edge.S(output ? "m_inputPinID" : "m_outputPinID"));
            return otherPin?.S("m_type") != type;
        });
        return true;
    }

    public static bool Remove(Kv graph, Kv node, Kv pin, bool output)
    {
        if (!graph.A("m_nodes").Contains(node) || !node.A(ArrayKey(output)).Remove(pin)) return false;
        var id = pin.S("m_ID");
        graph.A("m_connections").RemoveAll(edge => output
            ? edge.S("m_fromNodeID") == node.S("m_ID") && edge.S("m_outputPinID") == id
            : edge.S("m_toNodeID") == node.S("m_ID") && edge.S("m_inputPinID") == id);
        return true;
    }
}
