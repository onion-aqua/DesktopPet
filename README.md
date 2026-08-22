# DesktopPet

A Windows desktop pet built with WPF and a custom layered cutout animation runtime. The project does not require Live2D Cubism at runtime.

## Features

- Front, side, back, and held character views
- Jointed walking, jumping, waving, typing, eating, dragging, and sleeping actions
- Layered tail, skirt, hair, ear, and ahoge spring physics
- Twenty-one runtime expression styles
- Transparent, always-on-top desktop window and tray controls
- Reproducible authoring scripts for registered cutout assets

## Requirements

- Windows 10 or later
- .NET 8 SDK
- Python with Pillow only when regenerating authored image layers

## Run

```powershell
dotnet run --project .\WpfApp1\WpfApp1.csproj
```

## Build

```powershell
dotnet build .\WpfApp1\WpfApp1.csproj -c Release
```

Runtime assets and rig documentation are under `WpfApp1/Assets/PetRig`.
