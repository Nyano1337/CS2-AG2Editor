using AG2.Core;

internal static class EnumFieldsTests
{
    public static void Run(Action<bool, string> assert)
    {
        var metadata = EnumFields.LoadBuiltIn();
        const string owner = "animdoclib:CNmGraphDocTimeConditionNode";
        var type = metadata.Find(owner, "m_type")!;
        var op = metadata.Find(owner, "m_operator")!;
        assert(type.Type == "animlib:CNmTimeConditionNode::ComparisonType_t", "Enum resolves across schema modules");
        assert(type.Members.Select(m => m.Name).SequenceEqual(new[] { "PercentageThroughState", "PercentageThroughSyncEvent", "ElapsedTime" }), "Time comparison types");
        assert(op.Members.Select(m => m.Name).SequenceEqual(new[] { "LessThan", "LessThanEqual", "GreaterThan", "GreaterThanEqual" }), "Time operators");
        assert(metadata.Find(owner, "m_flComparand") == null && metadata.Find("other:CNmGraphDocTimeConditionNode", "m_type") == null,
            "Only registered owner and field pairs use enum editors");
        foreach (var source in new[] { "\"ElapsedTime\"", "ElapsedTime", "2", "02", "\"FutureValue\"", "42", "\"\"" })
        {
            var value = Kv3.ParseValue(source);
            var (options, selected) = type.Choices(value);
            assert(selected.Value.Raw == source && value.Raw == source, "Opening an enum preserves original KV3 spelling");
            assert(options.Contains(selected), "Current value always remains selectable");
            var target = options.Single(o => o.Label == "PercentageThroughSyncEvent").Value;
            var expected = source.StartsWith('"') ? "\"PercentageThroughSyncEvent\"" : char.IsDigit(source[0]) ? "1" : "PercentageThroughSyncEvent";
            assert(target.Raw == expected, "Enum selection retains symbolic or numeric representation");
            assert(Kv3.ParseValue(Kv3.WriteValue(target)).Raw == target.Raw, "Selected enum round-trips");
        }
        foreach (var fields in metadata.Classes.Values)
            foreach (var field in fields.Values)
                assert(field.Members.Count > 0 && field.Members.All(m => decimal.TryParse(m.Value, out _)), "Exported enum members have valid numeric values");
    }
}
