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
$window.Close()
Write-Output 'PASS WPF property order: pinned alias/ID, member offsets, read-only/editable views, runtime nested classes, classless array structs'
