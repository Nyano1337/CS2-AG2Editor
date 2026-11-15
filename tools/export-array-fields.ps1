param(
    [Parameter(Mandatory)][string]$Schema,
    [string]$Output = 'src/AG2.Core/Data/array-fields.json'
)
$ErrorActionPreference = 'Stop'
$data = Get-Content -LiteralPath $Schema -Raw | ConvertFrom-Json -AsHashtable
$classes = @{}
foreach ($class in $data.classes) { $classes[$class.module + ':' + $class.name] = $class }

function Get-Defaults($class) {
    $result = [ordered]@{}
    foreach ($parent in $class.parents) {
        $inherited = Get-Defaults $classes[$parent.module + ':' + $parent.name]
        foreach ($key in $inherited.Keys) { $result[$key] = $inherited[$key] }
    }
    foreach ($metadata in $class.metadata) {
        if ($metadata.name -eq 'MGetKV3ClassDefaults' -and $metadata.value -is [System.Collections.IDictionary]) {
            foreach ($key in $metadata.value.Keys) { $result[$key] = $metadata.value[$key] }
        }
    }
    return ,$result
}

function Get-Arrays($class) {
    $result = [ordered]@{}
    foreach ($parent in $class.parents) {
        $inherited = Get-Arrays $classes[$parent.module + ':' + $parent.name]
        foreach ($key in $inherited.Keys) { $result[$key] = $inherited[$key] }
    }
    foreach ($field in $class.fields) {
        if ($field.type.name -ne 'CUtlVector') { continue }
        $element = $field.type.inner
        $elementClass = ''
        if ($element.category -eq 'declared_class') {
            $elementClass = $element.module + ':' + $element.name
            $default = Get-Defaults $classes[$elementClass]
            if ($default.Count -eq 0) { throw "Missing element defaults for $elementClass" }
        } elseif ($element.category -eq 'builtin') {
            $default = if ($element.name -eq 'bool') { $false } else { 0 }
        } elseif ($element.name -in @('CUtlString', 'CGlobalSymbol', 'V_uuid_t')) {
            $default = if ($element.name -eq 'V_uuid_t') { [Guid]::Empty.ToString() } else { '' }
        } else {
            # Graph topology and polymorphic node lists are managed by the canvas.
            continue
        }
        $result[$field.name] = [ordered]@{ ElementClass = $elementClass; Default = $default }
    }
    return ,$result
}

$owners = [ordered]@{}
foreach ($class in $data.classes | Where-Object { $_.module -eq 'animdoclib' -and $_.name -match 'NmGraphDoc' } | Sort-Object { $_.name }) {
    $arrays = Get-Arrays $class
    if ($arrays.Count -gt 0) { $owners[$class.module + ':' + $class.name] = $arrays }
}
[ordered]@{ SchemaRevision = [string]$data.revision; Classes = $owners } |
    ConvertTo-Json -Depth 60 | Set-Content -LiteralPath $Output -Encoding utf8
Write-Output "Exported array fields for $($owners.Count) classes from schema $($data.revision)"
