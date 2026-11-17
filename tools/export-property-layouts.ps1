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
function Get-ValueType($type) {
    if (!$type) { return '' }
    switch ($type.category) {
        'ptr' { return Get-ValueType $type.inner }
        'declared_class' { return 'Object' }
        'declared_enum' { return 'Enum' }
        'builtin' {
            if ($type.name -eq 'bool') { return 'Bool' }
            if ($type.name -match '^u?int(8|16|32|64)$') { return 'Int' }
            if ($type.name -in @('float32','float64','float','double')) { return 'Float' }
        }
        'atomic' {
            if ($type.name -eq 'Vector2D') { return 'Vector2D' }
            if ($type.name -in @('Vector','Vector3D')) { return 'Vector3D' }
            if ($type.name -eq 'Vector4D') { return 'Vector4D' }
            if ($type.name -in @('Quaternion','QAngle')) { return 'Array[Float]' }
            if ($type.name -eq 'Color') { return 'Array[Int]' }
            if ($type.name -in @('CUtlString','CGlobalSymbol','CUtlSymbol','CUtlSymbolLarge','V_uuid_t','CResourceName')) { return 'String' }
            if ($type.name -in @('Range_t','CPiecewiseCurve','std::pair')) { return 'Object' }
            if ($type.name -in @('CUtlVector','CUtlLeanVector','CUtlLeanVectorFixedGrowable')) {
                $element = Get-ValueType $type.inner
                if ($element) { return "Array[$element]" }
            }
        }
        'array' {
            $element = Get-ValueType $type.inner
            if ($element) { return "Array[$element]" }
        }
    }
    # Unknown/custom serialization is inferred from the KV3 value instead of guessed.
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
        $valueType = Get-ValueType $field.type
        if ($valueType) { $entry.ValueType = $valueType }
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
