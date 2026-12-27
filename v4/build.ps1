$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$env:DOTNET_ROOT="$env:LOCALAPPDATA\VergeDev\dotnet"
$env:PATH="$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$publish="$PSScriptRoot\out\publish"
if(Test-Path $publish) {Remove-Item -LiteralPath $publish -Force -Recurse}
dotnet publish VergeQuality4.csproj -c Release -r win-x64 --self-contained true -o $publish --verbosity quiet
if($LASTEXITCODE){exit $LASTEXITCODE}
$bin="$PSScriptRoot\bin\Release\net10.0-windows10.0.26100.0\win-x64"
foreach($resource in @("App.xbf","Dashboard.xbf","Quick.xbf","VergeQuality4.pri")){
  Copy-Item -LiteralPath "$bin\$resource" -Destination $publish
}
if(Test-Path "$publish\preview-error.txt"){throw 'Do not ship diagnostic artifacts'}
$licenses=New-Item -ItemType Directory -Force "$publish\licenses"
Copy-Item "$env:DOTNET_ROOT\LICENSE.txt","$env:DOTNET_ROOT\ThirdPartyNotices.txt" -Destination $licenses.FullName
foreach($name in @("base","foundation","interactiveexperiences","winui")) {
  Get-ChildItem -Path "$env:USERPROFILE\.nuget\packages\microsoft.windowsappsdk.$name\2.7.2" -File -Filter '*.txt' | ForEach-Object {
    Copy-Item $_.FullName -Destination "$licenses\$name-$($_.Name)"
  }
}
$compiler="$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
if(!(Test-Path $compiler)) {$compiler="${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"}
& $compiler /Qp VergeQuality.iss
exit $LASTEXITCODE
