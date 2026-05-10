Add-Type -AssemblyName System.Drawing

$iconPath = Join-Path $PSScriptRoot 'UgreenMouseFix.ico'
$bitmap = New-Object System.Drawing.Bitmap 64, 64
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.Clear([System.Drawing.Color]::Transparent)

$bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.Rectangle 0, 0, 64, 64),
    [System.Drawing.Color]::FromArgb(25, 125, 105),
    [System.Drawing.Color]::FromArgb(35, 80, 165),
    45
)
$graphics.FillEllipse($bg, 5, 5, 54, 54)

$mouseBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
$linePen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(25, 125, 105)), 3
$graphics.FillEllipse($mouseBrush, 21, 12, 22, 40)
$graphics.DrawLine($linePen, 32, 15, 32, 28)

$slowPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 210, 70)), 5
$slowPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$slowPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$graphics.DrawArc($slowPen, 14, 36, 36, 16, 195, 150)

$handle = $bitmap.GetHicon()
$icon = [System.Drawing.Icon]::FromHandle($handle)
$stream = [System.IO.File]::Create($iconPath)
$icon.Save($stream)
$stream.Close()

$graphics.Dispose()
$bg.Dispose()
$mouseBrush.Dispose()
$linePen.Dispose()
$slowPen.Dispose()
$icon.Dispose()
$bitmap.Dispose()

Write-Host "Created $iconPath"
