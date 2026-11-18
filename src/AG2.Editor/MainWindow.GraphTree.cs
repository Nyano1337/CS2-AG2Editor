using AG2.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace AG2.Editor;

public sealed partial class MainWindow
{
    private static readonly Style GraphTreeItemStyle = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
               xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="TreeViewItem">
            <Setter Property="Foreground" Value="#dbe4f0"/>
            <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="TreeViewItem">
                        <StackPanel>
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="16"/>
                                    <ColumnDefinition Width="*"/>
                                </Grid.ColumnDefinitions>
                                <ToggleButton x:Name="Expander" Focusable="False" Width="16"
                                              Foreground="{TemplateBinding Foreground}"
                                              IsChecked="{Binding IsExpanded, RelativeSource={RelativeSource TemplatedParent}}">
                                    <ToggleButton.Template>
                                        <ControlTemplate TargetType="ToggleButton">
                                            <Border Background="Transparent">
                                                <Path x:Name="Arrow" Data="M 4,2 L 8,6 L 4,10" Width="12" Height="12"
                                                      VerticalAlignment="Center" Stroke="{TemplateBinding Foreground}" StrokeThickness="1.2"/>
                                            </Border>
                                            <ControlTemplate.Triggers>
                                                <Trigger Property="IsChecked" Value="True">
                                                    <Setter TargetName="Arrow" Property="Data" Value="M 2,4 L 6,8 L 10,4"/>
                                                </Trigger>
                                            </ControlTemplate.Triggers>
                                        </ControlTemplate>
                                    </ToggleButton.Template>
                                </ToggleButton>
                                <Border x:Name="HeaderBorder" Grid.Column="1" Background="Transparent" Padding="3,2" CornerRadius="2">
                                    <ContentPresenter x:Name="PART_Header" ContentSource="Header" HorizontalAlignment="Left"/>
                                </Border>
                            </Grid>
                            <ItemsPresenter x:Name="Children" Margin="16,0,0,0" Visibility="Collapsed"/>
                        </StackPanel>
                        <ControlTemplate.Triggers>
                            <Trigger Property="HasItems" Value="False"><Setter TargetName="Expander" Property="Visibility" Value="Hidden"/></Trigger>
                            <Trigger Property="IsExpanded" Value="True"><Setter TargetName="Children" Property="Visibility" Value="Visible"/></Trigger>
                            <Trigger SourceName="HeaderBorder" Property="IsMouseOver" Value="True"><Setter TargetName="HeaderBorder" Property="Background" Value="#28313d"/></Trigger>
                            <Trigger Property="IsSelected" Value="True">
                                <Setter TargetName="HeaderBorder" Property="Background" Value="#36516d"/>
                                <Setter Property="Foreground" Value="#edf2f7"/>
                            </Trigger>
                            <MultiTrigger>
                                <MultiTrigger.Conditions>
                                    <Condition Property="IsSelected" Value="True"/>
                                    <Condition Property="IsSelectionActive" Value="False"/>
                                </MultiTrigger.Conditions>
                                <Setter TargetName="HeaderBorder" Property="Background" Value="#303d4d"/>
                            </MultiTrigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
        """);

    private static string GraphTreeKey(GraphRef graph) => graph.Data.S("m_ID") is { Length: > 0 } id ? id : graph.Path;

    private static void SetGraphTreeLabel(TreeViewItem item, GraphRef graph)
    {
        item.Header = graph.Label;
        item.Tag = graph;
        item.ToolTip = graph.Path + "\n" + graph.Data.S("_class") + "\n点击定位，按 Enter 进入；拖动可调整同级顺序";
    }

    private void RefreshGraphTreeLabels()
    {
        if (document == null) return;
        var graphs = Graph.All(document.Root).ToDictionary(g => g.Data);
        void Update(ItemCollection rows)
        {
            foreach (TreeViewItem row in rows)
            {
                if (row.Tag is GraphRef previous && graphs.TryGetValue(previous.Data, out var graph))
                    SetGraphTreeLabel(row, graph);
                Update(row.Items);
            }
        }
        Update(tree.Items);
        if (canvas.GraphData != null && graphs.TryGetValue(canvas.GraphData, out var current)) UpdateBreadcrumb(current);
    }

    private Border? GraphTreeHeader(object source)
    {
        for (var element = source as Visual; element != null && element != tree;
             element = VisualTreeHelper.GetParent(element) as Visual)
            if (element is Border { Name: "HeaderBorder", TemplatedParent: TreeViewItem } header) return header;
        return null;
    }

    private const string GraphRowFormat = "AG2.Editor.GraphTreeRow";
    private (TreeViewItem Row, Point Start)? pendingGraphDrag;
    private TreeViewItem? draggedGraphRow;
    private Border? markedHeader;

    private void ClickGraphTreeHeader(object sender, MouseButtonEventArgs e)
    {
        pendingGraphDrag = null;
        if (GraphTreeHeader(e.OriginalSource)?.TemplatedParent is not TreeViewItem item) return;
        item.Focus(); // Commit the inspector before switching to another node's parent graph.
        LocateGraphTreeItem(item);
        if (item.Tag is GraphRef { OwnerNode: not null }) pendingGraphDrag = (item, e.GetPosition(tree));
        e.Handled = true;
    }

    private void StartGraphTreeDrag(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) { pendingGraphDrag = null; return; }
        if (pendingGraphDrag is not { } pending) return;
        var delta = e.GetPosition(tree) - pending.Start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        pendingGraphDrag = null;
        draggedGraphRow = pending.Row;
        try { DragDrop.DoDragDrop(tree, new DataObject(GraphRowFormat, "move"), DragDropEffects.Move); }
        finally { draggedGraphRow = null; ClearGraphDropMark(); }
    }

    private void ClearGraphDropMark()
    {
        markedHeader?.ClearValue(Border.BorderBrushProperty);
        markedHeader?.ClearValue(Border.BorderThicknessProperty);
        markedHeader = null;
    }

    private void HandleGraphTreeDrag(object sender, DragEventArgs e)
    {
        if (draggedGraphRow?.Tag is not GraphRef source || !e.Data.GetDataPresent(GraphRowFormat, false)) return;
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        ClearGraphDropMark();
        if (GraphTreeHeader(e.OriginalSource) is not { TemplatedParent: TreeViewItem { Tag: GraphRef target } } header) return;
        var after = e.GetPosition(header).Y >= header.ActualHeight / 2;
        if (!TryGraphMove(source, target, after, apply: e.RoutedEvent == DragDrop.PreviewDropEvent)) return;
        e.Effects = DragDropEffects.Move;
        if (e.RoutedEvent != DragDrop.PreviewDropEvent)
        {
            markedHeader = header;
            header.BorderBrush = Brushes.LightSkyBlue;
            header.BorderThickness = after ? new Thickness(0, 0, 0, 2) : new Thickness(0, 2, 0, 0);
        }
    }

    private bool TryGraphMove(GraphRef source, GraphRef target, bool after, bool apply)
    {
        if (source.Parent is not { } parent || parent.Data != target.Parent?.Data ||
            source.OwnerNode is not { } moving || target.OwnerNode is not { } anchor || moving == anchor) return false;
        var nodes = parent.Data.A("m_nodes");
        var from = nodes.IndexOf(moving);
        var to = nodes.IndexOf(anchor);
        if (from < 0 || to < 0 || canvas.GraphData != parent.Data) return false;
        to += (after ? 1 : 0) - (from < to ? 1 : 0);
        if (from == to) return false;
        if (apply)
        {
            Checkpoint();
            nodes.RemoveAt(from);
            nodes.Insert(to, moving);
            Refresh(parent.Data.S("m_ID"));
            SelectGraphInTree(tree.Items, source.Data);
            (tree.SelectedItem as TreeViewItem)?.Focus();
        }
        return true;
    }

    private void LocateGraphTreeItem(TreeViewItem item)
    {
        if (item.Tag is not GraphRef graph) return;
        if (graph.Parent is { } parent && graph.OwnerNode is { } owner)
        {
            SetGraph(parent);
            canvas.FocusNode(owner, focusCanvas: false);
        }
        else SetGraph(graph);
        item.IsSelected = true;
        item.Focus();
    }

    private Dictionary<string, bool> CaptureGraphTreeExpansion()
    {
        var result = new Dictionary<string, bool>();
        void Visit(ItemCollection items)
        {
            foreach (TreeViewItem item in items)
            {
                if (item.Tag is GraphRef graph) result[GraphTreeKey(graph)] = item.IsExpanded;
                Visit(item.Items);
            }
        }
        Visit(tree.Items);
        return result;
    }
}
