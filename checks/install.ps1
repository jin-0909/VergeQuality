$ErrorActionPreference="Stop"
$setup=(Resolve-Path "$PSScriptRoot\..\v4\out\VergeQuality-4.3.1-Setup.exe").Path
$dir=Join-Path "$env:TEMP\opencode" ("vq4-install-"+[guid]::NewGuid().ToString('N'))
$data=Join-Path $env:LOCALAPPDATA "VergeQuality4"
$key="HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{5E8E9B3C-E12A-4837-AC77-00CCFCB8294F}_is1"
$link=Join-Path ([Environment]::GetFolderPath('Programs')) "Verge 优选.lnk"
$exe=Join-Path $dir 'VergeQuality4.exe'
$script=Join-Path $env:APPDATA 'io.github.clash-verge-rev.clash-verge-rev\profiles\Script.js'
$before=(Get-FileHash $script).Hash
foreach($p in @($dir,$key,$link,$data)) {if(Test-Path -LiteralPath $p){throw "Already exists: $p"}}
if(!(Get-Process -Name VergeQuality -ErrorAction SilentlyContinue)){throw "3.0 read-only guard absent"}
if(Get-Process -Name VergeQuality4 -ErrorAction SilentlyContinue){throw "4.0 already running"}
function RunFile($path,$arglist) {
  $proc=Start-Process -FilePath $path -ArgumentList $arglist -PassThru -Wait
  if($proc.ExitCode -ne 0){throw "Exit $($proc.ExitCode): $path"}
}
try {
  RunFile $setup "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=`"$dir`""
  if(!(Test-Path $exe) -or !(Test-Path -LiteralPath $key) -or !(Test-Path $link)){throw 'Installation or registration failed'}
  Get-ItemProperty -LiteralPath $key | Select-Object DisplayName,DisplayVersion,InstallLocation,UninstallString
  Write-Host "Installed files: $((Get-ChildItem $dir -Recurse -File).Count)"
  $proc=Start-Process $exe -ArgumentList '--login' -PassThru
  if($proc.WaitForExit(4500)){throw "Background exited $($proc.ExitCode)"}
  $proc.Refresh()
  Write-Host "Process memory (MiB) $([math]::Round($proc.WorkingSet64/1MB,1))"
  Write-Host "Process private bytes (MiB) $([math]::Round($proc.PrivateMemorySize64/1MB,1))"
  python -X utf8 "$PSScriptRoot\tray.py" $proc.Id
  if($LASTEXITCODE -ne 0){throw 'Tray toggle failed'}
  RunFile $exe '--stop'
  if(!$proc.WaitForExit(10000)){throw 'Shutdown failed'}
  if((Get-FileHash $script).Hash -ne $before){throw 'Unexpected change to Clash'}
  Write-Host 'Background launch, single instance and orderly exit passed'
} finally {
  $uninstall=Join-Path $dir 'unins000.exe'
  if(Test-Path $uninstall){RunFile $uninstall "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=`"$env:TEMP\opencode\vq4-cleanup-test.log`""}
}
foreach($p in @($dir,$key,$link,$data)){if(Test-Path -LiteralPath $p){throw "Residue: $p"}}
if((Get-FileHash $script).Hash -ne $before){throw 'Uninstall affected unrelated script'}
Write-Host 'Uninstall passed; no app directory, data, shortcut or registration remains. Clash script intact.'
