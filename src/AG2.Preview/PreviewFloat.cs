using System.Globalization;
using AG2.Core;

namespace AG2.Preview;

internal sealed record PreviewFloat(float? Start, float? Min, float? Max)
{
    public static Dictionary<string, PreviewFloat> Collect(Kv root)
    {
        var result = new Dictionary<string, PreviewFloat>(StringComparer.Ordinal);
        foreach (var n in root["m_pRootGraph"]?.A("m_nodes") ?? [])
        {
            if (n.S("_class") != "CNmGraphDocFloatControlParameterNode") continue;
            float? Read(string key) => float.TryParse(n.S(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) && float.IsFinite(f) ? f : null;
            result[n.S("m_name")] = new(Read("m_previewStartValue"), Read("m_previewMin"), Read("m_previewMax"));
        }
        return result;
    }
}
