using AG2.Core;
using System.Text.Json;

namespace AG2.CatalogBuilder;

// Build serializable defaults from declarations first, with schema-provided values taking precedence.
public sealed class SchemaTemplateDefaults
{
    private readonly Dictionary<string, JsonElement> classes;
    private readonly Dictionary<string, JsonElement> enums;
    private static string Key(JsonElement value) => value.GetProperty("module").GetString() + ":" + value.GetProperty("name").GetString();
    private static string Name(JsonElement value) => value.GetProperty("name").GetString()!;
    public IEnumerable<JsonElement> Nodes => classes.Values.Where(c =>
        c.GetProperty("module").GetString() == "animdoclib" && Name(c).StartsWith("CNmGraphDoc", StringComparison.OrdinalIgnoreCase) && Name(c).EndsWith("Node", StringComparison.Ordinal));

    public SchemaTemplateDefaults(JsonElement schema)
    {
        classes = schema.GetProperty("classes").EnumerateArray().ToDictionary(Key);
        enums = schema.TryGetProperty("enums", out var values) ? values.EnumerateArray().ToDictionary(Key) : [];
    }

    public bool Derives(string module, string name, string parent, int depth = 0) => depth < 64 &&
        (name == parent || classes.TryGetValue(module + ":" + name, out var c) && c.TryGetProperty("parents", out var parents) &&
            parents.EnumerateArray().Any(p => Derives(p.GetProperty("module").GetString()!, Name(p), parent, depth + 1)));

    private IEnumerable<JsonElement> Lineage(JsonElement c, int depth = 0)
    {
        if (depth >= 64) throw new InvalidDataException("Recursive schema inheritance: " + Key(c));
        if (c.TryGetProperty("parents", out var parents))
            foreach (var parent in parents.EnumerateArray())
                foreach (var ancestor in Lineage(classes[Key(parent)], depth + 1)) yield return ancestor;
        yield return c;
    }

    public Kv Create(string module, string name) => ClassDefault(module + ":" + name, null, 0);

    private Kv ClassDefault(string key, Kv? supplied, int depth)
    {
        if (depth >= 64) throw new InvalidDataException("Recursive schema value type: " + key);
        var result = Kv.Obj();
        var fields = new Dictionary<string, JsonElement>();
        bool polymorphic = false;
        foreach (var c in Lineage(classes[key]))
        {
            if (c.TryGetProperty("fields", out var declarations))
                foreach (var field in declarations.EnumerateArray()) fields[Name(field)] = field.GetProperty("type");
            if (!c.TryGetProperty("metadata", out var metadata)) continue;
            foreach (var m in metadata.EnumerateArray())
            {
                polymorphic |= Name(m) == "MHasKV3TransferPolymorphicClassname";
                if (Name(m) == "MGetKV3ClassDefaults" && m.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Object)
                    foreach (var field in Convert(value).Fields!) result[field.Key] = field.Value;
            }
        }
        if (supplied?.Fields != null)
            foreach (var field in supplied.Fields) result[field.Key] = field.Value.Clone();
        foreach (var (field, type) in fields)
        {
            try { result[field] = Complete(type, result[field], depth + 1); }
            catch (InvalidDataException ex) { throw new InvalidDataException($"{key}.{field}: {ex.Message}", ex); }
        }
        if (polymorphic) result["_class"] = Kv.Str(Name(classes[key]));
        return result;
    }

    private Kv Complete(JsonElement type, Kv? value, int depth)
    {
        var category = type.GetProperty("category").GetString();
        if (category == "ptr")
            return value?.Fields != null ? Complete(type.GetProperty("inner"), value, depth + 1) : value ?? new Kv();
        if (category == "declared_class")
        {
            if (value != null && value.Fields == null) return value;
            var key = Key(type);
            if (value?.S("_class") is { Length: > 0 } actual)
            {
                var module = type.GetProperty("module").GetString()!;
                if (classes.ContainsKey(module + ":" + actual)) key = module + ":" + actual;
                else
                {
                    var matches = classes.Keys.Where(k => k.EndsWith(":" + actual, StringComparison.Ordinal)).ToArray();
                    if (matches.Length == 1) key = matches[0];
                    else return value; // Preserve opaque polymorphic data when its declaration is unavailable.
                }
            }
            return ClassDefault(key, value, depth + 1);
        }
        var name = type.TryGetProperty("name", out var n) ? n.GetString()! : "";
        if (category == "array" || category == "atomic" && name.StartsWith("CUtl") && name.Contains("Vector"))
        {
            if (value?.Items != null)
                return Kv.Arr(value.Items.Select(item => Complete(type.GetProperty("inner"), item, depth + 1)));
            if (value != null) return value;
            return category == "array"
                ? Kv.Arr(Enumerable.Range(0, type.GetProperty("count").GetInt32()).Select(_ => Complete(type.GetProperty("inner"), null, depth + 1)))
                : Kv.Arr([]);
        }
        if (value != null) return value;
        if (category == "declared_enum")
        {
            if (enums.TryGetValue(Key(type), out var e))
                foreach (var member in e.GetProperty("members").EnumerateArray())
                    if (member.GetProperty("value").ToString() == "0") return Kv.Str(Name(member));
            return new Kv { Raw = "0" };
        }
        if (category == "builtin")
        {
            if (name == "bool") return new Kv { Raw = "false" };
            if (name is "float32" or "float64" or "float" or "double") return new Kv { Raw = "0.0" };
            if (name.StartsWith("int") || name.StartsWith("uint") || name is "char" or "byte") return new Kv { Raw = "0" };
        }
        if (category == "atomic")
        {
            if (name is "CUtlString" or "CGlobalSymbol" or "CUtlSymbol" or "CUtlSymbolLarge" or "CResourceName") return Kv.Str("");
            if (name == "V_uuid_t") return Kv.Str(Guid.Empty.ToString());
            var dimensions = name switch { "Vector2D" => 2, "Vector" or "Vector3D" or "QAngle" => 3, "Vector4D" or "Quaternion" => 4, _ => 0 };
            if (dimensions > 0) return Kv.Arr(Enumerable.Range(0, dimensions).Select(_ => new Kv { Raw = "0.0" }));
            if (name == "Color") return Kv.Arr(Enumerable.Range(0, 4).Select(_ => new Kv { Raw = "0" }));
            if (name == "Range_t") return Kv3.ParseValue("{m_flMin=0.0 m_flMax=0.0}");
            if (name == "CPiecewiseCurve") return Kv3.ParseValue("{m_spline=[] m_tangents=[] m_vDomainMins=[0.0,0.0] m_vDomainMaxs=[0.0,0.0]}");
            if (name == "std::pair")
            {
                var pair = Kv.Obj(); pair["first"] = Complete(type.GetProperty("inner"), null, depth + 1);
                pair["second"] = Complete(type.GetProperty("inner2"), null, depth + 1); return pair;
            }
        }
        throw new InvalidDataException($"Unsupported schema type {category}/{name}; add its KV3 representation before exporting.");
    }

    private static Kv Convert(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => new() { Fields = value.EnumerateObject().ToDictionary(p => p.Name, p => Convert(p.Value)) },
        JsonValueKind.Array => Kv.Arr(value.EnumerateArray().Select(Convert)),
        JsonValueKind.String => Kv.Str(value.GetString()!),
        _ => new() { Raw = value.GetRawText() }
    };
}
