param(
    [Parameter(Mandatory)][string]$Schema,
    [string]$Output = 'src/AG2.Core/Data/pin-metadata.json'
)
$ErrorActionPreference = 'Stop'
$data = Get-Content -LiteralPath $Schema -Raw | ConvertFrom-Json -AsHashtable
$classes = @{}
foreach ($class in $data.classes) { $classes[$class.module + ':' + $class.name] = $class }
function Test-FlowNode($class) {
    if ($class.module -eq 'animdoclib' -and $class.name -eq 'CNmGraphDocFlowNode') { return $true }
    foreach ($parent in $class.parents) {
        if (Test-FlowNode $classes[$parent.module + ':' + $parent.name]) { return $true }
    }
    return $false
}
$flowNodes = @($data.classes | Where-Object { $_.module -eq 'animdoclib' -and (Test-FlowNode $_) } | Sort-Object name | ForEach-Object name)
$pin = $classes['animdoclib:NmGraphDocPin_t']
$default = ($pin.metadata | Where-Object name -eq MGetKV3ClassDefaults).value
$enumType = ($pin.fields | Where-Object name -eq m_type).type
$enum = $data.enums | Where-Object { $_.module -eq $enumType.module -and $_.name -eq $enumType.name }
if (!$default -or !$enum) { throw 'Missing pin defaults or enum' }
[ordered]@{
    SchemaRevision = [string]$data.revision
    FlowNodeClasses = $flowNodes
    Types = @($enum.members | ForEach-Object name)
    DefaultPin = $default
} | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $Output -Encoding utf8
Write-Output "Exported pin metadata for $($flowNodes.Count) FlowNode classes"
