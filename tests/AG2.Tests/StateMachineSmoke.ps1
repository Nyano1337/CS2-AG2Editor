# Run after ./build.ps1: pwsh -NoProfile -STA -File tests/AG2.Tests/StateMachineSmoke.ps1
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Add-Type -AssemblyName PresentationFramework,PresentationCore
Add-Type -Path (Join-Path $repoRoot '.build/AG2.Core.dll')
Add-Type -Path (Join-Path $repoRoot '.build/AG2.Editor.dll')
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$window = [AG2.Editor.MainWindow]::new($null)
$canvas = [AG2.Editor.MainWindow].GetField('canvas',$flags).GetValue($window)
$graph = [AG2.Core.Kv3]::ParseValue(@'
{_class="CNmGraphDocStateMachineGraph" m_ID="sm" m_graphType="StateMachine" m_entryStateID="a" m_nodes=[
 {_class="CNmGraphDocStateNode" m_ID="a" m_position=[10,20]},
 {_class="CNmGraphDocStateNode" m_ID="b" m_position=[20,20]},
 {_class="CNmGraphDocTransitionConduitNode" m_ID="ab" m_startStateID="a" m_endStateID="b"
  m_pSecondaryGraph={_class="CNmGraphDocFlowGraph" m_ID="condition" m_graphType="TransitionConduit" m_nodes=[]}},
 {_class="CNmGraphDocTransitionConduitNode" m_ID="ba" m_startStateID="b" m_endStateID="a"},
 {_class="CNmGraphDocTransitionConduitNode" m_ID="bb" m_startStateID="b" m_endStateID="b"}
]}
'@)
$root = [AG2.Core.Kv]::Obj(); $root['m_pRootGraph']=$graph
$doc = [AG2.Core.Kv3]::new();$doc.Root=$root
$documentField = [AG2.Editor.MainWindow].GetField('document',$flags)
$documentField.SetValue($window,$doc);$canvas.GraphData=$graph
$before=$doc.ToString()
$canvas.Measure([Windows.Size]::new(1200,800));$canvas.Arrange([Windows.Rect]::new(0,0,1200,800))
$canvas.ArrangeGraph()
$after=$doc.ToString()
$undo=[AG2.Editor.MainWindow].GetField('undo',$flags).GetValue($window)
if($before -eq $after -or $undo.Count -ne 1){throw 'Layout did not create exactly one undo entry'}
$canvas.ArrangeGraph()
if($undo.Count -ne 1){throw 'Repeated layout added undo entry'}
$routes=[AG2.Editor.GraphCanvas].GetMethod('StateRoutes',$flags)
$routes.Invoke($canvas,@()) | Out-Null
$cacheField=[AG2.Editor.GraphCanvas].GetField('stateRoutes',$flags)
$cached=$cacheField.GetValue($canvas)
if($cached.Count -ne 6){throw 'Missing transition routes'}
$canvas.Selected=$graph.A('m_nodes')[2]
$routes.Invoke($canvas,@()) | Out-Null
if(![object]::ReferenceEquals($cached,$cacheField.GetValue($canvas))){throw 'Selection unnecessarily rebuilt routes'}
$canvas.UpdateLayout()
$bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new(1200,800,96,96,[Windows.Media.PixelFormats]::Pbgra32)
$bitmap.Render($canvas)
# Dragging recomputes routes, including those of other transitions that must avoid the moved card.
$node=$graph.A('m_nodes')[1]
[AG2.Core.Graph]::Position($node,900,420)
$routes.Invoke($canvas,@()) | Out-Null
if([object]::ReferenceEquals($cached,$cacheField.GetValue($canvas))){throw 'Move retained stale routes'}
$history=[AG2.Editor.MainWindow].GetMethod('History',$flags)
$history.Invoke($window,@($false)) | Out-Null
if($documentField.GetValue($window).ToString() -ne $before){throw 'Undo failed to restore all original data'}
$history.Invoke($window,@($true)) | Out-Null
# Redo restores the state captured at Undo, including our synthetic move.
if([AG2.Core.Graph]::Coord($canvas.GraphData.A('m_nodes')[1],0) -ne 900){throw 'Redo failed to restore positions'}
$transition=$canvas.GraphData.A('m_nodes')[2]
$canvas.EnterNode.Invoke($transition)
if($canvas.GraphData.S('m_ID') -ne 'condition'){throw 'Transition condition subgraph is no longer accessible'}
if(@($routes.Invoke($canvas,@())).Count -ne 0){throw 'Condition graph retained state routes'}
# A state can own both graphs; secondary-first member order must not affect double-click navigation.
$back=[AG2.Editor.MainWindow].GetMethod('NavigateBack',$flags)
$back.Invoke($window,@()) | Out-Null
$state=$canvas.GraphData.A('m_nodes')[0]
$state['m_pSecondaryGraph']=[AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocFlowGraph" m_ID="secondary" m_nodes=[]}')
$state['m_pChildGraph']=[AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocFlowGraph" m_ID="primary" m_nodes=[]}')
$canvas.Selected=$state
$canvas.EnterNode.Invoke($state)
if($canvas.GraphData.S('m_ID') -ne 'primary'){throw 'Double-click did not prefer the direct primary graph'}
$back.Invoke($window,@()) | Out-Null
if($canvas.GraphData.S('m_ID') -ne 'sm' -or $canvas.Selected.S('m_ID') -ne 'a'){throw 'Back lost the parent graph or selection'}
$createMenu=[AG2.Editor.GraphCanvas].GetMethod('CreateNodeMenu',$flags)
$globalTransition=[AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocGlobalTransitionNode" m_ID="global" m_stateID="b" m_name="unrelated alias"}')
$state['m_pSecondaryGraph'].A('m_nodes').Add($globalTransition)
$canvas.EnterGraph.Invoke($state['m_pSecondaryGraph'])
$canvas.Selected=$globalTransition
$targetItem=$createMenu.Invoke($canvas,@($globalTransition)).Items[0]
if ($targetItem.Header -ne '查看目标' -or !$targetItem.IsEnabled) {throw 'Global transition target action must be first'}
$targetItem.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
if ($canvas.GraphData.S('m_ID') -ne 'sm' -or $canvas.Selected.S('m_ID') -ne 'b') {throw 'Global transition did not navigate by state ID'}
$back.Invoke($window,@()) | Out-Null
$globalTransition['m_stateID']=[AG2.Core.Kv]::Str('missing')
if ($createMenu.Invoke($canvas,@($globalTransition)).Items[0].IsEnabled) {throw 'Missing state should disable navigation'}
$entryOverride=[AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocEntryOverrideNode" m_ID="entry" m_stateID="a" m_name="different alias"}')
$canvas.GraphData.A('m_nodes').Add($entryOverride)
$canvas.Selected=$entryOverride
$entryTarget=$createMenu.Invoke($canvas,@($entryOverride)).Items[0]
if ($entryTarget.Header -ne '查看目标' -or !$entryTarget.IsEnabled) {throw 'EntryOverride target action must be first'}
$entryTarget.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
if ($canvas.GraphData.S('m_ID') -ne 'sm' -or $canvas.Selected.S('m_ID') -ne 'a') {throw 'EntryOverride did not navigate by state ID'}
$back.Invoke($window,@()) | Out-Null
$paramRef=[AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocIDParameterReferenceNode" m_ID="ref" m_name="stale alias"}')
$canvas.GraphData.A('m_nodes').Add($paramRef)
$canvas.Selected=$paramRef
foreach ($kind in 'Control','Virtual') {
    $definition=[AG2.Core.Kv3]::ParseValue("{_class=`"CNmGraphDocID${kind}ParameterNode`" m_ID=`"test-$kind`" m_name=`"same alias`"}")
    $state['m_pChildGraph'].A('m_nodes').Add($definition)
    $paramRef['m_parameterUUID']=[AG2.Core.Kv]::Str("TEST-$kind")
    $action=$createMenu.Invoke($canvas,@($paramRef)).Items[0]
    if ($action.Header -ne '查看目标' -or !$action.IsEnabled) {throw 'Parameter target must be first'}
    $action.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
    if ($canvas.GraphData.S('m_ID') -ne 'primary' -or $canvas.Selected -ne $definition) {throw 'Wrong parameter definition selected'}
    $back.Invoke($window,@()) | Out-Null
}
$paramRef['m_parameterUUID']=[AG2.Core.Kv]::Str('missing')
if ($createMenu.Invoke($canvas,@($paramRef)).Items[0].IsEnabled) {throw 'Dangling parameter target should be disabled'}
$back.Invoke($window,@()) | Out-Null
foreach($entry in @(@('进入主子图','primary'),@('进入次级子图','secondary'))) {
    $menu=$createMenu.Invoke($canvas,@($state))
    $item=@($menu.Items | Where-Object { $_ -is [Windows.Controls.MenuItem] -and $_.Header -eq $entry[0] })
    if($item.Count -ne 1){throw "Missing menu item: $($entry[0])"}
    $item[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
    if($canvas.GraphData.S('m_ID') -ne $entry[1]){throw "Menu entered the wrong graph: $($entry[0])"}
    $back.Invoke($window,@()) | Out-Null
}
$menu=$createMenu.Invoke($canvas,@($canvas.GraphData.A('m_nodes')[1]))
if(@($menu.Items | Where-Object { $_ -is [Windows.Controls.MenuItem] -and $_.Header -like '进入*子图' }).Count -ne 0){throw 'Leaf node offered child navigation'}
$menu=$createMenu.Invoke($canvas,@($canvas.GraphData.A('m_nodes')[2]))
if(@($menu.Items | Where-Object { $_ -is [Windows.Controls.MenuItem] -and $_.Header -eq '进入次级子图' }).Count -ne 1){throw 'Secondary-only node has no navigation menu'}
# Tree deletion removes the selected graph, not its owner or sibling; undo/redo restores the subtree.
$refresh=[AG2.Editor.MainWindow].GetMethod('Refresh',$flags)
$deleteGraph=[AG2.Editor.MainWindow].GetMethod('DeleteSelectedGraph',$flags)
$tree=[AG2.Editor.MainWindow].GetField('tree',$flags).GetValue($window)
$state['m_name']=[AG2.Core.Kv]::Str('original-alias')
$refresh.Invoke($window,@('sm',$false)) | Out-Null
$secondaryItem = @($tree.SelectedItem.Items | Where-Object { $_.Tag.Data.S('m_ID') -eq 'secondary' })[0]
$tree.Measure([Windows.Size]::new(320,360)); $tree.Arrange([Windows.Rect]::new(0,0,320,360)); $tree.UpdateLayout()
$secondaryItem.ApplyTemplate() | Out-Null
$header = $secondaryItem.Template.FindName('HeaderBorder',$secondaryItem)
$click = [Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,0,[Windows.Input.MouseButton]::Left)
$click.RoutedEvent = [Windows.Input.Mouse]::PreviewMouseDownEvent
$header.RaiseEvent($click)
if (!$click.Handled -or $canvas.GraphData.S('m_ID') -ne 'sm' -or $canvas.Selected -ne $state -or $tree.SelectedItem -ne $secondaryItem) { throw 'Tree click did not focus the owner and retain the selected graph row' }
$doubleClick = [Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,0,[Windows.Input.MouseButton]::Left)
$doubleClick.GetType().GetProperty('ClickCount').SetValue($doubleClick,2)
$doubleClick.RoutedEvent = [Windows.Input.Mouse]::PreviewMouseDownEvent
$header.RaiseEvent($doubleClick)
if (!$doubleClick.Handled -or $canvas.GraphData.S('m_ID') -ne 'sm' -or $canvas.Selected -ne $state -or $tree.SelectedItem -ne $secondaryItem) { throw 'Tree double-click must only locate the owner' }
$props=[AG2.Editor.MainWindow].GetField('properties',$flags).GetValue($window)
$aliasBox=@($props.Children | Where-Object { $_ -is [Windows.Controls.TextBox] -and $_.Text -eq 'original-alias' })[0]
$aliasBox.Text='action2'
$blur=[Windows.Input.KeyboardFocusChangedEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,0,$aliasBox,$tree)
$blur.RoutedEvent=[Windows.Input.Keyboard]::LostKeyboardFocusEvent
$aliasBox.RaiseEvent($blur)
if ($secondaryItem.Header -ne 'action2 [secondary]' -or $secondaryItem.Tag.Path -notlike '*action2*' -or
    $secondaryItem.Parent.Items.Header -notcontains 'action2') { throw 'Alias commit did not update both graph rows and paths' }
$move=[AG2.Editor.MainWindow].GetMethod('TryGraphMove',$flags)
$sibling=@($secondaryItem.Parent.Items | Where-Object { $_.Tag.Data.S('m_ID') -eq 'condition' })[0]
$beforeOrder=$documentField.GetValue($window).ToString()
if (!$move.Invoke($window,@($sibling.Tag,$secondaryItem.Tag,$false,$true)) -or $canvas.GraphData.A('m_nodes')[0].S('m_ID') -ne 'ab') {throw 'Sibling move did not reorder KV3 nodes'}
if ($tree.SelectedItem.Tag.Data.S('m_ID') -ne 'condition') {throw 'Moved row lost selection'}
$history.Invoke($window,@($false)) | Out-Null
if ($documentField.GetValue($window).ToString() -ne $beforeOrder) {throw 'Undo did not restore exact graph order'}
$state=$canvas.GraphData.A('m_nodes')[0]
$canvas.EnterGraph.Invoke($state['m_pSecondaryGraph'])
if($tree.SelectedItem.Tag.Data.S('m_ID') -ne 'secondary'){throw 'Tree selection did not follow navigation'}
$deleteGraph.Invoke($window,@()) | Out-Null
if($canvas.GraphData.S('m_ID') -ne 'sm' -or $state['m_pSecondaryGraph'].Raw -ne 'null' -or
    $state['m_pChildGraph'].S('m_ID') -ne 'primary' -or !$canvas.GraphData.A('m_nodes').Contains($state)) {
    throw 'Tree graph deletion removed the wrong data or did not return to parent'
}
$history.Invoke($window,@($false)) | Out-Null
if($canvas.GraphData.A('m_nodes')[0]['m_pSecondaryGraph'].S('m_ID') -ne 'secondary'){throw 'Undo did not restore deleted graph'}
$history.Invoke($window,@($true)) | Out-Null
if($canvas.GraphData.A('m_nodes')[0]['m_pSecondaryGraph'].Raw -ne 'null'){throw 'Redo did not delete graph again'}
$state=$canvas.GraphData.A('m_nodes')[0]
$canvas.EnterGraph.Invoke($state['m_pChildGraph'])
$deleteGraph.Invoke($window,@()) | Out-Null
if($state['m_pChildGraph'].Raw -ne 'null' -or $canvas.GraphData.S('m_ID') -ne 'sm'){throw 'Primary graph deletion failed'}
$beforeRootDelete=$documentField.GetValue($window).ToString()
$beforeRootUndo=$undo.Count
$deleteGraph.Invoke($window,@()) | Out-Null
if($documentField.GetValue($window).ToString() -ne $beforeRootDelete -or $undo.Count -ne $beforeRootUndo){throw 'Root graph deletion was not blocked'}
# Reproduce deleting a graph below an expanded non-root branch (Root / Action Tests / condition).
$machine=$canvas.GraphData
$wrapper=[AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocFlowGraph" m_ID="wrapper" m_nodes=[{_class="CNmGraphDocStateMachineNode" m_ID="owner" m_name="Action Tests"}]}')
$wrapper.A('m_nodes')[0]['m_pChildGraph']=$machine
$documentField.GetValue($window).Root['m_pRootGraph']=$wrapper
$refresh.Invoke($window,@('sm',$false)) | Out-Null
$tree.SelectedItem.IsExpanded=$true
$canvas.EnterGraph.Invoke($machine.A('m_nodes')[2]['m_pSecondaryGraph'])
$deleteGraph.Invoke($window,@()) | Out-Null
if($tree.SelectedItem.Tag.Data.S('m_ID') -ne 'sm' -or !$tree.SelectedItem.IsExpanded){throw 'Deleting a child collapsed its non-root parent'}
$refresh.Invoke($window,@('sm',$false)) | Out-Null
if(!$tree.SelectedItem.IsExpanded){throw 'Refreshing collapsed an expanded branch'}
$tree.SelectedItem.IsExpanded=$false
$refresh.Invoke($window,@('sm',$false)) | Out-Null
if($tree.SelectedItem.IsExpanded){throw 'Refreshing expanded a collapsed branch'}
$tree.SelectedItem.IsExpanded=$true
$tree.Measure([Windows.Size]::new(320,360));$tree.Arrange([Windows.Rect]::new(0,0,320,360));$tree.UpdateLayout()
$selectedItem=$tree.SelectedItem
$selectedItem.ApplyTemplate() | Out-Null
$header=$selectedItem.Template.FindName('HeaderBorder',$selectedItem)
if($header.Background.ToString() -ne '#FF303D4D' -or $selectedItem.Foreground.ToString() -ne '#FFEDF2F7') {
    throw 'Inactive tree selection did not use readable dark colors'
}
$previewFolder=Join-Path $repoRoot '.local/ui-smoke'
[IO.Directory]::CreateDirectory($previewFolder) | Out-Null
$treeBitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new(320,360,96,96,[Windows.Media.PixelFormats]::Pbgra32)
$treeBitmap.Render($tree)
$encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($treeBitmap))
$stream=[IO.File]::Create((Join-Path $previewFolder 'graph-tree.png'))
try {$encoder.Save($stream)} finally {$stream.Dispose()}
[AG2.Editor.MainWindow].GetField('saved',$flags).SetValue($window,$documentField.GetValue($window).ToString())
$window.Close()
Write-Output 'PASS state-machine rendering, navigation, deletion, root protection, expansion preservation and dark tree selection'
