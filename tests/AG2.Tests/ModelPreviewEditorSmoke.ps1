# Run after ./build.ps1: pwsh -NoProfile -STA -File tests/AG2.Tests/ModelPreviewEditorSmoke.ps1
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot)
Add-Type -AssemblyName PresentationFramework,PresentationCore
Add-Type -Path (Join-Path $repo '.build/AG2.Core.dll')
Add-Type -Path (Join-Path $repo '.build/AG2.Editor.dll')
$window = [AG2.Editor.MainWindow]::new($null)
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
function Set-Field($name, $value) { [AG2.Editor.MainWindow].GetField($name,$flags).SetValue($window,$value) }
$write = [AG2.Editor.MainWindow].GetMethod('WriteModelPreviewSnapshot',$flags)
$session = Join-Path $repo ('.local/model-preview-editor-tests/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $session -Force | Out-Null
$source = Join-Path $session 'source.vnmgraph'
[IO.File]::WriteAllText($source, 'original file')
$doc = [AG2.Core.Kv3]::Parse([AG2.Core.Kv3]::DefaultHeader + "`n{value=1}")
try {
    Set-Field 'document' $doc
    Set-Field 'file' $source
    Set-Field 'previewSession' $session
    $write.Invoke($window,@()) | Out-Null
    $first = Get-Content (Join-Path $session 'request.json') -Raw | ConvertFrom-Json
    if ($first.SourceFile -ne $source -or $first.Document -ne $doc.ToString() -or $first.OwnerProcessId -ne $PID) { throw 'Initial snapshot was incorrect.' }
    $doc.Root['value'] = [AG2.Core.Kv]::Str('pending edit')
    $write.Invoke($window,@()) | Out-Null
    $edited = Get-Content (Join-Path $session 'request.json') -Raw | ConvertFrom-Json
    if ($edited.Revision -le $first.Revision -or $edited.Document -ne $doc.ToString()) { throw 'Pending edits were not synchronized.' }
    if ([IO.File]::ReadAllText($source) -ne 'original file') { throw 'Preview saved over the original source.' }
    Set-Field 'file' (Join-Path $session 'renamed.vnmgraph')
    $write.Invoke($window,@()) | Out-Null
    $renamed = Get-Content (Join-Path $session 'request.json') -Raw | ConvertFrom-Json
    if ($renamed.SourceFile -notlike '*renamed.vnmgraph') { throw 'Snapshot did not follow save-as.' }
    Set-Field 'file' $null
    $write.Invoke($window,@()) | Out-Null
    $unsaved = Get-Content (Join-Path $session 'request.json') -Raw | ConvertFrom-Json
    if ($unsaved.SourceFile -ne '') { throw 'New document retained the old source path.' }
    Write-Output 'PASS editor preview snapshots: pending edits, revisions, source preservation, save-as and new documents'
} finally {
    Set-Field 'saved' $doc.ToString()
    $window.Close()
}
