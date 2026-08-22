param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

$sourceImage = [System.Drawing.Bitmap]::new($Source)
$views = @(
    @{ Name = 'pet-front'; X = 8; Y = 8; Width = 323; Height = 440 },
    @{ Name = 'pet-side';  X = 324; Y = 8; Width = 294; Height = 440 },
    @{ Name = 'pet-back';  X = 610; Y = 8; Width = 323; Height = 440 }
)

try {
    foreach ($view in $views) {
        $bitmap = [System.Drawing.Bitmap]::new($view.Width, $view.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            for ($y = 0; $y -lt $view.Height; $y++) {
                for ($x = 0; $x -lt $view.Width; $x++) {
                    $pixel = $sourceImage.GetPixel($view.X + $x, $view.Y + $y)
                    $max = [Math]::Max($pixel.R, [Math]::Max($pixel.G, $pixel.B))
                    $min = [Math]::Min($pixel.R, [Math]::Min($pixel.G, $pixel.B))
                    $brightness = ($pixel.R + $pixel.G + $pixel.B) / 3
                    $alpha = 255

                    # Remove the white paper and faint guide lines while preserving colored edges.
                    if (($brightness -gt 238 -and ($max - $min) -lt 34) -or
                        ($brightness -gt 220 -and ($max - $min) -lt 15)) {
                        $alpha = 0
                    }

                    $bitmap.SetPixel($x, $y, [System.Drawing.Color]::FromArgb($alpha, $pixel.R, $pixel.G, $pixel.B))
                }
            }

            $outputPath = Join-Path $OutputDirectory ($view.Name + '.png')
            $bitmap.Save($outputPath, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $bitmap.Dispose()
        }
    }
}
finally {
    $sourceImage.Dispose()
}
