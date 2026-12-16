<#
.SYNOPSIS
    Makes LocalXI's app icon from the mascot art (src\LocalXI.App\Assets\Sprites\localximascot.png, by
    @m3gatr0nous) and writes src\LocalXI.App\Assets\LocalXI.ico plus a 256px PNG preview.

.DESCRIPTION
    Needs Windows PowerShell (powershell.exe -STA). Large sizes show the whole mascot; 32px and smaller show its
    crowned head, which still reads at taskbar size. Each size is drawn separately with high quality scaling.
#>
param(
    [string]$Source = (Join-Path $PSScriptRoot '..\src\LocalXI.App\Assets\Sprites\localximascot.png'),
    [string]$OutDir = (Join-Path $PSScriptRoot '..\src\LocalXI.App\Assets'),
    # The same icon at 1024px, to upload to the Discord Developer Portal (app icon and the "localxi" art asset).
    [string]$DiscordIcon = (Join-Path $PSScriptRoot '..\docs\discord\localxi-discord-icon.png')
)

Add-Type -AssemblyName PresentationCore, WindowsBase
$ErrorActionPreference = 'Stop'

$art = New-Object System.Windows.Media.Imaging.BitmapImage
$art.BeginInit()
$art.CacheOption = 'OnLoad'
$art.UriSource = New-Object System.Uri((Resolve-Path $Source).Path)
$art.EndInit()
$art.Freeze()

# Square areas of the art, in its own pixels (454 x 560).
$whole = New-Object System.Windows.Rect(-53, 0, 560, 560)
$head = New-Object System.Windows.Rect(100, 35, 265, 265)

function Render([int]$size) {
    $area = if ($size -le 32) { $head } else { $whole }
    $scale = $size / $area.Width
    $visual = New-Object System.Windows.Media.DrawingVisual
    [System.Windows.Media.RenderOptions]::SetBitmapScalingMode($visual, 'HighQuality')
    $dc = $visual.RenderOpen()
    $dc.PushClip((New-Object System.Windows.Media.RectangleGeometry((New-Object System.Windows.Rect(0, 0, $size, $size)))))
    $dc.DrawImage($art, (New-Object System.Windows.Rect((-$area.X * $scale), (-$area.Y * $scale), ($art.PixelWidth * $scale), ($art.PixelHeight * $scale))))
    $dc.Pop()
    $dc.Close()
    $bitmap = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = New-Object System.IO.MemoryStream
    $encoder.Save($stream)
    , $stream.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($size in $sizes) { , (Render $size) }

# ICO: header, one directory entry per size, then the PNGs.
$ico = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($ico)
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dimension = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $writer.Write([byte]$dimension); $writer.Write([byte]$dimension); $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $writer.Write($image) }
$writer.Flush()

[System.IO.File]::WriteAllBytes((Join-Path $OutDir 'LocalXI.ico'), $ico.ToArray())
[System.IO.File]::WriteAllBytes((Join-Path $OutDir 'LocalXI-256.png'), $images[-1])
New-Item -ItemType Directory -Force (Split-Path $DiscordIcon) | Out-Null
[System.IO.File]::WriteAllBytes($DiscordIcon, (Render 1024))
"Wrote LocalXI.ico ($($sizes -join ', ') px) and LocalXI-256.png to $OutDir"



