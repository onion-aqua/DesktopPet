using System.IO;
using System.Text.Json;

namespace WpfApp1;

internal sealed class CutoutRigDefinition
{
    public int FormatVersion { get; init; } = 1;
    public double CanvasWidth { get; init; }
    public double CanvasHeight { get; init; }
    public Dictionary<string, CutoutJointDefinition> Joints { get; init; } = [];
    public Dictionary<string, CutoutViewDefinition> Views { get; init; } = [];

    public static CutoutRigDefinition Load(string path)
    {
        var model = JsonSerializer.Deserialize<CutoutRigDefinition>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidDataException("Cutout rig file is empty.");
        if (model.FormatVersion != 1) throw new InvalidDataException($"Unsupported cutout rig version: {model.FormatVersion}");
        if (model.CanvasWidth <= 0 || model.CanvasHeight <= 0) throw new InvalidDataException("Cutout rig canvas must be positive.");
        if (!model.Joints.ContainsKey("root")) throw new InvalidDataException("Cutout rig requires a root joint.");
        if (!model.Views.ContainsKey("front")) throw new InvalidDataException("Cutout rig requires a front view.");
        return model;
    }
}

internal sealed class CutoutJointDefinition
{
    public string? Parent { get; init; }
    public double PivotX { get; init; }
    public double PivotY { get; init; }
    public double MinAngle { get; init; } = -180;
    public double MaxAngle { get; init; } = 180;
    public double Stiffness { get; init; } = 145;
    public double Damping { get; init; } = 22;
}

internal sealed class CutoutViewDefinition
{
    public List<CutoutPartDefinition> Parts { get; init; } = [];
}

internal sealed class CutoutPartDefinition
{
    public string Name { get; init; } = "";
    public string Texture { get; init; } = "";
    public string Joint { get; init; } = "root";
    public int ZIndex { get; init; }
    public int? ActiveZIndex { get; init; }
    public int? OutwardZIndex { get; init; }
    public string? Slot { get; init; }
    public string? Expression { get; init; }
    public double Opacity { get; init; } = 1;
    public double? ClipX { get; init; }
    public double? ClipY { get; init; }
    public double? ClipWidth { get; init; }
    public double? ClipHeight { get; init; }
    public string? VisibilityRule { get; init; }
}
