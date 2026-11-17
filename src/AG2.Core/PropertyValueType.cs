using System.Globalization;

namespace AG2.Core;

// Friendly value types for the property panel; never changes the serialized value.
public static class PropertyValueType
{
    public static int VectorDimensions(string? declaredType) => declaredType switch
    {
        "Vector2D" => 2, "Vector3D" => 3, "Vector4D" => 4, _ => 0
    };

    public static string? ElementType(string? declaredType) =>
        VectorDimensions(declaredType) > 0 ? "Float" :
        declaredType != null && declaredType.StartsWith("Array[", StringComparison.Ordinal) && declaredType.EndsWith(']')
            ? declaredType[6..^1] : null;

    public static string Describe(Kv value, Kv? defaultElement = null, string? declaredType = null)
    {
        if (!string.IsNullOrEmpty(declaredType)) return declaredType;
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
