param(
    [Parameter(Mandatory)][string]$Schema,
    [string]$Output = 'src/AG2.Core/Data/enum-fields.json'
)
$ErrorActionPreference = 'Stop'
$data = Get-Content -LiteralPath $Schema -Raw | ConvertFrom-Json -AsHashtable
$classes = @{}
$enums = @{}
foreach ($class in $data.classes) { $classes[$class.module + ':' + $class.name] = $class }
foreach ($enum in $data.enums) { $enums[$enum.module + ':' + $enum.name] = $enum }
function Get-Enums($class) {
    $result = [ordered]@{}
    foreach ($parent in $class.parents) {
        $inherited = Get-Enums $classes[$parent.module + ':' + $parent.name]
        foreach ($key in $inherited.Keys) { $result[$key] = $inherited[$key] }
    }
    foreach ($field in $class.fields) {
        # A derived declaration overrides an inherited field with the same name.
        $result.Remove($field.name)
        if ($field.type.category -ne 'declared_enum') { continue }
        $enumKey = $field.type.module + ':' + $field.type.name
        $enum = $enums[$enumKey]
        if (!$enum) { throw "Missing enum $enumKey" }
        $members = @($enum.members | ForEach-Object {
            [ordered]@{ Name = $_.name; Value = [string]$_.value }
        })
        $result[$field.name] = [ordered]@{ Type = $enumKey; Members = $members }
    }
    return ,$result
}
$owners = [ordered]@{}
foreach ($class in $data.classes | Where-Object { $_.module -eq 'animdoclib' -and $_.name -match 'NmGraphDoc' } | Sort-Object { $_.name }) {
    $fields = Get-Enums $class
    if ($fields.Count -gt 0) { $owners[$class.module + ':' + $class.name] = $fields }
}
[ordered]@{ SchemaRevision = [string]$data.revision; Classes = $owners } |
    ConvertTo-Json -Depth 60 | Set-Content -LiteralPath $Output -Encoding utf8
Write-Output "Exported enum fields for $($owners.Count) classes from schema $($data.revision)"
