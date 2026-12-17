$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
'lib','cache','app' | ForEach-Object {New-Item -Force -ItemType Directory $_ | Out-Null}
$env:TEMP=$env:TMP=$env:DOTNET_CLI_HOME=$env:HF_HOME="$PSScriptRoot\cache"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1'
