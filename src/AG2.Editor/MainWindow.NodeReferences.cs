using AG2.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AG2.Editor;

public sealed partial class MainWindow
{
    private void ShowNodeReferences(Kv target)
    {
        if (document is not { } source) return;
        var hits = NodeReferences.Find(source.Root, target);
        var dialog = new Window
        {
            Owner = this, Title = "查看引用", Width = 760, Height = 420, MinWidth = 440, MinHeight = 260,
            Background = Background, Foreground = Foreground, FontFamily = FontFamily, FontSize = FontSize,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        foreach (var type in new[] { typeof(ListBox), typeof(Button) }) dialog.Resources[type] = Resources[type];
        var panel = new DockPanel { Margin = new(14) };
        dialog.Content = panel;
        var title = new TextBlock { Text = $"{Graph.Label(target)}   ·   {target.S("m_ID")}", Margin = new(0, 0, 0, 8) };
        DockPanel.SetDock(title, Dock.Top); panel.Children.Add(title);
        var footer = new DockPanel { Margin = new(0, 8, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom); panel.Children.Add(footer);
        var close = new Button { Content = "关闭", IsCancel = true };
        var locate = new Button { Content = "定位引用", IsDefault = true, IsEnabled = false };
        foreach (var button in new[] { close, locate }) { DockPanel.SetDock(button, Dock.Right); footer.Children.Add(button); }
        footer.Children.Add(new TextBlock { Text = hits.Count == 0 ? "当前文档没有引用此节点" : $"共 {hits.Count} 处引用", VerticalAlignment = VerticalAlignment.Center });
        var list = new ListBox { ItemsSource = hits };
        panel.Children.Add(list);
        list.SelectionChanged += (_, _) => locate.IsEnabled = list.SelectedItem is NodeReference { Graph: not null };
        if (hits.Count > 0) list.SelectedIndex = 0;
        locate.Click += (_, _) => dialog.DialogResult = true;
        list.MouseDoubleClick += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left && locate.IsEnabled && e.OriginalSource is DependencyObject element &&
                ItemsControl.ContainerFromElement(list, element) is ListBoxItem) dialog.DialogResult = true;
        };
        if (dialog.ShowDialog() != true || list.SelectedItem is not NodeReference { Graph: { } graph } hit) return;
        if (!ReferenceEquals(source, document)) { MessageBox.Show(this, "文档已更新，请重新查看引用。", "查看引用"); return; }
        SetGraph(graph);
        if (hit.Node != null) canvas.FocusNode(hit.Node);
        else if (hit.Connection != null) canvas.FocusConnection(hit.Connection);
        else { canvas.Selected = null; Inspect(null); canvas.Fit(); canvas.Focus(); canvas.InvalidateVisual(); }
    }
}
