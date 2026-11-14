using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AG2.Core;

// Raw scalar spelling is retained: resource annotations, enum tokens and numeric precision.
public sealed class Kv
{
    public Dictionary<string, Kv>? Fields { get; set; }
    public List<Kv>? Items { get; set; }
    public string Raw { get; set; } = "null";
    public Kv? this[string key] { get => Fields?.GetValueOrDefault(key); set { Fields ??= []; Fields[key] = value ?? new(); } }
    public string Text => Raw.StartsWith('"') ? JsonSerializer.Deserialize<string>(Raw) ?? "" : Raw;
    public string S(string key) => this[key]?.Text ?? "";
    public List<Kv> A(string key) => this[key]?.Items ?? [];
    public static Kv Str(string text) => new() { Raw = JsonSerializer.Serialize(text, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) };
    public static Kv Obj() => new() { Fields = [] };
    public static Kv Arr(IEnumerable<Kv> values) => new() { Items = values.ToList() };
    public Kv Clone() => Kv3.ParseValue(Kv3.WriteValue(this));
    public IEnumerable<Kv> Walk()
    {
        yield return this;
        foreach (var child in Fields?.Values ?? Enumerable.Empty<Kv>()) foreach (var value in child.Walk()) yield return value;
        foreach (var child in Items ?? []) foreach (var value in child.Walk()) yield return value;
    }
}

public sealed class Kv3
{
    public const string DefaultHeader = "<!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} format:generic:version{7412167c-06e9-4698-aff2-e63eb59037e7} -->";
    public string Header { get; set; } = DefaultHeader;
    public Kv Root { get; set; } = Kv.Obj();
    public static Kv3 Parse(string source)
    {
        var header = Regex.Match(source, @"<!--.*?-->", RegexOptions.Singleline);
        return new() { Header = header.Success ? header.Value : DefaultHeader, Root = ParseValue(source) };
    }
    public override string ToString() => Header + "\n" + WriteValue(Root) + "\n";
    public static string WriteValue(Kv value, int depth = 0)
    {
        var indent = new string(' ', depth * 2);
        if (value.Fields is { } fields)
            return "{\n" + string.Join("\n", fields.Select(p => indent + "  " + (Regex.IsMatch(p.Key, @"^[a-zA-Z_][a-zA-Z0-9_]*$") ? p.Key : Kv.Str(p.Key).Raw) + " = " + WriteValue(p.Value, depth + 1))) + "\n" + indent + "}";
        if (value.Items is { } items)
            return items.All(v => v.Fields == null && v.Items == null) ? "[ " + string.Join(", ", items.Select(v => v.Raw)) + " ]" : "[\n" + string.Join("\n", items.Select(v => indent + "  " + WriteValue(v, depth + 1) + ",")) + "\n" + indent + "]";
        return value.Raw;
    }
    public static Kv ParseValue(string source) => new Parser(source).Parse();
    private sealed class Parser(string source)
    {
        private int p;
        private void Skip()
        {
            while (p < source.Length)
            {
                if (char.IsWhiteSpace(source[p]) || source[p] == ',') { p++; continue; }
                string? end = source.AsSpan(p).StartsWith("<!--") ? "-->" : source.AsSpan(p).StartsWith("/*") ? "*/" : source.AsSpan(p).StartsWith("//") ? "\n" : null;
                if (end == null) return;
                var next = source.IndexOf(end, p + 2, StringComparison.Ordinal);
                if (next < 0 && end != "\n") throw new FormatException("Unterminated comment");
                p = next < 0 ? source.Length : next + end.Length;
            }
        }
        private void Expect(char c) { Skip(); if (p >= source.Length || source[p++] != c) throw new FormatException($"Expected {c} at {p}"); }
        private string Token()
        {
            Skip(); int start = p;
            if (p < source.Length && source[p] == '"')
            {
                p++;
                while (p < source.Length) { if (source[p] == '\\') { p += 2; continue; } if (source[p++] == '"') return source[start..p]; }
                throw new FormatException("Unterminated string");
            }
            while (p < source.Length && !char.IsWhiteSpace(source[p]) && !"{}[]=,:\"".Contains(source[p])) p++;
            if (p == start) throw new FormatException($"Unexpected token at {p}");
            return source[start..p];
        }
        public Kv Parse() { var result = Value(0); Skip(); if (p != source.Length) throw new FormatException($"Trailing content at {p}"); return result; }
        private Kv Value(int depth)
        {
            if (depth > 256) throw new FormatException("KV3 nesting exceeds 256");
            Skip(); if (p >= source.Length) throw new FormatException("Unexpected end");
            if (source[p] == '{')
            {
                p++; var obj = Kv.Obj(); Skip();
                while (p < source.Length && source[p] != '}') { var key = new Kv { Raw = Token() }.Text; Expect('='); if (obj.Fields!.ContainsKey(key)) throw new FormatException("Duplicate key: " + key); obj[key] = Value(depth + 1); Skip(); }
                Expect('}'); return obj;
            }
            if (source[p] == '[')
            {
                p++; var list = new List<Kv>(); Skip();
                while (p < source.Length && source[p] != ']') { list.Add(Value(depth + 1)); Skip(); }
                Expect(']'); return Kv.Arr(list);
            }
            var raw = Token(); Skip();
            if (p < source.Length && source[p] == ':') { p++; raw += ":" + Token(); }
            return new() { Raw = raw };
        }
    }
}
