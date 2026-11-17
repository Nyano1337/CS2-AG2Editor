using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace AG2.Editor;

public sealed partial class MainWindow
{
    private void ApplyLogVisibility() => logPanel.Visibility = settings.LogEnabled ? Visibility.Visible : Visibility.Collapsed;

    private void Configure()
    {
        var dialog = new Window
        {
            Title = "设置", Owner = this, Width = 700, MinWidth = 460, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Background = Background, Foreground = Foreground, FontFamily = FontFamily, FontSize = FontSize
        };
        foreach (var type in new[] { typeof(TextBox), typeof(Button) }) dialog.Resources[type] = Resources[type];
        var panel = new StackPanel { Margin = new(18) };
        dialog.Content = panel;
        var enableLog = new CheckBox { Content = "开启底部日志打印", Foreground = Foreground, IsChecked = settings.LogEnabled };
        panel.Children.Add(enableLog);
        panel.Children.Add(new TextBlock { Text = "外部工具", FontWeight = FontWeights.SemiBold, Margin = new(0, 18, 0, 0) });

        TextBox PathField(string label, string value, bool folder = false)
        {
            panel.Children.Add(new TextBlock { Text = label, Margin = new(0, 10, 0, 3) });
            var row = new DockPanel();
            panel.Children.Add(row);
            var box = new TextBox { Text = value, VerticalContentAlignment = VerticalAlignment.Center, Padding = new(5, 2, 5, 2) };
            AutomationProperties.SetName(box, label);
            var browse = new Button { Content = "浏览…", Margin = new(6, 0, 0, 0) };
            AutomationProperties.SetName(browse, "浏览：" + label);
            DockPanel.SetDock(browse, Dock.Right); row.Children.Add(browse); row.Children.Add(box);
            browse.Click += (_, _) =>
            {
                var path = box.Text.Trim();
                var directory = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
                var initial = Directory.Exists(directory) ? directory : "";
                if (folder)
                {
                    var picker = new OpenFolderDialog { Title = "选择" + label, InitialDirectory = initial };
                    if (picker.ShowDialog(dialog) == true) box.Text = picker.FolderName;
                }
                else
                {
                    var picker = new OpenFileDialog { Title = "选择 " + label, Filter = "可执行文件 (*.exe)|*.exe",
                        InitialDirectory = initial, FileName = File.Exists(path) ? Path.GetFileName(path) : "" };
                    if (picker.ShowDialog(dialog) == true) box.Text = picker.FileName;
                }
            };
            return box;
        }
        var viewer = PathField("Source2Viewer CLI（反编译器）", settings.Viewer);
        var compiler = PathField("ResourceCompiler（资源编译器）", settings.Compiler);
        var game = PathField("游戏目录（game/csgo）", settings.Game, folder: true);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 16, 0, 0) };
        panel.Children.Add(buttons);
        var save = new Button { Content = "保存", IsDefault = true, MinWidth = 72 };
        buttons.Children.Add(save); buttons.Children.Add(new Button { Content = "取消", IsCancel = true, MinWidth = 72 });
        save.Click += (_, _) =>
        {
            var updated = new Settings { Viewer = viewer.Text.Trim(), Compiler = compiler.Text.Trim(), Game = game.Text.Trim(), LogEnabled = enableLog.IsChecked == true };
            try { updated.Save(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(dialog, ex.Message, "设置保存失败", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            settings = updated;
            ApplyLogVisibility();
            dialog.DialogResult = true;
        };
        dialog.ShowDialog();
    }
}
