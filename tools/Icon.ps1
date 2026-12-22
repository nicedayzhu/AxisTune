$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$folder=Join-Path (Split-Path -Parent $PSScriptRoot) 'src\AxisTune\Resources'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
$ico=Join-Path $folder 'AxisTune.ico'
$sizes=@(16,20,24,32,40,48,64,128,256)
$images=[Collections.Generic.List[byte[]]]::new()
foreach($size in $sizes){
    $im=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($im)
    $g.SmoothingMode='AntiAlias'
    $g.PixelOffsetMode='HighQuality'
    $g.ScaleTransform($size/128.0,$size/128.0)
    $shape=[Drawing.Drawing2D.GraphicsPath]::new()
    $shape.AddArc(3,3,56,56,180,90)
    $shape.AddArc(69,3,56,56,270,90)
    $shape.AddArc(69,69,56,56,0,90)
    $shape.AddArc(3,69,56,56,90,90)
    $shape.CloseFigure()
    $bg=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#4055D5'))
    $g.FillPath($bg,$shape)
    $pen=[Drawing.Pen]::new([Drawing.Color]::White,10)
    $pen.StartCap='Round'
    $pen.EndCap='Round'
    $g.DrawLine($pen,29,84,97,84)
    $g.DrawLine($pen,29,84,91,38)
    $pen.Width=6
    $g.DrawArc($pen,-13,42,84,84,-36,36)
    $g.FillEllipse([Drawing.Brushes]::White,82,29,18,18)
    $mem=[IO.MemoryStream]::new()
    $im.Save($mem,[Drawing.Imaging.ImageFormat]::Png)
    $images.Add($mem.ToArray())
    $mem.Dispose();$shape.Dispose();$g.Dispose();$bg.Dispose();$pen.Dispose();$im.Dispose()
}
$writer=[IO.BinaryWriter]::new([IO.File]::Create($ico))
try{
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    for($i=0;$i -lt $sizes.Count;$i++){
        $sz=[byte]($sizes[$i]%256)
        $writer.Write($sz);$writer.Write($sz);$writer.Write([uint16]0)
        $writer.Write([uint16]1);$writer.Write([uint16]32)
        $writer.Write([uint32]$images[$i].Length);$writer.Write([uint32]$offset)
        $offset+=$images[$i].Length
    }
    foreach($img in $images){$writer.Write([byte[]]$img)}
}finally{$writer.Dispose()}
