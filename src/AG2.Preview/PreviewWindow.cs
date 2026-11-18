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
    private readonly TabControl playbackTabs = new() { Dock = DockStyle.Right, Width = 350 };
    private readonly ListBox sequences = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
    private readonly ListBox clips = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
    private ListBox? ActiveList => playbackTabs.SelectedIndex switch { 1 => sequences, 2 => clips, _ => null };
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
        Button("重播", () => { try { if (ActiveList != null) PlaySelectedAnimation(); else if (compiled != null) AttachGraph(compiled, compiledDocument!); } catch (Exception ex) { Report(ex.Message); } });
        Button("适应模型", viewport.FrameModel);
        bar.Controls.Add(automatic); bar.Controls.Add(paused);
        paused.CheckedChanged += (_, _) => viewport.Paused = paused.Checked;
        speed.ValueChanged += (_, _) => viewport.Speed = (float)speed.Value;
        speed.BackColor = Color.FromArgb(24, 30, 40); speed.ForeColor = Color.Gainsboro;
        bar.Controls.Add(new Label { Text = "速度", AutoSize = true, Padding = new(0, 5, 0, 0) }); bar.Controls.Add(speed);
        status.BackColor = Color.FromArgb(24, 30, 40); status.ForeColor = Color.Gainsboro;
        var graphPage = new TabPage("AnimGraph") { BackColor = BackColor, ForeColor = ForeColor };
        graphPage.Controls.Add(parameters);
        playbackTabs.TabPages.Add(graphPage);
        foreach (var (title, list) in new[] { ("Sequence", sequences), ("vnmclip", clips) })
        {
            var page = new TabPage(title) { BackColor = BackColor };
            list.BackColor = status.BackColor; list.ForeColor = ForeColor;
            page.Controls.Add(list); playbackTabs.TabPages.Add(page);
            list.SelectedIndexChanged += (_, _) => { if (ActiveList == list) PlaySelectedAnimation(); };
        }
        playbackTabs.Deselected += (_, e) => { if (e.TabPage == graphPage) graphStatus = status.Text; };
        playbackTabs.SelectedIndexChanged += (_, _) =>
        {
            automatic.Enabled = recompile.Enabled = ActiveList == null;
            if (modelPath == null) return;
            try
            {
                if (ActiveList != null) PlaySelectedAnimation();
                else { viewport.ResumeGraph(); Report(graphStatus); }
            }
            catch (Exception ex) { Report(ex.Message); }
        };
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
            if (busy || ActiveList != null || modelPath == null || (!force && (!automatic.Checked || request.Revision == appliedRevision))) return;
            if (request.SourceFile.Length == 0) { appliedRevision = request.Revision; force = false; Report("当前是尚未保存的新文档，请保存后重新点击动画预览。"); return; }
            busy = true; force = false;
            var version = request;
            appliedRevision = version.Revision;
            Report("正在编译当前图…");
            var output = await compiler.Compile(version, lifetime.Token);
            ReadRequest();
            if (closing || request?.Revision != version.Revision) return;
            if (ActiveList != null) { appliedRevision = -1; force = true; return; }
            AttachGraph(output, version.Document); compiled = output; compiledDocument = version.Document; compiler.ReleaseOld(output);
            Report($"已更新至修改版本 {version.Revision} · {Path.GetFileName(version.SourceFile)}\n左键旋转 · 右键平移 · 滚轮缩放。预览使用 Source2Viewer 运行时，最终行为以游戏为准。");
            if (smoke)
            {
                var dropdowns = parameters.Controls.OfType<Panel>().SelectMany(row => row.Controls.OfType<ParameterChoiceBox>()).ToArray();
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
                foreach (var (tab, list, report) in new[] { (1, sequences, "sequence"), (2, clips, "vnmclip") })
                {
                    if (list.Items.Count == 0) continue;
                    playbackTabs.SelectedIndex = tab;
                    await Task.Delay(500, lifetime.Token);
                    var playing = await viewport.ReadAnimationAsync();
                    if (playing.Name != list.SelectedItem as string || viewport.RenderError != null)
                        throw new InvalidOperationException($"{report} selection did not reach the model.");
                    var poses = viewport.PoseChanges;
                    paused.Checked = true;
                    var stop = await viewport.ReadAnimationAsync();
                    await Task.Delay(120, lifetime.Token);
                    if ((await viewport.ReadAnimationAsync()).Time != stop.Time) throw new InvalidOperationException($"{report} did not pause.");
                    PlaySelectedAnimation();
                    if ((await viewport.ReadAnimationAsync()).Time != 0) throw new InvalidOperationException($"{report} did not restart.");
                    paused.Checked = false;
                    File.WriteAllText(Path.Combine(session, report + ".json"), JsonSerializer.Serialize(new { list.Items.Count, playing.Name, playing.Time, PoseChanges = poses }));
                }
                playbackTabs.SelectedIndex = 0;
                var restored = await viewport.ReadParametersAsync();
                if (restored == null || afterReload.IdParameters.Any(p => restored.IdParameters[p.Key] != p.Value))
                    throw new InvalidOperationException("Switching playback tabs lost graph parameters.");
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
        catch (Exception ex) { if (ActiveList != null && !smoke) graphStatus = ex.Message; else Report(ex.Message); if (smoke) Close(); }
        finally { busy = false; if (closing && !IsDisposed) Close(); }
    }
    private void ChooseModel()
    {
        using var dialog = new OpenFileDialog { Title = "选择编译后的模型", Filter = "Source 2 模型|*.vmdl_c" };
        if (modelPath != null) dialog.FileName = modelPath;
        if (dialog.ShowDialog(this) == DialogResult.OK)
            try { LoadModel(dialog.FileName); } catch (Exception ex) { Report(ex.ToString()); }
    }
    private void PlaySelectedAnimation()
    {
        if (modelPath == null || ActiveList is not { } list) return;
        var name = list.SelectedItem as string;
        var kind = playbackTabs.SelectedTab!.Text;
        try
        {
            viewport.PlayAnimation(name);
            Report(name == null ? $"此模型没有可预览的 {kind}。" : $"{kind}：{name}");
        }
        catch (Exception ex) { Report(ex.Message); }
    }
    private void LoadModel(string path)
    {
        modelPath = null; compiled = null; compiledDocument = null;
        sequences.Items.Clear(); clips.Items.Clear(); graphStatus = "";
        foreach (Control control in parameters.Controls.Cast<Control>().ToArray()) control.Dispose();
        var names = viewport.LoadModel(path);
        sequences.Items.AddRange(names.Sequences); clips.Items.AddRange(names.Clips);
        if (sequences.Items.Count > 0) sequences.SelectedIndex = 0;
        if (clips.Items.Count > 0) clips.SelectedIndex = 0;
        modelPath = path; appliedRevision = -1;
        viewport.Paused = paused.Checked; viewport.Speed = (float)speed.Value;
        if (ActiveList != null) PlaySelectedAnimation();
        if (rememberModel)
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CS2-AG2Editor");
            Directory.CreateDirectory(directory); File.WriteAllText(Path.Combine(directory, "preview-model.txt"), path);
        }
        Text = $"动画预览 — {Path.GetFileName(path)}";
    }
    private void AttachGraph(string path, string sourceDocument)
    {
        var root = Kv3.Parse(sourceDocument).Root;
        var choices = PreviewParameterChoices.Collect(root);
        var floats = PreviewFloat.Collect(root);
        var graph = viewport.LoadGraph(path, floats);
        parameters.SuspendLayout();
        foreach (Control control in parameters.Controls.Cast<Control>().ToArray()) control.Dispose();
        parameters.Controls.Clear();
        void Section(string name) => parameters.Controls.Add(new Label { Text = name, AutoSize = true,
            ForeColor = Color.LightSteelBlue, Margin = new(0, 10, 0, 4) });
        void Row(string name, Control editor)
        {
            var row = new Panel { Width = 307, Height = 25, Margin = Padding.Empty };
            var label = new Label { Text = name, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Left, Width = 133 };
            editor.Dock = DockStyle.Fill;
            row.Controls.Add(editor); row.Controls.Add(label); parameters.Controls.Add(row);
        }
        if (graph.FloatParameters.Count != 0) Section("Values");
        foreach (var (name, current) in graph.FloatParameters.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var editor = CreateFloatEditor(name, current, floats.GetValueOrDefault(name), value => viewport.SetFloat(graph, name, value));
            Row(name, editor);
        }
        if (graph.IdParameters.Count != 0) Section("Identifiers");
        foreach (var (name, current) in graph.IdParameters.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            choices.TryGetValue(name, out var source);
            var options = (source?.Values ?? []).Union(graph.KnownIds[name], StringComparer.Ordinal).ToArray();
            var box = new ParameterChoiceBox(PreviewParameterChoices.WithCurrent(options, current), current, false)
                { Name = name, AccessibleName = name };
            box.SelectedIndexChanged += (_, _) => { if (box.SelectedItem is string value) viewport.SetId(graph, name, value); };
            Row(name, box);
        }
        if (graph.BoolParameters.Count != 0) Section("Flags");
        foreach (var (name, value) in graph.BoolParameters.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var box = new CheckBox { Text = name, Checked = value, AutoSize = true };
            box.CheckedChanged += (_, _) => viewport.SetBool(graph, name, box.Checked); parameters.Controls.Add(box);
        }
        if (graph.VectorParameters.Count != 0) Section("Vectors");
        foreach (var name in graph.VectorParameters.Keys.ToArray())
        {
            var value = graph.VectorParameters[name];
            var box = new TextBox { Width = 225, BackColor = status.BackColor, ForeColor = ForeColor, Text = FormattableString.Invariant($"{value.X}, {value.Y}, {value.Z}") };
            box.TextChanged += (_, _) =>
            {
                var parts = box.Text.Split(',');
                if (parts.Length == 3 && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
                    float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z) &&
                    float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z)) viewport.SetVector(graph, name, new(x, y, z, 0));
            };
            Row(name, box);
        }
        if (parameters.Controls.Count == 0) Section("当前图没有可调的 Bool / Float / ID / Vector 参数。");
        parameters.ResumeLayout();
    }

    private Control CreateFloatEditor(string name, float initial, PreviewFloat? spec, Action<float> update)
    {
        var panel = new Panel();
        var current = initial;
        var box = new TextBox { AccessibleName = name, BackColor = status.BackColor, ForeColor = ForeColor,
            Dock = DockStyle.Fill, Text = current.ToString("R", CultureInfo.InvariantCulture) };
        TrackBar? slider = null;
        void Sync()
        {
            box.Text = current.ToString("R", CultureInfo.InvariantCulture);
            if (slider != null && spec is { Min: float lo, Max: float hi })
                slider.Value = (int)Math.Round(Math.Clamp(((double)current - lo) / ((double)hi - lo), 0, 1) * slider.Maximum);
        }
        if (spec is { Min: float min, Max: float max } && min < max && float.IsFinite(initial))
        {
            slider = new TrackBar { AccessibleName = name, Maximum = 1000, LargeChange = 100, TickStyle = TickStyle.None, Dock = DockStyle.Fill };
            box.Dock = DockStyle.Right; box.Width = 65;
            panel.Controls.Add(slider);
            slider.Scroll += (_, _) =>
            {
                current = (float)(min + ((double)max - min) * slider.Value / slider.Maximum);
                Sync(); update(current);
            };
            Sync();
        }
        void Commit()
        {
            if (float.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && float.IsFinite(value) && value != current)
            {
                current = value; update(value);
            }
            Sync();
        }
        box.Validated += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { Commit(); e.SuppressKeyPress = true; } };
        panel.Controls.Add(box);
        return panel;
    }
}
