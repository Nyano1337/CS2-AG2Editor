namespace AG2.Core;

// Field names and defaults match the decompiled chicken document, not an invented graph format.
public static class NodeTemplates
{
    public static IEnumerable<Kv> Basic()
    {
        foreach (var type in new[] { "Bool", "Float", "ID", "Vector" })
        {
            var n = Base("CNmGraphDoc" + type + "ControlParameterNode", "New" + type);
            n["m_outputPins"] = Kv.Arr([Pin("Value", type, true)]);
            n["m_groupName"] = Kv.Str(""); n["m_dictionaryParameterBinding"] = Kv.Str(Guid.Empty.ToString());
            if (type == "Bool") n["m_previewStartValue"] = new() { Raw = "false" };
            if (type == "ID") { n["m_previewStartValue"] = Kv.Str(""); n["m_expectedValues"] = Kv.Arr([]); }
            if (type == "Float") { n["m_previewStartValue"] = new() { Raw = "0.0" }; n["m_previewMin"] = new() { Raw = "0.0" }; n["m_previewMax"] = new() { Raw = "1.0" }; }
            yield return n;
        }
        var result = Base("CNmGraphDocPoseResultNode", "Result"); result["m_inputPins"] = Kv.Arr([Pin("Out", "Pose", false)]); result["m_resultType"] = Kv.Str("Pose"); yield return result;
    }
    private static Kv Base(string cls, string name)
    {
        var n = Kv.Obj(); n["_class"] = Kv.Str(cls); n["m_ID"] = Kv.Str(Graph.Id()); n["m_name"] = Kv.Str(name); n["m_floatingComment"] = Kv.Str(""); Graph.Position(n, 0, 0); n["m_inputPins"] = Kv.Arr([]); n["m_outputPins"] = Kv.Arr([]); return n;
    }
    private static Kv Pin(string name, string type, bool multiple)
    {
        var p = Kv.Obj(); p["m_ID"] = Kv.Str(Graph.Id()); p["m_name"] = Kv.Str(name); p["m_type"] = Kv.Str(type); p["m_bIsDynamicPin"] = new() { Raw = "false" }; p["m_bAllowMultipleOutConnections"] = new() { Raw = multiple ? "true" : "false" }; return p;
    }
}
