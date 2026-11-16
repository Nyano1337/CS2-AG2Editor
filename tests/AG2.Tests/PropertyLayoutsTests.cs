using AG2.Core;

internal static class PropertyLayoutsTests
{
    public static void Run(Action<bool, string> assert)
    {
        var layouts = PropertyLayouts.LoadBuiltIn();
        const string owner = "animdoclib:CNmGraphDocTimeConditionNode";
        var node = Kv3.ParseValue("""
            {z_unknown=0 m_operator="LessThan" m_type="ElapsedTime" m_position=[0,0]
             m_ID="id" m_name="alias" m_flComparand=0.0 m_floatingComment="" a_unknown=1}
            """);
        var before = Kv3.WriteValue(node);
        assert(layouts.OrderedKeys(node, owner).SequenceEqual(new[]
        {
            "m_name", "m_ID", "m_floatingComment", "m_position", "m_flComparand", "m_type", "m_operator", "z_unknown", "a_unknown"
        }), "Alias and ID stay first; inherited and own members follow offsets, not alphabetic or file order");
        assert(Kv3.WriteValue(node) == before, "Property sorting does not reorder serialized KV3");
        assert(layouts.Find(owner, "m_floatingComment")?.Offset == 32 && layouts.Find(owner, "m_type")?.Offset == 268 && layouts.Find(owner, "m_operator")?.Offset == 269,
            "Base and derived offsets match schema");
        const string pose = "animdoclib:CNmGraphDocAnimationPoseNode";
        var declared = layouts.Find(pose, "m_pDefaultVariationData")!.ObjectClass;
        var actual = layouts.ResolveClass("CNmGraphDocAnimationPoseNode::CData", declared);
        assert(actual == "animdoclib:CNmGraphDocAnimationPoseNode::CData", "Runtime class overrides declared base layout");
        assert(layouts.OrderedKeys(Kv3.ParseValue("{m_variationTimeValue=0.0 m_clip=resource:\"clip.vnmclip\"}"), actual)
            .SequenceEqual(new[] { "m_clip", "m_variationTimeValue" }), "Nested CData uses its member offsets");
        var elementClass = layouts.Find(pose, "m_overrides")!.ElementClass;
        var elementOwner = layouts.ResolveClass("", elementClass);
        assert(layouts.OrderedKeys(Kv3.ParseValue("{m_pData={} m_variationID=\"Default\"}"), elementOwner)
            .SequenceEqual(new[] { "m_variationID", "m_pData" }), "Classless array structs use declared element layout");
        assert(layouts.ResolveClass("CNmGraphVariationUserData") == "animlib:CNmGraphVariationUserData", "Referenced cross-module classes resolve");
        assert(layouts.OrderedKeys(node, "unknown:Class").SequenceEqual(new[]
        {
            "m_name", "m_ID", "z_unknown", "m_operator", "m_type", "m_position", "m_flComparand", "m_floatingComment", "a_unknown"
        }), "Unknown class retains source ordering after the two pinned fields");
        foreach (var (className, fields) in layouts.Classes)
        {
            var sample = Kv.Obj();
            foreach (var key in fields.Keys.Reverse()) sample[key] = Kv.Str("");
            var offsets = layouts.OrderedKeys(sample, className).Where(key => key is not "m_name" and not "m_ID")
                .Select(key => fields[key].Offset ?? int.MaxValue).ToArray();
            assert(offsets.SequenceEqual(offsets.Order()), "Every exported class orders ordinary members by offset");
        }
    }
}
