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
        assert(choices["action"].SequenceEqual(new[] { "idle", "walk", "run", "Run" }), "Preview preserves declared option order and case while removing duplicates");
        assert(!choices.ContainsKey("free") && !choices.ContainsKey("float") && !choices.ContainsKey("comparison"), "Only ID parameters with explicit choices get a dropdown");
        assert(choices["blank"].SequenceEqual(new[] { "" }), "An explicitly declared empty ID remains a choice");
        assert(PreviewParameterChoices.WithCurrent(choices["action"], "").First() == "", "Opening a dropdown preserves the unset runtime value");
        assert(PreviewParameterChoices.WithCurrent(choices["action"], "old_action").First() == "old_action", "Reload preserves a value removed from the new declaration");
        assert(PreviewParameterChoices.WithCurrent(choices["action"], "walk").Length == 4, "An existing selection is not duplicated");
        assert(Kv3.WriteValue(document) == before, "Preview choices do not mutate source KV3");
        assert(PreviewParameterChoices.Collect(Kv.Obj()).Count == 0, "Missing graph metadata yields free input");
    }
}
