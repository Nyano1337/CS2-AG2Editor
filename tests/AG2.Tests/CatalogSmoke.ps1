# Run after ./build.ps1: pwsh -NoProfile -STA -File tests/AG2.Tests/CatalogSmoke.ps1
$ErrorActionPreference='Stop'
$repoRoot=Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Add-Type -AssemblyName PresentationFramework
Add-Type -Path (Join-Path $repoRoot '.build/AG2.Core.dll')
Add-Type -Path (Join-Path $repoRoot '.build/AG2.Editor.dll')
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$type=[AG2.Editor.MainWindow]
$window=[AG2.Editor.MainWindow]::new($null)
$canvas=$type.GetField('canvas',$flags).GetValue($window)
try {
    $type.GetMethod('New',$flags).Invoke($window,@()) | Out-Null
    $type.GetMethod('RefreshPalette',$flags).Invoke($window,@()) | Out-Null
    $palette=$type.GetField('palette',$flags).GetValue($window)
    if($palette.Items.Count -ne 130){throw 'Expected 130 concrete schema templates'}
    $search=$type.GetField('search',$flags).GetValue($window)
    $search.Text='ChainLookat'
    if($palette.Items.Count -ne 1){throw 'ChainLookat is not discoverable in template search'}
    $palette.SelectedItem=$palette.Items[0]
    $entry=$palette.SelectedItem.Tag
    if($entry.ClassName -cne 'CnmGraphDocChainLookatNode' -or $entry.Origin -ne 'Schema defaults'){throw 'Search exposed a VPK instance or changed class spelling'}
    $insert=$type.GetMethod('InsertTemplate',$flags)
    $insert.Invoke($window,@($entry,$canvas.GraphData,[Windows.Point]::new(120,80))) | Out-Null
    $insert.Invoke($window,@($entry,$canvas.GraphData,[Windows.Point]::new(480,80))) | Out-Null
    $nodes=$canvas.GraphData.A('m_nodes')
    if($nodes.Count -ne 2 -or $nodes[0].S('m_ID') -eq $nodes[1].S('m_ID')){throw 'New template insertion failed or reused identity'}
    foreach($node in $nodes){
        if($node.A('m_inputPins').Count -ne 3 -or $node.A('m_outputPins').Count -ne 1 -or
            $node['m_pDefaultVariationData'].S('m_endEffectorBoneName') -ne ''){throw 'New schema template lost pins or copied VPK bone settings'}
    }
    Write-Output 'PASS template palette: 130 templates, ChainLookat search, insertion, independent IDs and schema pins'
} finally {
    $doc=$type.GetField('document',$flags).GetValue($window)
    if($doc){$type.GetField('saved',$flags).SetValue($window,$doc.ToString())}
    $window.Close()
}
