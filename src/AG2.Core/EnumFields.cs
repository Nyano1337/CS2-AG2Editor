using System.Globalization;
using System.Text.Json;

namespace AG2.Core;

public sealed record EnumOption(string Label, Kv Value);
public sealed class EnumMember
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class EnumField
{
    public string Type { get; set; } = "";
    public List<EnumMember> Members { get; set; } = [];

    public (List<EnumOption> Options, EnumOption Selected) Choices(Kv current)
    {
        bool quoted = current.Raw.StartsWith('"');
        bool numeric = !quoted && decimal.TryParse(current.Raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
        var options = new List<EnumOption>();
        EnumOption? selected = null;
        foreach (var member in Members)
        {
            var value = quoted ? Kv.Str(member.Name) : new Kv { Raw = numeric ? member.Value : member.Name };
            bool matches = numeric
                ? decimal.Parse(member.Value, CultureInfo.InvariantCulture) == decimal.Parse(current.Raw, CultureInfo.InvariantCulture)
                : member.Name == current.Text;
            // Preserve the original spelling even when merely opening or reselecting a value.
            var option = new EnumOption(member.Name, matches ? current.Clone() : value);
            options.Add(option);
            if (matches) selected ??= option;
        }
        if (selected == null)
        {
            selected = new EnumOption($"{current.Text}（未知值）", current.Clone());
            options.Insert(0, selected);
        }
        return (options, selected);
    }
}

public sealed class EnumFields
{
    public string SchemaRevision { get; set; } = "";
    public Dictionary<string, Dictionary<string, EnumField>> Classes { get; set; } = [];

    public static EnumFields LoadBuiltIn()
    {
        using var stream = typeof(EnumFields).Assembly.GetManifestResourceStream("AG2.Core.enum-fields.json")
            ?? throw new InvalidOperationException("Missing enum field metadata.");
        return JsonSerializer.Deserialize<EnumFields>(stream)!;
    }

    public EnumField? Find(string owner, string field) => Classes.GetValueOrDefault(owner)?.GetValueOrDefault(field);
}
