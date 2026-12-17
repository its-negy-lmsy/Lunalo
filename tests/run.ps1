. "$PSScriptRoot/../env.ps1"
./build.ps1
$b=[Drawing.Bitmap]::new(800,480)
$g=[Drawing.Graphics]::FromImage($b)
$g.Clear([Drawing.Color]::White)
$g.FillRectangle([Drawing.Brushes]::Red,520,320,160,80)
$g.DrawString('SAVE',[Drawing.Font]::new('Arial',28),[Drawing.Brushes]::White,540,335)
$b.Save("$PWD\cache\fixture.png")
$g.Dispose()
$b.Dispose()
foreach($mode in '--ui-test','--voice-test','--probe'){
 $p=Start-Process app/Lunalo.exe -ArgumentList $mode -WindowStyle Hidden -Wait -PassThru
 if($p.ExitCode){throw "$mode failed. Check cache/startup.log"}
 if($mode -eq '--ui-test'){
  Get-Content cache/ui-test.txt
  if((Get-Content cache/ui-test.txt -Tail 1) -ne 'PASS'){throw 'Desktop test failed'}
 }elseif($mode -eq '--voice-test'){
  Get-Content cache/voice-test.txt
  if((Get-Content cache/voice-test.txt -Tail 1) -ne 'PASS'){throw 'Voice test failed'}
 }else{
  Get-Content cache/results.txt
  if(Select-String -Quiet 'Exception' cache/results.txt){throw 'Adapter failure'}
 }
}
