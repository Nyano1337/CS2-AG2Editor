# Run after ./build.ps1: pwsh -NoProfile -STA -File tests/AG2.Tests/PropertyOrderSmoke.ps1
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Add-Type -AssemblyName PresentationFramework
[System.Reflection.Assembly]::LoadFrom((Join-Path $repoRoot '.build/AG2.Core.dll')) | Out-Null
[System.Reflection.Assembly]::LoadFrom((Join-Path $repoRoot '.build/AG2.Editor.dll')) | Out-Null
$flags = [System.Reflection.BindingFlags]'Instance,NonPublic'
$window = [AG2.Editor.MainWindow]::new($null)
$show = [AG2.Editor.MainWindow].GetMethod('ShowProperties',$flags)
$panel = [AG2.Editor.MainWindow].GetField('properties',$flags).GetValue($window)
function Labels($container) {
    foreach ($child in $container.Children) {
        if ($child -is [System.Windows.Controls.StackPanel]) { $child.Children[0].Text }
        elseif ($child -is [System.Windows.Controls.Expander]) { $child.Header.Children[0].Text }
    }
}
$node = [AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocTimeConditionNode" m_operator="LessThan" m_type="ElapsedTime" m_position=[0,0] m_ID="id" m_name="alias" m_flComparand=0.0 m_floatingComment=""}')
$before = [AG2.Core.Kv3]::WriteValue($node)
foreach ($preview in @($true,$false)) {
    $show.Invoke($window,@($node,$preview)) | Out-Null
    $actual = @(Labels $panel) -join ','
    if ($actual -ne '别名,m_ID,m_floatingComment,m_position,m_flComparand,m_type,m_operator') { throw "Wrong node property order: $actual" }
    if ([AG2.Core.Kv3]::WriteValue($node) -ne $before) { throw 'Displaying properties mutated KV3' }
}
$node = [AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocAnimationPoseNode" m_overrides=[{m_pData={_class="CNmGraphDocAnimationPoseNode::CData" m_variationTimeValue=0.0 m_clip=resource:"test.vnmclip"} m_variationID="Default"}] m_pDefaultVariationData={_class="CNmGraphDocAnimationPoseNode::CData" m_variationTimeValue=0.0 m_clip=resource:"default.vnmclip"}}')
$show.Invoke($window,@($node,$true)) | Out-Null
$defaultData = @($panel.Children | Where-Object { $_ -is [System.Windows.Controls.Expander] -and $_.Header.Children[0].Text -eq 'm_pDefaultVariationData' })[0]
if ((@(Labels $defaultData.Content) -join ',') -ne 'm_clip,m_variationTimeValue') { throw 'Nested runtime class order failed' }
$overrides = @($panel.Children | Where-Object { $_ -is [System.Windows.Controls.Expander] -and $_.Header.Children[0].Text -like 'm_overrides*' })[0]
$item = $overrides.Content.Children[0]
if ((@(Labels $item.Content) -join ',') -ne 'm_variationID,m_pData') { throw 'Classless array item order failed' }
function TypeLabels($container, $prefix = '') {
    foreach ($child in $container.Children) {
        if ($child -is [System.Windows.Controls.StackPanel] -and $child.Children.Count -ge 2) {
            $types[$prefix + $child.Children[0].Text] = $child.Children[1].Text
        } elseif ($child -is [System.Windows.Controls.Expander]) {
            $name = $prefix + ($child.Header.Children[0].Text -replace ' \(\d+\)$','')
            $types[$name] = $child.Header.Children[1].Text
            TypeLabels $child.Content ($name + '/')
        }
    }
}
$node = [AG2.Core.Kv3]::ParseValue(@'
{_class="CnmGraphDocChainLookatNode" m_position=[1,2]
 m_pDefaultVariationData={_class="CnmGraphDocChainLookatNode::CData" m_chainWeights=[0,1] m_endEffectorForwardAxis=[0,1,0]}
 m_overrides=[{m_variationID="Default" m_pData={_class="CnmGraphDocChainLookatNode::CData" m_chainWeights=[1]}}]}
'@)
$before = [AG2.Core.Kv3]::WriteValue($node)
foreach ($preview in @($true,$false)) {
    $show.Invoke($window,@($node,$preview)) | Out-Null
    $types = @{}; TypeLabels $panel
    if ($types['m_position'] -ne '<Vector2D>' -or $types['m_pDefaultVariationData/m_endEffectorForwardAxis'] -ne '<Vector3D>') { throw 'Vector type labels lost dimensions' }
    foreach ($path in @('m_pDefaultVariationData/m_chainWeights')) {
        if ($types[$path] -ne '<Array[Float]>') { throw "Incorrect schema array type at ${path}: $($types[$path])" }
    }
    foreach ($path in @('m_pDefaultVariationData/m_chainWeights/[0]','m_pDefaultVariationData/m_chainWeights/[1]',
        'm_position/x','m_position/y','m_pDefaultVariationData/m_endEffectorForwardAxis/x',
        'm_pDefaultVariationData/m_endEffectorForwardAxis/y','m_pDefaultVariationData/m_endEffectorForwardAxis/z',
        'm_overrides/[0]/m_pData/m_chainWeights/[0]')) {
        if ($types[$path] -ne '<Float>') { throw "Lost schema component type at ${path}: $($types[$path])" }
    }
    if ([AG2.Core.Kv3]::WriteValue($node) -ne $before) { throw 'Schema labels changed serialized values' }
}
$node = [AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocTimeConditionNode" m_ID="typed" m_flComparand=0.0}')
$doc = [AG2.Core.Kv3]::new()
$graph = [AG2.Core.Kv3]::ParseValue('{m_ID="graph" m_nodes=[]}')
$graph.A('m_nodes').Add($node); $doc.Root=$graph
[AG2.Editor.MainWindow].GetField('document',$flags).SetValue($window,$doc)
$canvas = [AG2.Editor.MainWindow].GetField('canvas',$flags).GetValue($window)
$canvas.GraphData=$graph
$show.Invoke($window,@($node,$false)) | Out-Null
$box = @($panel.Children | Where-Object { $_ -is [System.Windows.Controls.TextBox] })[-1]
$box.Text='7'
$event = [System.Windows.Input.KeyboardFocusChangedEventArgs]::new([System.Windows.Input.Keyboard]::PrimaryDevice,0,$box,$canvas)
$event.RoutedEvent=[System.Windows.Input.Keyboard]::LostKeyboardFocusEvent
$box.RaiseEvent($event)
$types = @{}; TypeLabels $panel
if($node['m_flComparand'].Raw -ne '7' -or $types['m_flComparand'] -ne '<Float>') { throw 'Editing an integer changed Float label or normalized its spelling' }
# Exercise all vector dimensions, including 4D even though current node schema has no Vector4D field.
$layouts = [AG2.Editor.MainWindow].GetField('propertyLayouts',$flags).GetValue($window)
$vectorFields = [Collections.Generic.Dictionary[string,AG2.Core.PropertyLayout]]::new()
$layouts.Classes['animdoclib:VectorEditorTest'] = $vectorFields
foreach ($dimension in @(2,3,4)) {
    $layout = [AG2.Core.PropertyLayout]::new(); $layout.ValueType="Vector${dimension}D"
    $vectorFields['m_value']=$layout
    $node = [AG2.Core.Kv3]::ParseValue('{_class="VectorEditorTest" m_ID="vector" m_value=[' + ((1..$dimension) -join ',') + ']}')
    $graph.A('m_nodes').Clear(); $graph.A('m_nodes').Add($node)
    $show.Invoke($window,@($node,$false)) | Out-Null
    $vector = @($panel.Children | Where-Object { $_ -is [System.Windows.Controls.Expander] })[0]
    $names = @(Labels $vector.Content)
    if(($names -join ',') -ne (@('x','y','z','w')[0..($dimension-1)] -join ',') -or !$vector.IsExpanded) { throw 'Vector component names or expansion incorrect' }
    if(@($vector.Header.Children | Where-Object { $_ -is [System.Windows.Controls.Button] }).Count -ne 0) { throw 'Fixed vector exposed resizing controls' }
    $components = @($vector.Content.Children | Where-Object { $_ -is [System.Windows.Controls.TextBox] })
    $box=$components[-1]; $box.Text='9.25'
    $event=[System.Windows.Input.KeyboardFocusChangedEventArgs]::new([System.Windows.Input.Keyboard]::PrimaryDevice,0,$box,$canvas)
    $event.RoutedEvent=[System.Windows.Input.Keyboard]::LostKeyboardFocusEvent; $box.RaiseEvent($event)
    if($node.A('m_value').Count -ne $dimension -or $node.A('m_value')[-1].Raw -ne '9.25' -or $node.A('m_value')[0].Raw -ne '1') { throw 'Component edit changed vector shape or siblings' }
    $box.Text='invalid'; $box.RaiseEvent($event)
    if($node.A('m_value')[-1].Raw -ne '9.25' -or $box.Text -ne '9.25') { throw 'Invalid component input was accepted' }
    $show.Invoke($window,@($node,$true)) | Out-Null
    $vector = @($panel.Children | Where-Object { $_ -is [System.Windows.Controls.Expander] })[0]
    if(@($vector.Content.Children | Where-Object { $_ -is [System.Windows.Controls.TextBox] -and !$_.IsReadOnly }).Count -ne 0) { throw 'Read-only vector became editable' }
}
$node = [AG2.Core.Kv3]::ParseValue('{_class="CNmGraphDocBlend2DNode" m_blendSpace={m_points=[[0,1],[2,3]]}}')
$show.Invoke($window,@($node,$true)) | Out-Null
$types = @{}; TypeLabels $panel
if($types['m_blendSpace/m_points'] -ne '<Array[Vector2D]>' -or $types['m_blendSpace/m_points/[0]'] -ne '<Vector2D>' -or
   $types['m_blendSpace/m_points/[0]/x'] -ne '<Float>' -or $types['m_blendSpace/m_points/[1]/y'] -ne '<Float>') { throw 'Blend2D points lost vector array/component types' }
[AG2.Editor.MainWindow].GetField('saved',$flags).SetValue($window,$doc.ToString())
$window.Close()
Write-Output 'PASS WPF properties: member order, nested classes, schema array/component types, integer edits and KV3 spelling preservation'
