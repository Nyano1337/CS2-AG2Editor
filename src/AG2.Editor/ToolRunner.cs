using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace AG2.Editor;
public sealed class Settings
{
    public string Viewer { get; set; } = @"C:\Users\Administrator\Desktop\Source2Viewer-cli\Source2Viewer-CLI.exe";
    public string Compiler { get; set; } = @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\resourcecompiler.exe";
    public string Game { get; set; } = @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\csgo";
    public string Vpk { get; set; } = @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\csgo\pak01_dir.vpk";
    public static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CS2-AG2Editor");
    public static Settings Load() { var p = Path.Combine(DirectoryPath, "settings.json"); try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(p)) ?? new(); } catch { return new(); } }
    public void Save() { Directory.CreateDirectory(DirectoryPath); File.WriteAllText(Path.Combine(DirectoryPath, "settings.json"), JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
}
public static class ToolRunner
{
    public static async Task<int> Run(string executable, IEnumerable<string> args, Action<string> log, CancellationToken token)
    {
        if (!File.Exists(executable)) throw new FileNotFoundException("工具路径不存在，请打开工具设置。", executable);
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(executable)! };
        foreach (var a in args) info.ArgumentList.Add(a);
        log(executable + " " + string.Join(" ", info.ArgumentList.Select(a => "\"" + a + "\"")));
        using var process = Process.Start(info) ?? throw new InvalidOperationException("无法启动工具");
        using var registration = token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } });
        async Task Pump(StreamReader stream) { while (await stream.ReadLineAsync() is { } line) log(line); }
        await Task.WhenAll(Pump(process.StandardOutput), Pump(process.StandardError), process.WaitForExitAsync(token));
        log("Exit code: " + process.ExitCode); return process.ExitCode;
    }
}
