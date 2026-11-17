# CS2 AnimGraph 2 Editor

基于 **.NET 10 / WPF** 的 Windows 桌面编辑器。编辑 Source 2 Viewer 反编译出的真实 `CNmGraphDocument` / `.vnmgraph`，提供类似蓝图的节点画布。独立模型预览程序使用 **.NET 11、OpenTK 和 Source2Viewer 的 ValveResourceFormat.Renderer**。

## 启动

安装 .NET 10 SDK（Windows），在仓库目录运行：

```powershell
.\build.ps1
.\.build\AG2.Editor.exe
```

脚本构建 Release 版本，输出到仓库根目录的 `.build`（已忽略，不提交 Git）。所有构建均以根目录 `build.ps1` 为入口。预览程序输出到 `.build/preview`，携带自己的 .NET 11 运行时；首次构建会恢复 NuGet 依赖，缺少 .NET 11 SDK 时会通过微软安装脚本安装到仓库的 `.local/dotnet11`，不改变系统 SDK。支持以第一个命令行参数传入 `.vnmgraph` 源文档。

## 工作流程

1. 点击 **工具设置**，配置 Source2Viewer CLI、resourcecompiler 和 game 目录。默认值匹配最初开发机器，其他电脑需修改。设置保存在 `%LOCALAPPDATA%/CS2-AG2Editor/settings.json`。
2. 点击 **打开** 或拖入 `.vnmgraph` 源文件。用 **打开** 选择已解包的 `.vnmgraph_c` 时，编辑器会调用 Source2Viewer CLI 反编译。反编译缓存放在 LocalAppData，编辑后另存为源文件。
3. 在左侧树选择子图，或双击带子图的节点。`Esc` 按访问历史逐次返回上一个图，恢复原来的画布位置、缩放和选中节点；拖动或连线过程中第一次 `Esc` 结束当前操作。中键/右键拖动画布，滚轮缩放，`F` 适应画布。打开文档和切换子图时使用文件中的节点坐标。点击“适应画布”左侧的“自动布局”可整理当前子图，按数据流从左到右布局，优先对齐 Pose 主链的实际引脚位置，参数分支靠近使用它们的节点，并反复调整分支顺序以减少交叉。独立区域分别布局后组合，未连接节点单独成组；循环只影响所在区域，无连线数据流图使用网格。状态机按入口和状态转换关系独立布局：入口状态标记 Entry，转换卡片放在相应状态之间，回跳放在外侧，自循环与双向转换使用带方向箭头的避障折线。入口覆盖节点靠近入口，全局转换节点单独摆放；未从入口到达的状态另组布局。选中转换卡片会高亮其两段连线，双击仍进入条件子图；条件子图沿用数据流布局。布局变更会更新节点的 `m_position` 并记为一次可撤销的编辑，保存时写入文件。切换子图、编辑和撤销/重做沿用当前坐标，重新打开文档时读取已保存坐标。新增和复制节点时不自动布局，也不移动或缩放画布。模板拖入画布时显示跟随鼠标的半透明节点，松开左键后在预览位置创建；移出画布或按 Esc 取消时不创建。简单单输入/单输出比较节点显示为紧凑卡片。所有节点均可直接左键拖动，位置变更支持撤销并保存到 `m_position`。右键单击节点可选择“复制”“删除”；FlowNode 及其派生节点还提供“添加输入”“添加输出”，在子菜单中选择引脚类型即可创建。右键引脚可“重命名”“设置类型”或“删除引脚”；重命名只修改名称，“设置类型”子菜单勾选当前类型，切换时仅清理不匹配的连线，类型与连线变更可一起撤销；删除会同时清理关联连线；引脚增删支持撤销、重做和保存。右键拖动仍可平移画布；输出引脚拖到输入引脚连线；单击连线可橙色高亮选中，按 Delete 或 Backspace 删除连线，支持撤销和重做，点击节点或空白处取消连线选中；`Alt+单击` 引脚断开该引脚所有连线。
4. 属性面板中，“别名”和 m_ID 置顶，其余已知字段按 schema 成员偏移升序显示；嵌套对象和数组结构体同样排序，未收录字段保留相对顺序放在末尾，不改变 KV3 文档字段顺序。普通字符串直接输入文本，无需外层双引号，空字符串显示为空白；保存时自动保留 KV3 字符串的引号和转义。布尔属性通过下拉框选择 `false` 或 `true`。已知枚举属性标为 `<Enum>`，通过同样的下拉框选择枚举成员；未知旧值保留显示，选择新值前不修改文档。其他原始 KV3 值（如带 `resource:` 标记的资源引用）保持原语法，数组保留方括号。文本框在离开时应用，下拉框在选择时应用。顶部“KV3预览”位于“校验”左侧，使用 Windows 默认关联程序打开 KV3：已有保存路径的文档直接打开原 `.vnmgraph`，有未保存修改时先保存，保存失败则停止预览；尚未指定保存路径的新文档才将当前内容写入系统临时目录 `CS2-AG2Editor/previews` 下的临时文件。外部编辑文件后需重新打开该文件才能将更改载入编辑器。
5. 节点模板面板使用内置的 **130 个 Schema 节点模板**。可按分类筛选或搜索。不适用于当前图的模板显示为灰色，仍可单击查看只读属性；左下角显示分类和适用图类型。单击模板可在右侧预览只读属性，按住左键拖入画布可预览半透明节点，松开后在当前位置添加并显示可编辑属性，画布保持当前位置与缩放。模板同时覆盖 CNmGraphDoc / CnmGraphDoc 类名，优先使用 schema 默认值，缺失字段按类型初始化，并合并继承字段；内部节点、引脚、子图分配新 GUID。状态和状态机按图类型限制插入，高级状态转换可通过属性或外部编辑源 KV3 文件后重新打开进行配置。详见 [节点库来源与更新](docs/node-catalog.md)。
6. `Ctrl+S` 保存，`Ctrl+Z/Y` 撤销/重做（保留当前子图的位置、缩放及仍存在的选中节点），`Ctrl+D` 复制，`Delete` 删除节点。保存先写临时文件再替换目标文件。最多保留 40 次编辑快照。
7. **兼容修复**可迁移已确认的 Chain Lookat 旧字段名，并将 State 节点空字符串形式的 `m_cloneStateVersion` 修正为零 UUID（该字段为 `V_uuid_t`，空字符串会被编译器拒绝）。已有非空版本值保持不变，修复支持撤销。打开已解包的编译文件及创建模板时自动应用修复；已有源文件可手动点击 **兼容修复**，保存后生效。若新旧字段同时存在且值冲突，则停止修复。StateMachine 和 State 默认模板内已连接 `ReferencePose → Result`，可以直接替换为实际动画。StateMachine 插入外层图后仍需连接到该图的姿势输出；创建模板不会改接已有图的输出。
8. **校验**检查重复 GUID、连线端点和引脚类型；新建连线还检查环路、输入占用和输出多连接限制。**编译**保存文档并调用官方编译器，异步显示标准输出、错误和退出码，可取消。

