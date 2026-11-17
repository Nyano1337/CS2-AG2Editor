using AG2.Core;
using AG2.CatalogBuilder;
using System.Text.Json;

internal static class SchemaTemplateDefaultsTests
{
    public static void Run(Action<bool, string> assert)
    {
        using var schema = JsonDocument.Parse("""
        {"classes":[
          {"module":"animdoclib","name":"CNmGraphDocNode","flags":["abstract"],"fields":[
            {"name":"m_ID","type":{"category":"atomic","name":"V_uuid_t"}},
            {"name":"m_name","type":{"category":"atomic","name":"CUtlString"}},
            {"name":"m_position","type":{"category":"atomic","name":"Vector2D"}}
          ],"metadata":[{"name":"MHasKV3TransferPolymorphicClassname"},{"name":"MGetKV3ClassDefaults","value":{"m_name":"base"}}]},
          {"module":"other","name":"Data","fields":[
            {"name":"amount","type":{"category":"builtin","name":"float32"}},
            {"name":"label","type":{"category":"atomic","name":"CUtlString"}}
          ],"metadata":[{"name":"MGetKV3ClassDefaults","value":{"amount":2.5}}]},
          {"module":"animdoclib","name":"Data","fields":[{"name":"wrongModule","type":{"category":"builtin","name":"bool"}}]},
          {"module":"animdoclib","name":"CnmGraphDocFallbackNode","parents":[{"module":"animdoclib","name":"CNmGraphDocNode"}],"fields":[
            {"name":"count","type":{"category":"builtin","name":"int32"}},
            {"name":"weight","type":{"category":"builtin","name":"float32"}},
            {"name":"enabled","type":{"category":"builtin","name":"bool"}},
            {"name":"mode","type":{"category":"declared_enum","module":"other","name":"Mode"}},
            {"name":"noZeroMode","type":{"category":"declared_enum","module":"other","name":"NoZero"}},
            {"name":"data","type":{"category":"declared_class","module":"other","name":"Data"}},
            {"name":"next","type":{"category":"ptr","inner":{"category":"declared_class","module":"animdoclib","name":"CnmGraphDocFallbackNode"}}},
            {"name":"weights","type":{"category":"atomic","name":"CUtlVector","inner":{"category":"builtin","name":"float32"}}},
            {"name":"fixed","type":{"category":"array","count":2,"inner":{"category":"builtin","name":"uint8"}}},
            {"name":"vector","type":{"category":"atomic","name":"Vector"}},
            {"name":"rotation","type":{"category":"atomic","name":"Quaternion"}}
          ],"metadata":[{"name":"MGetKV3ClassDefaults","value":"Could not parse KV3 Defaults"}]},
          {"module":"animdoclib","name":"CnmGraphDocPartialNode","parents":[{"module":"animdoclib","name":"CnmGraphDocFallbackNode"}],
            "metadata":[{"name":"MGetKV3ClassDefaults","value":{"count":7,"weight":0.75,"enabled":true,"data":{"label":"supplied"},"weights":[1.0,2.0]}}]}
        ],"enums":[
          {"module":"other","name":"Mode","members":[{"name":"One","value":1},{"name":"Zero","value":0}]},
          {"module":"other","name":"NoZero","members":[{"name":"One","value":1}]}
        ]}
        """);
        var defaults = new SchemaTemplateDefaults(schema.RootElement);
        assert(defaults.Nodes.Count() == 3, "Schema node discovery includes both CNm and Cnm spellings");
        var value = defaults.Create("animdoclib", "CnmGraphDocFallbackNode");
        assert(value.S("count") == "0" && value.S("weight") == "0.0" && value.S("enabled") == "false", "Missing scalars are value-initialized");
        assert(value.S("m_name") == "base" && value.A("m_position").Count == 2, "Inherited defaults and missing inherited fields are retained");
        assert(value.S("mode") == "Zero" && value.S("noZeroMode") == "0", "Enum initialization uses zero, not its first declared member");
        assert(value["next"]!.Raw == "null" && value.A("weights").Count == 0, "Pointers are null and dynamic containers are empty");
        assert(value.A("fixed").Count == 2 && value.A("fixed").All(v => v.Raw == "0"), "Fixed arrays initialize every element");
        assert(value.A("vector").Count == 3 && value.A("rotation").Count == 4 && value.A("rotation").All(v => v.Raw == "0.0"), "Atomic vector components are zero initialized");
        assert(value["data"]!.S("amount") == "2.5" && value["data"]!.S("label") == "" && value["data"]!["wrongModule"] == null, "Cross-module embedded class defaults resolve by qualified name");
        var partial = defaults.Create("animdoclib", "CnmGraphDocPartialNode");
        assert(partial.S("count") == "7" && partial.S("enabled") == "true" && partial.S("weight") == "0.75", "Explicit schema values win over type initialization");
        assert(partial["data"]!.S("label") == "supplied" && partial["data"]!.S("amount") == "2.5" && partial.A("weights").Count == 2, "Partial nested overrides retain nested defaults and arrays");
        var entry = new CatalogEntry { ClassName = "CnmGraphDocFallbackNode", Template = Kv3.WriteValue(value) };
        var first = NodeCatalog.Create(entry); var second = NodeCatalog.Create(entry);
        assert(first.S("m_ID") != second.S("m_ID") && first.S("m_ID") != Guid.Empty.ToString(), "Zero UUID fallback becomes a fresh identity for Cnm nodes");

        var catalog = NodeCatalog.LoadBuiltIn();
        foreach (var name in new[] { "ChainLookat", "ConstFloat", "ConstVector", "FootIK", "TwoBoneIK", "DurationScale", "SpeedScale" })
        {
            var template = catalog.Entries.Single(e => e.Origin == "Schema defaults" && e.ClassName == "CnmGraphDoc" + name + "Node");
            var node = NodeCatalog.Create(template);
            assert(template.Creatable && node.S("m_name") == name && node.S("_class") == template.ClassName, "New schema template is creatable with original class spelling: " + name);
            assert(GraphPins.IsFlowNode(node), "New schema template retains flow-node metadata: " + name);
        }
        var chain = NodeCatalog.Create(catalog.Entries.Single(e => e.Origin == "Schema defaults" && e.ClassName == "CnmGraphDocChainLookatNode"));
        assert(chain.A("m_inputPins").Count == 3 && chain.A("m_outputPins").Count == 1 && chain["m_pDefaultVariationData"]!.S("m_nChainLength") == "2", "ChainLookat retains its schema pins and nonzero default chain length");
    }
}
