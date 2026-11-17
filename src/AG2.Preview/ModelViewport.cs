using System.Diagnostics;
using System.Numerics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using OpenTK.GLControl;
using OpenTK.Graphics.OpenGL;
using OpenTK.Windowing.Common;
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
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly Stopwatch time = Stopwatch.StartNew();
    private double lastFrame;
    private Point lastMouse;
    private Vector3 center;
    private float distance = 120, yaw = .7f, pitch = .18f;
    private bool failed;
    private Matrix4x4[]? previousPose;
    public int PoseChanges { get; private set; }
    public Exception? RenderError { get; private set; }
    internal ILogger Logger = NullLogger.Instance;
    public event Action<Exception>? Failure;
    public AnimationGraph? Graph { get; private set; }
    public bool HasMeshes => model?.HasMeshes == true;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Paused { get => model?.AnimationController.IsPaused ?? false; set { if (model != null) model.AnimationController.IsPaused = value; } }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public float Speed { get => model?.AnimationController.FrametimeMultiplier ?? 1; set { if (model != null) model.AnimationController.FrametimeMultiplier = value; } }

    public ModelViewport() : base(new GLControlSettings { APIVersion = new(4, 6), Profile = ContextProfile.Core, Flags = ContextFlags.ForwardCompatible })
    {
        timer.Tick += (_, _) => { if (FindForm()?.WindowState != FormWindowState.Minimized) Draw(); };
        Paint += (_, _) => Draw();
        MouseDown += (_, e) => { lastMouse = e.Location; Focus(); };
        MouseMove += (_, e) =>
        {
            var dx = e.X - lastMouse.X; var dy = e.Y - lastMouse.Y; lastMouse = e.Location;
            if (e.Button == MouseButtons.Left) { yaw -= dx * .008f; pitch = Math.Clamp(pitch + dy * .008f, -1.5f, 1.5f); }
            else if (e.Button == MouseButtons.Right && renderer != null)
                center += (-renderer.Camera.Right * dx + renderer.Camera.Up * dy) * distance * .0015f;
        };
        MouseWheel += (_, e) => distance = Math.Clamp(distance * (e.Delta > 0 ? .85f : 1.18f), .5f, 100000);
    }

    private void Current() { MakeCurrent(); commands?.Begin(); }
    public void LoadModel(string path)
    {
        timer.Stop(); Current(); ReleaseScene(); failed = false;
        GL.LoadBindings(new GLFWBindingsContext());
        GLEnvironment.Initialize(NullLogger.Instance);
        loader = new GameFileLoader(null, Path.GetFullPath(path), Logger);
        context = new RendererContext(loader, Logger);
        context.TextureStreaming.Mode = ValveResourceFormat.Renderer.Materials.TextureStreamingMode.Synchronous;
        commands = context.Device.CreateContext(); commands.Begin();
        GLEnvironment.SetDefaultRenderState();
        renderer = new Renderer(context);
        renderer.LoadRendererResources();
        text = new TextRenderer(context, renderer.Camera); text.Load();
        target = Framebuffer.Prepare("Model preview", Math.Max(1, Width), Math.Max(1, Height), 1, ImageFormat.RGBA16161616F, ImageFormat.D32);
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
        FrameModel(); lastFrame = time.Elapsed.TotalSeconds; timer.Start();
    }

    public AnimationGraph LoadGraph(string path)
    {
        if (model == null || loader == null) throw new InvalidOperationException("请先选择模型。");
        Current();
        // Read a fresh resource, rather than reuse a resource cache from an earlier compile.
        using var resource = new Resource(); resource.Read(path);
        if (resource.ResourceType != ResourceType.NmGraph || resource.DataBlock is not BinaryKV3 binary)
            throw new InvalidDataException("编译产物不是 AnimGraph 2。");
        var graph = AnimationGraph.TryLoad(binary, loader, name => model.Animations.GetValueOrDefault(name) as ClipAnimation)
            ?? throw new InvalidDataException("无法加载动画图或骨架，请检查依赖资源。");
        var wasPaused = Paused; var speed = Speed;
        model.SetAnimationGraph(graph); Graph = graph; Paused = wasPaused; Speed = speed;
        failed = false; RenderError = null; previousPose = null; PoseChanges = 0; timer.Start(); return graph;
    }
    public void FrameModel()
    {
        if (model == null) return;
        center = model.BoundingBox.Center;
        distance = Math.Max(10, model.BoundingBox.Size.Length() * .85f);
    }
    private void Draw()
    {
        if (renderer == null || target == null || failed || Width < 1 || Height < 1) return;
        try
        {
            Current();
            target.Resize(Width, Height, 1); screen.Resize(Width, Height);
            renderer.Camera.SetViewportSize(Width, Height);
            renderer.Camera.Location = center + new Vector3(MathF.Cos(yaw) * MathF.Cos(pitch), MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch)) * distance;
            renderer.Camera.LookAt(center); renderer.Camera.RecalculateMatrices();
            var now = time.Elapsed.TotalSeconds; var delta = (float)Math.Clamp(now - lastFrame, 0, .1); lastFrame = now;
            renderer.Update(new Scene.UpdateContext { Camera = renderer.Camera, TextRenderer = text!, Timestep = delta });
            if (model != null)
            {
                var pose = model.AnimationController.Pose;
                if (previousPose != null && !previousPose.SequenceEqual(pose)) PoseChanges++;
                if (previousPose?.Length != pose.Length) previousPose = new Matrix4x4[pose.Length];
                pose.CopyTo(previousPose, 0);
            }
            renderer.Render(target); renderer.PostprocessRender(target, screen);
            SwapBuffers();
        }
        catch (Exception ex) { failed = true; RenderError = ex; timer.Stop(); Failure?.Invoke(ex); }
    }
    public void CaptureFrame(string path)
    {
        Draw(); Current();
        using var bitmap = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, Width, Height), System.Drawing.Imaging.ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try { GL.BindFramebuffer(FramebufferTarget.ReadFramebuffer, 0); GL.ReadBuffer(ReadBufferMode.Front); GL.ReadPixels(0, 0, Width, Height, OpenTK.Graphics.OpenGL.PixelFormat.Bgra, PixelType.UnsignedByte, data.Scan0); }
        finally { bitmap.UnlockBits(data); }
        bitmap.RotateFlip(RotateFlipType.RotateNoneFlipY); bitmap.Save(path);
    }
    private void ReleaseScene()
    {
        renderer?.Dispose(); renderer = null; model = null; Graph = null;
        target?.Delete(); target = null;
        context?.Dispose(); context = null;
        modelResource?.Dispose(); modelResource = null;
        loader?.Dispose(); loader = null;
        commands?.End(); commands = null;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Stop(); timer.Dispose();
            if (context != null) { Current(); ReleaseScene(); }
        }
        base.Dispose(disposing);
    }
}
