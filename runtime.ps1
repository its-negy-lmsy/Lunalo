. "$PSScriptRoot\env.ps1"
$zip="$PSScriptRoot\cache\runtime.zip"
if(!(Test-Path $zip)){curl.exe -fLsS --retry 2 https://github.com/ggml-org/llama.cpp/releases/download/b13435/llama-b13435-bin-win-vulkan-x64.zip -o $zip}
if((Get-FileHash $zip).Hash -ne '3944d9c22ea564b768eff65086dd701686912b9d4c4f88306dff6fe9c35fffc4'){throw 'Invalid runtime checksum'}
tar.exe -xf $zip -C lib 'ggml-*.dll' 'ggml.dll' 'llama.dll' 'llama-common.dll' 'llama-server-impl.dll' 'libomp.dll' 'mtmd.dll' 'llama-server.exe' '*LICENSE*'
if($LASTEXITCODE){throw 'Extraction failed'}
Remove-Item -LiteralPath $zip
