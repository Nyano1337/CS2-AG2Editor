namespace AG2.Core;

/// <summary>Known decompiler field aliases verified against CS2 schema revision 11228971.</summary>
public static class GraphCompatibility
{
    private static readonly (string Old, string Current)[] ChainLookatAliases =
    [
        ("m_chainEndBoneName", "m_endEffectorBoneName"),
        ("m_chainForwardDir", "m_endEffectorForwardAxis")
    ];

    // Two passes ensure a conflicting alias never leaves a partially migrated document.
    public static int Repair(Kv root)
    {
        var targets = root.Walk().Where(v => v.S("_class") == "CnmGraphDocChainLookatNode::CData").ToList();
        foreach (var node in targets)
            foreach (var (old, current) in ChainLookatAliases)
                if (node[old] is { } previous && node[current] is { } existing && Kv3.WriteValue(previous) != Kv3.WriteValue(existing))
                    throw new InvalidOperationException($"Chain Lookat 同时存在不同的 {old} 和 {current}；请手动确认后再修复。");
        int changes = 0;
        foreach (var node in targets)
            foreach (var (old, current) in ChainLookatAliases)
                if (node[old] is { } previous)
                {
                    node[current] ??= previous;
                    node.Fields!.Remove(old);
                    changes++;
                }
        return changes;
    }
}
