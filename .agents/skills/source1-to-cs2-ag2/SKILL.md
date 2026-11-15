---
name: source1-to-cs2-ag2
description: 将 Source 1 角色模型和已有动作迁移为 CS2 自定义模型与 AnimGraph 2 资源。用于 L4D2 等模型的 Blender 导入、骨名与 Action 路径修正、模型和动画 DMX 导出，以及 ModelDoc 的 VMDL、VNMSKEL、VNMCLIP、VNMGRAPH 编译与验证。
---

# 将 Source 1 模型和动画迁移到 CS2

保留原角色的骨架、蒙皮和动作。在目标 CS2 addon 中建立模型与 AG2 资源的引用关系。若目标是替换 CS2 PlayerPawn 或复用另一角色的现成动画图，先确认对方的骨架、动画和控制参数契约，再判断是否需要重定向。

有些工程已经完成了导入或编译。先盘点 Blender 原工程、现有 DMX、相关文档的实际引用和最新编译产物，从断点继续。解释操作、只读排查、修改原项目分别按用户当前授权执行。用户要求在原 Blender 窗口操作时，按此操作并报告保存状态。

## Blender 和 DMX

1. **确认源模型与动作。** SourceIO 等支持 Source 1 的导入器可读取兼容的 `.mdl`。保留模型配套的 `.vvd`、`.vtx` 等文件和外置动画的 `.ani`，检查导入器实际读到了哪些 Action。动作库 `.mdl` 与模型 `.mdl` 可能分开。用 Action Editor 选中实际驱动网格的 Armature，确认动作、Action Slot、关键帧区间和可见网格的联动。
2. **确定统一骨名。** 对照目标编译后的 `.vmdl_c`、当前 Armature、骨架 DMX 和动画 DMX。只迁移已确认的名称差异，并检查名称冲突。Coach 的本地例子是 `ValveBiped.Bip01_Pelvis` 对应 `Bip01_Pelvis`。改名后核对蒙皮顶点组、附件和每条待导出 Action 的 F-Curve 路径。用修改后模型的实际播放验证。详见 [Blender 动作检查](references/coach-workflow.md#blender-动作检查)。
3. **从同一副骨架导出。** 导出一份带骨架、权重和网格的模型 DMX，以及每个目标 clip 对应的动画 DMX。模型 DMX 中兼容的骨架可以同时供 VMDL 和 VNMSKEL 读取。沿用已经验证的导出轴向、比例和 DMX 格式。保持源动作的采样速率，或者按目标速率重采样并检查时长。请求 30 FPS 时在输出属性确认 30 FPS，导出后用 clip 的帧数和时长验算。批量导出时核对每条 Action 对应的文件。

## ModelDoc 和 AG2

1. **挂载模型。** 在现有 VMDL 的 `RenderMeshFile` 指向模型 DMX，保留材质和已有的模型配置。需要传统模型序列供 ModelDoc 预览时，在 `AnimationList` 的序列中指定动画 DMX。AG2 播放使用下面的 clip 和 graph。
2. **建立骨架文档。** `CNmSkeletonDocument.m_sourceFilename` 指向含有骨架、参考姿势和正确骨名的 DMX。检查 `m_rootBoneName` 如何影响参考姿势和 root motion。编译后把 `m_boneIDs`、根骨和 `m_modelSpaceReferencePose` 和模型的同名骨作比较。直接选骨盆作根可能把骨盆平移归零。Coach 验证过留空后生成独立原点根，保留骨盆高度。已有专用根骨或依赖 root motion 的资产按其数据和用途选择。
3. **建立 clip。** `CNmClipDocument.m_sourceFilename` 指向对应动作 DMX，`m_animationSkeletonName` 指向同一 `.vnmskel`。ModelDoc 的 **Create AnimGraph2 → Convert Anim Sequences to Clips** 可用作生成入口。检查实际落盘的源文件和编译结果。编译通过后检查帧数、时长和动态姿势数据。空的 `m_compressedPoseData` 在静态 clip 中可成立，预期会动的 clip 则要继续检查骨名、Action 导出和帧范围。
4. **编写并挂载图。** 将图的 `Default` variation 绑定目标 `.vnmskel`，从 Clip 节点把姿势接到 Pose Result。需要多状态时，参考本机已编译的相近图，按目标状态与控制参数构建状态机。可借用 Chicken 的状态、全局过渡和参数引用结构，替换所有资源引用并重映射图、节点、引脚、连接和状态 GUID。VMDL 用 `NmSkeletonList → NmSkeletonReference` 挂载骨架，在 `AnimGraph2List` 下添加图。若实体通过 Identifier 选图，添加普通 `AnimGraph2` 节点，在 `Name` 填对应标识。Coach 使用 `worldmodel`，详见 [ModelDoc 的 AnimGraph2 Identifier](references/coach-workflow.md#modeldoc-的-animgraph2-identifier)。图中控制参数的名称、类型、值需和驱动它的代码或预览输入一致。

使用 addon 内相对资源路径，源文件在 `content/csgo_addons/<addon>`，编译产物在 `game/csgo_addons/<addon>`。核对引用的真实扩展名，尤其是 Blender 导出重复追加 `.dmx` 的情况。

## 编译和验收

- 用当前安装的 `resourcecompiler.exe` 依次构建 `.vnmskel`、实际引用的 `.vnmclip`、`.vnmgraph`。按依赖检查重编 `.vmdl`。用 `-game`、`-addon`、`-nop4`、`-v` 明确工程，必要时用 `-fshallow` 实际重编指定资源。覆盖现有源文档前保留可回退的备份。
- 以编译器实际的 `Wrote to` 和 `compiled / failed / skipped` 为准。核对生成路径、时间和资源类型。若命令行与 ModelDoc 结果不同，查看实际编译错误和资产搜索路径。 `Unrecognized tool 'animgraph2_editor'` 涉及工具入口，骨架或图的编译失败需要看对应资源日志。
- 用 Source2Viewer CLI 的 `-i <file> -b DATA` 检查骨名、clip 数据和图的状态机、根节点及资源引用。必要时读取 VMDL 的 `CTRL` 检查 `m_animGraph2Refs`。编辑器里模型的旧 Sequence 正常播放时，仍要单独验证 AG2 动作切换。报告已验证的范围和剩余问题。
- 使用 [Coach 实测记录与排查表](references/coach-workflow.md) 查精确命令、已验证配置和典型失败。工作区提供 `cs2-animgraph2` 技能时，可用它继续排查类型注册、schema 和反编译字段差异。
