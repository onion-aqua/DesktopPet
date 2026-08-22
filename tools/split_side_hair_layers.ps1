param([string]$ProjectDirectory = (Join-Path $PSScriptRoot '..\WpfApp1'))

Add-Type -AssemblyName System.Drawing

function Split-SideHairLayer {
    param([string]$Source, [string]$BaseOutput, [string]$HairOutput)

    $sourceBitmap = [System.Drawing.Bitmap]::new($Source)
    $baseBitmap = [System.Drawing.Bitmap]::new($sourceBitmap)
    $hairBitmap = [System.Drawing.Bitmap]::new($sourceBitmap.Width, $sourceBitmap.Height,
        [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        for ($y = 0; $y -lt $sourceBitmap.Height; $y++) {
            for ($x = 0; $x -lt $sourceBitmap.Width; $x++) {
                $pixel = $sourceBitmap.GetPixel($x, $y)
                if ($pixel.A -le 8) { continue }

                $isBlue = $pixel.B -gt ($pixel.R + 12) -and $pixel.B -gt ($pixel.G + 3)
                $isAhoge = $x -ge 118 -and $x -le 202 -and $y -le 68 -and $isBlue
                if ($isAhoge) {
                    $hairBitmap.SetPixel($x, $y, $pixel)
                    $baseBitmap.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(0, $pixel.R, $pixel.G, $pixel.B))
                }
            }
        }
        $baseBitmap.Save($BaseOutput, [System.Drawing.Imaging.ImageFormat]::Png)
        $hairBitmap.Save($HairOutput, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $hairBitmap.Dispose()
        $baseBitmap.Dispose()
        $sourceBitmap.Dispose()
    }
}

$physicsDirectory = Join-Path $ProjectDirectory 'Assets\PetRig\Parts\Physics'
$heldDirectory = Join-Path $ProjectDirectory 'Assets\PetRig\Parts\SideHeld'
Split-SideHairLayer (Join-Path $physicsDirectory 'side-character-base.png') `
    (Join-Path $physicsDirectory 'side-character-base-soft.png') `
    (Join-Path $physicsDirectory 'side-hair-soft.png')
Split-SideHairLayer (Join-Path $heldDirectory 'base.png') `
    (Join-Path $heldDirectory 'base-soft.png') `
    (Join-Path $heldDirectory 'hair-soft.png')
