# Build Windows tile sizes and monochrome tray masks from the supplied PNG.
# The supplied multi-resolution ICO is used unchanged for the main application.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$assets = Join-Path (Split-Path -Parent $PSScriptRoot) 'src/DeskBox/Assets'
$source = [Windows.Media.Imaging.BitmapImage]::new([Uri](Join-Path $assets 'featherdesk.png'))

function New-MarkPng([int]$width,[int]$height,[string]$solid = '') {
    $visual = [Windows.Media.DrawingVisual]::new()
    [Windows.Media.RenderOptions]::SetBitmapScalingMode($visual, 'HighQuality')
    $dc = $visual.RenderOpen()
    $size = [Math]::Min($width,$height)
    $dc.DrawImage($source,[Windows.Rect]::new(($width-$size)/2,($height-$size)/2,$size,$size))
    $dc.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $frame = $bitmap
    if ($solid) {
        # The white feather becomes negative space in the single-colour glyph.
        $pixels = [byte[]]::new($width*$height*4)
        $bitmap.CopyPixels($pixels,$width*4,0)
        $ink = [Windows.Media.ColorConverter]::ConvertFromString($solid)
        for ($i = 0; $i -lt $pixels.Length; $i += 4) {
            $alpha = [int]$pixels[$i+3]
            $alpha = [Math]::Max(0,[Math]::Min($alpha,[int](1.35*$alpha-1.5*$pixels[$i+2])))
            $pixels[$i] = $ink.B
            $pixels[$i+1] = $ink.G
            $pixels[$i+2] = $ink.R
            $pixels[$i+3] = $alpha
        }
        $frame = [Windows.Media.Imaging.BitmapSource]::Create($width,$height,96,96,[Windows.Media.PixelFormats]::Bgra32,$null,$pixels,$width*4)
    }
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($frame))
    $stream = [IO.MemoryStream]::new()
    try { $encoder.Save($stream); return ,$stream.ToArray() } finally { $stream.Dispose() }
}

function Write-MarkIcon([string]$Name,[string]$Solid = '') {
    $sizes = @(16,20,24,28,32,40,48,64,96,128,256)
    $offset = 6 + 16*$sizes.Count
    $writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $assets $Name)))
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)
        $images = foreach ($size in $sizes) {
            $png = New-MarkPng $size $size $Solid
            $writer.Write([byte]($size % 256))
            $writer.Write([byte]($size % 256))
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([int]$png.Length)
            $writer.Write([int]$offset)
            $offset += $png.Length
            ,$png
        }
        foreach($png in $images) { $writer.Write([byte[]]$png) }
    } finally { $writer.Dispose() }
}
foreach($theme in @('light','dark')) {
    $color = if ($theme -eq 'light') { '#FFFFFF' } else { '#111827' }
    Write-MarkIcon "featherdesk-tray-$theme.ico" $color
}
$tiles = @{
    'SplashScreen' = 620,300
    'Square150x150Logo' = 150,150
    'Square310x310Logo' = 310,310
    'Square44x44Logo' = 44,44
    'Square44x44Logo.targetsize-24_altform-unplated' = 24,24
    'Square44x44Logo.targetsize-48_altform-lightunplated' = 48,48
    'StoreLogo' = 50,50
    'Wide310x150Logo' = 310,150
}
foreach ($tile in $tiles.GetEnumerator()) {
    [IO.File]::WriteAllBytes((Join-Path $assets "Store/$($tile.Key).png"), (New-MarkPng $tile.Value[0] $tile.Value[1]))
}
