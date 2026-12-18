param(
    [Parameter(Mandatory = $true)]
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class NativeIconCleanup {
    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr handle);
}
'@

$outputDirectory = Split-Path -Parent $OutputPath
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null

$bitmap = [System.Drawing.Bitmap]::new(
    64,
    64,
    [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.Clear([System.Drawing.Color]::Transparent)

$rounded = [System.Drawing.Drawing2D.GraphicsPath]::new()
$diameter = 28
$rounded.AddArc(4, 4, $diameter, $diameter, 180, 90)
$rounded.AddArc(32, 4, $diameter, $diameter, 270, 90)
$rounded.AddArc(32, 32, $diameter, $diameter, 0, 90)
$rounded.AddArc(4, 32, $diameter, $diameter, 90, 90)
$rounded.CloseFigure()

$gradient = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
    [System.Drawing.PointF]::new(4, 4),
    [System.Drawing.PointF]::new(60, 60),
    [System.Drawing.Color]::FromArgb(244, 244, 244),
    [System.Drawing.Color]::FromArgb(164, 164, 164))
$graphics.FillPath($gradient, $rounded)

$bolt = @(
    [System.Drawing.PointF]::new(35, 8),
    [System.Drawing.PointF]::new(17, 36),
    [System.Drawing.PointF]::new(29, 36),
    [System.Drawing.PointF]::new(25, 56),
    [System.Drawing.PointF]::new(47, 27),
    [System.Drawing.PointF]::new(35, 27)
)
$white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(14, 14, 14))
$graphics.FillPolygon($white, $bolt)

$iconHandle = $bitmap.GetHicon()
try {
    $temporaryIcon = [System.Drawing.Icon]::FromHandle($iconHandle)
    $icon = $temporaryIcon.Clone()
    $stream = [System.IO.File]::Open($OutputPath, [System.IO.FileMode]::Create)
    try {
        $icon.Save($stream)
    }
    finally {
        $stream.Dispose()
        $icon.Dispose()
        $temporaryIcon.Dispose()
    }
}
finally {
    [NativeIconCleanup]::DestroyIcon($iconHandle) | Out-Null
    $white.Dispose()
    $gradient.Dispose()
    $rounded.Dispose()
    $graphics.Dispose()
    $bitmap.Dispose()
}
