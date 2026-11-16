param(
    [Parameter(Mandatory)][string]$Schema,
    [string]$Output = 'src/AG2.Core/Data/property-layouts.json'
)
$ErrorActionPreference = 'Stop'
$data = Get-Content -LiteralPath $Schema -Raw | ConvertFrom-Json -AsHashtable
$classes = @{}
foreach ($class in $data.classes) { $classes[$class.module + ':' + $class.name] = $class }
$needed = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
$pending = [System.Collections.Generic.Queue[string]]::new()
foreach ($class in $data.classes | Where-Object { $_.module -eq 'animdoclib' -and $_.name -match 'NmGraphDoc' }) {
    $pending.Enqueue($class.module + ':' + $class.name)
}
while ($pending.Count) {
    $key = $pending.Dequeue()
    if (!$needed.Add($key)) { continue }
    $class = $classes[$key]
    if (!$class) { throw "Missing class layout: $key" }
    foreach ($parent in $class.parents) { $pending.Enqueue($parent.module + ':' + $parent.name) }
    foreach ($field in $class.fields) {
        $type = $field.type
        while ($type) {
            if ($type.category -eq 'declared_class') { $pending.Enqueue($type.module + ':' + $type.name) }
            $type = $type.inner
        }
    }
}
function Get-ObjectClass($type) {
    while ($type.category -eq 'ptr') { $type = $type.inner }
    if ($type.category -eq 'declared_class') { return $type.module + ':' + $type.name }
    return ''
}
function Get-Fields($class) {
    $result = [ordered]@{}
    foreach ($parent in $class.parents) {
        $inherited = Get-Fields $classes[$parent.module + ':' + $parent.name]
        foreach ($name in $inherited.Keys) {
            $entry = [ordered]@{}
            foreach ($property in $inherited[$name].Keys) { $entry[$property] = $inherited[$name][$property] }
            if ($null -ne $entry.Offset) { $entry.Offset += [int]$parent.offset }
            $result[$name] = $entry
        }
    }
    foreach ($field in $class.fields) {
        $entry = [ordered]@{ Offset = $field.offset }
        $objectClass = Get-ObjectClass $field.type
        if ($objectClass) { $entry.ObjectClass = $objectClass }
        elseif ($field.type.inner) {
            $elementClass = Get-ObjectClass $field.type.inner
            if ($elementClass) { $entry.ElementClass = $elementClass }
        }
        $result[$field.name] = $entry
    }
    return ,$result
}
$owners = [ordered]@{}
foreach ($key in $needed | Sort-Object) { $owners[$key] = Get-Fields $classes[$key] }
[ordered]@{ SchemaRevision = [string]$data.revision; Classes = $owners } |
    ConvertTo-Json -Depth 60 | Set-Content -LiteralPath $Output -Encoding utf8
Write-Output "Exported member layouts for $($owners.Count) classes from schema $($data.revision)"
