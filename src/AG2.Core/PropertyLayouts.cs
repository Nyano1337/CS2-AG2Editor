using System.Text.Json;

namespace AG2.Core;

public sealed class PropertyLayout
{
    public int? Offset { get; set; }
    public string ValueType { get; set; } = "";
    public string ObjectClass { get; set; } = "";
    public string ElementClass { get; set; } = "";
}

public sealed class PropertyLayouts
{
    public string SchemaRevision { get; set; } = "";
    public Dictionary<string, Dictionary<string, PropertyLayout>> Classes { get; set; } = [];

    public static PropertyLayouts LoadBuiltIn()
    {
        using var stream = typeof(PropertyLayouts).Assembly.GetManifestResourceStream("AG2.Core.property-layouts.json")
            ?? throw new InvalidOperationException("Missing property layout metadata.");
        return JsonSerializer.Deserialize<PropertyLayouts>(stream)!;
    }
    public PropertyLayout? Find(string owner, string field) => Classes.GetValueOrDefault(owner)?.GetValueOrDefault(field);

    public IEnumerable<string> OrderedKeys(Kv value, string owner) => (value.Fields?.Keys.AsEnumerable() ?? [])
        .OrderBy(key => key == "m_name" ? 0 : key == "m_ID" ? 1 : 2)
        .ThenBy(key => Find(owner, key)?.Offset ?? int.MaxValue);

    public string ResolveClass(string className, string? declaredClass = null)
    {
        if (string.IsNullOrEmpty(className)) return declaredClass ?? "";
        if (!string.IsNullOrEmpty(declaredClass) && declaredClass.EndsWith(":" + className, StringComparison.Ordinal)) return declaredClass;
        var local = "animdoclib:" + className;
        if (Classes.ContainsKey(local)) return local;
        var matches = Classes.Keys.Where(key => key.EndsWith(":" + className, StringComparison.Ordinal)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : "";
    }
}
