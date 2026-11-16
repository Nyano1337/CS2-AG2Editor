# 节点目录的来源与更新

目录嵌入 `AG2.Core/Data/node-catalog.json`，启动即可使用，无需先打开 chicken/worldmodel，也不依赖开发者机器上的缓存。

2026-11-15 的证据：

- Schema revision `11228971`，游戏数据日期 `Nov 11 2026`；来源 https://s2v.app/SchemaExplorer/cs2 ，按 llms.txt 下载完整 JSON。
- 127 个 `animdoclib::CNmGraphDoc*Node` 类，合并父类 `MGetKV3ClassDefaults` 后提供 **116 个具体节点默认模板**。7 个抽象类和 4 个缺少具体值类型的通用基类作为类型记录保留在目录中。
- CS2 `pak01_dir.vpk` 反编译 **232 个 `.vnmgraph`**，遍历 **70,832 个节点实例**，观察到 **80 个编辑节点类型**；按类、输入/输出引脚布局及操作符等区分，提供 **442 个 VPK 实例预设**。同类型预设不是新增节点类型。
- IDA 中 `animationsystem.dll` 的输入 MD5：`7e408b152fd68a97826aaf9dd117d979`，imagebase `0x180000000`。直接读取已命名的虚表符号，未自行解析 RTTI、未修改 IDB/SDK。
- 示例：`CNmFloatMathNode::CDefinition` 虚表 `0x180699f58`；`CNmBlend2DNode::CDefinition` `0x18069f238`；`CNmTwoBoneIKNode::CDefinition` `0x1806a1810`。完整匹配符号及地址在每个目录项的 `RuntimeSymbols` 中。

编辑节点与运行时节点不是一一对应。目录中的运行时证据按名称或参数类名次序匹配，用于追踪。16 个未匹配的运行时类型记录在目录的 `RuntimeOnly` 字段。SDK 中未查到对应 `CNmGraphDoc*` 声明，默认模板以 schema 为准。没有推断或重建内存结构。

## 使用

节点模板面板只列出可创建的 Schema 默认模板，提供分类筛选和文本搜索。列表下方显示所选模板的分类，右侧显示只读属性。将模板拖到画布即可创建节点并编辑它的属性。

变体节点的 `m_pDefaultVariationData` 默认展开，按实际 `CData` 对象显示字段。`m_overrides` 中已有的覆盖项及嵌套对象、数组也可逐层展开。展开字段中的字符串直接输入，布尔值和已知枚举使用下拉框；嵌套 `_class` 隐藏，类名可通过 Object 标题的悬停提示查看，节点自身的 `m_ID` 只读。字段修改支持撤销和重做。

其他内嵌对象和结构体也按字段逐层展开，包括没有 `_class` 的 `m_inputTimeRemapRange`，可分别编辑 `m_flMin`、`m_flMax`。模板预览中的子字段保持只读。

属性面板中的 `CUtlVector` 字段在名称旁提供“＋”，按 schema 元素类型创建默认值，支持空数组、事件和选项结构体、字符串及数值列表。新增变体覆盖项会复制当前节点的默认变体数据，随后可填写 `m_variationID` 并调整覆盖字段。每个元素编号旁提供“×”用于删除，删除后自动更新编号。增删支持撤销和重做，模板预览中的按钮禁用。固定长度的坐标、向量字段沿用固定长度。

数组字段元数据内置于 `AG2.Core/Data/array-fields.json`，来源为 schema revision `11228971`。刷新 schema 后，运行 `./tools/export-array-fields.ps1 -Schema <cs2.json路径>` 可重新生成。结构体中的事件 `m_ID` 可编辑，节点自身的 `m_ID` 只读。

枚举字段元数据内置于 `AG2.Core/Data/enum-fields.json`，来源为 schema revision `11228971`，包含 63 个类的枚举字段。导出时按模块和类名解析父类字段及跨模块枚举，使用完整成员列表，不按属性名猜测。刷新 schema 后运行 `./tools/export-enum-fields.ps1 -Schema <cs2.json路径>` 可重新生成。枚举属性显示为 `<Enum>`，沿用布尔下拉框的尺寸和样式。已加载文档中的未知值保留为“未知值”选项；选择成员时保持原来的字符串、裸符号或数字表示，不在查看属性时改写 KV3。

目录保留 VPK 实例供分析。图类型限制优先采用 VPK 观察结果。未观察到的节点使用保守的 FlowGraph / Pose 检查，实际支持的上下文由编译器确认。

从默认模板创建时为节点、引脚和嵌套子图分配独立 GUID；含单个状态的默认状态机还会绑定该状态的 entry / override 引用。抽象类和通用基类禁止创建。资源路径、参数选择、完整状态转移和引擎语义仍需配置并由可用的 Valve 编译器检查。

## 重新生成

先刷新 schema（开发机器上使用 `py C:\Users\Administrator\cs2_schema\update.py`），并确保 animationsystem.dll 数据库的 Nexus 已启动。以下命令在仓库根目录运行，工具路径按本机调整：

```powershell
py tools/capture_catalog_evidence.py --schema C:\Users\Administrator\cs2_schema\cs2.json
& 'C:\Users\Administrator\Desktop\Source2Viewer-cli\Source2Viewer-CLI.exe' -i 'C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\csgo\pak01_dir.vpk' -e vnmgraph_c -d -o .local/all-graphs -q
./build.ps1
dotnet ./.build/AG2.CatalogBuilder.dll .local/schema-nodes.json .local/ida-nodes.json .local/all-graphs src/AG2.Core/Data/node-catalog.json
./tools/export-array-fields.ps1 -Schema C:\Users\Administrator\cs2_schema\cs2.json
./tools/export-enum-fields.ps1 -Schema C:\Users\Administrator\cs2_schema\cs2.json
./build.ps1
dotnet ./.build/AG2.Tests.dll
```

游戏更新时使用空的提取目录，避免旧资源混入统计。`--instances` 可以覆盖 Nexus 实例目录；抓取脚本不输出 token。原始资源、完整 schema 和 IDA 本机路径保存在忽略的 `.local` 中；提交的目录保留节点配置片段、相对资源路径、revision 和符号地址，不打包游戏二进制。

生成器从 schema 默认值和真实 VPK 节点生成数据；普通使用和编译不需要 Python、IDA 或 SDK。默认值与实例参数保留原样，不将资源实例伪称为通用默认值。现有官方编译器限制仍然适用，目录测试不能替代游戏内运行验证。
