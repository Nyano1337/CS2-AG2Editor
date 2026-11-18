using System.Diagnostics;
using System.Numerics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using OpenTK.GLControl;
using OpenTK.Graphics.OpenGL;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;
using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes;
using Renderer = ValveResourceFormat.Renderer.Renderer;
using TextRenderer = ValveResourceFormat.Renderer.TextRenderer;

namespace AG2.Preview;

internal sealed class ModelViewport : GLControl
{
    private RendererContext? context;
    private ValveResourceFormat.Renderer.GraphicsContext? commands;
    private GameFileLoader? loader;
    private Renderer? renderer;
    private TextRenderer? text;
    private Framebuffer? target;
    private readonly Framebuffer screen = Framebuffer.GLDefaultFramebuffer;
    private ModelSceneNode? model;
    private Resource? modelResource;
    private RenderLoop? loop;
    private IGLFWGraphicsContext? glContext;
    private AnimationGraph? graph;
    private int generation, renderWidth = 1, renderHeight = 1;
    private bool suspended, isPaused;
    private float playbackSpeed = 1;
    private int poseChanges;
    private long frameCount;
    private bool hasMeshes;
    private Exception? renderError;
    private readonly Stopwatch time = Stopwatch.StartNew();
    private double lastFrame;
    private Point lastMouse;
    private Vector3 center;
    private float distance = 120, yaw = .7f, pitch = .18f;
    private bool failed;
    private Matrix4x4[]? previousPose;
    public int PoseChanges => Volatile.Read(ref poseChanges);
    public long FrameCount => Interlocked.Read(ref frameCount);
    public Exception? RenderError => Volatile.Read(ref renderError);
    internal ILogger Logger = NullLogger.Instance;
    public event Action<Exception>? Failure;
    public PreviewParameters? Parameters { get; private set; }
    public bool HasMeshes => Volatile.Read(ref hasMeshes);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Paused { get => Volatile.Read(ref isPaused); set => Post(() => { isPaused = value; if (model != null) model.AnimationController.IsPaused = value; }); }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public float Speed { get => Volatile.Read(ref playbackSpeed); set => Post(() => { playbackSpeed = value; if (model != null) model.AnimationController.FrametimeMultiplier = value; }); }

