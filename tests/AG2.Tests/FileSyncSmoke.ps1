# Run after ./build.ps1: pwsh -NoProfile -STA -File tests/AG2.Tests/FileSyncSmoke.ps1
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Add-Type -AssemblyName PresentationFramework,PresentationCore
Add-Type -Path (Join-Path $repoRoot '.build/AG2.Core.dll')
Add-Type -Path (Join-Path $repoRoot '.build/AG2.Editor.dll')
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$type = [AG2.Editor.MainWindow]
$window = [AG2.Editor.MainWindow]::new($null)
function Field($name) { $type.GetField($name,$flags) }
function Call($name, [object[]]$arguments = @()) {
    $method = $type.GetMethod($name,$flags)
    $parameters = $method.GetParameters()
    for ($i = 0; $i -lt $arguments.Length; $i++) {
        $arguments[$i] = [Management.Automation.LanguagePrimitives]::ConvertTo($arguments[$i],$parameters[$i].ParameterType)
    }
    $method.Invoke($window,$arguments)
}
function Doc { (Field 'document').GetValue($window) }
function Pump {
    $frame = [Windows.Threading.DispatcherFrame]::new()
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds(1500)
    $timer.add_Tick(({ $timer.Stop(); $frame.Continue = $false }).GetNewClosure())
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Assert($condition, $message) { if (!$condition) { throw $message } }
$folder = Join-Path $repoRoot ('.local/file-sync-smoke/' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($folder) | Out-Null
$path = Join-Path $folder 'source.vnmgraph'
try {
    Call 'New'
    (Field 'file').SetValue($window,$path)
    Assert (Call 'Save' @($false)) 'Initial save failed'
    $external = [AG2.Core.Kv3]::Parse((Doc).ToString())
    $external.Root['test_external'] = [AG2.Core.Kv]::Str('first')
    [IO.File]::WriteAllText($path,$external.ToString())
    Pump
    Assert ((Doc).Root.S('test_external') -eq 'first') 'Watcher did not reload external save'
    Assert ((Field 'saved').GetValue($window) -eq (Doc).ToString()) 'Reload left document dirty'
    Assert ((Field 'canvas').GetValue($window).GraphData -eq (Doc).Root['m_pRootGraph']) 'Canvas did not refresh'

    $external.Root['test_external'] = [AG2.Core.Kv]::Str('atomic')
    [IO.File]::WriteAllText($path + '.tmp',$external.ToString())
    [IO.File]::Move($path + '.tmp',$path,$true)
    Pump
    Assert ((Doc).Root.S('test_external') -eq 'atomic') 'Atomic replacement was not reloaded'

    [IO.File]::WriteAllText($path,'{ broken = ')
    Pump
    Assert ((Doc).Root.S('test_external') -eq 'atomic') 'Invalid external text replaced the document'
    $external.Root['test_external'] = [AG2.Core.Kv]::Str('recovered')
    [IO.File]::WriteAllText($path,$external.ToString())
    Pump
    Assert ((Doc).Root.S('test_external') -eq 'recovered') 'Watcher failed to recover after invalid text'

    # The conflict decision is injected into the same apply path used by the UI dialog.
    (Doc).Root['local_edit'] = [AG2.Core.Kv]::Str('keep me')
    $external.Root['test_external'] = [AG2.Core.Kv]::Str('conflict')
    Call 'ApplyExternalDocument' @($external.ToString(), [Func[bool]]{ return $false })
    Assert ((Doc).Root.S('local_edit') -eq 'keep me') 'Declining reload lost local changes'
    Assert ((Field 'saved').GetValue($window) -eq $external.ToString()) 'Declining reload did not update the disk baseline'
    $external.Root['test_external'] = [AG2.Core.Kv]::Str('accepted-conflict')
    Call 'ApplyExternalDocument' @($external.ToString(), [Func[bool]]{ return $true })
    Assert ((Doc).Root.S('test_external') -eq 'accepted-conflict') 'Accepting reload did not apply external changes'
    Call 'History' @($false)
    Assert ((Doc).Root.S('local_edit') -eq 'keep me') 'Undo could not recover local changes'

    # Reload cleanly, then save before the watcher debounce fires.
    Assert (Call 'LoadFile' @($path)) 'Reload failed'
    $external.Root['test_external'] = [AG2.Core.Kv]::Str('before-save')
    [IO.File]::WriteAllText($path,$external.ToString())
    Assert (Call 'Save' @($false)) 'Save-time synchronization failed'
    Assert ((Doc).Root.S('test_external') -eq 'before-save') 'Save overwrote a pending external change'
    $undoCount = (Field 'undo').GetValue($window).Count
    Pump
    Assert ((Field 'undo').GetValue($window).Count -eq $undoCount) 'Own save triggered another reload'

    $saveAs = Join-Path $folder 'renamed.vnmgraph'
    (Field 'file').SetValue($window,$saveAs)
    Assert (Call 'Save' @($false)) 'Save-as setup failed'
    $external.Root['test_external'] = [AG2.Core.Kv]::Str('old-path')
    [IO.File]::WriteAllText($path,$external.ToString())
    Pump
    Assert ((Doc).Root.S('test_external') -eq 'before-save') 'Old path still updated the editor'
    [IO.File]::WriteAllText($saveAs,$external.ToString())
    Pump
    Assert ((Doc).Root.S('test_external') -eq 'old-path') 'New path was not watched'
    Write-Output 'PASS external KV3 sync: watcher, atomic replace, invalid/recovery, conflict, undo, save race, self-save, save-as'
} finally {
    (Field 'saved').SetValue($window,(Doc).ToString())
    $window.Close()
}
