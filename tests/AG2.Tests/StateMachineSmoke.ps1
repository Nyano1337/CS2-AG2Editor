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
[AG2.Editor.MainWindow].GetField('saved',$flags).SetValue($window,$documentField.GetValue($window).ToString())
$window.Close()
Write-Output 'PASS state-machine rendering, route cache, undo/redo and condition navigation'
