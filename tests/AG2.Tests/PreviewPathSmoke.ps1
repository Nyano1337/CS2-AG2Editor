# Run after ./build.ps1: pwsh -NoProfile -STA -File tests/AG2.Tests/PreviewPathSmoke.ps1
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Add-Type -AssemblyName PresentationFramework,PresentationCore
Add-Type -Path (Join-Path $repoRoot '.build/AG2.Core.dll')
Add-Type -Path (Join-Path $repoRoot '.build/AG2.Editor.dll')
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$window = [AG2.Editor.MainWindow]::new($null)
$documentField = [AG2.Editor.MainWindow].GetField('document',$flags)
$fileField = [AG2.Editor.MainWindow].GetField('file',$flags)
$savedField = [AG2.Editor.MainWindow].GetField('saved',$flags)
$prepare = [AG2.Editor.MainWindow].GetMethod('PreparePreviewPath',$flags)
$doc = [AG2.Core.Kv3]::Parse([AG2.Core.Kv3]::DefaultHeader + "`n{value=1}")
$documentField.SetValue($window,$doc)
$folder = Join-Path $repoRoot ('.local/preview-smoke/' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($folder) | Out-Null
try {
    # Unsaved documents cannot open KV3 editing or create a temporary preview.
    $previousSaved = $savedField.GetValue($window)
    $tempRoot = Join-Path ([IO.Path]::GetTempPath()) 'CS2-AG2Editor/previews'
    $before = @(Get-ChildItem -LiteralPath $tempRoot -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object FullName)
    $preview = $prepare.Invoke($window,@())
    $after = @(Get-ChildItem -LiteralPath $tempRoot -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object FullName)
    if($null -ne $preview -or $null -ne $fileField.GetValue($window) -or
        $savedField.GetValue($window) -ne $previousSaved -or ($before -join "`n") -ne ($after -join "`n")) {
        throw 'Unsaved KV3 editing created a preview or changed the document save state'
    }
    # A known path saves pending changes and returns that exact source file.
    $source = Join-Path $folder 'source.vnmgraph'
    $fileField.SetValue($window,$source)
    if($prepare.Invoke($window,@()) -ne $source -or [IO.File]::ReadAllText($source) -ne $doc.ToString() -or
        $savedField.GetValue($window) -ne $doc.ToString()) { throw 'Saved-path preview did not save current content' }
    # Repeated previews without edits must not rewrite the source.
    $timestamp = [datetime]::new(2020,1,1,0,0,0,[DateTimeKind]::Utc)
    [IO.File]::SetLastWriteTimeUtc($source,$timestamp)
    if($prepare.Invoke($window,@()) -ne $source -or [IO.File]::GetLastWriteTimeUtc($source) -ne $timestamp) {
        throw 'Clean preview rewrote the source'
    }
    $doc.Root['value'] = [AG2.Core.Kv]::Str('edited')
    if($prepare.Invoke($window,@()) -ne $source -or [IO.File]::ReadAllText($source) -ne $doc.ToString()) {
        throw 'Dirty preview opened stale content'
    }
    # A new save-as path must be used immediately, leaving the previous file intact.
    $previousContent = [IO.File]::ReadAllText($source)
    $saveAs = Join-Path $folder 'renamed.vnmgraph'
    $fileField.SetValue($window,$saveAs)
    if($prepare.Invoke($window,@()) -ne $saveAs -or [IO.File]::ReadAllText($saveAs) -ne $doc.ToString() -or
        [IO.File]::ReadAllText($source) -ne $previousContent) { throw 'Preview failed to follow the save-as path' }
    # Failed saves abort preparation rather than opening the stale file or a cache.
    $fileField.SetValue($window,(Join-Path $folder 'missing/failure.vnmgraph'))
    $doc.Root['value'] = [AG2.Core.Kv]::Str('unsaved')
    $previousSaved = $savedField.GetValue($window)
    if($null -ne $prepare.Invoke($window,@()) -or $savedField.GetValue($window) -ne $previousSaved) {
        throw 'Failed save incorrectly produced a preview or cleared unsaved changes'
    }
    Write-Output 'PASS preview paths: unsaved, saved, clean, dirty, save-as and failed save'
} finally {
    $savedField.SetValue($window,$doc.ToString())
    $window.Close()
}
