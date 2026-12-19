# Regenerate the original app mark. The checked-in ICO keeps builds independent of GDI+ versions.
using namespace System.Drawing
using namespace System.Drawing.Drawing2D
using namespace System.IO
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
function Get-LumenTile([single]$inset,[single]$r){
    $path=[GraphicsPath]::new()
    $width=2*$r
    $end=256-$inset-$width
    $path.AddArc($inset,$inset,$width,$width,180,90)
    $path.AddArc($end,$inset,$width,$width,270,90)
    $path.AddArc($end,$end,$width,$width,0,90)
    $path.AddArc($inset,$end,$width,$width,90,90)
    $path.CloseFigure()
    return $path
}
function Get-LumenIconBytes([int]$size){
    $art=[Bitmap]::new(1024,1024)
    $g=[Graphics]::FromImage($art)
    $g.SmoothingMode=[SmoothingMode]::AntiAlias
    $g.ScaleTransform(4,4)
    $margin=if($size -le 24){3}else{10}
    $tile=Get-LumenTile $margin 55
    $light=Get-LumenTile ($margin+4) 52
    $back=[LinearGradientBrush]::new([Point]::new(57,0),[Point]::new(208,256),
        [Color]::FromArgb(45,53,80),[Color]::FromArgb(11,14,27))
    $edge=[Pen]::new([Color]::FromArgb(235,10,14,24),3.5)
    $rim=[LinearGradientBrush]::new([Point]::new(84,-24),[Point]::new(120,272),
        [Color]::FromArgb(170,155,189,255),[Color]::FromArgb(25,146,185,247))
    $glint=[Pen]::new($rim,2)
    $g.FillPath($back,$tile)
    $g.DrawPath($edge,$tile)
    $g.DrawPath($glint,$light)
    if($size -le 24) {
        $g.TranslateTransform(-14,-14)
        $g.ScaleTransform(1.11,1.11)
    }
    $ice=[LinearGradientBrush]::new([Point]::new(130,54),[Point]::new(130,190),
        [Color]::FromArgb(240,249,255),[Color]::FromArgb(120,176,255))
    $blue=[LinearGradientBrush]::new([Point]::new(125,92),[Point]::new(125,190),
        [Color]::FromArgb(179,227,255),[Color]::FromArgb(109,143,252))
    $iris=[SolidBrush]::new([Color]::FromArgb(161,144,255))
    $g.FillPolygon($ice,[Point[]]@([Point]::new(38,187),[Point]::new(117,65),[Point]::new(161,65),[Point]::new(82,187)))
    $g.FillPolygon($blue,[Point[]]@([Point]::new(101,187),[Point]::new(161,94),[Point]::new(183,128),[Point]::new(145,187)))
    $g.FillPolygon($iris,[Point[]]@([Point]::new(164,187),[Point]::new(193,143),[Point]::new(222,187)))
    foreach($resource in @($ice,$blue,$iris,$edge,$glint,$rim,$back,$light,$tile,$g)){$resource.Dispose()}
    $scaled=[Bitmap]::new($size,$size)
    $surface=[Graphics]::FromImage($scaled)
    $surface.PixelOffsetMode=[PixelOffsetMode]::Half
    $surface.InterpolationMode=[InterpolationMode]::HighQualityBicubic
    $surface.DrawImage($art,0,0,$size,$size)
    $memory=[MemoryStream]::new()
    $scaled.Save($memory,[System.Drawing.Imaging.ImageFormat]::Png)
    $surface.Dispose()
    $scaled.Dispose()
    $art.Dispose()
    $memory.Dispose()
    return ,$memory.ToArray()
}
$sizes=@(16,20,24,32,40,48,64,96,128,256)
$images=@{}
$buffer=[MemoryStream]::new()
$writer=[BinaryWriter]::new($buffer)
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$sizes.Count)
$offset=6+$sizes.Count*16
foreach($size in $sizes){
    $images[$size]=Get-LumenIconBytes $size
    $writer.Write([byte]($size % 256))
    $writer.Write([byte]($size % 256))
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([int]$images[$size].Length)
    $writer.Write([int]$offset)
    $offset+=$images[$size].Length
}
foreach($size in $sizes){$writer.Write([byte[]]$images[$size])}
$writer.Dispose()
[File]::WriteAllBytes("$PSScriptRoot\..\src\Desktop\Lumen.ico",$buffer.ToArray())
