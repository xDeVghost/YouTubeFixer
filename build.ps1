$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $scriptDir "src"
$iconPath = Join-Path $scriptDir "app.ico"
$manifestPath = Join-Path $scriptDir "app.manifest"
$releaseDir = Join-Path $scriptDir "release"
if (-not (Test-Path $releaseDir)) { New-Item -ItemType Directory -Path $releaseDir | Out-Null }
$outExeRelease = Join-Path $releaseDir "YouTubeFixer.exe"
$outShaPath = Join-Path $releaseDir "YouTubeFixer.exe.sha256"

Write-Host "[1/3] Generating app.ico..." -ForegroundColor Cyan
Add-Type -AssemblyName System.Drawing

function New-IconPngBytes([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [Math]::Max(1, [int]($size * 0.06))
    $w = $size - ($pad * 2)
    $h = $size - ($pad * 2)
    $radius = [int]($size * 0.24)

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius * 2
    $path.AddArc($pad, $pad, $d, $d, 180, 90)
    $path.AddArc($pad + $w - $d, $pad, $d, $d, 270, 90)
    $path.AddArc($pad + $w - $d, $pad + $h - $d, $d, $d, 0, 90)
    $path.AddArc($pad, $pad + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $rect = New-Object System.Drawing.Rectangle $pad, $pad, $w, $h
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 229, 45, 39),
        [System.Drawing.Color]::FromArgb(255, 179, 18, 23),
        45.0
    )
    $g.FillPath($brush, $path)

    # White play triangle
    $cx = $size * 0.52
    $cy = $size * 0.50
    $triW = $size * 0.28
    $triH = $size * 0.34
    $pts = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF ($cx - ($triW * 0.45)), ($cy - ($triH * 0.5))),
        (New-Object System.Drawing.PointF ($cx + ($triW * 0.60)), $cy),
        (New-Object System.Drawing.PointF ($cx - ($triW * 0.45)), ($cy + ($triH * 0.5)))
    )
    $whiteBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $g.FillPolygon($whiteBrush, $pts)

    # Small green checkmark badge in bottom-right corner
    if ($size -ge 24) {
        $bSize = $size * 0.34
        $bx = $size - $bSize - ($size * 0.03)
        $by = $size - $bSize - ($size * 0.03)
        $badgeBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 22, 163, 74))
        $borderPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([Math]::Max(1.5, $size * 0.04))
        $g.FillEllipse($badgeBrush, $bx, $by, $bSize, $bSize)
        $g.DrawEllipse($borderPen, $bx, $by, $bSize, $bSize)

        $checkPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([Math]::Max(1.5, $size * 0.06))
        $checkPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $checkPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $checkPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        $cpts = [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF ($bx + $bSize * 0.24), ($by + $bSize * 0.52)),
            (New-Object System.Drawing.PointF ($bx + $bSize * 0.44), ($by + $bSize * 0.71)),
            (New-Object System.Drawing.PointF ($bx + $bSize * 0.78), ($by + $bSize * 0.31))
        )
        $g.DrawLines($checkPen, $cpts)
        $checkPen.Dispose()
        $borderPen.Dispose()
        $badgeBrush.Dispose()
    }

    $whiteBrush.Dispose()
    $brush.Dispose()
    $path.Dispose()
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    [byte[]]$pngBytes = $ms.ToArray()
    $ms.Dispose()
    return ,$pngBytes
}

$sizes = @(16, 32, 48, 256)
$images = @()
foreach ($s in $sizes) {
    $b = New-IconPngBytes $s
    $images += ,@{ Size = $s; Bytes = ([byte[]]$b) }
}

$fs = [System.IO.File]::Create($iconPath)
$bw = New-Object System.IO.BinaryWriter $fs
# ICONDIR
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$images.Count)

$offset = 6 + (16 * $images.Count)
foreach ($img in $images) {
    $dim = if ($img.Size -ge 256) { [byte]0 } else { [byte]$img.Size }
    $bw.Write($dim)
    $bw.Write($dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$img.Bytes.Length)
    $bw.Write([uint32]$offset)
    $offset += $img.Bytes.Length
}
$bw.Flush()
foreach ($img in $images) {
    [byte[]]$chunk = $img.Bytes
    $fs.Write($chunk, 0, $chunk.Length)
}
$fs.Flush()
$bw.Close()
$fs.Close()

Write-Host "[2/3] Compiling C# sources with .NET Framework 4.8 csc.exe..." -ForegroundColor Cyan
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fx = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$csFiles = Get-ChildItem -Path $srcDir -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }
if (-not $csFiles -or $csFiles.Count -eq 0) {
    throw "No .cs files found in $srcDir"
}

$refs = @(
    "$fx\System.dll",
    "$fx\System.Core.dll",
    "$fx\System.Data.dll",
    "$fx\System.Drawing.dll",
    "$fx\System.IO.Compression.dll",
    "$fx\System.IO.Compression.FileSystem.dll",
    "$fx\System.Management.dll",
    "$fx\System.Net.Http.dll",
    "$fx\System.ServiceProcess.dll",
    "$fx\System.Web.Extensions.dll",
    "$fx\System.Windows.Forms.dll",
    "$fx\System.Xaml.dll",
    "$fx\System.Xml.dll",
    "$fx\WPF\PresentationCore.dll",
    "$fx\WPF\PresentationFramework.dll",
    "$fx\WPF\WindowsBase.dll"
)

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/debug-",
    "/utf8output",
    "/out:$outExeRelease",
    "/win32manifest:$manifestPath",
    "/win32icon:$iconPath"
)
foreach ($r in $refs) {
    $cscArgs += "/r:$r"
}
foreach ($f in $csFiles) {
    $cscArgs += $f
}

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$hash = (Get-FileHash -Path $outExeRelease -Algorithm SHA256).Hash
"$hash  YouTubeFixer.exe" | Out-File -FilePath $outShaPath -Encoding ASCII -NoNewline
$info = Get-Item $outExeRelease
Write-Host ("[3/3] Built clean release: {0} ({1:N0} KB)" -f $info.FullName, ($info.Length / 1024.0)) -ForegroundColor Green
Write-Host ("      SHA-256: {0}" -f $hash) -ForegroundColor DarkGray
