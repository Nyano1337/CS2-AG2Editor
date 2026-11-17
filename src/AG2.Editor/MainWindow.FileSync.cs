using AG2.Core;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace AG2.Editor;

public sealed partial class MainWindow
{
    private FileSystemWatcher? documentWatcher;
    private string? watchedFile, observedFileText;
    private readonly DispatcherTimer fileReloadTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private int fileReloadAttempts;
    private bool reloadingFile, fileSyncClosed;

    private void InitializeFileSync()
    {
        fileReloadTimer.Tick += (_, _) =>
        {
            fileReloadTimer.Stop();
            if (!SynchronizeExternalFile() && ++fileReloadAttempts < 5) fileReloadTimer.Start();
        };
        Activated += (_, _) => QueueFileReload();
        Closed += (_, _) =>
        {
            fileSyncClosed = true;
            fileReloadTimer.Stop();
            documentWatcher?.Dispose();
        };
    }

    private void WatchDocumentFile()
    {
        if (fileSyncClosed || string.Equals(watchedFile, file, StringComparison.OrdinalIgnoreCase)) return;
        fileReloadTimer.Stop();
        documentWatcher?.Dispose(); documentWatcher = null;
        watchedFile = file; observedFileText = null;
        if (file == null) return;
        try
        {
            documentWatcher = new(Path.GetDirectoryName(Path.GetFullPath(file))!, Path.GetFileName(file))
            { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName };
            var current = documentWatcher;
            void Changed(object sender, FileSystemEventArgs args) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (ReferenceEquals(documentWatcher, current)) QueueFileReload();
            }));
            documentWatcher.Changed += Changed;
            documentWatcher.Created += Changed;
            documentWatcher.Deleted += Changed;
            documentWatcher.Renamed += (sender, args) => Changed(sender, args);
            documentWatcher.Error += (_, _) => Dispatcher.BeginInvoke(new Action(QueueFileReload));
            documentWatcher.EnableRaisingEvents = true;
            QueueFileReload();
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        { Log("无法监听 KV3 文件修改：" + ex.Message); }
    }

    private void QueueFileReload()
    {
        if (fileSyncClosed || file == null) return;
        fileReloadAttempts = 0;
        fileReloadTimer.Stop(); fileReloadTimer.Start();
    }

    // Also checked before saving, so a queued filesystem event cannot be overwritten by our save.
    private bool SynchronizeExternalFile(Action<string>? onError = null)
    {
        if (reloadingFile || file == null || document == null) return true;
        reloadingFile = true;
        try
        {
            var text = File.ReadAllText(file);
            if (text == observedFileText) return true;
            ApplyExternalDocument(text, () => MessageBox.Show(this,
                "KV3 文件已被外部修改，编辑器中也有未保存的修改。\n\n是否载入外部版本？\n是：载入外部版本，当前修改可通过撤销恢复。\n否：保留编辑器版本，下次保存将覆盖外部修改。",
                "KV3 文件修改冲突", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
            observedFileText = text;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or System.Text.Json.JsonException)
        {
            var message = "KV3 外部修改暂未载入，保留当前文档：" + ex.Message;
            if (onError != null) onError(message);
            else if (fileReloadAttempts == 0) Log(message);
            return false;
        }
        finally { reloadingFile = false; }
    }

    private void ApplyExternalDocument(string text, Func<bool> confirmConflict)
    {
        var parsed = Kv3.Parse(text);
        if (parsed.Root.S("_class") != "CNmGraphDocument" || Graph.All(parsed.Root).Count == 0)
            throw new FormatException("不是可编辑的 CNmGraphDocument。");
        var normalized = parsed.ToString();
        if (normalized == saved) return; // Includes our own saves and formatting-only external edits.
        Keyboard.Focus(canvas); // Commit the active property editor before deciding whether there is a conflict.
        canvas.EndInteraction();
        if (Dirty && document!.ToString() != normalized && !confirmConflict())
        {
            // The disk baseline changed even when the user chooses to keep local edits.
            saved = normalized;
            Changed();
            return;
        }
        var graphId = canvas.GraphData?.S("m_ID");
        Checkpoint();
        document = parsed; saved = normalized;
        Refresh(graphId, arrange: false);
        Log("已同步 KV3 外部修改：" + file);
    }
}
