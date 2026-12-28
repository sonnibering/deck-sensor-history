# Windows icon asset generated from the same vector at each shell scale.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
function New-HistoryIconFrame([int]$pixels){
    $visual=[Windows.Media.DrawingVisual]::new()
    $ctx=$visual.RenderOpen()
    $ctx.PushTransform([Windows.Media.ScaleTransform]::new($pixels/128.0,$pixels/128.0))
    $center=[Windows.Point]::new(64,64)
    $edge=[Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#101C32'))
    $ctx.DrawEllipse($edge,$null,$center,63,63)
    $colors='#8CADFF','#B9B0FF','#B2C7FF','#6091FF','#A99BFF'
    $shade='#1BDEE2','#1DA6F8','#4665EF','#7873F4','#50E2F8'
    $blade=[Windows.Media.Geometry]::Parse('M 49,49 C 40,30 58,8 79,9 C 93,10 106,21 109,31 C 90,21 72,31 64,43 Q 55,43 49,49 Z')
    if($pixels -le 24) { $blade=[Windows.Media.Geometry]::Parse('M 47,52 C 39,24 60,6 81,9 Q 100,10 108,29 Q 75,23 65,44 Q 55,43 47,52 Z') }
    for($i=0;$i -lt 5;$i++){
        $ctx.PushTransform([Windows.Media.RotateTransform]::new(($i*72),64,64))
        $brush=[Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($colors[$i]),[Windows.Media.ColorConverter]::ConvertFromString($shade[$i]),110.0)
        $ctx.DrawGeometry($brush,$null,$blade)
        $ctx.Pop()
    }
    $ctx.DrawEllipse([Windows.Media.Brushes]::AliceBlue,$null,$center,12,12)
    $ctx.Pop()
    $ctx.Close()
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($pixels,$pixels,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $enc=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $buf=[IO.MemoryStream]::new()
    $enc.Save($buf)
    $result=$buf.ToArray()
    $buf.Dispose()
    return ,$result
}
$sizes=16,20,24,32,40,48,64,96,128,256
$parts=@{}
foreach($n in $sizes){$parts[$n]=New-HistoryIconFrame $n}
$writer=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'SensorHistory.ico')))
try{
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    foreach($n in $sizes){
        $writer.Write([byte]($n%256));$writer.Write([byte]($n%256))
        $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]32)
        $writer.Write([int]$parts[$n].Length);$writer.Write([int]$offset)
        $offset+=$parts[$n].Length
    }
    foreach($n in $sizes){$writer.Write([byte[]]$parts[$n])}
}finally{$writer.Dispose()}
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'SensorHistory.png'),$parts[256])
