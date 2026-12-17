Add-Type -AssemblyName PresentationCore,WindowsBase
$svg=[xml](Get-Content "$PSScriptRoot/lunalo.svg" -Raw)
$bin=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot/lunalo.ico"))
$sizes=16,24,32,48,64,128,256
$bin.Write([int]65536)
$bin.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
foreach($n in $sizes){
 $v=[Windows.Media.DrawingVisual]::new()
 $d=$v.RenderOpen()
 $d.PushTransform([Windows.Media.ScaleTransform]::new($n/64,$n/64))
 $d.DrawRoundedRectangle([Windows.Media.Brush]'#E1E7F0',$null,[Windows.Rect]::new(0,0,64,64),18,18)
 $d.DrawGeometry([Windows.Media.Brush]'#526985',$null,[Windows.Media.Geometry]::Parse($svg.svg.path.d))
 $d.DrawEllipse([Windows.Media.Brush]'#859BB5',$null,[Windows.Point]::new(44,20),6,6)
 $d.Pop()
 $d.Close()
 $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($n,$n,96,96,[Windows.Media.PixelFormats]::Pbgra32)
 $bitmap.Render($v)
 $enc=[Windows.Media.Imaging.PngBitmapEncoder]::new()
 $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
 $ms=[IO.MemoryStream]::new()
 $enc.Save($ms)
 $bin.Write([int](($n%256)*257))
 $bin.Write([int]2097153)
 $bin.Write([int]$ms.Length)
 $bin.Write([int]$offset)
 $pos=$bin.BaseStream.Position
 $bin.BaseStream.Position=$offset
 $bin.Write($ms.ToArray())
 $offset+=$ms.Length
 $bin.BaseStream.Position=$pos
 if($n -eq 128){[IO.File]::WriteAllBytes("$PSScriptRoot/../cache/icon.png",$ms.ToArray())}
}
$bin.Close()
