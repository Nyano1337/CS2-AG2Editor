# Coach 从 L4D2 迁移到 CS2

这是已验证案例。复用骨名、根骨、图参数或导出设置前，先核对当前资产。资源编译与 Blender 动作验证已经完成，游戏内状态切换未实测。

## Blender 动作检查

- Coach 的 Source 1 模型来自 `survivor_coach.mdl`，动作库使用 `anim_coach.mdl` 与 `anim_coach.ani`。导出端使用 Blender 中实际驱动网格的 `survivor_coach_ARM`，目标 Action 为 `idle_standing_rifle`、`a_WalkN_Rifle`、`a_RunN_Rifle`。
- 在 Blender 5.3 中，用 Pose Mode 选中目标骨骼后按 `Ctrl+F2`，可以对 **Bones** 做查找／替换。Coach 对 `ValveBiped.` 使用字面查找、空替换。检查骨盆、手指和脚趾等骨骼的实际结果。
- 旧 Action 可能还保留 `pose.bones["ValveBiped.Bip01_Pelvis"].location` 一类路径。Action 选中后若通道变红，检查活动 Slot 和路径目标，也检查当前帧是否落在动作的关键帧区间。
- 批量改路径时，先限定目标 Armature、Action 和 Slot。Blender 5.3 可遍历 `action.layers → layer.strips → strip.channelbag(slot) → bag.fcurves`。对每条待改 F-Curve，去掉骨名部分的前缀，保留属性部分和 `array_index`。用 `armature_object.path_resolve(new_path)` 验证目标，并检查同一 Slot 中 `(data_path, array_index)` 是否冲突。确认后赋值 `curve.data_path`，刷新 Action 和场景帧。关键帧数据和蒙皮权重沿用。
- Coach 现场修复中，走路和跑步各迁移 504 条通道，待机已使用新骨名。每条动作在第 10、20、30 帧都验证了骨架变换和网格形变，三条动作的无效通道都是零。

## 文件与骨架

目标 addon 为 `ag2_test`，资源位于 `models/survivors/`。工作用 DMX 在 Blender 中保持原有的轴向和比例，导出为 Binary 9 / Model 22。实际使用的帧率可从三个 clip 的帧数与时长复核。

| 资源 | 用途或引用 |
| --- | --- |
| `coach_model_merged.dmx` | 最终使用匹配模型骨名的版本，含网格、权重和参考骨架 |
| `coach.vmdl` | 渲染模型，同时引用 `coach.vnmskel` 和 `coach.vnmgraph` |
| `coach.vnmskel` | `m_sourceFilename` 指向骨名统一后的模型 DMX，`m_rootBoneName = ""` |
| `clips/coach_idle_standing_rifle.vnmclip` | 源文件 `anims/idle_standing_rifle.dmx`，207 帧，约 6.8667 秒 |
| `clips/coach_a_walk_n_rifle.vnmclip` | 源文件 `anims/a_WalkN_Rifle.dmx`，63 帧，约 2.0667 秒 |
| `clips/coach_a_run_n_rifle.vnmclip` | 源文件 `anims/a_RunN_Rifle.dmx`，40 帧，1.3 秒 |
| `coach.vnmgraph` | `Default` variation 使用 `coach.vnmskel`，引用上述三个 clip |

Coach 的原始 DMX 里是 `ValveBiped.Bip01_Pelvis`。在已测 CS2 构建中，ModelDoc 产物使用 `Bip01_Pelvis`，AG2 用原始 DMX 编译时读到的名字则为 `ValveBiped_Bip01_Pelvis`。原始 DMX 上给 `m_rootBoneName` 填点号写法或裸骨名都会报 `Cant find specified root bone`，填下划线写法能编译，但与模型的 63 个骨名仍然完全对不上。重新导出统一命名的 DMX，或使用已验证的同骨名副本，再用编译产物核对。

对统一命名的副本，选 `Bip01_Pelvis` 作根时，AG2 参考姿势把骨盆平移归零。留空后生成 `null_root_motion_generated`，骨盆保持在 `Z ≈ 30.175`。实测得到 73 根 AG2 骨，模型使用的 63 根全部同名，参考姿势位置与旋转也匹配。显式 root motion 根有不同语义，按资产用途判断。

## Chicken 状态机参考

