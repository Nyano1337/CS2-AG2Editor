using AG2.Core;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Threading;

namespace AG2.Editor;

public sealed partial class MainWindow
{
    private Process? modelPreview;
    private string? previewSession;
    private long previewRevision;
    private readonly DispatcherTimer previewDebounce = new() { Interval = TimeSpan.FromMilliseconds(650) };

    private void OpenModelPreview()
    {
        Keyboard.Focus(canvas);
        if (document == null) { Log("请先新建或打开动画图。"); return; }
        if (file == null && !Save(false)) return;
        if (modelPreview is { HasExited: false })
        {
            QueueModelPreview();
            try { File.WriteAllText(Path.Combine(previewSession!, "activate"), ""); }
            catch (IOException ex) { Log("无法激活动画预览：" + ex.Message); }
            return;
        }
        var executable = Path.Combine(AppContext.BaseDirectory, "preview", "AG2.Preview.exe");
        if (!File.Exists(executable)) { Log("动画预览程序不存在，请从根目录运行 build.ps1 完整构建。"); return; }
        try
        {
            previewSession = Path.Combine(Settings.DirectoryPath, "preview-sessions", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(previewSession);
            WriteModelPreviewSnapshot();
            var start = new ProcessStartInfo(executable) { UseShellExecute = false };
            start.ArgumentList.Add(previewSession);
            modelPreview?.Dispose();
            modelPreview = Process.Start(start);
            Log("动画预览已打开；修改提交后自动编译并刷新预览。");
        }
        catch (Exception ex) { Log("无法打开动画预览：" + ex.Message); }
    }

    private void QueueModelPreview()
    {
        if (modelPreview is not { HasExited: false }) return;
        previewDebounce.Stop(); previewDebounce.Start();
    }

    private void WriteModelPreviewSnapshot()
    {
        previewDebounce.Stop();
        if (previewSession == null) return;
        var path = Path.Combine(previewSession, "request.json");
        var request = new ModelPreviewRequest(++previewRevision, file ?? "", document?.ToString() ?? "",
            settings.Compiler, settings.Game, Environment.ProcessId);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(request));
        File.Move(path + ".tmp", path, true);
    }

    private void CloseModelPreview()
    {
        previewDebounce.Stop();
        if (previewSession != null && modelPreview is { HasExited: false })
            try { File.WriteAllText(Path.Combine(previewSession, "close"), ""); } catch (IOException) { }
        modelPreview?.Dispose(); modelPreview = null;
    }
}
