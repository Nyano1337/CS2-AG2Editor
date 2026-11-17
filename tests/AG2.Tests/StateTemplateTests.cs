using AG2.Core;

internal static class StateTemplateTests
{
    public static void Run(Action<bool, string> assert)
    {
        var state = Kv3.ParseValue("{_class=\"CNmGraphDocStateNode\" m_cloneStateVersion=\"\" m_cloneSourceStateID=\"00000000-0000-0000-0000-000000000000\"}");
        assert(GraphCompatibility.Repair(state) == 1 && state.S("m_cloneStateVersion") == Guid.Empty.ToString(), "Empty state version becomes a zero UUID accepted by resourcecompiler");
        assert(GraphCompatibility.Repair(state) == 0, "State version repair is idempotent");
        state["m_cloneStateVersion"] = Kv.Str(Graph.Id());
        var before = Kv3.WriteValue(state);
        assert(GraphCompatibility.Repair(state) == 0 && Kv3.WriteValue(state) == before, "Existing clone version is preserved");
        var other = Kv3.ParseValue("{_class=\"Other\" m_cloneStateVersion=\"\"}");
        assert(GraphCompatibility.Repair(other) == 0 && other.S("m_cloneStateVersion") == "", "UUID repair is scoped to StateNode");
        state["m_cloneStateVersion"] = Kv.Str("");
        var conflict = Kv.Arr([state, Kv3.ParseValue("{_class=\"CnmGraphDocChainLookatNode::CData\" m_chainEndBoneName=\"a\" m_endEffectorBoneName=\"b\"}")]);
        before = Kv3.WriteValue(conflict);
        try { GraphCompatibility.Repair(conflict); assert(false, "Expected conflicting alias rejection"); }
        catch (InvalidOperationException) { assert(Kv3.WriteValue(conflict) == before, "Alias conflict does not partially repair UUIDs"); }
        var catalog = NodeCatalog.LoadBuiltIn();
        foreach (var cls in new[] { "CNmGraphDocStateNode", "CNmGraphDocStateMachineNode" })
        {
            var entry = catalog.Entries.Single(e => e.ClassName == cls && e.Origin == "Schema defaults");
            foreach (var root in new[] { Kv3.ParseValue(entry.Template), NodeCatalog.Create(entry), NodeCatalog.Create(entry) })
            {
                var states = root.Walk().Where(n => n.S("_class") == "CNmGraphDocStateNode").ToList();
                assert(states.Count > 0 && states.All(n => n.S("m_cloneStateVersion") == Guid.Empty.ToString()), "State and nested StateMachine templates use valid zero clone versions");
                foreach (var s in states)
                {
                    var graph = s["m_pChildGraph"]!;
                    var pose = graph.A("m_nodes").Single(n => n.S("_class") == "CNmGraphDocReferencePoseNode");
                    var result = graph.A("m_nodes").Single(n => n.S("_class") == "CNmGraphDocPoseResultNode");
                    var connection = graph.A("m_connections").Single();
                    assert(connection.S("m_fromNodeID") == pose.S("m_ID") && connection.S("m_toNodeID") == result.S("m_ID") &&
                        connection.S("m_outputPinID") == pose.A("m_outputPins")[0].S("m_ID") &&
                        connection.S("m_inputPinID") == result.A("m_inputPins")[0].S("m_ID"), "Default state has a connected reference pose, including remapped instance IDs");
                    assert(Graph.Coord(pose, 0) + GraphLayout.NodeWidth < Graph.Coord(result, 0), "Default reference pose is left of the result without overlap");
                }
            }
        }
        var prepared = catalog.Entries.Select(e => e.Template).ToArray();
        catalog.PrepareStateTemplates();
        assert(prepared.SequenceEqual(catalog.Entries.Select(e => e.Template)), "Preparing state defaults is idempotent and preserves existing graphs");
        var legacyEntry = new CatalogEntry { ClassName = "CNmGraphDocStateNode", Template = Kv3.WriteValue(state) };
        assert(NodeCatalog.Create(legacyEntry).S("m_cloneStateVersion") == Guid.Empty.ToString(), "Instantiation also repairs older catalogs");
    }
}
