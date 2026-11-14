# 已验证记录：2026-11-15

这些是具体构建的证据，不是未来构建的常量。先核对本机版本与文件内容，不按旧地址打补丁。

## 版本和代码位置

- schema revision `11228971`，数据日期 `Nov 11 2026`。
- `resourcecompiler.dll` SHA256：`7091085d260786ca6963b78b9139fac086355ba98b18aac1754f4cc12c69f6b2`。
- CompileNmGraph 字符串 VA `0x1827875e0`；注册表引用 `0x18307bc90`；工厂入口 `0x18019c690`。
- 配置加载代码 `0x181f1d7a0`，在 `0x181f1d804` 调用导入函数 `tier0!Plat_IsRunningOnCustomerMachine`；普通用户分支跳过 internal 配置。
- 上述结论来自本机 PE 的只读字符串引用、导入表和反汇编，不涉及 DLL 修改。项目内更详细记录：`C:\Users\Administrator\Desktop\git_station\CS2-AG2Editor\docs\compiler-diagnostics.md`。

## common 配置中验证过的最小注册

将缺失项合并到已有 `assettypes` 对象，先备份；不要用此片段覆盖整个文件。实际编译器标识为 `CompileNmSkeleton`，不要照搬 wiki 中不同写法 `CompileNmSkel`。

```text
nm_skeleton = {
    _class = "CResourceAssetTypeInfo"
    m_FriendlyName = "AnimGraph2 Skeleton"
    m_Ext = "vnmskel"
    m_CompilerIdentifier = "CompileNmSkeleton"
    m_Blocks = [ { m_BlockID = "DATA" m_Encoding = "RESOURCE_ENCODING_KV3" } ]
}
nm_clip = {
    _class = "CResourceAssetTypeInfo"
    m_FriendlyName = "AnimGraph2 Clip"
    m_Ext = "vnmclip"
    m_CompilerIdentifier = "CompileNmClip"
    m_CompileDependsOnResourceTypes = [ "vnmskel" ]
}
nm_graph = {
    _class = "CResourceAssetTypeInfo"
    m_FriendlyName = "AnimGraph2 Graph"
    m_Ext = "vnmgraph"
    m_CompilerIdentifier = "CompileNmGraph"
    m_CompileDependsOnResourceTypes = [ "vnmskel", "vnmclip" ]
    m_Blocks = [ { m_BlockID = "DATA" m_Encoding = "RESOURCE_ENCODING_KV3" } ]
}
```

## 实测结果与历史备份

- 补注册前：`Failed to find compiler for file`，`0 compiled, 0 failed`。
- 补注册后：进入图编译，报 `No chain end bone set for variation: Default!`。
- 两个 Chain Lookat 节点的四处旧字段更名后：`OK: 1 compiled, 0 failed, 0 skipped`。
- 产物：`game\csgo_addons\ag2_test\animation\graphs\chicken\chicken.vnmgraph_c`，当时大小 28,361 字节，Source2Viewer 识别为 NmGraph，含 RERL / RED2 / DATA 块。未验证游戏内行为等价。
- 这次配置备份：`game\bin\assettypes_common.txt.ag2-backup-20261115-050743`。
- 这次源图备份：`content\csgo_addons\ag2_test\animation\graphs\chicken\chicken.vnmgraph.before-schema-fix-20261115-051304.bak`。
- 这些历史备份只用于说明此次操作，后续操作要创建新的备份；不要覆盖它们或在游戏更新后直接恢复旧版全局配置。

公开格式参考：https://www.source2.wiki/FileFormats/asset-types 。wiki 的编译器名称列表不能证明本机资产类型注册完整。
