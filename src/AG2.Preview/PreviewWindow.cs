using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using AG2.Core;

namespace AG2.Preview;

internal sealed class PreviewWindow : Form
{
    private readonly string session;
    private readonly PreviewCompiler compiler;
    private readonly ModelViewport viewport = new() { Dock = DockStyle.Fill };
    private readonly FlowLayoutPanel parameters = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(8) };
    private readonly TabControl playbackTabs = new() { Dock = DockStyle.Right, Width = 260 };
    private readonly ListBox sequences = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
    private bool InSequenceMode => playbackTabs.SelectedIndex == 1;
    private string graphStatus = "";
    private readonly TextBox status = new() { Dock = DockStyle.Bottom, Height = 100, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly CheckBox automatic = new() { Text = "自动更新", Checked = true, AutoSize = true };
    private readonly CheckBox paused = new() { Text = "暂停", AutoSize = true };
    private readonly NumericUpDown speed = new() { Minimum = 0, Maximum = 4, DecimalPlaces = 2, Increment = .1m, Value = 1, Width = 65 };
    private readonly System.Windows.Forms.Timer poll = new() { Interval = 400 };
    private readonly CancellationTokenSource lifetime = new();
    private ModelPreviewRequest? request;
    private string? compiled, modelPath, compiledDocument;
    private long appliedRevision = -1;
    private bool busy, closing, force;
    private readonly bool smoke;
    private readonly bool rememberModel;

    public PreviewWindow(string session, string? initialModel, bool smoke)
    {
        this.session = Path.GetFullPath(session); compiler = new(this.session); this.smoke = smoke;
        rememberModel = initialModel == null;
        viewport.Logger = new PreviewLogger(Path.Combine(this.session, "renderer.log"));
        Text = "动画预览 — AnimGraph 2"; Width = 1180; Height = 820;
        MinimumSize = new(900, 560); Font = new Font("Segoe UI", 9);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Color.FromArgb(28, 34, 45); ForeColor = Color.Gainsboro;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, Padding = new(6) };
        Button Button(string title, Action click)
        {
            var b = new Button { Text = title, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(36, 45, 59), ForeColor = Color.Gainsboro };
            b.FlatAppearance.BorderColor = Color.FromArgb(64, 78, 96);
            b.Click += (_, _) => click(); bar.Controls.Add(b); return b;
        }
        Button("选择模型…", ChooseModel);
        var recompile = Button("重新编译", () => force = true);
        Button("重播", () => { try { if (InSequenceMode) SelectSequence(); else if (compiled != null) AttachGraph(compiled, compiledDocument!); } catch (Exception ex) { Report(ex.Message); } });
        Button("适应模型", viewport.FrameModel);
        bar.Controls.Add(automatic); bar.Controls.Add(paused);
        paused.CheckedChanged += (_, _) => viewport.Paused = paused.Checked;
        speed.ValueChanged += (_, _) => viewport.Speed = (float)speed.Value;
        speed.BackColor = Color.FromArgb(24, 30, 40); speed.ForeColor = Color.Gainsboro;
        bar.Controls.Add(new Label { Text = "速度", AutoSize = true, Padding = new(0, 5, 0, 0) }); bar.Controls.Add(speed);
        status.BackColor = Color.FromArgb(24, 30, 40); status.ForeColor = Color.Gainsboro;
        var graphPage = new TabPage("AnimGraph") { BackColor = BackColor, ForeColor = ForeColor };
        graphPage.Controls.Add(parameters);
        var sequencePage = new TabPage("Sequence") { BackColor = BackColor };
        sequences.BackColor = status.BackColor; sequences.ForeColor = ForeColor;
        sequencePage.Controls.Add(sequences);
        playbackTabs.TabPages.AddRange([graphPage, sequencePage]);
        playbackTabs.SelectedIndexChanged += (_, _) =>
        {
            automatic.Enabled = recompile.Enabled = !InSequenceMode;
            if (modelPath == null) return;
            try
            {
                if (InSequenceMode) { graphStatus = status.Text; SelectSequence(); }
                else { viewport.ResumeGraph(); Report(graphStatus); }
            }
            catch (Exception ex) { Report(ex.Message); }
        };
        sequences.SelectedIndexChanged += (_, _) => { if (InSequenceMode && modelPath != null) SelectSequence(); };
        Controls.Add(viewport); Controls.Add(playbackTabs); Controls.Add(status); Controls.Add(bar);
        Resize += (_, _) => viewport.SuspendRendering(WindowState == FormWindowState.Minimized);
        viewport.Failure += ex => Report(ex.ToString());
        Shown += async (_, _) =>
        {
            try
            {
                ReadRequest();
                var savedModel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CS2-AG2Editor", "preview-model.txt");
                var candidate = initialModel ?? (File.Exists(savedModel) ? File.ReadAllText(savedModel) : null);
                if (candidate != null && File.Exists(candidate)) LoadModel(candidate);
                else Report("选择与当前图骨架匹配的 .vmdl_c 模型。左键旋转，右键平移，滚轮缩放。\n修改图后自动编译；此窗口不改写源图。");
                poll.Start(); await Tick();
            }
            catch (Exception ex) { Report(ex.ToString()); if (smoke) Close(); else poll.Start(); }
        };
        poll.Tick += async (_, _) => await Tick();
        FormClosing += (_, e) =>
        {
            if (closing) return;
            closing = true; poll.Stop(); lifetime.Cancel();
            if (busy) { e.Cancel = true; Hide(); }
        };
        FormClosed += (_, _) => { compiler.Dispose(); viewport.Dispose(); lifetime.Dispose(); poll.Dispose(); };
    }

    private void Report(string message)
    {
        status.Text = message.ReplaceLineEndings(Environment.NewLine);
        try { File.WriteAllText(Path.Combine(session, "status.txt"), message); } catch (IOException) { }
    }
    private void ReadRequest()
    {
        var path = Path.Combine(session, "request.json");
        if (File.Exists(path)) request = JsonSerializer.Deserialize<ModelPreviewRequest>(File.ReadAllText(path));
    }
    private async Task Tick()
    {
        if (closing) return;
        try
        {
            if (File.Exists(Path.Combine(session, "close"))) { Close(); return; }
            ReadRequest();
            if (request == null) return;
            try { using var owner = Process.GetProcessById(request.OwnerProcessId); if (owner.HasExited) { Close(); return; } }
            catch (ArgumentException) { Close(); return; }
            var activate = Path.Combine(session, "activate");
            if (File.Exists(activate)) { File.Delete(activate); WindowState = FormWindowState.Normal; Activate(); }
            if (busy || InSequenceMode || modelPath == null || (!force && (!automatic.Checked || request.Revision == appliedRevision))) return;
            if (request.SourceFile.Length == 0) { appliedRevision = request.Revision; force = false; Report("当前是尚未保存的新文档，请保存后重新点击动画预览。"); return; }
            busy = true; force = false;
            var version = request;
            appliedRevision = version.Revision;
            Report("正在编译当前图…");
            var output = await compiler.Compile(version, lifetime.Token);
            ReadRequest();
            if (closing || request?.Revision != version.Revision) return;
            if (InSequenceMode) { appliedRevision = -1; force = true; return; }
            AttachGraph(output, version.Document); compiled = output; compiledDocument = version.Document; compiler.ReleaseOld(output);
            Report($"已更新至修改版本 {version.Revision} · {Path.GetFileName(version.SourceFile)}\n左键旋转 · 右键平移 · 滚轮缩放。预览使用 Source2Viewer 运行时，最终行为以游戏为准。");
            if (smoke)
            {
                var dropdowns = parameters.Controls.OfType<ParameterChoiceBox>().ToArray();
                File.WriteAllText(Path.Combine(session, "dropdowns.json"), JsonSerializer.Serialize(
                    dropdowns.ToDictionary(box => box.Name, box => box.Items.Cast<string>().ToArray())));
                foreach (var box in dropdowns)
                {
                    var selected = box.SelectedIndex;
                    for (int i = 0; i < box.Items.Count; i++)
                    {
                        box.SelectedIndex = i;
                        if ((await viewport.ReadParametersAsync())!.IdParameters[box.Name] != (string)box.Items[i]!)
                            throw new InvalidOperationException("Dropdown did not update the runtime parameter: " + box.Name);
                        await Task.Delay(250, lifetime.Token);
                    }
                    box.SelectedIndex = selected;
                }
                // Reproduce a UI stall while a native dropdown is open. Rendering must not depend on its message pump.
                if (dropdowns.Length > 0) dropdowns[0].DroppedDown = true;
                await Task.Delay(250, lifetime.Token);
                var frameBefore = viewport.FrameCount;
                Thread.Sleep(500);
                var framesWhileUiBlocked = viewport.FrameCount - frameBefore;
                if (dropdowns.Length > 0) dropdowns[0].DroppedDown = false;
                if (framesWhileUiBlocked < 5) throw new InvalidOperationException("Rendering stalled with the UI thread: " + framesWhileUiBlocked);
                File.WriteAllText(Path.Combine(session, "render-thread.json"), JsonSerializer.Serialize(new { FramesWhileUiBlocked = framesWhileUiBlocked, BlockMilliseconds = 500 }));
                var beforeReload = (await viewport.ReadParametersAsync())!;
                viewport.Paused = true; viewport.Speed = .75f;
                AttachGraph(output, version.Document);
                var afterReload = (await viewport.ReadParametersAsync())!;
                if (!viewport.Paused || viewport.Speed != .75f || beforeReload.IdParameters.Any(p => afterReload.IdParameters[p.Key] != p.Value))
                    throw new InvalidOperationException("Graph reload lost playback controls or parameters.");
                if (beforeReload.IdParameters.FirstOrDefault() is { Key: { } oldName } oldParameter)
                {
                    viewport.SetId(beforeReload, oldName, "__stale_control__");
                    if ((await viewport.ReadParametersAsync())!.IdParameters[oldName] != oldParameter.Value)
                        throw new InvalidOperationException("A stale control changed the new graph.");
                }
                viewport.SuspendRendering(true);
                await viewport.ReadParametersAsync();
                var suspendedFrame = viewport.FrameCount;
                await Task.Delay(150, lifetime.Token);
                if (viewport.FrameCount != suspendedFrame) throw new InvalidOperationException("Suspended viewport kept drawing.");
                viewport.SuspendRendering(false); viewport.Paused = false; viewport.Speed = 1;
                if (sequences.Items.Count > 0)
                {
                    playbackTabs.SelectedIndex = 1;
                    await Task.Delay(500, lifetime.Token);
                    var playing = await viewport.ReadSequenceAsync();
                    if (playing.Name != sequences.SelectedItem as string || viewport.RenderError != null)
                        throw new InvalidOperationException("Sequence selection did not reach the model.");
                    var sequencePoses = viewport.PoseChanges;
                    paused.Checked = true;
                    var stop = await viewport.ReadSequenceAsync();
                    await Task.Delay(120, lifetime.Token);
                    if ((await viewport.ReadSequenceAsync()).Time != stop.Time) throw new InvalidOperationException("Sequence did not pause.");
                    SelectSequence();
                    if ((await viewport.ReadSequenceAsync()).Time != 0) throw new InvalidOperationException("Sequence did not restart.");
                    paused.Checked = false;
                    playbackTabs.SelectedIndex = 0;
                    var restored = await viewport.ReadParametersAsync();
                    if (restored == null || afterReload.IdParameters.Any(p => restored.IdParameters[p.Key] != p.Value))
                        throw new InvalidOperationException("Switching to Sequence lost graph parameters.");
                    File.WriteAllText(Path.Combine(session, "sequence.json"), JsonSerializer.Serialize(new { sequences.Items.Count, playing.Name, playing.Time, PoseChanges = sequencePoses }));
                }
                var oldSize = ClientSize;
                ClientSize = new(oldSize.Width + 40, oldSize.Height + 30);
                await Task.Delay(150, lifetime.Token);
                ClientSize = oldSize;
                // Reload the model too: teardown and initialization must both stay on the GL owner thread.
                viewport.LoadModel(modelPath!);
                AttachGraph(output, version.Document);
                await Task.Delay(2400, lifetime.Token);
                if (viewport.RenderError != null) throw viewport.RenderError;
                await viewport.CaptureFrameAsync(Path.Combine(session, "preview.png"));
                using (var screenshot = new Bitmap(Width, Height))
                {
                    DrawToBitmap(screenshot, new Rectangle(0, 0, Width, Height));
                    using var frame = Image.FromFile(Path.Combine(session, "preview.png"));
                    using var graphics = Graphics.FromImage(screenshot);
                    graphics.DrawImageUnscaled(frame, viewport.PointToScreen(Point.Empty) - (Size)Location);
                    screenshot.Save(Path.Combine(session, "window.png"));
                }
                File.WriteAllText(Path.Combine(session, "smoke-ok"), $"meshes={viewport.HasMeshes}; parameters={viewport.Parameters?.Count}; poseChanges={viewport.PoseChanges}");
                Close();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (InSequenceMode) graphStatus = ex.Message; else Report(ex.Message); if (smoke) Close(); }
        finally { busy = false; if (closing && !IsDisposed) Close(); }
    }
    private void ChooseModel()
    {
        using var dialog = new OpenFileDialog { Title = "选择编译后的模型", Filter = "Source 2 模型|*.vmdl_c" };
        if (modelPath != null) dialog.FileName = modelPath;
        if (dialog.ShowDialog(this) == DialogResult.OK)
            try { LoadModel(dialog.FileName); } catch (Exception ex) { Report(ex.ToString()); }
    }
    private void SelectSequence()
    {
        if (modelPath == null) return;
        var name = sequences.SelectedItem as string;
        try
        {
            viewport.PlaySequence(name);
            Report(name == null ? "此模型没有可预览的 Sequence。" : $"Sequence：{name}");
        }
        catch (Exception ex) { Report(ex.Message); }
    }
    private void LoadModel(string path)
    {
        modelPath = null; compiled = null; compiledDocument = null;
        sequences.Items.Clear(); graphStatus = "";
        foreach (Control control in parameters.Controls.Cast<Control>().ToArray()) control.Dispose();
        var names = viewport.LoadModel(path);
        sequences.Items.AddRange(names);
        if (names.Length > 0) sequences.SelectedIndex = 0;
        modelPath = path; appliedRevision = -1;
        viewport.Paused = paused.Checked; viewport.Speed = (float)speed.Value;
        if (InSequenceMode) SelectSequence();
        if (rememberModel)
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CS2-AG2Editor");
            Directory.CreateDirectory(directory); File.WriteAllText(Path.Combine(directory, "preview-model.txt"), path);
        }
        Text = $"动画预览 — {Path.GetFileName(path)}";
    }
    private void AttachGraph(string path, string sourceDocument)
    {
        var choices = PreviewParameterChoices.Collect(Kv3.Parse(sourceDocument).Root);
        var graph = viewport.LoadGraph(path);
        parameters.SuspendLayout();
        foreach (Control control in parameters.Controls.Cast<Control>().ToArray()) control.Dispose();
        parameters.Controls.Clear();
        void Label(string name) => parameters.Controls.Add(new Label { Text = name, AutoSize = true, MaximumSize = new(230, 0), Margin = new(0, 8, 0, 2) });
        foreach (var name in graph.BoolParameters.Keys.ToArray())
        {
            var box = new CheckBox { Text = name, Checked = graph.BoolParameters[name], AutoSize = true, MaximumSize = new(230, 0) };
            box.CheckedChanged += (_, _) => viewport.SetBool(graph, name, box.Checked); parameters.Controls.Add(box);
        }
        foreach (var name in graph.FloatParameters.Keys.ToArray())
        {
            Label(name + " <Float>");
            var box = new NumericUpDown { Width = 225, BackColor = status.BackColor, ForeColor = ForeColor, DecimalPlaces = 3, Minimum = -1000000, Maximum = 1000000, Increment = .1m,
                Value = float.IsFinite(graph.FloatParameters[name]) ? (decimal)Math.Clamp(graph.FloatParameters[name], -1000000, 1000000) : 0 };
            box.ValueChanged += (_, _) => viewport.SetFloat(graph, name, (float)box.Value); parameters.Controls.Add(box);
        }
        foreach (var name in graph.IdParameters.Keys.ToArray())
        {
            Label(name + " <ID>");
            if (choices.TryGetValue(name, out var expected))
            {
                var box = new ParameterChoiceBox(PreviewParameterChoices.WithCurrent(expected.Values, graph.IdParameters[name]), graph.IdParameters[name], expected.AllowCustom)
                    { Name = name, AccessibleName = name };
                if (expected.AllowCustom) box.TextChanged += (_, _) => viewport.SetId(graph, name, box.Text);
                else box.SelectedIndexChanged += (_, _) => { if (box.SelectedItem is string value) viewport.SetId(graph, name, value); };
                parameters.Controls.Add(box);
            }
            else
            {
                var box = new TextBox { Name = name, AccessibleName = name, Width = 225, BackColor = status.BackColor, ForeColor = ForeColor, Text = graph.IdParameters[name] };
                box.TextChanged += (_, _) => viewport.SetId(graph, name, box.Text); parameters.Controls.Add(box);
            }
        }
        foreach (var name in graph.VectorParameters.Keys.ToArray())
        {
            Label(name + " <Vector: X, Y, Z>"); var value = graph.VectorParameters[name];
            var box = new TextBox { Width = 225, BackColor = status.BackColor, ForeColor = ForeColor, Text = FormattableString.Invariant($"{value.X}, {value.Y}, {value.Z}") };
            box.TextChanged += (_, _) =>
            {
                var parts = box.Text.Split(',');
                if (parts.Length == 3 && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
                    float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z) &&
                    float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z)) viewport.SetVector(graph, name, new(x, y, z, 0));
            };
            parameters.Controls.Add(box);
        }
        if (parameters.Controls.Count == 0) Label("当前图没有可调的 Bool / Float / ID / Vector 参数。");
        parameters.ResumeLayout();
    }
}
