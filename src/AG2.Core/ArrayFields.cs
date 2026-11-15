using System.Text.Json;

namespace AG2.Core;

public sealed class ArrayField
{
    public string ElementClass { get; set; } = "";
    public JsonElement Default { get; set; }

    public Kv CreateElement(Kv node)
    {
        var value = Convert(Default);
        if (ElementClass == "animdoclib:CNmGraphDocVariationDataNode::OverrideValue_t" &&
            node["m_pDefaultVariationData"] is { Fields: not null } data)
            value["m_pData"] = data.Clone();
        return value;
    }

    private static Kv Convert(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => new() { Fields = value.EnumerateObject().ToDictionary(p => p.Name, p => Convert(p.Value)) },
        JsonValueKind.Array => Kv.Arr(value.EnumerateArray().Select(Convert)),
        JsonValueKind.String => Kv.Str(value.GetString()!),
        _ => new() { Raw = value.GetRawText() }
    };
}

public sealed class ArrayFields
{
    public string SchemaRevision { get; set; } = "";
    public Dictionary<string, Dictionary<string, ArrayField>> Classes { get; set; } = [];

    public static ArrayFields LoadBuiltIn()
    {
        using var stream = typeof(ArrayFields).Assembly.GetManifestResourceStream("AG2.Core.array-fields.json")
            ?? throw new InvalidOperationException("Missing array field metadata.");
        return JsonSerializer.Deserialize<ArrayFields>(stream)!;
    }

    public ArrayField? Find(string owner, string field) =>
        Classes.GetValueOrDefault(owner)?.GetValueOrDefault(field);
}
