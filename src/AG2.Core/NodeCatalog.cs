using System.Reflection;
using System.Text.Json;

namespace AG2.Core;

public sealed class CatalogEntry
{
    public string ClassName { get; set; } = "";
    public string Variant { get; set; } = "";
    public string Category { get; set; } = "";
    public string Origin { get; set; } = "";
    public string TemplateSource { get; set; } = "";
    public string Template { get; set; } = "";
    public string[] Sources { get; set; } = [];
    public string[] GraphKinds { get; set; } = [];
    public string[] RuntimeSymbols { get; set; } = [];
    public string Notes { get; set; } = "";
    public int Occurrences { get; set; }
    public string Label => ClassName.Replace("CNmGraphDoc", "") + (Variant.Length == 0 ? "" : " · " + Variant);
    public bool Creatable => Template.Length > 0;
}

public sealed class NodeCatalog
{
    public string SchemaRevision { get; set; } = "";
    public string BinaryMd5 { get; set; } = "";
    public int GraphFiles { get; set; }
    public List<CatalogEntry> Entries { get; set; } = [];
    public string[] RuntimeOnly { get; set; } = [];
    public static NodeCatalog LoadBuiltIn()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AG2.Core.node-catalog.json");
        return stream == null ? new() : JsonSerializer.Deserialize<NodeCatalog>(stream) ?? new();
    }
    public static string CategoryFor(string name)
    {
        var n = name.Replace("CNmGraphDoc", "");
        if (n.Contains("Parameter")) return "参数 / Parameters";
        if (n.Contains("Transition") || n.Contains("State") || n.Contains("Entry")) return "状态机 / State machine";
        if (n.Contains("Event") || n.Contains("Sync")) return "事件 / Events";
        if (n.Contains("BoneMask")) return "骨骼遮罩 / Bone mask";
        if (n.Contains("IK") || n.Contains("Warp") || n.Contains("Bone") || n.Contains("Lookat") || n.Contains("RootMotion")) return "骨骼与运动 / Motion";
        if (n.Contains("Float")) return "浮点运算 / Float";
        if (n.Contains("Vector")) return "向量 / Vector";
        if (n.Contains("Target")) return "目标 / Target";
        if (n.Contains("ID")) return "标识符 / ID";
        if (n.Contains("Bool") || n is "AndNode" or "OrNode" or "NotNode") return "逻辑 / Logic";
        if (n.Contains("Clip") || n.Contains("Pose") || n.Contains("Blend") || n.Contains("Layer") || n.Contains("Scale")) return "动画与混合 / Animation";
        return "图与其他 / Graph";
    }
    public static Kv Create(CatalogEntry entry)
    {
        if (!entry.Creatable) throw new InvalidOperationException("此类型仅有类型证据，尚无可用默认值。");
        var copy = Graph.Duplicate(Kv3.ParseValue(entry.Template));
        GraphCompatibility.Repair(copy);
        foreach (var obj in copy.Walk().Where(v => v.Fields != null && v["m_ID"] != null))
        {
            // Defaults contain empty IDs, including child graphs and pins. Do not touch semantic variation IDs.
            if (obj.S("m_ID").Length == 0 && (obj.S("_class").StartsWith("CNmGraphDoc") || obj["m_bIsDynamicPin"] != null || obj["m_fromNodeID"] != null)) obj["m_ID"] = Kv.Str(Graph.Id());
        }
        foreach (var graph in Graph.All(copy).Where(g => g.Data.S("m_graphType") == "StateMachine"))
        {
            var states = graph.Data.A("m_nodes").Where(n => n.S("_class") == "CNmGraphDocStateNode").ToList();
            if (states.Count != 1) continue;
            var id = states[0].S("m_ID"); if (graph.Data.S("m_entryStateID").Length == 0) graph.Data["m_entryStateID"] = Kv.Str(id);
            foreach (var conduit in graph.Data.A("m_nodes").Where(n => n.S("_class") is "CNmGraphDocEntryStateOverrideConduitNode" or "CNmGraphDocGlobalTransitionConduitNode"))
                foreach (var n in conduit.Walk().Where(n => n.Fields != null && n["m_stateID"] != null && n.S("m_stateID").Length == 0)) n["m_stateID"] = Kv.Str(id);
        }
        if (string.IsNullOrWhiteSpace(copy.S("m_name"))) copy["m_name"] = Kv.Str(entry.ClassName.Replace("CNmGraphDoc", "").Replace("Node", ""));
        return copy;
    }
    public static bool CanInsert(CatalogEntry entry, Kv graph)
    {
        if (!entry.Creatable) return false;
        var kind = graph.S("m_graphType");
        if (entry.GraphKinds.Length > 0) return entry.GraphKinds.Contains(kind);
        var template = Kv3.ParseValue(entry.Template);
        if (template.A("m_inputPins").Concat(template.A("m_outputPins")).Any(p => p.S("m_type") == "Pose")) return kind == "BlendTree";
        return graph.S("_class") == "CNmGraphDocFlowGraph";
    }
}
