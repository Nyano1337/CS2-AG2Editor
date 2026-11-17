param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Model,
    [Parameter(Mandatory)][string]$Compiler,
    [Parameter(Mandatory)][string]$Game,
    [switch]$ExpectAnimation,
    [string]$ChoiceParameter,
    [string[]]$ExpectedChoices
)
# Run after ./build.ps1. Requires a valid graph under a Source 2 content root,
# its matching compiled model, resourcecompiler, and an OpenGL 4.6 graphics device.
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot)
$Source = (Resolve-Path -LiteralPath $Source).Path
$Model = (Resolve-Path -LiteralPath $Model).Path
$originalHash = (Get-FileHash -LiteralPath $Source).Hash
$document = [IO.File]::ReadAllText($Source)
$session = Join-Path $repo ('.local/model-preview-tests/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $session -Force | Out-Null
$p = $null
function Send-Snapshot([long]$revision, [string]$text) {
    $request = @{ Revision=$revision; SourceFile=$Source; Document=$text; Compiler=$Compiler; Game=$Game; OwnerProcessId=$PID }
    $path = Join-Path $session 'request.json'
    [IO.File]::WriteAllText($path+'.tmp', ($request | ConvertTo-Json -Depth 4))
    [IO.File]::Move($path+'.tmp', $path, $true)
}
function Wait-Status([string]$pattern) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.Elapsed.TotalSeconds -lt 60) {
        $path = Join-Path $session 'status.txt'
        if ((Test-Path $path) -and [IO.File]::ReadAllText($path) -match $pattern) { return }
        if ($p.HasExited) { throw 'Preview exited before the expected status.' }
        Start-Sleep -Milliseconds 100
    }
    throw "Timed out waiting for $pattern. See $session"
}
function Start-Preview([bool]$smoke) {
    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $repo '.build/preview/AG2.Preview.exe'))
    $start.UseShellExecute=$false; $start.CreateNoWindow=$true; $start.WindowStyle='Hidden'
    $start.ArgumentList.Add($session); $start.ArgumentList.Add($Model)
    if ($smoke) { $start.ArgumentList.Add('--smoke') }
    return [Diagnostics.Process]::Start($start)
}
try {
    Send-Snapshot 1 $document
    $p = Start-Preview $false
    Wait-Status '已更新至修改版本 1'
    # Invalid edits must not terminate the viewer. A subsequent valid edit must recover.
    Send-Snapshot 2 'invalid kv3 document'
    Wait-Status '编译失败，继续显示上次成功的预览'
    Send-Snapshot 3 $document
    Wait-Status '已更新至修改版本 3'
    [IO.File]::WriteAllText((Join-Path $session 'close'), '')
    if (!$p.WaitForExit(10000)) { throw 'Preview did not close.' }
    $p.Dispose(); $p=$null
    Remove-Item -LiteralPath (Join-Path $session 'close')

    # The helper records a real OpenGL frame and counts changes in skinning poses.
    $p = Start-Preview $true
    if (!$p.WaitForExit(45000)) { throw 'Render test timed out.' }
    $result = [IO.File]::ReadAllText((Join-Path $session 'smoke-ok'))
    if ($result -notmatch 'meshes=True') { throw 'No model meshes were rendered.' }
    if ($ExpectAnimation -and ($result -notmatch 'poseChanges=(\d+)' -or [int]$Matches[1] -lt 2)) { throw "Animation did not advance: $result" }
    $renderThread = Get-Content (Join-Path $session 'render-thread.json') -Raw | ConvertFrom-Json
    if ($renderThread.FramesWhileUiBlocked -lt 5) { throw 'Rendering stopped while the UI thread was blocked.' }
    Write-Output "PASS independent rendering: $($renderThread.FramesWhileUiBlocked) frames during $($renderThread.BlockMilliseconds) ms UI stall"
    if ($ChoiceParameter) {
        $dropdowns = Get-Content (Join-Path $session 'dropdowns.json') -Raw | ConvertFrom-Json -AsHashtable
        if (!$dropdowns.ContainsKey($ChoiceParameter)) { throw "Missing dropdown: $ChoiceParameter" }
        foreach ($choice in $ExpectedChoices) {
            if ($dropdowns[$ChoiceParameter] -cnotcontains $choice) { throw "Missing choice: $choice" }
        }
        Write-Output "PASS dropdown $ChoiceParameter options and runtime selection changes"
    }
    if ((Get-FileHash -LiteralPath $Source).Hash -ne $originalHash) { throw 'Preview modified the source document.' }
    Write-Output "PASS hot reload, compile failure recovery, source preservation, rendering: $result"
    Write-Output "Capture and diagnostics: $session"
} finally {
    if ($p) {
        if (!$p.HasExited) {
            [IO.File]::WriteAllText((Join-Path $session 'close'), '')
            if (!$p.WaitForExit(10000)) { $p.Kill($true) }
        }
        $p.Dispose()
    }
}
