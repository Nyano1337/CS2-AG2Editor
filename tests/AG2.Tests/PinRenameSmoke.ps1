# Run after ./build.ps1: pwsh -NoProfile -STA -File tests/AG2.Tests/PinRenameSmoke.ps1
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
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
$output = [AG2.Core.GraphPins]::Add($graph,$a,$true,'Float')
$inputPin = [AG2.Core.GraphPins]::Add($graph,$b,$false,'Float')
[AG2.Core.Graph]::Connect($graph,$a,$output,$b,$inputPin)
$root = [AG2.Core.Kv]::Obj(); $root['m_pRootGraph'] = $graph
$doc = [AG2.Core.Kv3]::new(); $doc.Root = $root
[AG2.Editor.MainWindow].GetField('document',$flags).SetValue($window,$doc)
$canvas.GraphData = $graph
$method = [AG2.Editor.GraphCanvas].GetMethod('CreatePinMenu',$flags)
$undo = [AG2.Editor.MainWindow].GetField('undo',$flags).GetValue($window)
$original = $doc.ToString()
$originalName = $output.S('m_name')
$pinId = $output.S('m_ID')
$edges = [AG2.Core.Kv3]::WriteValue($graph['m_connections'])
$menu = $method.Invoke($canvas,@($a,$output,$true))
$rename = @($menu.Items | Where-Object Header -eq '重命名')[0]
function ClickRename { $rename.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.MenuItem]::ClickEvent)) }
# PowerShell coerces a null script-block result to an empty string; use a typed null-returning delegate.
$parameter = [System.Linq.Expressions.Expression]::Parameter([string], 'current')
$canvas.PinNameRequested = [System.Linq.Expressions.Expression]::Lambda[Func[string,string]](
    [System.Linq.Expressions.Expression]::Constant($null, [string]),
    [System.Linq.Expressions.ParameterExpression[]]@($parameter)).Compile()
ClickRename
$canvas.PinNameRequested = [Func[string,string]]{ param($current) $current }
ClickRename
if ($undo.Count -ne 0 -or $doc.ToString() -ne $original) { throw 'Cancel or unchanged name mutated document/history' }
$canvas.PinNameRequested = [Func[string,string]]{ param($current) '速度 "X"Y' }
ClickRename
if ($output.S('m_name') -ne '速度 "X"Y' -or $undo.Count -ne 1) { throw 'Rename did not apply once' }
if ($output.S('m_ID') -ne $pinId -or [AG2.Core.Kv3]::WriteValue($graph['m_connections']) -ne $edges) { throw 'Rename changed pin identity or links' }
if ([AG2.Core.Kv3]::Parse($doc.ToString()).Root['m_pRootGraph'].A('m_nodes')[0].A('m_outputPins')[0].S('m_name') -ne '速度 "X"Y') { throw 'Name did not round-trip' }
$history = [AG2.Editor.MainWindow].GetMethod('History',$flags)
$history.Invoke($window,@($false)) | Out-Null
if ($canvas.GraphData.A('m_nodes')[0].A('m_outputPins')[0].S('m_name') -ne $originalName) { throw 'Undo failed' }
$history.Invoke($window,@($true)) | Out-Null
if ($canvas.GraphData.A('m_nodes')[0].A('m_outputPins')[0].S('m_name') -ne '速度 "X"Y') { throw 'Redo failed' }
$currentNode = $canvas.GraphData.A('m_nodes')[0]
$currentPin = $currentNode.A('m_outputPins')[0]
$typeMenu = $method.Invoke($canvas,@($currentNode,$currentPin,$true))
$types = @($typeMenu.Items | Where-Object Header -eq '设置类型')[0]
$currentType = @($types.Items | Where-Object Header -eq Float)[0]
if (!$currentType.IsChecked -or $currentType.IsEnabled -or @($types.Items | Where-Object IsChecked).Count -ne 1) { throw 'Current pin type is not marked correctly' }
$changeType = @($types.Items | Where-Object Header -eq Bool)[0]
$changeType.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.MenuItem]::ClickEvent))
if ($currentPin.S('m_type') -ne 'Bool' -or $currentPin.S('m_ID') -ne $pinId -or $canvas.GraphData.A('m_connections').Count -ne 0) { throw 'Type menu did not update type and remove incompatible link' }
$history.Invoke($window,@($false)) | Out-Null
if ($canvas.GraphData.A('m_nodes')[0].A('m_outputPins')[0].S('m_type') -ne 'Float' -or $canvas.GraphData.A('m_connections').Count -ne 1) { throw 'Type undo did not restore type and link' }
$history.Invoke($window,@($true)) | Out-Null
if ($canvas.GraphData.A('m_nodes')[0].A('m_outputPins')[0].S('m_type') -ne 'Bool' -or $canvas.GraphData.A('m_connections').Count -ne 0) { throw 'Type redo failed' }
Write-Output 'PASS pin type menu: checked current type, type update, compatible links, undo/redo'
$canvas.PinNameRequested = [Func[string,string]]{ param($current) throw 'Stale menu opened prompt' }
ClickRename
$currentDoc = [AG2.Editor.MainWindow].GetField('document',$flags).GetValue($window)
[AG2.Editor.MainWindow].GetField('saved',$flags).SetValue($window,$currentDoc.ToString())
$window.Close()
Write-Output 'PASS pin rename: menu, cancel/no-op, escaped text, preserved IDs/links, undo/redo, stale-menu guard'
