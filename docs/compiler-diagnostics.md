# AG2 编译器识别问题（2026-11-15）

## 已验证根因

Source2Wiki 的 `vnmgraph → CompileNmGraph` 描述与本机二进制吻合。本机 `game/bin/assettypes_common.txt` 没有 `m_Ext = "vnmgraph"` 注册，所以编译器无法按扩展名选择后端。显式 `-game .../game/csgo -addon ag2_test` 的详细日志显示 content/addon 路径解析正确，但补注册之前仍失败。

`resourcecompiler.dll` SHA256：`7091085d260786ca6963b78b9139fac086355ba98b18aac1754f4cc12c69f6b2`。`CompileNmGraph` 注册名在 VA `0x1827875e0`，注册表引用位于 `0x18307bc90`，工厂入口为 `0x18019c690`。这些是对本机 PE 文件的只读字符串引用与反汇编证据，未修改 DLL。

加载配置的代码位于 `0x181f1d7a0`：读取 `assettypes_common.txt` 后，在 `0x181f1d804` 调用导入的 `tier0!Plat_IsRunningOnCustomerMachine`；普通用户环境跳过 `assettypes_internal.txt`。因此仅添加 internal 文件无效。

## 本机修改

已在 `game/bin/assettypes_common.txt` 的 `assettypes` 对象里补充三项：

- `vnmskel` → `CompileNmSkeleton`，DATA 使用 KV3。
- `vnmclip` → `CompileNmClip`，编译依赖 `vnmskel`。
- `vnmgraph` → `CompileNmGraph`，DATA 使用 KV3，编译依赖 `vnmskel`、`vnmclip`。

这是用于验证当前图编译入口的最小注册，不能视为 Valve 完整内部资产配置。源文件原始字节备份在同目录 `assettypes_common.txt.ag2-backup-20261115-050743`；要回退，恢复该备份即可。Steam 校验或工具更新可能覆盖修改，更新后需要重新核对，不要覆盖新版本的资产配置。无效的 internal 测试文件已移出游戏目录，存入忽略的 `.local/compile-diagnostics`。

## 实测过程与字段兼容修复

使用 `resourcecompiler.exe -i <chicken.vnmgraph绝对路径> -game <game/csgo绝对路径> -addon ag2_test -nop4`，输出已从“Failed to find compiler for file / 0 failed”变成：

```
RESOURCE COMPILE ERROR: Failed to compile graph doc!
RESOURCE COMPILE ERROR: No chain end bone set for variation: Default!
ERROR: 0 compiled, 1 failed, 0 skipped
```

源文档的 `CnmGraphDocChainLookatNode::CData` 使用 `m_chainEndBoneName = "head"` 和 `m_chainForwardDir`。刷新后的 schema revision `11228971` 使用 `m_endEffectorBoneName` 和 `m_endEffectorForwardAxis`，还定义 `m_endEffectorOffset`、`m_chainWeights` 等字段。因此“骨骼为空”并不证明文件中没有写 head，而是说明当前反编译字段与编译器读取的 schema 不一致。随后备份用户源图并仅替换上述两个字段名（两处节点，共四处替换），保留 `head`、轴向向量和其他参数。官方编译成功：`OK: 1 compiled, 0 failed, 0 skipped`。产物位于 `game/csgo_addons/ag2_test/animation/graphs/chicken/chicken.vnmgraph_c`，28,361 字节，Source2Viewer 可识别为 NmGraph，包含 RERL / RED2 / DATA 块。原文件备份为同目录 `chicken.vnmgraph.before-schema-fix-20261115-051304.bak`。尚未验证游戏内行为等价性。

编辑器新增“兼容修复”按钮；导入和节点模板创建时自动迁移这一已知别名。迁移仅匹配 `CnmGraphDocChainLookatNode::CData`，支持默认变体和 overrides，遇到冲突先整体拒绝，保证不会部分应用。测试覆盖字段值保留、类型范围、幂等性和冲突原子性。

参考：https://www.source2.wiki/FileFormats/asset-types