## 模型预览

点击 **KV3预览** 右侧的 **模型预览**，在独立窗口中选择 `.vmdl_c` 模型。编辑图后自动编译当前快照并更新动画，支持参数调整、暂停、重播、播放速度和相机操作；编译失败时保留上次成功的预览。图需保存到工程 `content` 目录，预览不会覆盖原文件。详见 [模型预览使用说明](docs/model-preview.md)。

## 编译状态与当前边界

这是可运行的源文档节点编辑器，尚不是 Valve 内部 AnimGraph2 工具的完整替代品。模型预览使用 Source2Viewer 的 AnimGraph2 求值器，不运行 CS2 引擎，隐藏节点、游戏实体交互和部分动画行为的支持取决于该运行时；最终行为需在游戏中验证。尚无专用变体/状态转换设计器。节点目录来自 schema、DLL 符号和实际资源，但并不保证覆盖所有引擎隐藏类型及合法上下文。新建空图需要补齐骨架、动画源和最终 Pose Result；结构校验不能替代引擎语义检查。

**已定位并修复本机编译器识别问题**：2026-11-15 确认 `resourcecompiler.dll` 包含 `CompileNmGraph`，但 `game/bin/assettypes_common.txt` 缺少 AG2 类型注册。备份并补充注册后，发现反编译文件的 `m_chainEndBoneName` / `m_chainForwardDir` 与当前 schema 的 `m_endEffectorBoneName` / `m_endEffectorForwardAxis` 不一致。修正 chicken 中两处节点的四个字段名后，官方编译器已返回 `OK: 1 compiled, 0 failed`，生成的 `.vnmgraph_c` 可由 Source2Viewer 读取；尚未完成游戏内行为验证。详情见 [编译器诊断](docs/compiler-diagnostics.md)。编译输出位置由 Valve 的 content/game 工程映射决定。

KV3 读写保留字段顺序、未知字段、标量文本精度、资源类型注解及文档头，但规范化缩进并移除普通注释；不是字节级往返。解析器针对已验证的 AnimGraph2 文本文档，不是覆盖所有 KV3 编码的通用库；二进制文件必须先经过 Source2Viewer。遇到不支持的语法会报错，不应以手动删字段的方式绕过。

## 验证

无需测试框架依赖：

```powershell
.\build.ps1
dotnet ./.build/AG2.Tests.dll
# 本地提取资源后可追加真实文件路径：
dotnet ./.build/AG2.Tests.dll .local/extracted/animation/graphs/chicken/chicken.vnmgraph .local/extracted/animation/graphs/worldmodel/worldmodel.vnmgraph
```

已验证 chicken：307 子图 / 1,271 节点 / 845 数据流连线；worldmodel：765 子图 / 3,028 节点 / 2,135 连线。测试包含 KV3 往返、全部字段节点数量保留、无效语法拒绝、资源注解、引脚类型、环路拒绝和复制 GUID 重映射。桌面实测节点拖动、属性显示和撤销恢复。

## 目录与提交

- `src/AG2.Core`：KV3 AST/解析器、图结构操作与校验。
- `src/AG2.Editor`：WPF 画布、属性面板、文件工作流与外部工具进程。
- `src/AG2.Preview`：独立的模型渲染、AnimGraph2 播放与自动编译预览窗口。
- `tests/AG2.Tests`：无第三方依赖的回归测试控制台。
- `.local`：本机测试资源，已忽略；不提交 Valve 资源或外部程序。

`.gitignore` 排除 bin/obj、IDE 缓存、提取资源、编译产物、日志、临时文件和本地设置。仓库不包含 Valve 游戏资源或编译器。预览程序构建时从 NuGet 获取 Source2Viewer 的开源渲染库；内置环境光贴图使用 CC0 许可，详见 [第三方说明](src/AG2.Preview/THIRD_PARTY_NOTICES.md)。

格式依据：本机 Source2Viewer CLI 对用户提供 VPK 的反编译输出，以及 [ValveResourceFormat 格式支持文档](https://github.com/ValveResourceFormat/ValveResourceFormat/blob/master/docs/guides/format-support.md)。节点库还使用新下载的 CS2 schema 默认值以及 animationsystem.dll 中已有的 Class Informer 虚表命名作为证据。未修改 SDK/IDA 数据库，也未推断内存布局。
