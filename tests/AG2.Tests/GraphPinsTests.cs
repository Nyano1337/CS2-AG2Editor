using AG2.Core;

internal static class GraphPinsTests
{
    public static void Run(Action<bool, string> assert)
    {
        Kv Node(string type = "CNmGraphDocTimeConditionNode")
        {
            var node = Kv.Obj(); node["_class"] = Kv.Str(type); node["m_ID"] = Kv.Str(Graph.Id());
            return node;
        }
        var a = Node(); var b = Node(); var c = Node();
        var state = Node("CNmGraphDocStateNode");
        var graph = Kv.Obj(); graph["m_nodes"] = Kv.Arr([a, b, c, state]);
        assert(GraphPins.IsFlowNode(a) && GraphPins.IsFlowNode(Node("CNmGraphDocStateMachineNode")) &&
            GraphPins.IsFlowNode(Node("CNmGraphDocTransitionNode")), "Pins use actual FlowNode inheritance");
        assert(!GraphPins.IsFlowNode(state) && !GraphPins.IsFlowNode(Node("CNmGraphDocTransitionConduitNode")), "State-machine graph nodes are not FlowNodes");
        var before = Kv3.WriteValue(graph);
        foreach (var (node, type) in new[] { (state, "Bool"), (Node(), "Bool"), (a, "Invalid") })
        {
            bool rejected = false;
            try { GraphPins.Add(graph, node, false, type); } catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { rejected = true; }
            assert(rejected && Kv3.WriteValue(graph) == before, "Invalid pin insertion does not mutate the graph");
        }
        var output = GraphPins.Add(graph, a, true, "Bool");
        var secondOutput = GraphPins.Add(graph, a, true, "Bool");
        var input = GraphPins.Add(graph, b, false, "Bool");
        var secondInput = GraphPins.Add(graph, b, false, "Bool");
        var otherInput = GraphPins.Add(graph, c, false, "Bool");
        assert(output.S("m_name") == "Output 1" && secondOutput.S("m_name") == "Output 2" && input.S("m_name") == "Input 1", "New pins have unique directional names");
        assert(Guid.TryParse(output.S("m_ID"), out _) && output.S("m_ID") != secondOutput.S("m_ID"), "New pins receive unique UUIDs");
        assert(output.S("m_type") == "Bool" && output.S("m_bIsDynamicPin") == "true" && output.S("m_bAllowMultipleOutConnections") == "false", "New dynamic pins retain schema defaults");
        output["m_bAllowMultipleOutConnections"] = new() { Raw = "true" };
        Graph.Connect(graph, a, output, b, input);
        Graph.Connect(graph, a, output, c, otherInput);
        Graph.Connect(graph, a, secondOutput, b, secondInput);
        var connected = Kv3.WriteValue(graph);
        var originalPinId = output.S("m_ID");
        var originalPinName = output.S("m_name");
        assert(!GraphPins.SetType(graph, a, output, true, "Bool") && Kv3.WriteValue(graph) == connected, "Setting the current type is a no-op");
        assert(!GraphPins.SetType(graph, a, output, false, "Float") && Kv3.WriteValue(graph) == connected, "Changing type with wrong direction is rejected");
        bool invalidType = false;
        try { GraphPins.SetType(graph, a, output, true, "Invalid"); } catch (ArgumentException) { invalidType = true; }
        assert(invalidType && Kv3.WriteValue(graph) == connected, "Invalid type cannot mutate pins or connections");
        assert(GraphPins.SetType(graph, a, output, true, "Float") && graph.A("m_connections").Count == 1, "Output type change removes incompatible fan-out edges");
        assert(output.S("m_ID") == originalPinId && output.S("m_name") == originalPinName && output.S("m_bAllowMultipleOutConnections") == "true", "Type change preserves pin identity, name and flags");
        assert(Graph.Validate(graph).Count == 0, "Type change leaves a structurally valid graph");
        GraphPins.SetType(graph, a, output, true, "Bool");
        Graph.Connect(graph, a, output, b, input);
        Graph.Connect(graph, a, output, c, otherInput);
        assert(GraphPins.SetType(graph, b, input, false, "Float") && graph.A("m_connections").Count == 2, "Input type change removes only its incompatible incoming edge");
        // Keep an imported mismatched edge when changing the pin makes it compatible.
        input["m_type"] = Kv.Str("Bool");
        Graph.Connect(graph, a, output, b, input);
        input["m_type"] = Kv.Str("Float");
        GraphPins.SetType(graph, a, output, true, "Float");
        assert(graph.A("m_connections").Count == 2 && graph.A("m_connections").Any(e => e.S("m_inputPinID") == input.S("m_ID")), "Type change preserves attached edges compatible with the new type");
        GraphPins.SetType(graph, a, output, true, "Bool");
        GraphPins.SetType(graph, b, input, false, "Bool");
        Graph.Connect(graph, a, output, b, input);
        Graph.Connect(graph, a, output, c, otherInput);
        connected = Kv3.WriteValue(graph);
        assert(!GraphPins.Remove(graph, a, output, false) && Kv3.WriteValue(graph) == connected, "Wrong pin direction cannot delete anything");
        assert(GraphPins.Remove(graph, a, output, true) && graph.A("m_connections").Count == 1, "Deleting output removes every fan-out edge");
        assert(graph.A("m_connections")[0].S("m_outputPinID") == secondOutput.S("m_ID"), "Unrelated edges survive deletion");
        assert(GraphPins.Remove(graph, b, secondInput, false) && graph.A("m_connections").Count == 0, "Deleting input removes its incoming edge");
        assert(!GraphPins.Remove(graph, b, secondInput, false), "Repeated deletion is a no-op");
        assert(Graph.Validate(graph).Count == 0 && Graph.Validate(Kv3.ParseValue(connected)).Count == 0, "Before and after snapshots have valid endpoints");
        var saved = Kv3.WriteValue(graph);
        assert(Kv3.WriteValue(Kv3.ParseValue(saved)) == saved, "Edited pins round-trip through KV3");
        var compact = Node("CNmGraphDocIDComparisonNode"); graph.A("m_nodes").Add(compact);
        GraphPins.Add(graph, compact, false, "ID"); GraphPins.Add(graph, compact, true, "Bool");
        assert(GraphLayout.IsCompact(compact), "Single-input comparison remains compact");
        var extra = GraphPins.Add(graph, compact, false, "ID");
        assert(!GraphLayout.IsCompact(compact) && GraphLayout.Height(compact) > 56, "Adding a pin expands compact node geometry");
        GraphPins.Remove(graph, compact, extra, false);
        assert(GraphLayout.IsCompact(compact), "Removing extra pin restores compact geometry");
    }
}
