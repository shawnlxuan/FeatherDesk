# Start only the Debug app. Its data root and single-instance scope follow this process override.
[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $repo 'src\DeskBox\bin\x64\Debug\net10.0-windows10.0.22621.0'
$exe = Join-Path $dir 'FeatherDesk.exe'
foreach ($file in 'FeatherDesk.exe','FeatherDesk.dll','FeatherDesk.pri','Assets\featherdesk.ico','Assets\featherdesk.png','deskbox_native.dll','deskbox_qjs.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $dir $file) -PathType Leaf)) {
        throw "Missing $file. Run scripts/test-featherdesk.ps1 first."
    }
}
$dataRoot = Join-Path $env:LOCALAPPDATA 'FeatherDesk-Dev'
Write-Output "FeatherDesk profile: $dataRoot"
if ($CheckOnly) { return }
$oldRoot = $env:DESKBOX_DEV_DATA_ROOT
try {
    $env:DESKBOX_DEV_DATA_ROOT = $dataRoot
    Start-Process -FilePath $exe -WorkingDirectory $dir -WindowStyle Hidden
}
finally {
    $env:DESKBOX_DEV_DATA_ROOT = $oldRoot
}
