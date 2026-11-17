using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using AG2.Core;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;

namespace AG2.Preview;

internal sealed class PreviewWindow : Form
{
    private readonly string session;
    private readonly PreviewCompiler compiler;
    private readonly ModelViewport viewport = new() { Dock = DockStyle.Fill };
    private readonly FlowLayoutPanel parameters = new() { Dock = DockStyle.Right, Width = 260, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(8) };
    private readonly TextBox status = new() { Dock = DockStyle.Bottom, Height = 100, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly CheckBox automatic = new() { Text = "自动更新", Checked = true, AutoSize = true };
    private readonly CheckBox paused = new() { Text = "暂停", AutoSize = true };
    private readonly NumericUpDown speed = new() { Minimum = 0, Maximum = 4, DecimalPlaces = 2, Increment = .1m, Value = 1, Width = 65 };
    private readonly System.Windows.Forms.Timer poll = new() { Interval = 400 };
    private readonly CancellationTokenSource lifetime = new();
    private ModelPreviewRequest? request;
    private string? compiled, modelPath;
    private long appliedRevision = -1;
    private bool busy, closing, force;
    private readonly bool smoke;
    private readonly bool rememberModel;

    public PreviewWindow(string session, string? initialModel, bool smoke)
    {
        this.session = Path.GetFullPath(session); compiler = new(this.session); this.smoke = smoke;
        rememberModel = initialModel == null;
        viewport.Logger = new PreviewLogger(Path.Combine(this.session, "renderer.log"));
        Text = "模型预览 — AnimGraph 2"; Width = 1180; Height = 820;
        MinimumSize = new(900, 560); Font = new Font("Segoe UI", 9);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Color.FromArgb(28, 34, 45); ForeColor = Color.Gainsboro;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, Padding = new(6) };
        void Button(string title, Action click)
        {
            var b = new Button { Text = title, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(36, 45, 59), ForeColor = Color.Gainsboro };
            b.FlatAppearance.BorderColor = Color.FromArgb(64, 78, 96);
            b.Click += (_, _) => click(); bar.Controls.Add(b);
        }
        Button("选择模型…", ChooseModel);
        Button("重新编译", () => force = true);
        Button("重播", () => { try { if (compiled != null) AttachGraph(compiled); } catch (Exception ex) { Report(ex.Message); } });
        Button("适应模型", viewport.FrameModel);
        bar.Controls.Add(automatic); bar.Controls.Add(paused);
        paused.CheckedChanged += (_, _) => viewport.Paused = paused.Checked;
        speed.ValueChanged += (_, _) => viewport.Speed = (float)speed.Value;
        speed.BackColor = Color.FromArgb(24, 30, 40); speed.ForeColor = Color.Gainsboro;
        bar.Controls.Add(new Label { Text = "速度", AutoSize = true, Padding = new(0, 5, 0, 0) }); bar.Controls.Add(speed);
        status.BackColor = Color.FromArgb(24, 30, 40); status.ForeColor = Color.Gainsboro;
        Controls.Add(viewport); Controls.Add(parameters); Controls.Add(status); Controls.Add(bar);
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
            if (busy || modelPath == null || (!force && (!automatic.Checked || request.Revision == appliedRevision))) return;
            if (request.SourceFile.Length == 0) { appliedRevision = request.Revision; force = false; Report("当前是尚未保存的新文档，请保存后重新点击模型预览。"); return; }
            busy = true; force = false;
            var version = request;
            appliedRevision = version.Revision;
            Report("正在编译当前图…");
            var output = await compiler.Compile(version, lifetime.Token);
            ReadRequest();
            if (closing || request?.Revision != version.Revision) return;
            AttachGraph(output); compiled = output; compiler.ReleaseOld(output);
            Report($"已更新至修改版本 {version.Revision} · {Path.GetFileName(version.SourceFile)}\n左键旋转 · 右键平移 · 滚轮缩放。预览使用 Source2Viewer 运行时，最终行为以游戏为准。");
            if (smoke)
            {
                await Task.Delay(2400, lifetime.Token);
                if (viewport.RenderError != null) throw viewport.RenderError;
                viewport.CaptureFrame(Path.Combine(session, "preview.png"));
                using (var screenshot = new Bitmap(Width, Height))
                {
                    DrawToBitmap(screenshot, new Rectangle(0, 0, Width, Height));
                    using var frame = Image.FromFile(Path.Combine(session, "preview.png"));
                    using var graphics = Graphics.FromImage(screenshot);
                    graphics.DrawImageUnscaled(frame, viewport.PointToScreen(Point.Empty) - (Size)Location);
                    screenshot.Save(Path.Combine(session, "window.png"));
                }
                File.WriteAllText(Path.Combine(session, "smoke-ok"), $"meshes={viewport.HasMeshes}; parameters={viewport.Graph?.ParameterNames.Length}; poseChanges={viewport.PoseChanges}");
                Close();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Report(ex.Message); if (smoke) Close(); }
        finally { busy = false; if (closing && !IsDisposed) Close(); }
    }
    private void ChooseModel()
    {
        using var dialog = new OpenFileDialog { Title = "选择编译后的模型", Filter = "Source 2 模型|*.vmdl_c" };
        if (modelPath != null) dialog.FileName = modelPath;
        if (dialog.ShowDialog(this) == DialogResult.OK)
            try { LoadModel(dialog.FileName); } catch (Exception ex) { Report(ex.ToString()); }
    }
    private void LoadModel(string path)
    {
        modelPath = null; compiled = null;
        viewport.LoadModel(path); modelPath = path; compiled = null; appliedRevision = -1;
        viewport.Paused = paused.Checked; viewport.Speed = (float)speed.Value;
        foreach (Control control in parameters.Controls.Cast<Control>().ToArray()) control.Dispose();
        parameters.Controls.Clear();
        if (rememberModel)
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CS2-AG2Editor");
            Directory.CreateDirectory(directory); File.WriteAllText(Path.Combine(directory, "preview-model.txt"), path);
        }
        Text = $"模型预览 — {Path.GetFileName(path)}";
    }
    private void AttachGraph(string path)
    {
        var previous = viewport.Graph;
        var graph = viewport.LoadGraph(path);
        if (previous != null)
        {
            foreach (var p in previous.BoolParameters) if (graph.BoolParameters.ContainsKey(p.Key)) graph.BoolParameters[p.Key] = p.Value;
            foreach (var p in previous.FloatParameters) if (graph.FloatParameters.ContainsKey(p.Key)) graph.FloatParameters[p.Key] = p.Value;
            foreach (var p in previous.IdParameters) if (graph.IdParameters.ContainsKey(p.Key)) graph.IdParameters[p.Key] = p.Value;
            foreach (var p in previous.VectorParameters) if (graph.VectorParameters.ContainsKey(p.Key)) graph.VectorParameters[p.Key] = p.Value;
        }
        parameters.SuspendLayout();
        foreach (Control control in parameters.Controls.Cast<Control>().ToArray()) control.Dispose();
        parameters.Controls.Clear();
        void Label(string name) => parameters.Controls.Add(new Label { Text = name, AutoSize = true, MaximumSize = new(230, 0), Margin = new(0, 8, 0, 2) });
        foreach (var name in graph.BoolParameters.Keys.ToArray())
        {
            var box = new CheckBox { Text = name, Checked = graph.BoolParameters[name], AutoSize = true, MaximumSize = new(230, 0) };
            box.CheckedChanged += (_, _) => graph.BoolParameters[name] = box.Checked; parameters.Controls.Add(box);
        }
        foreach (var name in graph.FloatParameters.Keys.ToArray())
        {
            Label(name + " <Float>");
            var box = new NumericUpDown { Width = 225, BackColor = status.BackColor, ForeColor = ForeColor, DecimalPlaces = 3, Minimum = -1000000, Maximum = 1000000, Increment = .1m,
                Value = float.IsFinite(graph.FloatParameters[name]) ? (decimal)Math.Clamp(graph.FloatParameters[name], -1000000, 1000000) : 0 };
            box.ValueChanged += (_, _) => graph.FloatParameters[name] = (float)box.Value; parameters.Controls.Add(box);
        }
        foreach (var name in graph.IdParameters.Keys.ToArray())
        {
            Label(name + " <ID>"); var box = new TextBox { Width = 225, BackColor = status.BackColor, ForeColor = ForeColor, Text = graph.IdParameters[name] };
            box.TextChanged += (_, _) => graph.IdParameters[name] = box.Text; parameters.Controls.Add(box);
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
                    float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z)) graph.VectorParameters[name] = new(x, y, z, 0);
            };
            parameters.Controls.Add(box);
        }
        if (parameters.Controls.Count == 0) Label("当前图没有可调的 Bool / Float / ID / Vector 参数。");
        parameters.ResumeLayout();
    }
}
