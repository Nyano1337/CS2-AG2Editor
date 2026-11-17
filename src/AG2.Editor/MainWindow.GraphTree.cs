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

    private void ClickGraphTreeHeader(object sender, MouseButtonEventArgs e)
    {
        for (var element = e.OriginalSource as Visual; element != null && element != tree;
             element = VisualTreeHelper.GetParent(element) as Visual)
        {
            if (element is not Border { Name: "HeaderBorder", TemplatedParent: TreeViewItem item }) continue;
            LocateGraphTreeItem(item);
            e.Handled = true;
            return;
        }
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
