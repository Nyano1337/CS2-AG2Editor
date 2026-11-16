$ErrorActionPreference = 'Stop'

$solutionPath = Join-Path $PSScriptRoot 'CS2-AG2Editor.slnx'
$outputPath = Join-Path $PSScriptRoot '.build'

& dotnet build $solutionPath --configuration Release -m:1 "-p:OutDir=$outputPath" -p:TargetPlatformDisplayName=Windows
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Write-Host "Build output: $outputPath"
Write-Host "Editor: $(Join-Path $outputPath 'AG2.Editor.exe')"
