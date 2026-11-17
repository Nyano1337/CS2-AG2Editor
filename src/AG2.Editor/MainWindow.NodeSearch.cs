using AG2.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace AG2.Editor;

public sealed partial class MainWindow
{
    private string lastNodeQuery = "";
    private bool searchAllGraphs;
    private enum NodeSearchMode { Alias, Id, Type }
    private NodeSearchMode lastSearchMode;

    private sealed record NodeHit(GraphRef Graph, Kv Node, string GraphType, string Alias, string ClassName)
    {
        public string TypeName { get; } = AG2.Core.Graph.TypeLabel(ClassName);
        public string Id { get; } = Node.S("m_ID");
        public string IdLabel => $"{Id}   ·   {this}";
        public override string ToString() => string.IsNullOrWhiteSpace(Alias) ? $"{TypeName}   ·   {Graph.Path}" : $"{Alias}   ·   {TypeName}   ·   {Graph.Path}";
    }

    private void FindNode()
    {
        if (document is not { } source || canvas.GraphData is not { } current) return;
        canvas.Focus();
        canvas.EndInteraction();
        var dialog = new Window
        {
            Owner = this, Title = "查找节点", Width = 680, Height = 420, MinWidth = 420, MinHeight = 270,
            Background = Background, Foreground = Foreground, FontFamily = FontFamily, FontSize = FontSize,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        foreach (var type in new[] { typeof(TextBox), typeof(ListBox), typeof(Button) })
            dialog.Resources[type] = Resources[type];

        var pane = new DockPanel { Margin = new(14) };
        dialog.Content = pane;
        var header = new DockPanel { Margin = new(0, 0, 0, 8) };
        DockPanel.SetDock(header, Dock.Top); pane.Children.Add(header);
        var scopes = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(scopes, Dock.Right); header.Children.Add(scopes);
        RadioButton Option(Panel parent, string label, bool active)
        {
            var radio = new RadioButton { Content = label, IsChecked = active, Foreground = Foreground,
                VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 0, 0, 0) };
            parent.Children.Add(radio); return radio;
        }
        var local = Option(scopes, "当前", !searchAllGraphs);
        var global = Option(scopes, "全局", searchAllGraphs);
        var query = new TextBox { Text = lastNodeQuery, Padding = new(5, 3, 5, 3) };
        AutomationProperties.SetName(query, "搜索节点");
        header.Children.Add(query);
        var filters = new WrapPanel { Margin = new(0, 0, 0, 8) };
        DockPanel.SetDock(filters, Dock.Top); pane.Children.Add(filters);
        var byAlias = Option(filters, "别名", lastSearchMode == NodeSearchMode.Alias);
        var byId = Option(filters, "ID", lastSearchMode == NodeSearchMode.Id);
        var byType = Option(filters, "类型", lastSearchMode == NodeSearchMode.Type);
        NodeSearchMode Mode() => byId.IsChecked == true ? NodeSearchMode.Id :
            byType.IsChecked == true ? NodeSearchMode.Type : NodeSearchMode.Alias;
        filters.Children.Add(new TextBlock { Text = "图类型", Margin = new(24, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        var graphs = Graph.All(source.Root);
        var kinds = graphs.Select(g => g.Data.S("m_graphType")).Where(s => s.Length > 0)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        var graphType = new ComboBox { MinWidth = 130, ItemsSource = kinds.Prepend("全部").ToArray(), SelectedIndex = 0 };
        AutomationProperties.SetName(graphType, "图类型");
        filters.Children.Add(graphType);
        var footer = new DockPanel { Margin = new(0, 8, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom); pane.Children.Add(footer);
        var go = new Button { Content = "定位节点", IsDefault = true };
        DockPanel.SetDock(go, Dock.Right); footer.Children.Add(go);
        var statusText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        footer.Children.Add(statusText);
        var results = new ListBox();
        pane.Children.Add(results);

        var index = graphs.SelectMany(g => g.Data.A("m_nodes")
            .Select(n => new NodeHit(g, n, g.Data.S("m_graphType"), n.S("m_name"), n.S("_class")))).ToArray();
        void Filter()
        {
            var term = query.Text.Trim();
            var kind = graphType.SelectedIndex > 0 ? graphType.SelectedItem as string : null;
            var active = term.Length != 0 || kind != null;
            var mode = Mode();
            string SearchValue(NodeHit h) => mode switch { NodeSearchMode.Id => h.Id, NodeSearchMode.Type => h.ClassName, _ => h.Alias };
            NodeHit[] hits = !active ? [] : index
                .Where(h => (global.IsChecked == true || ReferenceEquals(h.Graph.Data, current))
                    && (kind == null || h.GraphType == kind)
                    && SearchValue(h).Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(h => SearchValue(h).Equals(term, StringComparison.OrdinalIgnoreCase)
                    || mode == NodeSearchMode.Type && h.TypeName.Equals(term, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            results.DisplayMemberPath = mode == NodeSearchMode.Id ? nameof(NodeHit.IdLabel) : "";
            results.ItemsSource = hits;
            results.SelectedIndex = hits.Length > 0 ? 0 : -1;
            if (hits.Length > 0) results.ScrollIntoView(hits[0]);
            go.IsEnabled = hits.Length > 0;
            statusText.Text = !active ? "" : hits.Length == 0 ? "未找到匹配的节点" : $"{hits.Length} 个匹配节点";
        }
        query.TextChanged += (_, _) => Filter();
        global.Checked += (_, _) => Filter(); local.Checked += (_, _) => Filter();
        byAlias.Checked += (_, _) => Filter(); byId.Checked += (_, _) => Filter(); byType.Checked += (_, _) => Filter();
        graphType.SelectionChanged += (_, _) => Filter();
        query.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Down or Key.Up) || results.Items.Count == 0) return;
            results.SelectedIndex = Math.Clamp(results.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, results.Items.Count - 1);
            results.ScrollIntoView(results.SelectedItem); e.Handled = true;
        };
        results.MouseDoubleClick += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject target &&
                ItemsControl.ContainerFromElement(results, target) is ListBoxItem) dialog.DialogResult = true;
        };
        go.Click += (_, _) => dialog.DialogResult = true;
        dialog.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; dialog.DialogResult = false; } };
        dialog.Loaded += (_, _) => { query.Focus(); query.SelectAll(); };
        Filter();
        var accepted = dialog.ShowDialog() == true;
        lastNodeQuery = query.Text; searchAllGraphs = global.IsChecked == true; lastSearchMode = Mode();
        if (!accepted || results.SelectedItem is not NodeHit hit) return;
        if (!ReferenceEquals(document, source)) { Log("文档已更新，请重新查找节点。"); return; }
        SetGraph(hit.Graph);
        canvas.FocusNode(hit.Node);
    }
}
