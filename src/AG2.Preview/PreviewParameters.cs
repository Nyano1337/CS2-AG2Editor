using System.Numerics;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;

namespace AG2.Preview;

// Copies only: controls must never read or write the live runtime dictionaries.
internal sealed record PreviewParameters(int Generation, int Count,
    IReadOnlyDictionary<string, bool> BoolParameters, IReadOnlyDictionary<string, float> FloatParameters,
    IReadOnlyDictionary<string, string> IdParameters, IReadOnlyDictionary<string, Vector4> VectorParameters)
{
    public Dictionary<string, string[]> KnownIds { get; init; } = [];
    public static PreviewParameters Capture(AnimationGraph graph, int generation) => new(generation, graph.ParameterNames.Length,
        new Dictionary<string, bool>(graph.BoolParameters), new Dictionary<string, float>(graph.FloatParameters),
        new Dictionary<string, string>(graph.IdParameters), new Dictionary<string, Vector4>(graph.VectorParameters));
}
