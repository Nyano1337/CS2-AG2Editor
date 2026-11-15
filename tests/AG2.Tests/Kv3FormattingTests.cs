using AG2.Core;

internal static class Kv3FormattingTests
{
    public static void Run(Action<bool, string> assert)
    {
        var value = Kv3.ParseValue("""
            { model={name="coach"} nodes=[{id=1},{}] strings=["a",resource:"b.vnmclip"]
              vector=[-16.0,16.0,72.0] empty=[] many=[0,1,2,3,4,5] nested=[[1,2],["a"]] }
            """);
        var expected = string.Join("\n", new[]
        {
            "{", "\tmodel =", "\t{", "\t\tname = \"coach\"", "\t}",
            "\tnodes =", "\t[", "\t\t{", "\t\t\tid = 1", "\t\t},", "\t\t{", "\t\t},", "\t]",
            "\tstrings =", "\t[", "\t\t\"a\",", "\t\tresource:\"b.vnmclip\",", "\t]",
            "\tvector = [ -16.0, 16.0, 72.0 ]", "\tempty = [  ]",
            "\tmany =", "\t[", "\t\t0, 1, 2, 3,", "\t\t4, 5,", "\t]",
            "\tnested =", "\t[", "\t\t[ 1, 2 ],", "\t\t[", "\t\t\t\"a\",", "\t\t],", "\t]", "}"
        });
        var written = Kv3.WriteValue(value);
        assert(written == expected, "KV3 uses tab indentation, separate container brackets and Source2Viewer array layout");
        assert(Kv3.WriteValue(Kv3.ParseValue(written)) == written, "Formatting is stable across parsing");
        assert(Kv3.WriteValue(Kv3.ParseValue("[true,false,null,1e-9]")) == "[ true, false, null, 1e-9 ]",
            "Short simple arrays preserve scalar spelling");
        var document = new Kv3 { Root = value };
        assert(document.ToString() == Kv3.DefaultHeader + "\n" + expected + "\n", "Document serialization uses the same formatter");
        var originalLeaves = value.Walk().Where(v => v.Fields == null && v.Items == null).Select(v => v.Raw);
        var parsedLeaves = Kv3.ParseValue(written).Walk().Where(v => v.Fields == null && v.Items == null).Select(v => v.Raw);
        assert(originalLeaves.SequenceEqual(parsedLeaves), "Formatting preserves all scalar values and resource flags");
    }
}
