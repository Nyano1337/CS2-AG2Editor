# 节点目录的来源与更新

目录嵌入 `AG2.Core/Data/node-catalog.json`，启动即可使用，无需先打开 chicken/worldmodel，也不依赖开发者机器上的缓存。

2026-11-15 的证据：

- Schema revision `11228971`，游戏数据日期 `Nov 11 2026`；来源 https://s2v.app/SchemaExplorer/cs2 ，按 llms.txt 下载完整 JSON。
- 127 个 `animdoclib::CNmGraphDoc*Node` 类，合并父类 `MGetKV3ClassDefaults` 后提供 **116 个具体节点默认模板**。7 个 abstract 类和 4 个缺少具体值类型的通用基类仅展示类型。
- CS2 `pak01_dir.vpk` 反编译 **232 个 `.vnmgraph`**，遍历 **70,832 个节点实例**，观察到 **80 个编辑节点类型**；按类、输入/输出引脚布局及操作符等区分，提供 **442 个 VPK 实例预设**。同类型预设不是新增节点类型。
- IDA 中 `animationsystem.dll` 的输入 MD5：`7e408b152fd68a97826aaf9dd117d979`，imagebase `0x180000000`。直接读取已命名的虚表符号，未自行解析 RTTI、未修改 IDB/SDK。
- 示例：`CNmFloatMathNode::CDefinition` 虚表 `0x180699f58`；`CNmBlend2DNode::CDefinition` `0x18069f238`；`CNmTwoBoneIKNode::CDefinition` `0x1806a1810`。完整匹配符号及地址在每个目录项的 `RuntimeSymbols` 中。

编辑节点与运行时节点不是一一对应。目录中的运行时证据按名称或参数类名次序匹配，仅供追踪；16 个未匹配的运行时类型显示在“全部 / 运行时证据”中，不能直接创建。SDK 中未查到对应 `CNmGraphDoc*` 声明，默认模板以 schema 为准。没有推断或重建内存结构。

## 使用

节点模板面板提供 Schema 默认、VPK 实例、当前文档和全部四种来源，以及分类和文本搜索。详情显示来源、出现次数、适用图类型和 DLL 地址。

建议先选择 Schema 默认；VPK 实例带有实际资源路径、参数 UUID、事件等原图配置，插入后需按目标图重新绑定。图类型限制优先采用 VPK 观察结果；未观察到的节点仅做保守的 FlowGraph / Pose 检查，不代表已穷尽引擎的合法使用上下文。

从默认模板创建时为节点、引脚和嵌套子图分配独立 GUID；含单个状态的默认状态机还会绑定该状态的 entry / override 引用。抽象类和通用基类禁止创建。资源路径、参数选择、完整状态转移和引擎语义仍需配置并由可用的 Valve 编译器检查。

## 重新生成

先刷新 schema（开发机器上使用 `py C:\Users\Administrator\cs2_schema\update.py`），并确保 animationsystem.dll 数据库的 Nexus 已启动。以下命令在仓库根目录运行，工具路径按本机调整：

```powershell
py tools/capture_catalog_evidence.py --schema C:\Users\Administrator\cs2_schema\cs2.json
& 'C:\Users\Administrator\Desktop\Source2Viewer-cli\Source2Viewer-CLI.exe' -i 'C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\csgo\pak01_dir.vpk' -e vnmgraph_c -d -o .local/all-graphs -q
dotnet run --project tools/AG2.CatalogBuilder -c Release -- .local/schema-nodes.json .local/ida-nodes.json .local/all-graphs src/AG2.Core/Data/node-catalog.json
dotnet build CS2-AG2Editor.slnx -c Release
dotnet run --project tests/AG2.Tests -c Release
```

游戏更新时使用空的提取目录，避免旧资源混入统计。`--instances` 可以覆盖 Nexus 实例目录；抓取脚本不输出 token。原始资源、完整 schema 和 IDA 本机路径保存在忽略的 `.local` 中；提交的目录保留节点配置片段、相对资源路径、revision 和符号地址，不打包游戏二进制。

生成器从 schema 默认值和真实 VPK 节点生成数据；普通使用和编译不需要 Python、IDA 或 SDK。默认值与实例参数保留原样，不将资源实例伪称为通用默认值。现有官方编译器限制仍然适用，目录测试不能替代游戏内运行验证。
