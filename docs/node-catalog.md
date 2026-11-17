# 节点目录的来源与更新

目录嵌入 `AG2.Core/Data/node-catalog.json`，启动即可使用，无需先打开 chicken/worldmodel，也不依赖开发者机器上的缓存。

2026-11-18 更新：

- Schema revision `11228971`，游戏数据日期 `Nov 11 2026`；来源 https://s2v.app/SchemaExplorer/cs2 ，按 llms.txt 下载完整 JSON。
- 141 个 `animdoclib::CNmGraphDoc*Node` / `CnmGraphDoc*Node` 类，提供 **130 个具体节点模板**。模板优先保留 schema 默认值，缺失字段按类型初始化，并包含继承成员。7 个抽象类和 4 个缺少具体值类型的通用基类作为类型记录保留在目录中。
- CS2 `pak01_dir.vpk` 反编译 **232 个 `.vnmgraph`**，遍历 **70,832 个节点实例**，观察到 **80 个编辑节点类型**；按类、输入/输出引脚布局及操作符等区分，提供 **442 个 VPK 实例预设**。同类型预设不是新增节点类型。
- DLL 名称证据沿用 2026-11-15 的 IDA 快照，本次未重新分析当前 DLL；该快照中 `animationsystem.dll` 的输入 MD5：`7e408b152fd68a97826aaf9dd117d979`，imagebase `0x180000000`。直接读取已命名的虚表符号，未自行解析 RTTI、未修改 IDB/SDK。
- 示例：`CNmFloatMathNode::CDefinition` 虚表 `0x180699f58`；`CNmBlend2DNode::CDefinition` `0x18069f238`；`CNmTwoBoneIKNode::CDefinition` `0x1806a1810`。完整匹配符号及地址在每个目录项的 `RuntimeSymbols` 中。

编辑节点与运行时节点不是一一对应。目录中的运行时证据按名称或参数类名次序匹配，用于追踪。4 个未匹配的运行时类型记录在目录的 `RuntimeOnly` 字段。SDK 中未查到对应 `CNmGraphDoc*` 声明，默认模板以 schema 为准。没有推断或重建内存结构。

缺省初始化：整数为 `0`、浮点数为 `0.0`、布尔为 `false`、字符串为空、向量各分量为零、动态数组为空、指针为 `null`，结构体递归补齐。枚举优先使用数值为零的成员，没有零成员则保留数值 `0`。固定数组按声明长度初始化。节点身份 ID 在添加时生成，语义引用 UUID 不随意重新绑定。未知的特殊序列化类型会报告生成错误，不猜测其表示。

## 使用

画布的“自动布局”按连接关系分离独立区域，再分别进行分层布局。层级从输出端反推，让短参数分支靠近使用者；交替排序减少包含跨层连接的交叉，以实际引脚高度对齐连接，并按节点高度保留间隔。最长 Pose 链优先保持水平，多条同样长的 Pose 分支选择居中的分支作为对齐基准。布局不保证消除所有交叉，也不新增 reroute 节点。未连接节点集中为网格，循环区域单独回退为网格，状态机沿用原有网格布局。算法仅在主动整理时应用，一次操作可撤销，重复整理相同图不会产生额外撤销记录。

节点模板面板列出所有可创建的 Schema 具体节点模板（包括缺少默认值时由类型初始化的模板），提供分类筛选和文本搜索。列表下方显示所选模板的分类，右侧显示只读属性。将模板拖到画布即可创建节点并编辑它的属性。

变体节点的 `m_pDefaultVariationData` 默认展开，按实际 `CData` 对象显示字段。`m_overrides` 中已有的覆盖项及嵌套对象、数组也可逐层展开。展开字段中的字符串直接输入，布尔值和已知枚举使用下拉框；嵌套 `_class` 隐藏，类名可通过 Object 标题的悬停提示查看，节点自身的 `m_ID` 只读。字段修改支持撤销和重做。

其他内嵌对象和结构体也按字段逐层展开，包括没有 `_class` 的 `m_inputTimeRemapRange`，可分别编辑 `m_flMin`、`m_flMax`。模板预览中的子字段保持只读。

属性面板把 `m_name`（别名）和 `m_ID` 依次置顶，其余已知字段严格按成员偏移升序显示，合并继承字段。内嵌对象优先使用实际 `_class` 的布局；没有 `_class` 的结构体使用字段或数组元素的声明类型。布局元数据位于 `AG2.Core/Data/property-layouts.json`，来自 schema revision `11228971`，包含 185 个节点及相关类。可运行 `./tools/export-property-layouts.ps1 -Schema <cs2.json路径>` 更新。没有偏移证据的字段保留源顺序放在末尾，不猜测偏移。排序仅作用于显示，不重排 KV3 文档和数组元素。

