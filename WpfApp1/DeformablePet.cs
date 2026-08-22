using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace WpfApp1;

internal sealed class DeformablePet : Viewport3D
{
    private sealed class Spring(double stiffness, double damping)
    {
        private double _velocity;
        public double Value { get; private set; }

        public void Step(double target, double deltaSeconds)
        {
            _velocity += (target - Value) * stiffness * deltaSeconds;
            _velocity *= Math.Exp(-damping * deltaSeconds);
            Value += _velocity * deltaSeconds;
        }
    }

    private readonly Dictionary<string, BitmapImage> _textures = [];
    private readonly MeshGeometry3D _mesh = new();
    private readonly GeometryModel3D _geometry = new();
    private readonly Spring _lean = new(74, 11);
    private readonly Spring _squash = new(90, 13);
    private readonly Spring _wave = new(105, 10);
    private readonly Spring _tail = new(50, 7);
    private readonly Spring _step = new(110, 13);
    private readonly Spring _typing = new(100, 12);
    private PetModelDefinition? _definition;
    private PetViewDefinition? _view;
    private string _currentView = "front";
    private double _time;
    private double _bounce;
    private double _surprise;

    public DeformablePet()
    {
        ClipToBounds = false;
        IsHitTestVisible = false;

        Camera = new OrthographicCamera
        {
            Position = new Point3D(0, 0, 4),
            LookDirection = new Vector3D(0, 0, -1),
            UpDirection = new Vector3D(0, 1, 0),
            Width = 1.25,
            NearPlaneDistance = 0.1,
            FarPlaneDistance = 10
        };

        _geometry.Geometry = _mesh;
        var model = new ModelVisual3D { Content = _geometry };
        Children.Add(model);
    }

    public void LoadModel(string modelPath)
    {
        _definition = PetModelDefinition.Load(modelPath);
        var modelDirectory = Path.GetDirectoryName(modelPath)!;
        foreach (var (name, view) in _definition.Views)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(Path.Combine(modelDirectory, view.Texture), UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            _textures[name] = image;
        }

        SetView("front");
    }

