using AG2.Core;

internal static class PreviewParameterChoicesTests
{
    public static void Run(Action<bool, string> assert)
    {
        var document = Kv3.ParseValue("""
            { m_pRootGraph={ m_nodes=[
                {_class="CNmGraphDocIDControlParameterNode" m_name="action" m_expectedValues=["idle","walk","run","walk","Run"]},
                {_class="CNmGraphDocIDControlParameterNode" m_name="free" m_expectedValues=[]},
                {_class="CNmGraphDocIDControlParameterNode" m_name="blank" m_expectedValues=[""]},
                {_class="CNmGraphDocFloatControlParameterNode" m_name="float" m_expectedValues=["1"]},
                {_class="CNmGraphDocIDComparisonNode" m_name="comparison" m_values=["guess"]},
                {m_pChildGraph={m_nodes=[{_class="CNmGraphDocIDControlParameterNode" m_name="action" m_expectedValues=["nested"]}]}},
            ] } }
            """);
        var before = Kv3.WriteValue(document);
        var choices = PreviewParameterChoices.Collect(document);
        assert(choices["action"].Values.SequenceEqual(new[] { "idle", "walk", "run", "Run" }), "Preview preserves declared option order and case while removing duplicates");
        assert(!choices.ContainsKey("free") && !choices.ContainsKey("float") && !choices.ContainsKey("comparison"), "Unconnected comparisons do not supply parameter choices");
        assert(choices["blank"].Values.SequenceEqual(new[] { "" }), "An explicitly declared empty ID remains a choice");
        assert(PreviewParameterChoices.WithCurrent(choices["action"].Values, "").First() == "", "Opening a dropdown preserves the unset runtime value");
        assert(PreviewParameterChoices.WithCurrent(choices["action"].Values, "old_action").SequenceEqual(new[] { "", "old_action", "idle", "walk", "run", "Run" }), "Reload keeps both the clear option and an unlisted runtime value");
        assert(PreviewParameterChoices.WithCurrent(choices["action"].Values, "walk").SequenceEqual(new[] { "", "idle", "walk", "run", "Run" }), "A nonempty selection still has a clear option without reordering the declared choices");
        assert(PreviewParameterChoices.WithCurrent(["walk", "", "run"], "").SequenceEqual(new[] { "", "walk", "run" }), "An explicitly declared empty ID appears only once and first");
        assert(Kv3.WriteValue(document) == before, "Preview choices do not mutate source KV3");
        var nested = Kv3.ParseValue("""
            { m_pRootGraph={m_nodes=[
                {_class="CNmGraphDocIDControlParameterNode" m_name="weapon" m_ID="p"},
                {_class="CNmGraphDocIDControlParameterNode" m_name="other" m_ID="q"},
                {m_pChildGraph={m_nodes=[{m_pSecondaryGraph={m_nodes=[
                    {_class="CNmGraphDocIDParameterReferenceNode" m_parameterUUID="p" m_name="stale" m_ID="r" m_outputPins=[{m_type="ID" m_ID="out"}]},
                    {_class="CNmGraphDocIDComparisonNode" m_ID="c" m_inputPins=[{m_ID="in" m_type="ID" m_name="ID"}] m_values=["b","a","b"]},
                    {_class="CNmGraphDocBoneMaskSelectorNode" m_ID="s" m_inputPins=[{m_ID="in" m_type="ID" m_name="ID"}] m_options=["c"]},
                    {_class="CNmGraphDocIDComparisonNode" m_ID="wrong" m_inputPins=[{m_ID="in" m_type="ID" m_name="ID"}] m_values=["unrelated"]},
                ] m_connections=[
                    {m_fromNodeID="r" m_outputPinID="out" m_toNodeID="c" m_inputPinID="in"},
                    {m_fromNodeID="r" m_outputPinID="out" m_toNodeID="s" m_inputPinID="in"},
                    {m_fromNodeID="r" m_outputPinID="out" m_toNodeID="wrong" m_inputPinID="missing"},
                ]}}]}}
            ]} }
            """);
        var observed = PreviewParameterChoices.Collect(nested);
        assert(observed.Count == 1 && observed["weapon"].AllowCustom && observed["weapon"].Values.SequenceEqual(new[] { "a", "b", "c" }), "Attribute nested comparisons and selector options by parameter UUID and connected pins");
        nested["m_pRootGraph"]!.A("m_nodes")[0]["m_expectedValues"] = Kv.Arr([Kv.Str("declared")]);
        var declared = PreviewParameterChoices.Collect(nested)["weapon"];
        assert(!declared.AllowCustom && declared.Values.SequenceEqual(new[] { "declared" }), "Explicit choices retain priority over observed values");
        assert(PreviewParameterChoices.Collect(Kv.Obj()).Count == 0, "Missing graph metadata yields free input");
    }
}
