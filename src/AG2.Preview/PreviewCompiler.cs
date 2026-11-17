using System.Diagnostics;
using AG2.Core;

namespace AG2.Preview;

// Compiles snapshots alongside the document to preserve Source 2 content roots.
// Only files created by this session are removed. The user's source is never saved here.
internal sealed class PreviewCompiler(string session) : IDisposable
{
    private readonly List<string> owned = [];
    private readonly string token = Guid.NewGuid().ToString("N");
    private int attempt;
    public async Task<string> Compile(ModelPreviewRequest request, CancellationToken cancellation)
    {
        if (!File.Exists(request.SourceFile)) throw new InvalidOperationException("请先保存当前图，再打开动画预览。");
        var source = Path.GetFullPath(request.SourceFile);
        var marker = Path.DirectorySeparatorChar + "content" + Path.DirectorySeparatorChar;
        int split = source.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (split < 0) throw new InvalidOperationException("图文件必须位于 Source 2 工程的 content 目录中。");
        var outputRoot = source[..split] + Path.DirectorySeparatorChar + "game" + Path.DirectorySeparatorChar;
        var name = $"ag2preview_{token}_{++attempt}.vnmgraph";
        var snapshot = Path.Combine(Path.GetDirectoryName(source)!, name);
        var compiled = Path.Combine(outputRoot, Path.GetRelativePath(source[..(split + marker.Length)], snapshot)) + "_c";
        owned.Add(snapshot); owned.Add(compiled);
        await File.WriteAllTextAsync(snapshot, request.Document, cancellation);
        var start = new ProcessStartInfo(request.Compiler)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = session
        };
        foreach (var arg in new[] { "-i", snapshot, "-game", request.Game, "-nop4" }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("无法启动 resourcecompiler。");
        using var registration = cancellation.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } });
        var stdout = process.StandardOutput.ReadToEndAsync(cancellation);
        var stderr = process.StandardError.ReadToEndAsync(cancellation);
        await process.WaitForExitAsync(cancellation);
        var log = await stdout + Environment.NewLine + await stderr;
        await File.WriteAllTextAsync(Path.Combine(session, "compile.log"), log, cancellation);
        if (process.ExitCode != 0 || !File.Exists(compiled))
            throw new InvalidOperationException("编译失败，继续显示上次成功的预览。\n" + log);
        return compiled;
    }

    public void ReleaseOld(string keep)
    {
        foreach (var path in owned.Where(p => p != keep && p + "_c" != keep).ToArray())
            try { File.Delete(path); owned.Remove(path); } catch (IOException) { }
    }
    public void Dispose()
    {
        foreach (var path in owned) try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