    public void SetView(string name)
    {
        if (_definition is null || !_definition.Views.TryGetValue(name, out var view) || !_textures.TryGetValue(name, out var texture))
            return;
        if (_currentView == name && _view is not null)
            return;

        _currentView = name;
        _view = view;
        var brush = new ImageBrush(texture)
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None
        };
        _geometry.Material = new EmissiveMaterial(brush);
        _geometry.BackMaterial = _geometry.Material;
        BuildTopology();
        UpdateMesh();
    }

    public void UpdatePose(PetPose target, double deltaSeconds)
    {
        if (_definition is null || _view is null)
            return;

        deltaSeconds = Math.Clamp(deltaSeconds, 0.001, 0.1);
        _time += deltaSeconds;
        _bounce = target.Bounce;
        _surprise = target.Surprise;
        _lean.Step(target.Lean, deltaSeconds);
        _squash.Step(target.Squash, deltaSeconds);
        _wave.Step(target.Wave, deltaSeconds);
        _tail.Step(target.Tail, deltaSeconds);
        _step.Step(target.Step, deltaSeconds);
        _typing.Step(target.Type, deltaSeconds);
        UpdateMesh();
    }

    private void BuildTopology()
    {
        var columns = _definition!.GridColumns;
        var rows = _definition.GridRows;
        var textureCoordinates = new PointCollection((columns + 1) * (rows + 1));
        var indices = new Int32Collection(columns * rows * 6);

        for (var row = 0; row <= rows; row++)
        for (var column = 0; column <= columns; column++)
            textureCoordinates.Add(new System.Windows.Point(column / (double)columns, row / (double)rows));

        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
        {
            var topLeft = row * (columns + 1) + column;
            var topRight = topLeft + 1;
            var bottomLeft = topLeft + columns + 1;
            var bottomRight = bottomLeft + 1;
            indices.Add(topLeft);
            indices.Add(bottomLeft);
            indices.Add(topRight);
            indices.Add(topRight);
            indices.Add(bottomLeft);
            indices.Add(bottomRight);
        }

        _mesh.TextureCoordinates = textureCoordinates;
        _mesh.TriangleIndices = indices;
    }

    private void UpdateMesh()
    {
        var definition = _definition!;
        var view = _view!;
        var columns = definition.GridColumns;
        var rows = definition.GridRows;
        var height = definition.ModelHeight;
        var width = height * view.PixelWidth / view.PixelHeight;
        var points = new Point3DCollection((columns + 1) * (rows + 1));

        for (var row = 0; row <= rows; row++)
        for (var column = 0; column <= columns; column++)
        {
            var u = column / (double)columns;
            var v = row / (double)rows;
            var x = (u - 0.5) * width;
            var y = (0.5 - v) * height;

            var vertical = 1 - v;
            var squash = _squash.Value;
            x *= 1 + squash * 0.055;
            y *= 1 - squash * 0.045;
            x += _lean.Value * (vertical - 0.12) * 0.16;
            y += _bounce * 0.055;

            if (_currentView == "front")
                ApplyFrontDeformers(ref x, ref y, u, v, width, height);

            points.Add(new Point3D(x, y, 0));
        }

        _mesh.Positions = points;
    }

    private void ApplyFrontDeformers(ref double x, ref double y, double u, double v, double width, double height)
    {
        var regions = _definition!.Regions;

        if (regions.TryGetValue("leftArm", out var leftArm))
        {
            var weight = RegionWeight(leftArm, u, v);
            var wavePulse = _wave.Value * (0.72 + Math.Sin(_time * 8) * 0.28);
            x -= weight * wavePulse * width * 0.055;
            y += weight * wavePulse * height * 0.13;
            x += weight * _typing.Value * width * 0.065;
            y += weight * _typing.Value * Math.Sin(_time * 15) * height * 0.018;
        }

        if (regions.TryGetValue("rightArm", out var rightArm))
        {
            var weight = RegionWeight(rightArm, u, v);
            x -= weight * _typing.Value * width * 0.06;
            y -= weight * _typing.Value * Math.Sin(_time * 15) * height * 0.018;
        }

        if (regions.TryGetValue("tail", out var tail))
        {
            var weight = RegionWeight(tail, u, v);
            x += weight * _tail.Value * Math.Sin(_time * 5.2 + v * 4) * width * 0.055;
            y += weight * _tail.Value * Math.Cos(_time * 4.3 + u * 3) * height * 0.025;
        }

        if (regions.TryGetValue("leftFoot", out var leftFoot))
        {
            var weight = RegionWeight(leftFoot, u, v);
            x += weight * _step.Value * width * 0.065;
            y += weight * Math.Min(0, _step.Value) * height * 0.025;
        }

        if (regions.TryGetValue("rightFoot", out var rightFoot))
        {
            var weight = RegionWeight(rightFoot, u, v);
            x -= weight * _step.Value * width * 0.065;
            y -= weight * Math.Max(0, _step.Value) * height * 0.025;
        }

        if (regions.TryGetValue("hair", out var hair))
        {
            var weight = RegionWeight(hair, u, v);
            x -= weight * _lean.Value * width * 0.035 * v;
            y -= weight * _surprise * height * 0.025;
        }

        if (_surprise > 0)
        {
            x *= 1 + _surprise * 0.025;
            y *= 1 + _surprise * 0.018;
        }
    }

    private static double RegionWeight(PetRegionDefinition region, double u, double v)
    {
        var dx = (u - region.CenterU) / Math.Max(region.RadiusU, 0.001);
        var dy = (v - region.CenterV) / Math.Max(region.RadiusV, 0.001);
        var distance = Math.Sqrt(dx * dx + dy * dy);
        var linear = Math.Clamp(1 - distance, 0, 1);
        return linear * linear * (3 - 2 * linear);
    }
}
