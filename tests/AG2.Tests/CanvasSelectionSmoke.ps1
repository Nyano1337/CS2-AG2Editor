# Run after ./build.ps1: pwsh -NoProfile -STA -File tests/AG2.Tests/CanvasSelectionSmoke.ps1
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName PresentationCore
[System.Reflection.Assembly]::LoadFrom((Join-Path $repoRoot '.build/AG2.Core.dll')) | Out-Null
[System.Reflection.Assembly]::LoadFrom((Join-Path $repoRoot '.build/AG2.Editor.dll')) | Out-Null
$flags = [System.Reflection.BindingFlags]'Instance,NonPublic'
$window = [AG2.Editor.MainWindow]::new($null)
$canvas = [AG2.Editor.MainWindow].GetField('canvas', $flags).GetValue($window)
$graph = [AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocFlowGraph" m_ID="graph" m_graphType="BlendTree" m_nodes=[] m_connections=[]}')
$a = [AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocTimeConditionNode" m_ID="a" m_position=[0,0]}')
$b = [AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocTimeConditionNode" m_ID="b" m_position=[600,120]}')
$graph.A('m_nodes').Add($a); $graph.A('m_nodes').Add($b)
$output = [AG2.Core.GraphPins]::Add($graph, $a, $true, 'Float')
$inputPin = [AG2.Core.GraphPins]::Add($graph, $b, $false, 'Float')
[AG2.Core.Graph]::Connect($graph, $a, $output, $b, $inputPin)
$root = [AG2.Core.Kv]::Obj(); $root['m_pRootGraph'] = $graph
$doc = [AG2.Core.Kv3]::new(); $doc.Root = $root
[AG2.Editor.MainWindow].GetField('document', $flags).SetValue($window, $doc)
$canvas.GraphData = $graph
$select = [AG2.Editor.GraphCanvas].GetMethod('SelectAt', $flags)
$hit = [AG2.Editor.GraphCanvas].GetMethod('HitConnection', $flags)
$zoomField = [AG2.Editor.GraphCanvas].GetField('zoom', $flags)
$mid = [System.Windows.Point]::new(425,128)
$before = $doc.ToString()
foreach ($zoom in @(0.08,0.8,2.5)) {
    $zoomField.SetValue($canvas, $zoom)
    if (!$hit.Invoke($canvas, @([System.Windows.Point]::new(425,128+5/$zoom)))) { throw "Near-line hit failed at zoom $zoom" }
    if ($hit.Invoke($canvas, @([System.Windows.Point]::new(425,128+30/$zoom)))) { throw "Far-line miss failed at zoom $zoom" }
}
$zoomField.SetValue($canvas, 0.8)
$select.Invoke($canvas, @($mid)) | Out-Null
if (!$canvas.SelectedConnection -or $canvas.Selected -or $doc.ToString() -ne $before) { throw 'Selection changed document or kept node selection' }
$canvas.Measure([System.Windows.Size]::new(1000,500))
$canvas.Arrange([System.Windows.Rect]::new(0,0,1000,500))
$canvas.UpdateLayout()
$bitmap = [System.Windows.Media.Imaging.RenderTargetBitmap]::new(1000,500,96,96,[System.Windows.Media.PixelFormats]::Pbgra32)
$bitmap.Render($canvas)
$pixels = [byte[]]::new(1000*500*4)
$bitmap.CopyPixels($pixels,4000,0)
$orange = $false
foreach ($x in 398..402) { foreach ($y in 160..165) {
    $offset = ($y*1000+$x)*4
    if ($pixels[$offset] -eq 84 -and $pixels[$offset+1] -eq 180 -and $pixels[$offset+2] -eq 255) { $orange=$true }
} }
if (!$orange) { throw 'Selected wire was not rendered orange' }
$select.Invoke($canvas, @([System.Windows.Point]::new(100,30))) | Out-Null
if ($canvas.SelectedConnection -or !$canvas.Selected) { throw 'Node did not clear wire selection' }
$select.Invoke($canvas, @($mid)) | Out-Null
$select.Invoke($canvas, @([System.Windows.Point]::new(450,400))) | Out-Null
if ($canvas.SelectedConnection -or $canvas.Selected) { throw 'Background did not clear selection' }
$sourceParams = [System.Windows.Interop.HwndSourceParameters]::new('Wire key test')
$sourceParams.WindowStyle = -2147483648
$source = [System.Windows.Interop.HwndSource]::new($sourceParams)
$keys = [AG2.Editor.MainWindow].GetMethod('Keys', $flags)
$history = [AG2.Editor.MainWindow].GetMethod('History', $flags)
foreach ($key in @([System.Windows.Input.Key]::Delete,[System.Windows.Input.Key]::Back)) {
    $select.Invoke($canvas, @($mid)) | Out-Null
    $event = [System.Windows.Input.KeyEventArgs]::new([System.Windows.Input.Keyboard]::PrimaryDevice,$source,0,$key)
    $event.RoutedEvent = [System.Windows.Input.Keyboard]::PreviewKeyDownEvent
    $keys.Invoke($window,@($window,$event)) | Out-Null
    if (!$event.Handled -or $canvas.GraphData.A('m_connections').Count -ne 0 -or $canvas.GraphData.A('m_nodes').Count -ne 2) { throw "Delete failed for $key" }
    $history.Invoke($window,@($false)) | Out-Null
    if ($canvas.GraphData.A('m_connections').Count -ne 1) { throw 'Undo did not restore connection' }
    $history.Invoke($window,@($true)) | Out-Null
    if ($canvas.GraphData.A('m_connections').Count -ne 0) { throw 'Redo did not delete connection' }
    $history.Invoke($window,@($false)) | Out-Null
}
$select.Invoke($canvas,@($mid)) | Out-Null
$canvas.GraphData = [AG2.Core.Kv]::Obj()
if ($canvas.SelectedConnection -or $canvas.DeleteSelectedConnection()) { throw 'Graph change retained stale wire selection' }
$currentDoc = [AG2.Editor.MainWindow].GetField('document',$flags).GetValue($window)
[AG2.Editor.MainWindow].GetField('saved',$flags).SetValue($window,$currentDoc.ToString())
$source.Dispose(); $window.Close()
Write-Output 'PASS wire selection: zoom-aware hit test, orange rendering, node/background clearing, Delete/Backspace, undo/redo, graph-switch clearing'
