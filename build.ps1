$ErrorActionPreference = 'Stop'

$solutionPath = Join-Path $PSScriptRoot 'CS2-AG2Editor.slnx'
$outputPath = Join-Path $PSScriptRoot '.build'

& dotnet build $solutionPath --configuration Release -m:1 "-p:OutDir=$outputPath" -p:TargetPlatformDisplayName=Windows
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Write-Host "Build output: $outputPath"
$previewDotnet = Join-Path $PSScriptRoot '.local/dotnet11/dotnet.exe'
if (!(Test-Path -LiteralPath $previewDotnet)) {
    if ((& dotnet --list-sdks) -match '^11\.') {
        $previewDotnet = (Get-Command dotnet).Source
    } else {
        $installer = Join-Path $PSScriptRoot '.local/dotnet-install.ps1'
        New-Item -ItemType Directory (Split-Path $installer) -Force | Out-Null
        Invoke-WebRequest 'https://dot.net/v1/dotnet-install.ps1' -OutFile $installer
        & $installer -Version '11.0.100' -InstallDir (Join-Path $PSScriptRoot '.local/dotnet11') -NoPath
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}
# The viewer is isolated from the .NET 10 editor and ships its own runtime.
Push-Location (Join-Path $PSScriptRoot 'src/AG2.Preview')
try {
    & $previewDotnet publish AG2.Preview.csproj --configuration Release --output (Join-Path $outputPath 'preview') "-p:OutDir=$(Join-Path $outputPath 'preview')" -m:1 -p:TargetPlatformDisplayName=Windows
} finally { Pop-Location }
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "Editor: $(Join-Path $outputPath 'AG2.Editor.exe')"
