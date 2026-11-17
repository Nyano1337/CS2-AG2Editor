using AG2.Core;

internal static class PropertyValueTypeTests
{
    public static void Run(Action<bool, string> assert)
    {
        foreach (var (source, expected) in new (string, string)[]
        {
            ("\"\"", "String"), ("\"true\"", "String"), ("\"1.0\"", "String"),
            ("resource:\"animations/test.vnmclip\"", "String"),
            ("true", "Bool"), ("false", "Bool"), ("null", "Null"),
            ("-2", "Int"), ("0.0", "Float"), ("1e3", "Float"), ("-inf", "Float"),
            ("{}", "Object"), ("[]", "Array[?]"), ("[1,2]", "Array[Int]"),
            ("[1,2.5]", "Array[Float]"), ("[true,false]", "Array[Bool]"),
            ("[\"a\",\"b\"]", "Array[String]"), ("[{},{}]", "Array[Object]"),
            ("[[1.0],[2.0]]", "Array[Array[Float]]"), ("[1,\"a\"]", "Array[Mixed]")
        })
        {
            var value = Kv3.ParseValue(source);
            var before = Kv3.WriteValue(value);
            assert(PropertyValueType.Describe(value) == expected, $"Friendly type for {source}");
            assert(Kv3.WriteValue(value) == before, "Type display preserves KV3");
        }
        assert(PropertyValueType.Describe(Kv.Arr([]), Kv3.ParseValue("0.0")) == "Array[Float]", "Empty array uses known element default");
        assert(PropertyValueType.Describe(Kv.Arr([]), Kv.Obj()) == "Array[Object]", "Empty object array hides schema class name");
        var layouts = PropertyLayouts.LoadBuiltIn();
        foreach (var (owner, field, source, expected) in new (string, string, string, string)[]
        {
            ("CNmGraphDocTimeConditionNode", "m_position", "[1,2]", "Vector2D"),
            ("CNmGraphDocTimeConditionNode", "m_position", "[1.0,2.5]", "Vector2D"),
            ("CNmGraphDocTimeConditionNode", "m_flComparand", "1", "Float"),
            ("CNmGraphDocAnimationPoseNode::CData", "m_variationTimeValue", "1e2", "Float"),
            ("CNmGraphDocCommentNode", "m_size", "[100,100]", "Vector2D"),
            ("CNmGraphDocCommentNode", "m_nodeColor", "[255,76,76,76]", "Array[Int]"),
            ("CNmGraphDocTargetOffsetNode", "m_rotationOffset", "[0,0,0]", "Array[Float]"),
            ("CNmGraphDocVectorControlParameterNode", "m_previewStartValue", "[0,0,0]", "Vector3D"),
            ("CnmGraphDocChainLookatNode::CData", "m_chainWeights", "[]", "Array[Float]"),
            ("CnmGraphDocChainLookatNode::CData", "m_chainWeights", "[0,1]", "Array[Float]"),
            ("CNmBlendSpace2D", "m_points", "[[0,0],[1,1]]", "Array[Vector2D]"),
            ("CNmBlendSpace2D", "m_indices", "[]", "Array[Int]"),
            ("CNmGraphDocIDControlParameterNode", "m_expectedValues", "[]", "Array[String]"),
            ("CNmGraphDocStateNode", "m_timedStateEvents", "[]", "Array[Object]"),
            ("CNmGraphDocTimeConditionNode", "m_operator", "\"LessThan\"", "Enum")
        })
        {
            var declared = layouts.Find("animdoclib:" + owner, field)?.ValueType;
            assert(declared == expected, $"Schema declaration for {owner}.{field}");
            var value = Kv3.ParseValue(source);
            var before = Kv3.WriteValue(value);
            assert(PropertyValueType.Describe(value, declaredType: declared) == expected, $"Schema wins over spelling for {owner}.{field}");
            if (value.Items is { } items)
                foreach (var item in items)
                    assert(PropertyValueType.Describe(item, declaredType: PropertyValueType.ElementType(declared)) == PropertyValueType.ElementType(expected), "Array elements retain declared type");
            assert(Kv3.WriteValue(value) == before, "Schema type display preserves numeric spelling and KV3 structure");
        }
        assert(PropertyValueType.ElementType("Array[Array[Float]]") == "Array[Float]" &&
            PropertyValueType.ElementType(PropertyValueType.ElementType("Array[Array[Float]]")) == "Float", "Nested arrays propagate component types");
        assert(PropertyValueType.Describe(Kv3.ParseValue("1"), declaredType: "") == "Int", "Unknown schema fields retain value inference");
        foreach (var dimension in new[] { 2, 3, 4 })
        {
            var type = $"Vector{dimension}D";
            assert(PropertyValueType.VectorDimensions(type) == dimension && PropertyValueType.ElementType(type) == "Float", "Vector dimension and scalar component type");
            assert(PropertyValueType.Describe(Kv.Arr([]), declaredType: $"Array[{type}]") == $"Array[{type}]", "Empty vector array preserves its element type");
        }
    }
}