属性面板中的 `CUtlVector` 字段在名称旁提供“＋”，按 schema 元素类型创建默认值，支持空数组、事件和选项结构体、字符串及数值列表。新增变体覆盖项会复制当前节点的默认变体数据，随后可填写 `m_variationID` 并调整覆盖字段。每个元素编号旁提供“×”用于删除，删除后自动更新编号。增删支持撤销和重做，模板预览中的按钮禁用。固定长度的坐标、向量字段沿用固定长度。

数组字段元数据内置于 `AG2.Core/Data/array-fields.json`，来源为 schema revision `11228971`。刷新 schema 后，运行 `./tools/export-array-fields.ps1 -Schema <cs2.json路径>` 可重新生成。结构体中的事件 `m_ID` 可编辑，节点自身的 `m_ID` 只读。

枚举字段元数据内置于 `AG2.Core/Data/enum-fields.json`，来源为 schema revision `11228971`，包含 63 个类的枚举字段。导出时按模块和类名解析父类字段及跨模块枚举，使用完整成员列表，不按属性名猜测。刷新 schema 后运行 `./tools/export-enum-fields.ps1 -Schema <cs2.json路径>` 可重新生成。枚举属性显示为 `<Enum>`，沿用布尔下拉框的尺寸和样式。已加载文档中的未知值保留为“未知值”选项；选择成员时保持原来的字符串、裸符号或数字表示，不在查看属性时改写 KV3。

FlowNode 的节点右键菜单提供“添加输入”“添加输出”，子菜单列出 `NmGraphValueType_t` 中除 `Unknown` 外的类型。新增引脚使用唯一 GUID、自动生成的 `Input N` / `Output N` 名称，并标记为动态引脚；其他字段沿用 `NmGraphDocPin_t` 的 schema 默认值。右键引脚可重命名，弹窗默认填入当前名称，Enter 确认、Esc 取消；只修改名称，不改引脚 ID、类型及连线。“设置类型”子菜单显示可选类型并勾选当前类型，切换时保留引脚名称、ID 和其他标记，仅移除与新类型不兼容的关联连线；类型和连线变更共用一次撤销记录。也可删除引脚及当前图中相关连线。这些操作均可一次撤销或重做；取消重命名或名称未变时不产生修改记录。引脚数量变化会重新计算节点尺寸，不重新布局整个画布。

FlowNode 继承关系、引脚类型和默认值内置于 `AG2.Core/Data/pin-metadata.json`，可通过 `./tools/export-pin-metadata.ps1 -Schema <cs2.json路径>` 更新。数组可编辑不代表每一种节点都能编译任意引脚组合；特定节点所需的引脚数量、顺序、类型和相关配置仍由官方编译器检查。

目录保留 VPK 实例供分析。图类型限制优先采用 VPK 观察结果。未观察到的节点使用保守的 FlowGraph / Pose 检查，实际支持的上下文由编译器确认。

从默认模板创建时为节点、引脚和嵌套子图分配独立 GUID；含单个状态的默认状态机还会绑定该状态的 entry / override 引用。抽象类和通用基类禁止创建。资源路径、参数选择、完整状态转移和引擎语义仍需配置并由可用的 Valve 编译器检查。

## 重新生成

先刷新 schema（开发机器上使用 `py C:\Users\Administrator\cs2_schema\update.py`），并确保 animationsystem.dll 数据库的 Nexus 已启动。以下命令在仓库根目录运行，工具路径按本机调整：

```powershell
py tools/capture_catalog_evidence.py --schema C:\Users\Administrator\cs2_schema\cs2.json
& 'C:\Users\Administrator\Desktop\Source2Viewer-cli\Source2Viewer-CLI.exe' -i 'C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\csgo\pak01_dir.vpk' -e vnmgraph_c -d -o .local/all-graphs -q
./build.ps1
dotnet ./.build/AG2.CatalogBuilder.dll C:\Users\Administrator\cs2_schema\cs2.json .local/ida-nodes.json .local/all-graphs src/AG2.Core/Data/node-catalog.json
./tools/export-array-fields.ps1 -Schema C:\Users\Administrator\cs2_schema\cs2.json
./tools/export-enum-fields.ps1 -Schema C:\Users\Administrator\cs2_schema\cs2.json
./tools/export-pin-metadata.ps1 -Schema C:\Users\Administrator\cs2_schema\cs2.json
./tools/export-property-layouts.ps1 -Schema C:\Users\Administrator\cs2_schema\cs2.json
./build.ps1
dotnet ./.build/AG2.Tests.dll
```

游戏更新时使用空的提取目录，避免旧资源混入统计。`--instances` 可以覆盖 Nexus 实例目录；抓取脚本不输出 token。原始资源、完整 schema 和 IDA 本机路径保存在忽略的 `.local` 中；提交的目录保留节点配置片段、相对资源路径、revision 和符号地址，不打包游戏二进制。

生成器从 schema 默认值和真实 VPK 节点生成数据；普通使用和编译不需要 Python、IDA 或 SDK。默认值与实例参数保留原样，不将资源实例伪称为通用默认值。现有官方编译器限制仍然适用，目录测试不能替代游戏内运行验证。
