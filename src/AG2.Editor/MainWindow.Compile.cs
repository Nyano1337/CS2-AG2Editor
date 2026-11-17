using AG2.Core;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;

namespace AG2.Editor;

public sealed partial class MainWindow
{
    private async Task Compile()
    {
        if (document == null || operation != null) return;
        var errors = Graph.Validate(document.Root);
        if (errors.Count != 0) { ReportCompileFailure(string.Join(Environment.NewLine, errors)); return; }
        if (!Save(false, ReportCompileFailure)) return;

        var output = new ConcurrentQueue<string>();
        void Capture(string line) { output.Enqueue(line); Log(line); }
        operation = new();
        try
        {
            var exit = await ToolRunner.Run(settings.Compiler, ["-i", file!, "-game", settings.Game, "-nop4"], Capture, operation.Token);
            if (operation.IsCancellationRequested || !IsLoaded) return;
            if (exit != 0 || output.Any(IsCompilerError))
            {
                ReportCompileFailure($"编译失败（退出码 {exit}）", output);
                return;
            }
            if (settings.LogEnabled) Log("编译器退出成功，请检查日志中的输出路径和资源诊断。");
            else MessageBox.Show(this, "编译成功", "编译", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException) { Log("编译已取消"); }
        catch (Exception ex) { if (IsLoaded) ReportCompileFailure(ex.Message, output); }
        finally { operation.Dispose(); operation = null; }
    }

    private static bool IsCompilerError(string line)
    {
        var text = line.AsSpan().TrimStart();
        return text.StartsWith("RESOURCE COMPILE ERROR:", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase);
    }

    private void ReportCompileFailure(string message) => ReportCompileFailure(message, []);

    private void ReportCompileFailure(string message, IEnumerable<string> output)
    {
        if (settings.LogEnabled) { Log(message); return; }
        var dialog = new Window
        {
            Title = "编译失败", Owner = this, Width = 760, Height = 440, MinWidth = 360, MinHeight = 220,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Background = Background, Foreground = Foreground
        };
        foreach (var type in new[] { typeof(TextBox), typeof(Button) }) dialog.Resources[type] = Resources[type];
        var panel = new DockPanel { Margin = new(12) };
        var close = new Button { Content = "关闭", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 72 };
        DockPanel.SetDock(close, Dock.Bottom); panel.Children.Add(close);
        var lines = output.ToArray();
        var diagnostic = lines.FirstOrDefault(IsCompilerError);
        var summary = diagnostic == null ? message : message + Environment.NewLine + diagnostic.Trim();
        panel.Children.Add(new TextBox { Text = lines.Length == 0 ? summary : summary + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, lines),
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = panel;
        dialog.ShowDialog();
    }
}
