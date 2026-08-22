using System.IO;
using System.Text.Json;

namespace WpfApp1;

internal sealed class PetModelDefinition
{
    public int FormatVersion { get; init; } = 1;
    public int GridColumns { get; init; } = 14;
    public int GridRows { get; init; } = 18;
    public double ModelHeight { get; init; } = 1.36;
    public Dictionary<string, PetViewDefinition> Views { get; init; } = [];
    public Dictionary<string, PetRegionDefinition> Regions { get; init; } = [];

    public static PetModelDefinition Load(string path)
    {
        var json = File.ReadAllText(path);
        var model = JsonSerializer.Deserialize<PetModelDefinition>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidDataException("Pet model file is empty.");

        if (model.FormatVersion != 1)
            throw new InvalidDataException($"Unsupported pet model format version: {model.FormatVersion}");
        if (model.GridColumns < 2 || model.GridRows < 2)
            throw new InvalidDataException("Pet model grid must contain at least 2 x 2 cells.");
        if (!model.Views.ContainsKey("front"))
            throw new InvalidDataException("Pet model requires a front view.");
        return model;
    }
}

internal sealed class PetViewDefinition
{
    public string Texture { get; init; } = "";
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }
}

internal sealed class PetRegionDefinition
{
    public double CenterU { get; init; }
    public double CenterV { get; init; }
    public double RadiusU { get; init; } = 0.1;
    public double RadiusV { get; init; } = 0.1;
}

internal readonly record struct PetPose(
    double Lean = 0,
    double Squash = 0,
    double Bounce = 0,
    double Crouch = 0,
    double Jump = 0,
    double Walk = 0,
    double MoveX = 0,
    double MoveY = 0,
    double VelocityX = 0,
    double VelocityY = 0,
    double AccelerationX = 0,
    double AccelerationY = 0,
    double Grab = 0,
    double Wave = 0,
    double Tail = 0,
    double Step = 0,
    double Type = 0,
    double Surprise = 0,
    string? Expression = null);
