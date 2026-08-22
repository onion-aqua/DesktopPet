param(
    [string]$KritaPath = 'C:\Program Files\Krita (x64)\bin\krita.com'
)

$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $PSScriptRoot
$frameDirectory = Join-Path $projectRoot 'WpfApp1\Assets\Pet\Frames'
$sourceDirectory = Join-Path $projectRoot 'WpfApp1\Assets\Pet\KritaSources\Walk'
$baseFrame = Join-Path $frameDirectory 'walk-left.png'
$pythonScript = Join-Path $PSScriptRoot 'build_walk_cycle.py'

if (-not (Test-Path -LiteralPath $KritaPath)) {
    throw "Krita CLI was not found at: $KritaPath"
}

if (-not (Test-Path -LiteralPath $baseFrame)) {
    throw "Base walk frame was not found at: $baseFrame"
}

New-Item -ItemType Directory -Force -Path $sourceDirectory | Out-Null
$pythonPath = 'C:\Users\cheny\.cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe'
$pythonCommand = if (Test-Path -LiteralPath $pythonPath) { $pythonPath } else { (Get-Command python -ErrorAction SilentlyContinue).Source }
if (-not $pythonCommand) { throw 'Python with Pillow is required to prepare the clean keyframes.' }

& $pythonCommand $pythonScript --frames $frameDirectory --sources $sourceDirectory
if ($LASTEXITCODE -ne 0) { throw 'Failed to prepare the walk-cycle keyframes.' }

for ($index = 0; $index -lt 8; $index++) {
    $name = 'walk-{0:d2}' -f $index
    $draftPath = Join-Path $sourceDirectory ($name + '-source.png')
    $pngPath = Join-Path $frameDirectory ($name + '.png')
    & $KritaPath --export --export-filename $pngPath $draftPath
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $pngPath)) {
        throw "Krita failed to export $name"
    }
}

Write-Host "Krita exported 8 cleaned walk frames with exactly two visible feet per drawing to $frameDirectory"
