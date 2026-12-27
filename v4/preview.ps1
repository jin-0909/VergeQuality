$ErrorActionPreference='Stop'
$exe=Get-ChildItem "$PSScriptRoot\bin\Release" -Recurse -File -Filter 'VergeQuality4.exe' | Where-Object DirectoryName -NotMatch 'publish' | Select-Object -First 1
$log=Join-Path $exe.DirectoryName 'preview-error.txt'
if(Test-Path $log){Remove-Item $log}
$p=Start-Process $exe.FullName -ArgumentList '--preview' -PassThru
if(!$p.WaitForExit(18000)){Stop-Process -Id $p.Id;throw 'Preview timed out'}
if(Test-Path $log){Get-Content $log -TotalCount 12}
Write-Output "Exit: $($p.ExitCode)"
exit $p.ExitCode
