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
    }
}