    public ModelViewport() : base(new GLControlSettings { APIVersion = new(4, 6), Profile = ContextProfile.Core, Flags = ContextFlags.ForwardCompatible })
    {
        MouseDown += (_, e) => { lastMouse = e.Location; Focus(); };
        MouseMove += (_, e) =>
        {
            var dx = e.X - lastMouse.X; var dy = e.Y - lastMouse.Y; lastMouse = e.Location;
            if (e.Button == MouseButtons.Left) Post(() => { yaw -= dx * .008f; pitch = Math.Clamp(pitch + dy * .008f, -1.5f, 1.5f); });
            else if (e.Button == MouseButtons.Right) Post(() =>
            {
                if (renderer != null) center += (-renderer.Camera.Right * dx + renderer.Camera.Up * dy) * distance * .0015f;
            });
        };
        MouseWheel += (_, e) => { var scale = e.Delta > 0 ? .85f : 1.18f; Post(() => distance = Math.Clamp(distance * scale, .5f, 100000)); };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        renderWidth = Math.Max(1, ClientSize.Width); renderHeight = Math.Max(1, ClientSize.Height);
        var native = Context ?? throw new InvalidOperationException("无法创建 OpenGL 上下文。");
        native.MakeNoneCurrent(); // Transfer ownership before starting the renderer.
        glContext = native;
        loop = new RenderLoop(() =>
        {
            native.MakeCurrent(); native.SwapInterval = 0;
            GL.LoadBindings(new GLFWBindingsContext());
        }, Draw, () =>
        {
            try { ReleaseScene(); } finally { native.MakeNoneCurrent(); }
        }, NotifyFailure);
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        var width = ClientSize.Width; var height = ClientSize.Height;
        Post(() => { renderWidth = width; renderHeight = height; });
    }
    protected override void OnHandleDestroyed(EventArgs e)
    {
        StopRenderer();
        base.OnHandleDestroyed(e);
    }
    public void SuspendRendering(bool value) => Post(() => { suspended = value; lastFrame = time.Elapsed.TotalSeconds; });
    private void Post(Action action) => loop?.Post(action);
    private RenderLoop Worker => loop ?? throw new InvalidOperationException("预览窗口尚未就绪。");
    private void NotifyFailure(Exception ex)
    {
        Volatile.Write(ref renderError, ex);
        // Never wait for a UI callback: menus and disposal may be holding the UI thread.
        try { BeginInvoke((Action)(() => { if (!IsDisposed) Failure?.Invoke(ex); })); }
        catch (InvalidOperationException) { }
    }
    public (string[] Sequences, string[] Clips) LoadModel(string path)
    {
        Parameters = null;
        return Worker.Invoke(() =>
        {
            try
            {
                LoadModelCore(path);
                var animations = model!.Animations.Where(pair => pair.Value is not SequenceAnimation { Hidden: true })
                    .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).ToLookup(pair => pair.Value is ClipAnimation, pair => pair.Key);
                return (animations[false].ToArray(), animations[true].ToArray());
            }
            catch { failed = true; ReleaseScene(); throw; }
        });
    }
    private void LoadModelCore(string path)
    {
        ReleaseScene(); failed = false; Volatile.Write(ref renderError, null);
        GLEnvironment.Initialize(NullLogger.Instance);
        loader = new GameFileLoader(null, Path.GetFullPath(path), Logger);
        context = new RendererContext(loader, Logger);
        context.TextureStreaming.Mode = ValveResourceFormat.Renderer.Materials.TextureStreamingMode.Synchronous;
        commands = context.Device.CreateContext(); commands.Begin();
        GLEnvironment.SetDefaultRenderState();
        renderer = new Renderer(context);
        renderer.LoadRendererResources();
        text = new TextRenderer(context, renderer.Camera); text.Load();
        target = Framebuffer.Prepare("Model preview", Math.Max(1, renderWidth), Math.Max(1, renderHeight), 1, ImageFormat.RGBA16161616F, ImageFormat.D32);
        target.Initialize(); renderer.MainFramebuffer = target;
        renderer.Postprocess.Load(1); renderer.Initialize();
        using (var stream = typeof(ModelViewport).Assembly.GetManifestResourceStream("AG2.Preview.environment.vtex_c")!)
        using (var environment = new Resource { FileName = "preview_environment.vtex_c" })
        { environment.Read(stream); Renderer.LoadDefaultLighting(renderer.Scene, environment); }
        modelResource = loader.LoadFile(path) ?? throw new IOException("无法读取模型：" + path);
        if (modelResource.DataBlock is not Model definition) throw new InvalidDataException("文件不是编译后的模型。");
        model = new ModelSceneNode(renderer.Scene, definition);
        if (!model.HasMeshes) throw new InvalidDataException("模型没有可显示的网格，请检查资源依赖。");
        renderer.Scene.Add(model, true);
        renderer.Scene.Initialize(); context.ShaderLoader.LinkLoadedShaders();
        model.AnimationController.IsPaused = isPaused; model.AnimationController.FrametimeMultiplier = playbackSpeed;
        Volatile.Write(ref hasMeshes, true);
        FrameModelCore(); lastFrame = time.Elapsed.TotalSeconds;
    }

    private Dictionary<string, PreviewFloat> lastFloatSettings = [];
    public PreviewParameters LoadGraph(string path, Dictionary<string, PreviewFloat> floats) => Parameters = Worker.Invoke(() => LoadGraphCore(path, floats));
    public void PlayAnimation(string? name) => Worker.Invoke(() =>
    {
        if (model == null) return false;
        var animation = name == null ? null : model.Animations[name];
        model.SetAnimationGraph(null);
        model.SetAnimation(animation);
        model.AnimationController.Time = 0;
        ResetPlayback();
        return true;
    });

    public void ResumeGraph() => Worker.Invoke(() =>
    {
        if (model == null) return false;
        model.SetAnimation(null);
        model.SetAnimationGraph(graph);
        ResetPlayback();
        return true;
    });

    private void ResetPlayback()
    {
        model!.AnimationController.IsPaused = isPaused; model.AnimationController.FrametimeMultiplier = playbackSpeed;
        failed = false; Volatile.Write(ref renderError, null); previousPose = null; Volatile.Write(ref poseChanges, 0);
        lastFrame = time.Elapsed.TotalSeconds;
    }
    private PreviewParameters LoadGraphCore(string path, Dictionary<string, PreviewFloat> floats)
    {
        if (model == null || loader == null) throw new InvalidOperationException("请先选择模型。");
        // Read a fresh resource, rather than reuse a resource cache from an earlier compile.
        using var resource = new Resource(); resource.Read(path);
        if (resource.ResourceType != ResourceType.NmGraph || resource.DataBlock is not BinaryKV3 binary)
            throw new InvalidDataException("编译产物不是 AnimGraph 2。");
        var graph = AnimationGraph.TryLoad(binary, loader, name => model.Animations.GetValueOrDefault(name) as ClipAnimation)
            ?? throw new InvalidDataException("无法加载动画图或骨架，请检查依赖资源。");
        if (this.graph is { } previous)
        {
            foreach (var p in previous.BoolParameters) if (graph.BoolParameters.ContainsKey(p.Key)) graph.BoolParameters[p.Key] = p.Value;
            foreach (var p in previous.FloatParameters) if (graph.FloatParameters.ContainsKey(p.Key)) graph.FloatParameters[p.Key] = p.Value;
            foreach (var p in previous.IdParameters) if (graph.IdParameters.ContainsKey(p.Key)) graph.IdParameters[p.Key] = p.Value;
            foreach (var p in previous.VectorParameters) if (graph.VectorParameters.ContainsKey(p.Key)) graph.VectorParameters[p.Key] = p.Value;
        }
        foreach (var (name, spec) in floats)
            if (spec.Start is float start && graph.FloatParameters.ContainsKey(name) &&
                (this.graph?.FloatParameters.ContainsKey(name) != true || lastFloatSettings.GetValueOrDefault(name)?.Start != start))
                graph.FloatParameters[name] = start;
        model.SetAnimationGraph(graph); this.graph = graph; generation++;
        lastFloatSettings = floats;
        ResetPlayback();
        return PreviewParameters.Capture(graph, generation) with
        {
            KnownIds = graph.IdParameters.Keys.ToDictionary(name => name,
                name => graph.GetParameterIdOptions(name).Order(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal)
        };
    }
    public void SetBool(PreviewParameters owner, string name, bool value) => Post(() => { if (owner.Generation == generation) graph!.BoolParameters[name] = value; });
    public void SetFloat(PreviewParameters owner, string name, float value) => Post(() => { if (owner.Generation == generation) graph!.FloatParameters[name] = value; });
    public void SetId(PreviewParameters owner, string name, string value) => Post(() => { if (owner.Generation == generation) graph!.IdParameters[name] = value; });
    public void SetVector(PreviewParameters owner, string name, Vector4 value) => Post(() => { if (owner.Generation == generation) graph!.VectorParameters[name] = value; });
    public Task<PreviewParameters?> ReadParametersAsync() => Worker.InvokeAsync(() => graph == null ? null : PreviewParameters.Capture(graph, generation));
    public Task<(string? Name, float Time)> ReadAnimationAsync() => Worker.InvokeAsync(() =>
        (model?.AnimationController.ActiveAnimation?.Name, model?.AnimationController.Time ?? 0));
    public void FrameModel() => Post(FrameModelCore);
    private void FrameModelCore()
    {
        if (model == null) return;
        center = model.BoundingBox.Center;
        distance = Math.Max(10, model.BoundingBox.Size.Length() * .85f);
    }
    private void Draw()
    {
        if (renderer == null || target == null || failed || suspended || renderWidth < 1 || renderHeight < 1) return;
        try
        {
            target.Resize(renderWidth, renderHeight, 1); screen.Resize(renderWidth, renderHeight);
            renderer.Camera.SetViewportSize(renderWidth, renderHeight);
            renderer.Camera.Location = center + new Vector3(MathF.Cos(yaw) * MathF.Cos(pitch), MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch)) * distance;
            renderer.Camera.LookAt(center); renderer.Camera.RecalculateMatrices();
            var now = time.Elapsed.TotalSeconds; var delta = (float)Math.Clamp(now - lastFrame, 0, .1); lastFrame = now;
            renderer.Update(new Scene.UpdateContext { Camera = renderer.Camera, TextRenderer = text!, Timestep = delta });
            if (model != null)
            {
                var pose = model.AnimationController.Pose;
                if (previousPose != null && !previousPose.SequenceEqual(pose)) Interlocked.Increment(ref poseChanges);
                if (previousPose?.Length != pose.Length) previousPose = new Matrix4x4[pose.Length];
                pose.CopyTo(previousPose, 0);
            }
            renderer.Render(target); renderer.PostprocessRender(target, screen);
            glContext!.SwapBuffers();
            Interlocked.Increment(ref frameCount);
        }
        catch (Exception ex) { failed = true; NotifyFailure(ex); }
    }
    public Task<bool> CaptureFrameAsync(string path) => Worker.InvokeAsync(() => { CaptureFrameCore(path); return true; });
    private void CaptureFrameCore(string path)
    {
        Draw();
        if (RenderError != null) throw RenderError;
        using var bitmap = new Bitmap(renderWidth, renderHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, renderWidth, renderHeight), System.Drawing.Imaging.ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try { GL.BindFramebuffer(FramebufferTarget.ReadFramebuffer, 0); GL.ReadBuffer(ReadBufferMode.Front); GL.ReadPixels(0, 0, renderWidth, renderHeight, OpenTK.Graphics.OpenGL.PixelFormat.Bgra, PixelType.UnsignedByte, data.Scan0); }
        finally { bitmap.UnlockBits(data); }
        bitmap.RotateFlip(RotateFlipType.RotateNoneFlipY); bitmap.Save(path);
    }
    private void ReleaseScene()
    {
        generation++; Volatile.Write(ref hasMeshes, false);
        renderer?.Dispose(); renderer = null; model = null; graph = null;
        target?.Delete(); target = null;
        context?.Dispose(); context = null;
        modelResource?.Dispose(); modelResource = null;
        loader?.Dispose(); loader = null;
        commands?.End(); commands = null;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) StopRenderer();
        base.Dispose(disposing);
    }
    private void StopRenderer() { loop?.Dispose(); loop = null; glContext = null; }
}
