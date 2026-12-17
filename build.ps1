. "$PSScriptRoot/env.ps1"
if(!(Test-Path brand/lunalo.ico)){./brand/icon.ps1}
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$sdk=(dotnet --list-sdks | Select-Object -Last 1) -split ' \['
$csc=Join-Path ($sdk[1].TrimEnd(']')) "$($sdk[0])\Roslyn\bincore\csc.dll"
$refs='mscorlib','System','System.Core','System.Xaml','System.Xml','System.Security','System.Drawing','System.Net.Http','System.Windows.Forms','System.Web.Extensions','Microsoft.CSharp','WPF/WindowsBase','WPF/PresentationCore','WPF/PresentationFramework','WPF/UIAutomationClient','WPF/UIAutomationTypes'|ForEach-Object {"/r:$fx/$_.dll"}
$refs+="/r:$((Get-ChildItem "$env:WINDIR/Microsoft.NET/assembly/GAC_MSIL/System.Speech" -Recurse -Filter System.Speech.dll |Select-Object -First 1).FullName)"
dotnet $csc /nologo /noconfig /nostdlib /langversion:latest /target:winexe /platform:x64 /optimize+ /win32icon:brand/lunalo.ico /win32manifest:src/app.manifest /out:app/Lunalo.exe @refs src/*.cs
if($LASTEXITCODE){throw 'Compilation failed'}
