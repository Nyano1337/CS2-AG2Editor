# 动画预览

**KV3编辑** 仅允许已保存的文档，打开保存位置的实际文件；有待保存的修改时先保存，保存失败则不打开。未保存的文档会提示先保存，不创建系统临时 KV3 文件。

外部保存 KV3 后，编辑器自动同步画布、属性和动画预览，并尽量保留当前视角与节点选择。两边都有修改时会询问载入外部版本还是保留编辑器版本；载入前的内容可以撤销恢复。外部文件写入中或语法无效时保留当前文档，另存为后监听新路径。

顶部 **KV3编辑** 右侧的 **动画预览** 打开独立窗口。首次使用点击 **选择模型…**，选择与当前图骨架匹配的已编译 `.vmdl_c`；下次打开会恢复上次选择。模型应位于游戏的 `game` 目录或 addon 中，以便解析材质、骨架、动画片段和 VPK 依赖。需要支持 OpenGL 4.6 的显卡和驱动。

当前图必须先保存到 Source 2 工程的 `content` 目录，并在 **工具设置** 中配置有效的 resourcecompiler 和 game 路径。编辑器在属性修改应用、节点编辑或撤销后等待约 650 ms，再发送当前文档快照。预览程序在源图同目录创建独立的临时图，通过官方编译器生成 `.vnmgraph_c`，成功后替换正在播放的图。不会自动保存或覆盖原图；关闭窗口时清理本次预览创建的源文件和编译文件。预览目录的快照、编译和渲染日志在 `%LOCALAPPDATA%/CS2-AG2Editor/preview-sessions`，用于诊断。

- 左键拖动旋转，右键拖动平移，滚轮缩放；**适应模型** 重置取景。
- **暂停**、**重播** 和 **速度** 控制动画播放。
- 动画更新与 OpenGL 渲染运行在独立线程；展开下拉框不会暂停渲染。参数、相机和播放控制通过队列同步，最小化窗口时停止绘制。
- 右侧可以调整 Bool、Float、ID 和 Vector 控制参数；它们只影响当前预览。重新编译时保留仍然存在且类型相同的参数值。
- ID 参数声明了 `m_expectedValues` 时显示深色下拉框，例如 `action` 的 `idle / walk / run / attack / crawl`；未声明候选值时仍可自由输入。空值显示为“（空）”，已有值即使不在新候选列表中也会保留。候选列表随成功编译的图更新，编译失败时保持上次列表。
- **自动更新** 可以关闭；**重新编译** 手动预览最新快照，也可在修复依赖资源后重试。
- 编译失败显示错误，继续播放上次成功的图。编译期间又有编辑时丢弃旧结果，继续处理最新版本。关闭编辑器也会关闭预览。

Source2Viewer CLI 提供提取、反编译和导出，不提供交互预览接口。因此此窗口直接使用 MIT 许可的 [ValveResourceFormat.Renderer](https://github.com/ValveResourceFormat/ValveResourceFormat) 与 AnimGraph2 运行时。预览进程使用 .NET 11 并携带运行时，主编辑器仍使用 .NET 10；统一通过根目录 `build.ps1` 构建。

此预览不运行 CS2 游戏逻辑。动画求值和节点覆盖能力依赖 Source2Viewer，不能据此保证与游戏行为完全一致。只连接 ReferencePose 的图保持参考姿势是正常现象；要看到运动需要连接实际动画片段。

构建后可运行真实资源集成测试，覆盖自动更新、编译失败恢复、原文件不变及 OpenGL 渲染。给持续播放的动画图加 `-ExpectAnimation`，会额外验证骨骼姿势发生变化：

```powershell
pwsh -NoProfile -File tests/AG2.Tests/ModelPreviewSmoke.ps1 `
  -Source 'C:/.../content/csgo_addons/example/animation/graphs/example.vnmgraph' `
  -Model 'C:/.../game/csgo_addons/example/models/example.vmdl_c' `
  -Compiler 'C:/.../game/bin/win64/resourcecompiler.exe' `
  -Game 'C:/.../game/csgo' -ExpectAnimation
```
