# Generates ultra-minimal Windows 11 Fluent circular Sator ICO, SVG, and Microsoft Store PNG assets
# (Matching Sonor's clean circular ring + dark matte charcoal disc + single pure-white glyph aesthetic)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$repoRoot  = Split-Path -Parent $PSScriptRoot
$assetsDir = Join-Path $repoRoot "app\Assets"
$storeDir  = Join-Path $assetsDir "Store"
New-Item -ItemType Directory -Force -Path $storeDir | Out-Null

function Draw-SatorIcon {
    param(
        [System.Drawing.Graphics]$g,
        [float]$cx,
        [float]$cy,
        [float]$size
    )

    $g.SmoothingMode     = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode   = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

    $s  = $size / 512.0
    $ox = $cx - 256.0 * $s
    $oy = $cy - 256.0 * $s

    # 1. Clean minimal white outer ring (crisp white -> soft silver)
    $outerR = 230.0 * $s
    $outerRect = New-Object System.Drawing.RectangleF ($cx - $outerR), ($cy - $outerR), ($outerR * 2.0), ($outerR * 2.0)
    $ringBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $outerRect,
        [System.Drawing.Color]::FromArgb(255, 255, 255, 255),
        [System.Drawing.Color]::FromArgb(255, 212, 212, 216),
        45.0
    )
    $g.FillEllipse($ringBrush, $outerRect)
    $ringBrush.Dispose()

    # 2. Smooth dark matte charcoal inner disc (exact Sonor family disc)
    $innerR = 200.0 * $s
    $innerRect = New-Object System.Drawing.RectangleF ($cx - $innerR), ($cy - $innerR), ($innerR * 2.0), ($innerR * 2.0)
    $discBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $innerRect,
        [System.Drawing.Color]::FromArgb(255, 69, 68, 72),
        [System.Drawing.Color]::FromArgb(255, 28, 27, 30),
        45.0
    )
    $g.FillEllipse($discBrush, $innerRect)
    $discBrush.Dispose()

    # 3. Single ultra-minimal pure white downward arrow glyph centered inside the disc
    $stroke = [Math]::Max(1.8, 34.0 * $s)
    $glyphPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 248, 250, 252), $stroke)
    $glyphPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $glyphPen.EndCap   = [System.Drawing.Drawing2D.LineCap]::Round
    $glyphPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

    # Vertical stem
    $g.DrawLine($glyphPen, ($ox + 256 * $s), ($oy + 158 * $s), ($ox + 256 * $s), ($oy + 340 * $s))

    # Clean chevron head
    $chev = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF ($ox + 184 * $s), ($oy + 272 * $s)),
        (New-Object System.Drawing.PointF ($ox + 256 * $s), ($oy + 344 * $s)),
        (New-Object System.Drawing.PointF ($ox + 328 * $s), ($oy + 272 * $s))
    )
    $g.DrawLines($glyphPen, $chev)
    $glyphPen.Dispose()
}

function Save-Png {
    param([string]$path, [int]$width, [int]$height, [float]$scale = 0.90)
    $bmp = New-Object System.Drawing.Bitmap($width, $height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $iconSize = [Math]::Min($width, $height) * $scale
    Draw-SatorIcon -g $g -cx ($width / 2.0) -cy ($height / 2.0) -size $iconSize
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

function Save-MultiSizeIco {
    param([string]$icoPath, [int[]]$sizes)
    $pngBlobs = New-Object System.Collections.Generic.List[byte[]]
    foreach ($sz in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.Clear([System.Drawing.Color]::Transparent)
        Draw-SatorIcon -g $g -cx ($sz / 2.0) -cy ($sz / 2.0) -size ($sz * 0.96)
        $g.Dispose()
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngBlobs.Add($ms.ToArray())
        $ms.Dispose()
        $bmp.Dispose()
    }

    $fs = [System.IO.File]::Create($icoPath)
    $bw = New-Object System.IO.BinaryWriter($fs)
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$sizes.Count)

    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $sz = $sizes[$i]
        $blob = $pngBlobs[$i]
        $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
        $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]32)
        $bw.Write([uint32]$blob.Length)
        $bw.Write([uint32]$offset)
        $offset += $blob.Length
    }
    foreach ($blob in $pngBlobs) {
        $bw.Write($blob)
    }
    $bw.Flush()
    $bw.Dispose()
    $fs.Dispose()
}

# Generate ICO
Save-MultiSizeIco -icoPath (Join-Path $assetsDir "Sator.ico") -sizes @(16, 24, 32, 48, 64, 128, 256)

# Generate Store PNG assets
Save-Png -path (Join-Path $storeDir "StoreLogo.png")               -width 50  -height 50  -scale 0.92
Save-Png -path (Join-Path $storeDir "Square44x44Logo.png")         -width 44  -height 44  -scale 0.94
Save-Png -path (Join-Path $storeDir "Square150x150Logo.png")       -width 150 -height 150 -scale 0.72
Save-Png -path (Join-Path $storeDir "Wide310x150Logo.png")         -width 310 -height 150 -scale 0.72
Save-Png -path (Join-Path $storeDir "SplashScreen.png")            -width 620 -height 300 -scale 0.60
Save-Png -path (Join-Path $storeDir "StoreListingIcon300x300.png") -width 300 -height 300 -scale 0.90

# Generate crisp minimal SVG matching Sonor's circular Fluent style
$svg = @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" width="512" height="512">
  <defs>
    <linearGradient id="ringGrad" x1="15%" y1="8%" x2="85%" y2="92%">
      <stop offset="0%" stop-color="#FFFFFF"/>
      <stop offset="55%" stop-color="#F4F4F5"/>
      <stop offset="100%" stop-color="#D4D4D8"/>
    </linearGradient>
    <linearGradient id="discGrad" x1="20%" y1="12%" x2="80%" y2="88%">
      <stop offset="0%" stop-color="#454448"/>
      <stop offset="50%" stop-color="#2E2D30"/>
      <stop offset="100%" stop-color="#1C1B1E"/>
    </linearGradient>
    <filter id="glyphShadow" x="-25%" y="-25%" width="150%" height="150%">
      <feDropShadow dx="0" dy="8" stdDeviation="10" flood-color="#000000" flood-opacity="0.40"/>
    </filter>
  </defs>
  <circle cx="256" cy="256" r="230" fill="url(#ringGrad)"/>
  <circle cx="256" cy="256" r="200" fill="url(#discGrad)"/>
  <g fill="none" stroke="#F8FAFC" stroke-width="34" stroke-linecap="round" stroke-linejoin="round" filter="url(#glyphShadow)">
    <line x1="256" y1="158" x2="256" y2="340"/>
    <polyline points="184,272 256,344 328,272"/>
  </g>
</svg>
"@
[System.IO.File]::WriteAllText((Join-Path $assetsDir "Sator.svg"), $svg, [System.Text.Encoding]::UTF8)

Write-Host "Generated minimal Sator ICO, SVG, and Store PNG assets." -ForegroundColor Green
