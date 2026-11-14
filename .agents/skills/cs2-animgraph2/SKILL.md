---
name: cs2-animgraph2
description: 开发或维护 CS2 AnimGraph2 编辑器，导入、修复和编译 .vnmgraph，排查 resourcecompiler 类型注册和反编译字段兼容问题。适用于节点模板、schema 默认值及 VPK 资源验证，不用于普通 .NET 开发或原生插件调试。
---

# CS2 AnimGraph2 编辑与编译

以真实资源、最新 schema 和官方编译器结果为依据。反编译成功不代表源文档能原样重编译；编译成功不代表动画行为与原资源等价。

## 本机入口

- 编辑器仓库：`C:\Users\Administrator\Desktop\git_station\CS2-AG2Editor`，.NET 10 / WPF。
- Source2Viewer CLI：`C:\Users\Administrator\Desktop\Source2Viewer-cli\Source2Viewer-CLI.exe`。先查看本机 `--help`，优先使用现成 CLI，不为读取资源额外启动 GUI。
- CS2 根目录：`C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive`。下文路径相对此目录。
- 编译器：`game\bin\win64\resourcecompiler.exe`。
- 资源包：`game\csgo\pak01_dir.vpk`。
- 测试工程：`content\csgo_addons\ag2_test`；输出在 `game\csgo_addons\ag2_test`。先确认现场路径存在，不把旧的测试位置用于无关任务。

## 证据优先级

1. 分析 CS2 DLL 前刷新 schema：`py C:\Users\Administrator\cs2_schema\update.py`。开发/迁移模板时也应先确认 schema 是否已刷新。脚本按 `https://s2v.app/SchemaExplorer/llms.txt` 解析带哈希的游戏 JSON 地址；不写死下载 URL、不爬站、不把完整 JSON 放入上下文。
2. schema 注册类型按 `(module, name)` 区分；跨类型引用不要过滤掉其他 module。采用 **schema > SDK > 二进制证据 > 推断**。本地表为 `C:\Users\Administrator\cs2_schema\cs2.json`。
3. SDK：`C:\Users\Administrator\Desktop\git_station\CS2-NextNPC\source2sdk`，只读。查表中缺少完整布局的容器或引擎内部类型时再查它；不得改头文件、构建或更新其 submodule。
4. 如需查 IDA，按当前项目 AGENTS.md 的 Nexus 流程从 `%APPDATA%\Hex-Rays\IDA Pro\nexus\instances\*.json` 选择目标数据库；不写死端口、不打印 token。使用已有 Class Informer 命名，不自行遍历 RTTI；限制枚举数量和输出。
5. DLL 中有运行时节点或编译器名称，只证明存在相关证据，不自动证明编辑器默认值完整、文件类型已注册或某个具体源文件能编译。

## 分层排查编译失败

### `Failed to find compiler for file`

这是后端选择阶段的问题，先不修改图内容。

- 用 `-v` 核实 ContentRoot、ModName、RelativePath 和搜索路径。可显式指定 `-game <根目录>\game\csgo -addon ag2_test -nop4`；检查实际输出，不把加参数当作已解决。
- 检查 `game\bin\assettypes_common.txt` 是否有 `m_Ext = "vnmgraph"` 及 `m_CompilerIdentifier = "CompileNmGraph"`。
- 2026-11-15 已验证：本机 DLL 有 CompileNmGraph，但 common 配置缺少 AG2 注册。工具在 `Plat_IsRunningOnCustomerMachine()` 为真时跳过 `assettypes_internal.txt`；因此仅创建 internal 文件无效。此为已验证构建的行为，游戏更新后需重新核对，不能推广到所有 Source 2 工具。
- 如用户的修复任务需要补注册，先按字节备份原文件，再只修改 `assettypes` 中缺失的条目，避免重复注册、覆盖已有配置或替换整个文件。不修改 DLL。说明这是游戏安装目录中的全局工具配置，Steam 校验/更新可能覆盖它。
- 最小注册关系及回退证据见 [本机验证记录](references/verified-findings.md)。这份最小配置仅验证了 graph 编译入口，不是 Valve 内部配置的完整副本，也没有验证从源文件编译所有 clip/skeleton 的流程。

### 已进入编译：`No chain end bone set for variation: Default!`

先检查 `CnmGraphDocChainLookatNode::CData` 的字段名，而不是直接猜骨骼缺失。**类名中的 `Cnm` 大小写就是实际名称。**

| 旧反编译字段 | 当前已验证的 schema 字段 |
|---|---|
| `m_chainEndBoneName` | `m_endEffectorBoneName` |
| `m_chainForwardDir` | `m_endEffectorForwardAxis` |

- 修改前用最新 schema 复核映射，并备份用户的原始源文档。
- 仅迁移上述数据类中的键，覆盖默认变体和 overrides；保留骨骼名称、向量、链长等原值。不全文件盲目替换字符串，不擅自把骨骼设为 `head`。
- 已存在新字段时：相同值可移除冗余旧字段；不同值必须报告冲突，不猜测取舍。先检查整个迁移范围再修改，避免部分迁移。
- 仓库已有 `src/AG2.Core/GraphCompatibility.cs`，优先复用，迁移应幂等。直接打开源文件不会自动改盘；“兼容修复”可撤销并在保存后生效。VPK/编译文件导入、模板实例化会应用已知迁移。
- 修复此项后继续看官方编译器的新错误，不能预先承诺其他图也只需这两个更名。

## 节点目录的注意事项

- `MGetKV3ClassDefaults` 可能只包含派生类增量，需沿 schema 父类合并；不能把缺少字段直接理解为字段不存在。
- 节点类名有 `CNmGraphDoc...` 和 `CnmGraphDoc...` 等实际大小写，枚举时别因前缀大小写遗漏类型；写入 `_class` 时保留真实大小写。
- 抽象类、没有具体值类型的通用基类、只有运行时符号而无编辑配置的类型，不应伪装为可创建模板。
- 默认模板与 VPK 实例预设分开。实例携带资源路径、参数 GUID 等上下文；展示来源并提示重新绑定。模板数量不等于节点类型数量。
- 为新实例的节点、引脚和子图生成独立 GUID，重映射内部引用；不要改写语义性的 variation ID，也不要把跨图外部引用当作内部引用重写。
- 构建工具：`tools/AG2.CatalogBuilder`；证据脚本：`tools/capture_catalog_evidence.py`；内置数据：`src/AG2.Core/Data/node-catalog.json`。刷新时使用空提取目录，避免旧资源混入。

## 验证与交付

- 用官方编译器实际编译用户指定的测试源文件。区分 `compiled`、`skipped` 和 `failed`；文件存在或进程启动不算成功，避免把旧产物当新产物。
- 验证新产物路径、时间、大小，并用 Source2Viewer 读取资源类型/块。单独说明是否完成游戏内行为验证。
- 涉及代码修改时运行 `dotnet build CS2-AG2Editor.slnx -c Release` 和 `dotnet run --project tests/AG2.Tests -c Release`；真实资源可作为测试参数追加，不能因单元测试通过就宣称官方编译已成功。
- 明确报告修改了哪些源文件/工具配置、备份在哪里、当前编译结果和未验证项；更新过时的项目说明。
- 原始 VPK、提取资源、完整 schema、token、本机缓存和构建产物不提交。`.local/`、`bin/`、`obj/` 已忽略。只在用户授权的提交/推送范围内操作 Git；使用本 skill 本身不授权发布或推送。
