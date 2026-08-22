param(
    [string]$Source = "C:\Users\cheny\Pictures\Screenshots\sucai1.png"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$projectRoot = Split-Path -Parent $PSScriptRoot
$outputDir = Join-Path $projectRoot "WpfApp1\Assets\PetModel"
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

$sourceImage = [System.Drawing.Bitmap]::FromFile($Source)
try {
    $views = @(
        @{ Name = "front"; X = 20;  Y = 20; Width = 315; Height = 420 },
        @{ Name = "side";  X = 360; Y = 20; Width = 245; Height = 420 },
        @{ Name = "back";  X = 618; Y = 20; Width = 312; Height = 420 }
    )

    foreach ($view in $views) {
        $target = New-Object System.Drawing.Bitmap($view.Width, $view.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            $graphics = [System.Drawing.Graphics]::FromImage($target)
            try {
                $graphics.Clear([System.Drawing.Color]::Transparent)
                $sourceRect = New-Object System.Drawing.Rectangle($view.X, $view.Y, $view.Width, $view.Height)
                $targetRect = New-Object System.Drawing.Rectangle(0, 0, $view.Width, $view.Height)
                $graphics.DrawImage($sourceImage, $targetRect, $sourceRect, [System.Drawing.GraphicsUnit]::Pixel)
            }
            finally {
                $graphics.Dispose()
            }

            $target.Save((Join-Path $outputDir "$($view.Name).png"), [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $target.Dispose()
        }
    }
}
finally {
    $sourceImage.Dispose()
}

Write-Host "Prepared transparent pet model assets in $outputDir"
