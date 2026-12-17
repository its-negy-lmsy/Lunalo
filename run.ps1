. "$PSScriptRoot/env.ps1"
if(!(Test-Path app/Lunalo.exe)){./build.ps1}
Start-Process -FilePath "$PSScriptRoot/app/Lunalo.exe" -WindowStyle Normal
