using System.Globalization;

namespace AG2.Core;

// Friendly value types for the property panel; never changes the serialized value.
public static class PropertyValueType
{
    public static string Describe(Kv value, Kv? defaultElement = null)
    {
        if (value.Fields != null) return "Object";
        if (value.Items is { } items)
        {
            var types = items.Select(item => Describe(item)).Distinct().ToArray();
            var elementType = types.Length switch
            {
                0 => defaultElement == null ? "?" : Describe(defaultElement),
                1 => types[0],
                _ => types.All(type => type is "Int" or "Float") ? "Float" : "Mixed"
            };
            return $"Array[{elementType}]";
        }

        var raw = value.Raw;
        if (raw.StartsWith('"') || raw.Contains(":\"", StringComparison.Ordinal)) return "String";
        if (raw is "true" or "false") return "Bool";
        if (raw == "null") return "Null";
        if (raw.ToLowerInvariant() is "inf" or "+inf" or "-inf" or "nan") return "Float";
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            return raw.IndexOfAny(['.', 'e', 'E']) >= 0 ? "Float" : "Int";
        return "String";
    }
}
