# Exercise the actual wizard with a disposable AppId, a harmless stub and no real startup key.
param([switch]$WithRuntime)
$ErrorActionPreference='Stop'
$v4=(Resolve-Path "$PSScriptRoot\..\v4").Path
$id=[guid]::NewGuid().ToString().ToUpperInvariant()
$tmp=Join-Path ([IO.Path]::GetTempPath()) "opencode\vq-install-$id"
$first="$tmp\first"
$last="$tmp\第二个 目录"
$key="HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{$id}_is1"
$run="HKCU:\Software\VQ-Test-$id"
$compiler="$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
if(!(Test-Path $compiler)){$compiler="${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"}
$log="$tmp\events.txt"
function Start-Test($file,$arguments){
    $proc=Start-Process $file -ArgumentList "$arguments /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=`"$tmp\setup.log`"" -PassThru -Wait
    if($proc.ExitCode){throw "Installer failed: $tmp"}
}
function Assert-Test($condition,$name){
    if(!$condition){throw "$name failed: $tmp"}
    Write-Host "PASS: $name"
}
New-Item -Type Directory "$tmp\v4\out\publish\fixture" -Force | Out-Null
if($WithRuntime){
    if(!(Test-Path "$v4\out\publish\VergeQuality4.dll")){throw 'Run v4/build.ps1 first'}
    Get-ChildItem "$v4\out\publish" | Where-Object Name -ne 'VergeQuality4.exe' |
        Copy-Item -Destination "$tmp\v4\out\publish" -Recurse
}
Copy-Item "$v4\*.isl","$v4\*.txt","$v4\app.ico" "$tmp\v4"
Copy-Item "$v4\..\*.md","$v4\..\LICENSE" $tmp
$source=Get-Content "$v4\VergeQuality.iss" -Raw -Encoding utf8
$source=$source.Replace('5E8E9B3C-E12A-4837-AC77-00CCFCB8294F',$id).Replace('Software\Microsoft\Windows\CurrentVersion\Run',"Software\VQ-Test-$id")
$source=$source.Replace('{userdesktop}',"$tmp\desktop").Replace('{userprograms}',"$tmp\programs").Replace('{localappdata}',"$tmp\local")
if($source.Contains('5E8E9B3C') -or !$source.Contains($id) -or $source.Contains('CurrentVersion\Run')){throw 'Isolation check failed'}
Set-Content "$tmp\v4\VergeQuality.iss" $source -Encoding utf8BOM
Set-Content "$tmp\stub.cs" ('class Stub{static void Main(string[] args){System.IO.File.AppendAllText(@"'+$log+'",args[0]+"\n");}}')
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe "/out:$tmp\v4\out\publish\VergeQuality4.exe" "$tmp\stub.cs"
if($LASTEXITCODE){throw 'stub build failed'}
Set-Content "$tmp\v4\out\publish\fixture\keep.txt" "test"
& $compiler /Q /Ffixture "$tmp\v4\VergeQuality.iss"
if($LASTEXITCODE){throw "ISCC failed: $tmp"}
$setup="$tmp\v4\out\fixture.exe"
Start-Test $setup "/DIR=`"$first`" /TASKS=desktopicon"
Assert-Test ((Get-ItemProperty $key).InstallLocation.TrimEnd('\') -eq $first -and (Test-Path "$tmp\desktop\*.lnk")) 'new directory, desktop link'
Set-ItemProperty $key DisplayVersion '4.3.1'
New-Item $run | Out-Null
Set-ItemProperty $run VergeQuality4 "`"$first\VergeQuality4.exe`" --follow"
Start-Test $setup ''
Assert-Test ((Get-Content $log -Raw).Trim() -eq '--stop' -and (Test-Path "$tmp\desktop\*.lnk") -and (Get-ItemProperty $key).DisplayVersion -eq '4.4.0') 'in-place update'
Set-Content "$first\personal.txt" "keep me"
Start-Test $setup "/DIR=`"$last`" /TASKS=`"!desktopicon`""
Assert-Test ((Get-ItemProperty $key).InstallLocation.TrimEnd('\') -eq $last -and (Test-Path "$last\fixture\keep.txt") -and !(Test-Path "$tmp\desktop\*.lnk")) 'move, remove shortcut'
Assert-Test ((Get-ItemProperty $run).VergeQuality4 -eq "`"$last\VergeQuality4.exe`" --follow") 'startup path'
Assert-Test ((Test-Path "$first\personal.txt") -and !(Test-Path "$first\VergeQuality4.exe") -and !(Test-Path "$first\fixture\keep.txt") -and !(Test-Path "$first\unins000.exe")) 'safe cleanup'
if($WithRuntime){
    Assert-Test ((Get-ChildItem $first -Recurse -File).Count -eq 1 -and (Test-Path "$last\VergeQuality4.dll")) 'runtime migration'
}
Start-Test "$last\unins000.exe" ''
Assert-Test (!(Test-Path $key) -and !(Test-Path "$last\VergeQuality4.exe") -and ((Get-Content $log) -join ',') -eq '--stop,--stop,--cleanup') 'uninstall and control arguments'
Remove-Item $run
Remove-Item -LiteralPath $tmp -Recurse -Force
