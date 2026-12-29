# Reuse the repository's original 1024 px icon. No online conversion service.
#Requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$source=Join-Path $PSScriptRoot '../../Lumen.iOS/Assets.xcassets/AppIcon.appiconset/Lumen.png'
$icon=[Drawing.Bitmap]::new((Resolve-Path -LiteralPath $source).Path)
$null=[IO.Directory]::CreateDirectory($Destination)
try {
    if($icon.Width -ne $icon.Height -or $icon.Height -lt 300){throw 'Expected a square, high resolution brand icon.'}
    foreach($asset in @{Name='Square44x44Logo';Size=44},@{Name='Square150x150Logo';Size=150},
                      @{Name='StoreLogo';Size=50},@{Name='StoreTile';Size=300}){
        $n=$asset.Size
        $bitmap=[Drawing.Bitmap]::new($n,$n,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            $graphics=[Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::HighQuality
                $graphics.DrawImage($icon,[Drawing.Rectangle]::new(0,0,$n,$n))
            } finally { $graphics.Dispose() }
            $bitmap.Save((Join-Path $Destination ($asset.Name+'.png')),[Drawing.Imaging.ImageFormat]::Png)
        } finally { $bitmap.Dispose() }
    }
} finally { $icon.Dispose() }
