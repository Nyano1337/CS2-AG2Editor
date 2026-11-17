using AG2.Core;

int assertions = 0;
void Assert(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
var sample = Kv3.Parse(Kv3.DefaultHeader + "\n{ name=\"hello \\\"world\\\"\" ref=resource:\"a.vnmclip\" list=[1,-2.3,true,] nested={value=\"中文\"} /*comment*/ }");
Assert(sample.ToString() == Kv3.Parse(sample.ToString()).ToString(), "KV3 canonical round-trip");
Assert(sample.Root["ref"]!.Raw == "resource:\"a.vnmclip\"", "resource annotation");
foreach (var bad in new[] { "{a=}", "{a=1 a=2}", "[1", "\"oops", "{} trailing", "/* no end" })
{
    bool rejected = false; try { Kv3.ParseValue(bad); } catch (FormatException) { rejected = true; } Assert(rejected, "Reject malformed KV3: " + bad);
}
Kv Node(string name, string type)
{
    var n = Kv.Obj(); n["m_ID"] = Kv.Str(Graph.Id()); n["m_name"] = Kv.Str(name); n["_class"] = Kv.Str("CNmGraphDocTestNode");
    Kv Pin() { var p = Kv.Obj(); p["m_ID"] = Kv.Str(Graph.Id()); p["m_type"] = Kv.Str(type); return p; }
    n["m_inputPins"] = Kv.Arr([Pin()]); n["m_outputPins"] = Kv.Arr([Pin()]); return n;
}
var a = Node("a", "Float"); var b = Node("b", "Float"); var c = Node("c", "Bool");
var graph = Kv.Obj(); graph["m_nodes"] = Kv.Arr([a, b, c]); graph["m_connections"] = Kv.Arr([]);
Graph.Connect(graph, a, a.A("m_outputPins")[0], b, b.A("m_inputPins")[0]);
Assert(Graph.Validate(graph).Count == 0, "Connection validation");
bool fails = false; try { Graph.Connect(graph, b, b.A("m_outputPins")[0], a, a.A("m_inputPins")[0]); } catch (InvalidOperationException) { fails = true; } Assert(fails, "Reject dataflow cycle");
fails = false; try { Graph.Connect(graph, a, a.A("m_outputPins")[0], c, c.A("m_inputPins")[0]); } catch (InvalidOperationException) { fails = true; } Assert(fails, "Reject type mismatch");
var cloned = Graph.Duplicate(graph); Assert(Graph.Validate(cloned).Count == 0, "Clone remaps internal endpoints"); Assert(cloned.A("m_nodes")[0].S("m_ID") != a.S("m_ID"), "Clone has new IDs");
GraphLayoutTests.Run(Assert);
GraphAutoLayoutTests.Run(Assert);
StateMachineLayoutTests.Run(Assert);
StateTemplateTests.Run(Assert);
GraphStatisticsTests.Run(Assert);
Kv3FormattingTests.Run(Assert);
PropertyValueTypeTests.Run(Assert);
EnumFieldsTests.Run(Assert);
GraphPinsTests.Run(Assert);
NodeReferencesTests.Run(Assert);
PropertyLayoutsTests.Run(Assert);
PreviewParameterChoicesTests.Run(Assert);
RenderLoopTests.Run(Assert);
SchemaTemplateDefaultsTests.Run(Assert);
foreach (var path in args)
{
    var doc = Kv3.Parse(File.ReadAllText(path)); var serialized = doc.ToString(); var reloaded = Kv3.Parse(serialized);
    Assert(serialized == reloaded.ToString(), "Round-trip " + path);
    Assert(doc.Root.Walk().Count() == reloaded.Root.Walk().Count(), "All fields preserved " + path);
    var graphs = Graph.All(doc.Root); Assert(graphs.Count > 0, "Discover graphs");
    foreach (var g in graphs) GraphLayoutTests.Verify(g.Data, Assert);
    foreach (var g in graphs.Where(g => g.Data.S("m_graphType") == "StateMachine"))
    {
        var copy = g.Data.Clone();
        new GraphLayoutSession().ApplyLayout(copy);
        StateMachineLayoutTests.VerifyRoutes(copy, Assert);
        var ids = copy.A("m_nodes").Where(StateMachineLayout.IsState).Select(n => n.S("m_ID")).ToHashSet();
        var valid = copy.A("m_nodes").Count(n => StateMachineLayout.IsTransition(n) && ids.Contains(n.S("m_startStateID")) && ids.Contains(n.S("m_endStateID")));
        Assert(StateMachineRoutes.Build(copy).Count == valid * 2, "Every real transition has both directed legs after layout");
    }
    Assert(doc.ToString() == serialized, "Layout leaves real document unchanged");
    var errors = Graph.Validate(doc.Root); Assert(errors.Count == 0, string.Join("\n", errors.Take(12)));
    Console.WriteLine($"PASS {Path.GetFileName(path)}: {graphs.Count} graphs, {graphs.Sum(g => g.Data.A("m_nodes").Count)} nodes, {graphs.Sum(g => g.Data.A("m_connections").Count)} connections");
    var outDir = Environment.GetEnvironmentVariable("AG2_TEST_OUTPUT"); if (outDir != null) { Directory.CreateDirectory(outDir); File.WriteAllText(Path.Combine(outDir, Path.GetFileName(path)), serialized); }
}
var legacy = Kv3.ParseValue("{ _class=\"CnmGraphDocChainLookatNode::CData\" m_chainEndBoneName=\"head\" m_chainForwardDir=[1.0,0.0,0.0] m_nChainLength=3 }");
Assert(GraphCompatibility.Repair(legacy) == 2, "Migrate both Chain Lookat aliases");
Assert(legacy.S("m_endEffectorBoneName") == "head" && legacy["m_chainEndBoneName"] == null, "Preserve bone name");
Assert(Kv3.WriteValue(legacy["m_endEffectorForwardAxis"]!) == "[ 1.0, 0.0, 0.0 ]" && legacy.S("m_nChainLength") == "3", "Preserve axis and unrelated fields");
Assert(GraphCompatibility.Repair(legacy) == 0, "Migration is idempotent");
var unrelated = Kv3.ParseValue("{_class=\"Other\" m_chainEndBoneName=\"head\"}");
Assert(GraphCompatibility.Repair(unrelated) == 0 && unrelated["m_chainEndBoneName"] != null, "Migration is scoped to the exact data class");
var conflict = Kv3.ParseValue("[{_class=\"CnmGraphDocChainLookatNode::CData\" m_chainEndBoneName=\"head\"},{_class=\"CnmGraphDocChainLookatNode::CData\" m_chainEndBoneName=\"head\" m_endEffectorBoneName=\"neck\"}]");
var beforeConflict = Kv3.WriteValue(conflict); bool conflictRejected = false;
try { GraphCompatibility.Repair(conflict); } catch (InvalidOperationException) { conflictRejected = true; }
Assert(conflictRejected && Kv3.WriteValue(conflict) == beforeConflict, "Conflicting aliases leave entire document unchanged");
var catalog = NodeCatalog.LoadBuiltIn();
Assert(catalog.GraphFiles == 232, "Embedded catalog contains all scanned VPK graph files");
Assert(catalog.Entries.Count(e => e.Origin == "Schema defaults" && e.Creatable) >= 110, "Broad schema default coverage");
Assert(catalog.Entries.Count(e => e.Origin == "VPK example") >= 400, "VPK presets preserve distinct pin/operator variants");
foreach (var entry in catalog.Entries.Where(e => e.Creatable))
{
    var first = NodeCatalog.Create(entry); var second = NodeCatalog.Create(entry);
    Assert(first.S("m_ID") != second.S("m_ID"), "Fresh template GUID: " + entry.Label);
    Assert(Graph.Validate(first).Count == 0, "Valid nested template: " + entry.Label);
    foreach (var obj in first.Walk().Where(v => v.Fields != null && (v.S("_class").StartsWith("CNmGraphDoc", StringComparison.OrdinalIgnoreCase) || v["m_bIsDynamicPin"] != null) && v["m_ID"] != null))
        Assert(Guid.TryParse(obj.S("m_ID"), out var id) && id != Guid.Empty, "Assigned nested node/pin/graph ID: " + entry.Label);
    Assert(Kv3.WriteValue(first) == Kv3.WriteValue(Kv3.ParseValue(Kv3.WriteValue(first))), "Template KV3 roundtrip: " + entry.Label);
}
var stateTemplate = catalog.Entries.First(e => e.ClassName == "CNmGraphDocStateNode" && e.Origin == "Schema defaults");
var flow = Kv3.ParseValue("{_class=\"CNmGraphDocFlowGraph\" m_graphType=\"BlendTree\"}");
Assert(!NodeCatalog.CanInsert(stateTemplate, flow), "Reject state in blend tree");
var sm = NodeCatalog.Create(catalog.Entries.First(e => e.ClassName == "CNmGraphDocStateMachineNode" && e.Origin == "Schema defaults"));
var stateGraph = sm["m_pChildGraph"]!;
Assert(NodeCatalog.CanInsert(stateTemplate, stateGraph), "Allow state in state machine");
Assert(stateGraph.A("m_nodes").Any(n => n.S("m_ID") == stateGraph.S("m_entryStateID")), "Bind schema state machine entry ID");
Assert(catalog.Entries.Where(e => !e.Creatable).All(e => !NodeCatalog.CanInsert(e, flow)), "Abstract or unavailable types cannot be created");
Console.WriteLine($"PASS catalog: {catalog.Entries.Count(e => e.Creatable)} templates, {catalog.Entries.Count(e => e.RuntimeSymbols.Length > 0)} entries with DLL name evidence");
Console.WriteLine($"PASS {assertions} assertions");
