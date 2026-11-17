using AG2.Core;

internal static class NodeReferencesTests
{
    public static void Run(Action<bool, string> assert)
    {
        var doc = Kv3.ParseValue("""
            {meta=["abc"] m_pRootGraph={m_entryStateID="abc" m_nodes=[
                {m_ID="abc" m_name="Target" m_pSecondaryGraph={m_nodes=[
                    {m_ID="other" m_name="Target" m_parameterUUID="ABC" nested={refs=["abc","prefix-abc"]}}
                ]}},
                {m_ID="unrelated" m_name="Target"}
            ] m_connections=[{m_fromNodeID="abc" m_toNodeID="other"}]}}
            """);
        var root = doc["m_pRootGraph"]!;
        var target = root.A("m_nodes")[0];
        var child = target["m_pSecondaryGraph"]!;
        var hits = NodeReferences.Find(doc, target);
        assert(hits.Count == 5, "Find exact ID references, excluding the declaration, aliases and substrings");
        assert(hits.Count(h => h.Graph?.Data == child && h.Node == child.A("m_nodes")[0]) == 2 &&
            hits.Any(h => h.FieldPath == "nested.refs[0]"), "Nested graph references retain node and field ownership");
        assert(hits.Any(h => h.Graph?.Data == root && h.Connection == root.A("m_connections")[0]) &&
            hits.Any(h => h.Graph?.Data == root && h.FieldPath == "m_entryStateID") &&
            hits.Any(h => h.Graph == null && h.FieldPath == "meta[0]"), "Preserve graph, wire and document references");
        target["m_ID"] = Kv.Str(Guid.Empty.ToString());
        assert(NodeReferences.Find(doc, target).Count == 0, "An unset ID cannot be referenced");
    }
}