- 本机参考资源为 `content/csgo_addons/ag2_test/animation/graphs/chicken/chicken.vnmgraph`。沿用 `CNmGraphDocStateMachineNode` 下的 `CNmGraphDocStateMachineGraph`，每个 `CNmGraphDocStateNode` 有自己的 Clip → Pose Result 子图。指定 `m_entryStateID`，将状态机输出接到根图 Pose Result。
- Coach 用 Chicken 同样类型的 ID 控制参数 `action`，值为 `idle`、`walk`、`run`。用 `IDParameterReferenceNode` 和 `IDComparisonNode` 驱动全局过渡。Walk、Run 用 `Matches`，Idle 用 `DoesntMatch` 检查 `walk`、`run`。默认入口是 Idle，三态可互相切换，0.2 秒混合。三个 clip 循环，`m_bSampleRootMotion = false` 对应本例的外部位移驱动。
- 若仓库有 `AG2.Core`，可复用 `Kv3.Parse`、`Graph.Duplicate`、`Graph.Connect`、`Graph.Validate`。复制子图后对照目标资源、状态 GUID、参数 UUID、引脚和连接，最后用官方编译器确认。

## ModelDoc 的 AnimGraph2 Identifier

Coach 用 `worldmodel` 作为模型的 AnimGraph2 Identifier。在 ModelDoc 打开 `coach.vmdl`，在 `AnimGraph2List` 下添加或选择普通 `AnimGraph2` 节点。将 **Name** 设为 `worldmodel`，文件选 `models/survivors/coach.vnmgraph`。

```kv3
{
  _class = "AnimGraph2"
  name = "worldmodel"
  filename = "models/survivors/coach.vnmgraph"
}
```

保存并重新编译 `coach.vmdl`。用 Source2Viewer CLI 的 `-i <coach.vmdl_c> -b DATA,CTRL` 核对 `m_animGraph2Refs` 中同一条记录的 `m_sIdentifier = "worldmodel"` 和 `m_hGraph = resource:"models/survivors/coach.vnmgraph"`。在 Hammer 的实体属性 **AnimGraph2 Identifier** 填 `worldmodel`，对应键为 `animgraph2_identifier`。

需要提供默认图时，可在同一个列表中保留或添加 `DefaultAnimGraph2`，它的编译标识为空字符串。图内的 `Default` variation 绑定骨架，`action` 参数负责在这张图里切换 Idle、Walk、Run。

## 本机编译示例

按实际工程替换路径和文件名。下面从骨架开始逐个重编已经配置好的 Coach 源文档。处理失败时保留错误输出，核实目标依赖后继续。

```powershell
$install = 'C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive'
$addon = 'ag2_test'
$source = Join-Path $install "content\csgo_addons\$addon\models\survivors"
$game = Join-Path $install 'game\csgo'
$compiler = Join-Path $install 'game\bin\win64\resourcecompiler.exe'
$assets = @(
  'coach.vnmskel',
  'clips\coach_idle_standing_rifle.vnmclip',
  'clips\coach_a_walk_n_rifle.vnmclip',
  'clips\coach_a_run_n_rifle.vnmclip',
  'coach.vnmgraph',
  'coach.vmdl'
)
foreach ($asset in $assets) {
  & $compiler -game $game -addon $addon -nop4 -v -fshallow -i (Join-Path $source $asset)
  if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $asset" }
}
```

检查每个指定文件的 `Wrote to` 和编译统计。编译器的 `-dependency_check_only` 输出 `skipped` 时，只完成了依赖检查。若需只读复现，使用独立游戏／内容目录的副本，并从 verbose 日志确认 `CONTENTROOT` 与实际写入位置。

## 按现象排查

| 现象 | 先验证 |
| --- | --- |
| `Failed to find compiler for file` | 当前游戏构建有没有注册目标扩展名与编译器。该构建的标识为 `CompileNmSkeleton`、`CompileNmClip`、`CompileNmGraph`。用已有注册排查流程处理，避免拷贝整份全局配置。 |
| `Cant find specified root bone` | 依赖 DMX 存在，并查看 AG2 实际读取的骨名。Coach 的点号变下划线是本机编译观察。 |
| Asset Browser 里骨架整体低一截 | 核对双方骨名及模型空间的参考姿势，确认是否把骨盆作为了原点根骨。对比参考姿势与当前播放姿势。 |
| `NmClip` 有时长但没有动作 | 查 `m_compressedPoseData` 和动态轨，再查导出源路径、骨名匹配、Action Slot、关键帧范围。Coach 修复前三条 clip 都是空姿势数据，修复后各有 28 条动态旋转轨。 |
| 模型能播旧序列，AG2 状态不切换 | 核对实体 Identifier 是否匹配 VMDL 的 `m_animGraph2Refs`，再查图的 pose 输出、骨架与 clip 引用，以及运行时是否传入正确类型和值。 |
| 骨架、clip、图通过，模型依赖检查仍失效 | 根据编译器报告重建 VMDL 及其需要更新的依赖，再读取最终产物确认。 |
