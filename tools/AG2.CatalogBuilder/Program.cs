using AG2.Core;
using System.Text.Json;
using System.Text.RegularExpressions;

if (args.Length != 4) { Console.Error.WriteLine("Usage: AG2.CatalogBuilder <schema-nodes.json> <ida-nodes.json> <decompiled-folder> <catalog.json>"); return 2; }
using var schema = JsonDocument.Parse(File.ReadAllText(args[0]));
using var binary = JsonDocument.Parse(File.ReadAllText(args[1]));
var classes = schema.RootElement.GetProperty("nodes").EnumerateArray().ToDictionary(c => c.GetProperty("name").GetString()!);
var symbols = binary.RootElement.GetProperty("symbols").EnumerateArray().Select(s => (Name: s.GetProperty("name").GetString()!, Address: s.GetProperty("address").GetString()!)).ToList();
var catalog = new NodeCatalog { SchemaRevision = schema.RootElement.GetProperty("revision").ToString(), BinaryMd5 = binary.RootElement.GetProperty("md5").GetString()! };
var seen = new Dictionary<string, (Kv Node, string Source, int Count, HashSet<string> Kinds, HashSet<string> Sources)>();
var classKinds = new Dictionary<string, HashSet<string>>();
var classSources = new Dictionary<string, HashSet<string>>();
var classCounts = new Dictionary<string, int>();
string Signature(Kv node) => node.S("_class") + "|" + string.Join(";", new[] { "m_inputPins", "m_outputPins" }.Select(k => string.Join(",", node.A(k).Select(p => p.S("m_name") + ":" + p.S("m_type") + ":" + p.S("m_bIsDynamicPin"))))) + "|" + string.Join(";", new[] { "m_operator", "m_comparison", "m_resultType", "m_type", "m_timeMatchMode" }.Select(k => node.S(k)));
foreach (var file in Directory.EnumerateFiles(args[2], "*.vnmgraph", SearchOption.AllDirectories).Order())
{
    var doc = Kv3.Parse(File.ReadAllText(file)); if (doc.Root.S("_class") != "CNmGraphDocument") throw new InvalidDataException(file);
    catalog.GraphFiles++; var path = Path.GetRelativePath(args[2], file).Replace('\\', '/');
    foreach (var g in Graph.All(doc.Root)) foreach (var n in g.Data.A("m_nodes"))
    {
        var cls = n.S("_class"); var kind = g.Data.S("m_graphType");
        if (!classKinds.ContainsKey(cls)) { classKinds[cls] = []; classSources[cls] = []; classCounts[cls] = 0; }
        classKinds[cls].Add(kind); classSources[cls].Add(path); classCounts[cls]++;
        // Reusable VPK presets are leaf configurations; container defaults come from schema.
        if (Graph.All(n).Count > 0) continue;
        var key = Signature(n);
        if (seen.TryGetValue(key, out var old))
        {
            old.Kinds.Add(kind); old.Sources.Add(path);
            var replace = Kv3.WriteValue(n).Length < Kv3.WriteValue(old.Node).Length;
            seen[key] = (replace ? n : old.Node, replace ? path : old.Source, old.Count + 1, old.Kinds, old.Sources);
        }
        else seen[key] = (n, path, 1, [kind], [path]);
    }
}
Kv Convert(JsonElement e) => e.ValueKind switch
{
    JsonValueKind.Object => new() { Fields = e.EnumerateObject().ToDictionary(p => p.Name, p => Convert(p.Value)) },
    JsonValueKind.Array => Kv.Arr(e.EnumerateArray().Select(Convert)),
    JsonValueKind.String => Kv.Str(e.GetString()!),
    _ => new() { Raw = e.GetRawText() }
};
bool Derives(string name, string parent, int depth = 0) => depth < 20 && (name == parent || classes.TryGetValue(name, out var c) && c.TryGetProperty("parents", out var parents) && parents.EnumerateArray().Any(p => Derives(p.GetProperty("name").GetString()!, parent, depth + 1)));
Kv Defaults(string name, int depth = 0)
{
    var result = Kv.Obj(); if (depth >= 20 || !classes.TryGetValue(name, out var c)) return result;
    if (c.TryGetProperty("parents", out var parents)) foreach (var p in parents.EnumerateArray()) foreach (var field in Defaults(p.GetProperty("name").GetString()!, depth + 1).Fields!) result[field.Key] = field.Value;
    foreach (var m in c.GetProperty("metadata").EnumerateArray())
        if (m.GetProperty("name").GetString() == "MGetKV3ClassDefaults" && m.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Object)
            foreach (var field in Convert(v).Fields!) result[field.Key] = field.Value;
    return result;
}
string RuntimeName(string cls)
{
    var n = cls.Replace("CNmGraphDoc", "");
    var match = Regex.Match(n, @"^(Bool|Float|ID|Vector|Target|BoneMask)(ControlParameter|VirtualParameter)Node$");
    return "CNm" + (match.Success ? match.Groups[2].Value + match.Groups[1].Value + "Node" : n);
}
string[] Evidence(string cls) => symbols.Where(s => s.Name.Contains(RuntimeName(cls) + "@", StringComparison.Ordinal)).Select(s => s.Address + " " + s.Name).ToArray();
foreach (var (name, cls) in classes.OrderBy(p => p.Key))
{
    var isAbstract = cls.TryGetProperty("flags", out var flags) && flags.EnumerateArray().Any(f => f.GetString() == "abstract");
    var isGenericBase = name is "CNmGraphDocControlParameterNode" or "CNmGraphDocParameterReferenceNode" or "CNmGraphDocResultNode" or "CNmGraphDocVirtualParameterNode";
    var defaults = cls.GetProperty("metadata").EnumerateArray().FirstOrDefault(m => m.GetProperty("name").GetString() == "MGetKV3ClassDefaults");
    Kv? node = !isAbstract && !isGenericBase && defaults.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Object ? Defaults(name) : null;
    if (node != null)
    {
        node["_class"] = Kv.Str(name);
        GraphCompatibility.Repair(node);
    }
    var kinds = classKinds.GetValueOrDefault(name)?.Order().ToArray() ?? (Derives(name, "CNmGraphDocStateMachineGraphNode") ? ["StateMachine"] : Array.Empty<string>());
    catalog.Entries.Add(new() { ClassName = name, Category = NodeCatalog.CategoryFor(name), Origin = "Schema defaults", Template = node == null ? "" : Kv3.WriteValue(node), Sources = classSources.GetValueOrDefault(name)?.Order().ToArray() ?? [], GraphKinds = kinds, RuntimeSymbols = Evidence(name), Occurrences = classCounts.GetValueOrDefault(name), Notes = isAbstract ? "抽象基类，不能创建。" : isGenericBase ? "通用基类没有具体值类型，请选择对应 Bool/Float/ID/Vector/Target 等派生节点。" : node == null ? "schema 没有可解析默认值；仅显示类型。" : "schema 默认值（已合并继承）；资源路径、参数绑定和状态引用需按目标图配置。DLL 对应项是名称匹配证据，非编辑器与运行时类型一一映射保证。" });
}
foreach (var group in seen.Values.GroupBy(x => x.Node.S("_class")).OrderBy(g => g.Key))
{
    int index = 0;
    foreach (var sample in group.OrderBy(x => Signature(x.Node)))
    {
        var node = sample.Node.Clone(); Graph.Position(node, 0, 0);
        var cls = node.S("_class");
        // Keep samples even when pin signatures match: VPK parameters are useful real configurations.
        catalog.Entries.Add(new() { ClassName = cls, Variant = "VPK " + (++index), Category = NodeCatalog.CategoryFor(cls), Origin = "VPK example", TemplateSource = sample.Source, Template = Kv3.WriteValue(node), Sources = sample.Sources.Order().ToArray(), GraphKinds = sample.Kinds.Order().ToArray(), RuntimeSymbols = Evidence(cls), Occurrences = sample.Count, Notes = "实际资源配置；包含原始资源路径和可能的跨节点 GUID 引用，添加后需重新绑定。不是通用默认值。" });
    }
}
var matched = catalog.Entries.Select(e => RuntimeName(e.ClassName)).ToHashSet();
catalog.RuntimeOnly = symbols.Select(s => Regex.Match(s.Name, @"CNm\w+Node").Value).Where(n => n.Length > 0 && !matched.Contains(n)).Distinct().Order().ToArray();
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[3]))!);
catalog.PrepareStateTemplates();
File.WriteAllText(args[3], JsonSerializer.Serialize(catalog, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
Console.WriteLine($"Files={catalog.GraphFiles}, schema={classes.Count}, defaults={catalog.Entries.Count(e => e.Origin == "Schema defaults" && e.Creatable)}, VPK presets={catalog.Entries.Count(e => e.Origin == "VPK example")}, runtime-only={catalog.RuntimeOnly.Length}, seen types={classKinds.Count}, nodes={classCounts.Values.Sum()}");
return 0;
