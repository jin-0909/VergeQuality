$ErrorActionPreference='Stop'
$env:DOTNET_ROOT="$env:LOCALAPPDATA\VergeDev\dotnet"
$env:PATH="$env:DOTNET_ROOT;$env:LOCALAPPDATA\VergeDev\winapp;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
Set-Location $PSScriptRoot
dotnet @args
exit $LASTEXITCODE
