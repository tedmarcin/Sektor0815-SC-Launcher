# Render the repository's vector mark with WPF at each required size.
param([Parameter(Mandatory)][string]$Destination, [Parameter(Mandatory)][string]$Listing)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase, PresentationFramework
[xml]$mark = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '..\Assets\mark.svg')
$ink = [Windows.Media.BrushConverter]::new().ConvertFromString($mark.svg.stroke)
$bg = [Windows.Media.BrushConverter]::new().ConvertFromString('#090F18')
$pen = [Windows.Media.Pen]::new($ink, [double]$mark.svg.'stroke-width')
$pen.StartLineCap = $pen.EndLineCap = [Windows.Media.PenLineCap]::Round
$circle = $mark.svg.circle
function Write-LauncherLogo([string]$Path, [int]$Size) {
    $canvas = [Windows.Media.DrawingVisual]::new()
    $drawing = $canvas.RenderOpen()
    $drawing.DrawRectangle($bg, $null, [Windows.Rect]::new(0,0,$Size,$Size))
    $scale = $Size / 55.0
    $drawing.PushTransform([Windows.Media.TranslateTransform]::new(3.5*$scale,3.5*$scale))
    $drawing.PushTransform([Windows.Media.ScaleTransform]::new($scale,$scale))
    $drawing.DrawEllipse($null,$pen,[Windows.Point]::new($circle.cx,$circle.cy),$circle.r,$circle.r)
    $drawing.DrawGeometry($null,$pen,[Windows.Media.Geometry]::Parse($mark.svg.path[0].d))
    $drawing.DrawGeometry($ink,$null,[Windows.Media.Geometry]::Parse($mark.svg.path[1].d))
    $drawing.Pop()
    $drawing.Pop()
    $drawing.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size,$Size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($canvas)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.File]::Create($Path)
    try { $encoder.Save($stream) } finally { $stream.Dispose() }
}
[void][IO.Directory]::CreateDirectory($Destination)
Write-LauncherLogo (Join-Path $Destination 'StoreLogo.png') 50
Write-LauncherLogo (Join-Path $Destination 'Square44x44Logo.png') 44
Write-LauncherLogo (Join-Path $Destination 'Square150x150Logo.png') 150
Write-LauncherLogo (Join-Path $Listing 'Logo300.png') 300
Write-LauncherLogo (Join-Path $Listing 'Logo1080.png') 1080
