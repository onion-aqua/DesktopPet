using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfImage = System.Windows.Controls.Image;
using WpfEllipse = System.Windows.Shapes.Ellipse;

namespace WpfApp1;

/// <summary>Renders painted cutout parts through joints; source pixels are never mesh-warped.</summary>
internal sealed class CutoutPet : Viewbox
{
    private sealed class JointState(string name, CutoutJointDefinition definition)
    {
        public string Name { get; } = name;
        public CutoutJointDefinition Definition { get; } = definition;
        public JointPose Current { get; set; } = JointPose.Identity;
        public JointPose Target { get; set; } = JointPose.Identity;
        public Matrix World { get; set; } = Matrix.Identity;
        public double AngleVelocity, XVelocity, YVelocity, ScaleXVelocity, ScaleYVelocity;
    }

    private readonly record struct JointPose(double Angle, double X, double Y, double ScaleX, double ScaleY)
    {
        public static JointPose Identity => new(0, 0, 0, 1, 1);
    }

    private sealed record PartVisual(CutoutPartDefinition Part, WpfImage Image);
    private readonly record struct ExpressionStyle(
        string BaseSlot = "neutral",
        double EyeScaleY = 1,
        double EyeScaleDifference = 0,
        double EyeY = 0,
        double IrisX = 0,
        double IrisY = 0,
        double IrisDivergence = 0,
        double IrisScale = 1,
        double BrowLeftAngle = 0,
        double BrowRightAngle = 0,
        double BrowLeftY = 0,
        double BrowRightY = 0,
        double MouthScaleX = 1,
        double MouthScaleY = 1,
        double MouthAngle = 0,
        double MouthX = 0,
        double MouthY = 0);

    private static readonly Dictionary<string, ExpressionStyle> ExpressionStyles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["neutral"] = new("neutral"),
        ["joy"] = new("typing", .72, 0, 1, 0, 0, 0, 1.05, 0, 0, -3, -3, 1.45, 1.15, 0, -1, -2),
        ["trust"] = new("neutral", .86, 0, 1, 0, 0, 0, 1, 0, 0, 1, 1, 1.12, .9),
        ["fear"] = new("surprised", 1.12, 0, -1, 0, 0, 0, .78, -13, 13, -5, -5, .82, 1.08),
        ["surprise"] = new("surprised", 1.08, 0, -1, 0, 0, 0, .95, 0, 0, -5, -5, .88, 1),
        ["sadness"] = new("neutral", .78, 0, 3, 0, 2, 0, .95, -17, 17, -2, -2, .82, -.9, 0, 0, 1),
        ["disgust"] = new("typing", .62, .05, 2, -2, 0, 0, 1, 10, -4, 1, 0, 1, .42, 0, 0, -5),
        ["anger"] = new("typing", .7, 0, 2, 0, 0, 0, .82, 28, -28, 4, 4, 1.18, .68, 0, 0, -2),
        ["anticipation"] = new("neutral", .96, 0, 0, 2, 0, 0, 1.05, -3, 3, -2, -2, 1.12, .95),
        ["drunk"] = new("typing", .62, .13, 3, -1, 2, 3, .92, -5, 7, 2, -1, 1.2, .88, 0, 0, -1),
        ["wounded"] = new("neutral", .5, .18, 3, 0, 1, 0, .9, 16, -13, 2, 1, .88, -.8),
        ["blushing"] = new("neutral", .76, .04, 3, 3, 2, 0, 1, -5, 7, 1, 0, 1.05, .82, 0),
        ["unconscious"] = new("blink", 1, 0, 1, 0, 0, 0, 1, 0, 0, 2, 2, .78, .8, 0, 0, 2),
        ["thinking"] = new("neutral", .9, .04, 0, 3, -3, 0, 1, -7, 4, -3, 0, .84, .8, 0, 0, 0),
        ["eye-roll"] = new("neutral", .86, 0, 0, 0, -7, 0, .95, 0, 0, -5, -5, .88, .75),
        ["concentrating"] = new("neutral", .68, 0, 1, 0, 0, 0, .96, 12, -12, 1, 1, .9, .72),
        ["suspicious"] = new("neutral", .6, .08, 1, 4, 0, 0, .96, -8, -2, -4, 1, .9, -.76, 0, 0, 0),
        ["smug"] = new("neutral", .66, .05, 2, -2, 0, 0, 1, -5, 3, -3, 1, 1.12, .86, 0, 0, -1),
        ["confused"] = new("surprised", .96, .06, 0, 0, 0, 3, 1, -9, 7, -3, 1, .62, .72, 0, 0, -1),
        ["stealthy"] = new("neutral", .45, 0, 2, 3, 0, 0, .9, 10, -10, 1, 1, .78, .65),
        ["dying"] = new("neutral", .34, .08, 4, 0, 3, 2, .68, -12, 12, 2, 2, .7, .8, 0, 0, 2)
    };
    private readonly Canvas _canvas = new();
    private readonly Canvas _blushEffects = new() { Width = 338, Height = 445, IsHitTestVisible = false };
    private readonly Canvas _tearEffects = new() { Width = 338, Height = 445, IsHitTestVisible = false };
    private readonly Dictionary<string, JointState> _joints = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PartVisual> _parts = [];
    private CutoutRigDefinition? _definition;
    private string? _modelDirectory;
    private string _currentView = "";
    private string _expression = "neutral";
    private string _emotion = "neutral";
    private bool _blink;
    private double _time;
    private double _motionVelocityX, _motionVelocityY, _motionAccelerationX, _motionAccelerationY;

    public CutoutPet()
    {
        Stretch = Stretch.Uniform;
        IsHitTestVisible = false;
        Child = _canvas;
        AddFaceEffect(_blushEffects, 91, 177, 31, 12, System.Windows.Media.Color.FromArgb(105, 255, 105, 125));
        AddFaceEffect(_blushEffects, 192, 177, 31, 12, System.Windows.Media.Color.FromArgb(105, 255, 105, 125));
        AddFaceEffect(_tearEffects, 128, 172, 5, 15, System.Windows.Media.Color.FromArgb(190, 105, 205, 255));
        AddFaceEffect(_tearEffects, 174, 172, 5, 15, System.Windows.Media.Color.FromArgb(190, 105, 205, 255));
    }

    public void LoadModel(string modelPath)
    {
        _definition = CutoutRigDefinition.Load(modelPath);
        _modelDirectory = Path.GetDirectoryName(modelPath)!;
        _canvas.Width = _definition.CanvasWidth;
        _canvas.Height = _definition.CanvasHeight;
        _joints.Clear();
        foreach (var (name, joint) in _definition.Joints) _joints.Add(name, new JointState(name, joint));
        ValidateHierarchy();
        SetView("front");
    }

    public void SetView(string name)
    {
        if (_definition is null || _modelDirectory is null || _currentView == name || !_definition.Views.TryGetValue(name, out var view)) return;
        _currentView = name;
        _canvas.Children.Clear();
        _parts.Clear();
        foreach (var part in view.Parts.OrderBy(value => value.ZIndex))
        {
            if (!_joints.ContainsKey(part.Joint)) throw new InvalidDataException($"Part '{part.Name}' references missing joint '{part.Joint}'.");
            var image = new WpfImage
            {
                Width = _definition.CanvasWidth,
                Height = _definition.CanvasHeight,
                Stretch = Stretch.Fill,
                Source = LoadBitmap(Path.Combine(_modelDirectory, part.Texture)),
                Opacity = part.Opacity,
                IsHitTestVisible = false,
                RenderTransformOrigin = new System.Windows.Point(0, 0)
            };
            if (part.ClipWidth is { } clipWidth && part.ClipHeight is { } clipHeight)
                image.Clip = new RectangleGeometry(new Rect(part.ClipX ?? 0, part.ClipY ?? 0, clipWidth, clipHeight));
            Canvas.SetZIndex(image, part.ZIndex);
            _canvas.Children.Add(image);
            _parts.Add(new PartVisual(part, image));
        }
        if (name.Equals("front", StringComparison.OrdinalIgnoreCase))
        {
            Canvas.SetZIndex(_blushEffects, 135);
            Canvas.SetZIndex(_tearEffects, 225);
            _canvas.Children.Add(_blushEffects);
            _canvas.Children.Add(_tearEffects);
        }
        UpdateVisuals();
    }

    public void UpdatePose(PetPose pose, double deltaSeconds)
    {
        if (_definition is null) return;
        pose = pose with
        {
            VelocityX = _motionVelocityX,
            VelocityY = _motionVelocityY,
            AccelerationX = _motionAccelerationX,
            AccelerationY = _motionAccelerationY
        };
#if DEBUG
        pose = Environment.GetEnvironmentVariable("DESKTOP_PET_QA_PHYSICS")?.ToLowerInvariant() switch
        {
            "right" => pose with { VelocityX = 1, AccelerationX = 1 },
            "left" => pose with { VelocityX = -1, AccelerationX = -1 },
            "down" => pose with { VelocityY = 1, AccelerationY = 1 },
            "up" => pose with { VelocityY = -1, AccelerationY = -1 },
            _ => pose
        };
#endif
        var dt = Math.Clamp(deltaSeconds, .001, .05);
        _time += dt;
        foreach (var joint in _joints.Values) joint.Target = JointPose.Identity;
        var travelLean = pose.Walk * pose.MoveX * 0.42;
        var strideLift = pose.Walk * Math.Abs(pose.Step);
        var heldSwing = pose.Grab * Math.Sin(_time * 4.4);
        var heldLegSwing = pose.Grab * Math.Sin(_time * 5.2 + .65);
        var lateralInertia = pose.VelocityX * .82 + pose.AccelerationX * 1.75;
        var verticalInertia = pose.VelocityY * .62 + pose.AccelerationY * 1.5;
        var hairFlow = Math.Sin(_time * 2.7);
        var ahogeFlow = Math.Sin(_time * 3.6 + .4);
        var earFlow = Math.Sin(_time * 3.15);
        var walkEarBob = pose.Walk * pose.Step * .9;
        var wavePulse = pose.Wave * Math.Sin(_time * 8);
        var waveLift = pose.Wave * Math.Abs(Math.Sin(_time * 8));
        SetTarget("root", (pose.Lean + travelLean) * 5.5 + heldSwing * 1.2,
            x: pose.Grab * pose.MoveX * 1.8, y: -pose.Bounce * 12 - strideLift * 2.2 + pose.Crouch * 4,
            scaleX: 1 + pose.Squash * .018 + strideLift * .006 + pose.Crouch * .032,
            scaleY: 1 - pose.Squash * .024 - strideLift * .008 - pose.Crouch * .05);
        SetTarget("body", pose.Lean * 2.2 + pose.Walk * pose.MoveX * 1.4 - pose.Grab * pose.MoveX * 2.2
            + wavePulse * .85,
            y: -strideLift * 1.2 + pose.Grab * 10 + pose.Crouch * 2 - pose.Jump * 1.2 - waveLift * .65);
        SetTarget("head", -pose.Lean * 1.8 - pose.Walk * pose.MoveX * 1.1 + pose.Type * Math.Sin(_time * 8) * .8
            - wavePulse * 1.1,
            x: -pose.Grab * pose.MoveX * 1.4, y: -strideLift * 1.5 - pose.Grab * 10 - waveLift * .45,
            scaleX: 1 + pose.Surprise * .025, scaleY: 1 + pose.Surprise * .025);
        var wave = pose.Wave * (110 + Math.Sin(_time * 8) * 10);
        var armSwing = pose.Walk * pose.Step * 18;
        var typeLeft = Math.Sin(_time * 16);
        var typeRight = Math.Sin(_time * 16 + 2.1);
        SetTarget("arm-left", wave + pose.Type * (-19 + typeLeft * 6) + armSwing
            + pose.Grab * (7 + heldSwing * 2.5) + pose.Jump * 9,
            y: pose.Type * (1.3 + typeLeft * 1.8) + pose.Grab * 5 - pose.Jump * 2);
        SetTarget("arm-right", pose.Type * (19 - typeRight * 6) - armSwing
            - pose.Grab * (7 + heldSwing * 2.5) - pose.Jump * 9,
            y: pose.Type * (1.3 - typeRight * 1.8) + pose.Grab * 5 - pose.Jump * 2);
        SetTarget("tail", pose.Tail * Math.Sin(_time * 4.8 - pose.MoveX * .7) * 13
            - pose.Walk * pose.MoveX * 3.5 - pose.Grab * pose.MoveX * 7 - lateralInertia * 6.5
            - verticalInertia * 1.5 - wavePulse * 2.4);
        SetTarget("tail-side", pose.Tail * Math.Sin(_time * 4.2) * 7 - lateralInertia * 9 - verticalInertia * 2);
        SetTarget("tail-back", pose.Tail * Math.Sin(_time * 4.4) * 8 - lateralInertia * 8 - verticalInertia * 1.8);
        SetTarget("whale-ear-left", -lateralInertia * 6.2 + pose.Walk * pose.Step * 2.2
            + verticalInertia * 2.6 + earFlow * 1.15 + wavePulse * 2.1,
            x: -lateralInertia * .8, y: walkEarBob + Math.Abs(verticalInertia) * .7 + pose.Jump * 1.1
                - pose.Crouch * .35 + waveLift * .55);
        SetTarget("whale-ear-right", -lateralInertia * 6.2 + pose.Walk * pose.Step * 2.2
            + verticalInertia * 2.6 - earFlow * 1.15 - wavePulse * 1.65,
            x: -lateralInertia * .8, y: walkEarBob + Math.Abs(verticalInertia) * .7 + pose.Jump * 1.1
                - pose.Crouch * .35 + waveLift * .55);
        SetTarget("ear-screen-left", -lateralInertia * 4.2 + verticalInertia * 1.8 + earFlow * .75
            + wavePulse * 1.2,
            x: -lateralInertia * .35, y: walkEarBob + Math.Abs(verticalInertia) * .35 + pose.Jump * .65 + waveLift * .3);
        SetTarget("ear-screen-right", -lateralInertia * 4.2 + verticalInertia * 1.8 - earFlow * .75
            - wavePulse * .95,
            x: -lateralInertia * .35, y: walkEarBob + Math.Abs(verticalInertia) * .35 + pose.Jump * .65 + waveLift * .3);
        SetTarget("ear-side", pose.Walk * pose.Step * .65 - lateralInertia * 1.2,
            y: walkEarBob * 1.15 + Math.Abs(verticalInertia) * .25);
        SetTarget("ear-back-left", pose.Walk * pose.Step * .55 - lateralInertia,
            y: walkEarBob + Math.Abs(verticalInertia) * .25);
        SetTarget("ear-back-right", -pose.Walk * pose.Step * .55 - lateralInertia,
            y: walkEarBob + Math.Abs(verticalInertia) * .25);
        SetTarget("hair-front", -lateralInertia * 2.7 - verticalInertia * .75
            - pose.MoveX * pose.Walk * 1.1 + hairFlow * .55 - wavePulse * 1.45,
            x: -lateralInertia * .45,
            y: Math.Abs(verticalInertia) * .45 + strideLift * .35 + pose.Jump * 1.45
                - pose.Crouch * .45 + waveLift * .65);
        SetTarget("ahoge", -lateralInertia * 10.5 - verticalInertia * 2.8
            - pose.MoveX * pose.Walk * 2.8 + ahogeFlow * 2.2 - wavePulse * 4.1,
            x: -lateralInertia * 1.05,
            y: Math.Abs(verticalInertia) * .85 + strideLift * .65 + pose.Jump * 2.4
                - pose.Crouch * .7 + waveLift * 1.05);
        SetTarget("hair-side", -lateralInertia * 3.4 - verticalInertia * .8
            - pose.MoveX * pose.Walk * 1.5 - pose.Grab * pose.MoveX * 2.2 + hairFlow * .8,
            x: -lateralInertia * .35,
            y: Math.Abs(verticalInertia) * .45 + strideLift * .35 + pose.Grab * (1 + heldSwing * .35)
                + pose.Jump * .8 - pose.Crouch * .25);
        SetTarget("skirt", pose.Walk * pose.Step * 1.5 - lateralInertia * 3.6 - wavePulse * .85,
            x: -lateralInertia * 1.1,
            y: strideLift * .8 + Math.Abs(verticalInertia) * 1.2 + waveLift * .55);
        SetTarget("skirt-side", pose.Walk * pose.Step * 2.2 - lateralInertia * 4.4,
            x: -lateralInertia * 1.4, y: strideLift + Math.Abs(verticalInertia) * 1.3);
        SetTarget("skirt-back", pose.Walk * pose.Step * 1.8 - lateralInertia * 3.8,
            x: -lateralInertia * 1.2, y: strideLift * .9 + Math.Abs(verticalInertia) * 1.2);
        SetTarget("foot-left", pose.Step * 20 + pose.Crouch * 8 + pose.Jump * 22
            + pose.Grab * (12 + heldLegSwing * 7 - pose.MoveX * 3),
            x: pose.Walk * Math.Max(0, pose.Step) * 3.2 + pose.Grab * (-3.5 + heldLegSwing * 1.4 - pose.MoveX * 1.8),
            y: -pose.Walk * Math.Max(0, pose.Step) * 6 + pose.Crouch * 3 - pose.Jump * 6
                + pose.Grab * (10 + heldLegSwing * 3));
        SetTarget("foot-right", -pose.Step * 20 - pose.Crouch * 5 - pose.Jump * 11
            - pose.Grab * (12 - heldLegSwing * 7 + pose.MoveX * 3),
            x: -pose.Walk * Math.Max(0, -pose.Step) * 3.2 + pose.Grab * (3.5 + heldLegSwing * 1.4 - pose.MoveX * 1.8),
            y: -pose.Walk * Math.Max(0, -pose.Step) * 6 + pose.Crouch * 2 - pose.Jump * 2.5
                + pose.Grab * (10 - heldLegSwing * 3));
        SetTarget("side-leg-far", pose.Walk * pose.Step * 18,
            x: pose.Walk * Math.Max(0, pose.Step) * 2.4, y: -pose.Walk * Math.Max(0, pose.Step) * 4.5);
        SetTarget("side-leg-near", -pose.Walk * pose.Step * 20,
            x: -pose.Walk * Math.Max(0, -pose.Step) * 2.8, y: -pose.Walk * Math.Max(0, -pose.Step) * 5.5);
        SetTarget("held-leg-far", pose.Grab * (5 + heldLegSwing * 4 + pose.MoveX * 2),
            x: -pose.Grab * pose.MoveX * 1.2, y: pose.Grab * heldLegSwing * 1.2);
        SetTarget("held-leg-near", pose.Grab * (-5 - heldLegSwing * 5 + pose.MoveX * 2.5),
            x: -pose.Grab * pose.MoveX * 1.5, y: -pose.Grab * heldLegSwing * 1.5);
        SetTarget("hair-back", -pose.MoveX * pose.Walk * 2.7 - pose.Step * pose.Walk * 1.35
            - pose.Grab * pose.MoveX * 3.6 - lateralInertia * 4.2 - verticalInertia * .85
            + hairFlow * .9 - wavePulse * 2.35,
            x: -lateralInertia * .8,
            y: strideLift * .9 + pose.Grab * 4.5 + Math.Abs(verticalInertia) * 1.15
                + pose.Jump * 2.3 - pose.Crouch * .65 + waveLift * .9);
        _emotion = string.IsNullOrWhiteSpace(pose.Expression) ? "neutral" : pose.Expression;
        var style = GetExpressionStyle();
        _expression = _blink ? "blink" : style.BaseSlot;
        foreach (var joint in _joints.Values) StepJoint(joint, dt);
        UpdateVisuals();
    }

    public void SetBlink(bool blink)
    {
        _blink = blink;
        if (blink) _expression = "blink";
        else if (_expression == "blink") _expression = "neutral";
        UpdateVisuals();
    }

    public void SetMotionPhysics(double velocityX, double velocityY, double accelerationX, double accelerationY)
    {
        _motionVelocityX = velocityX;
        _motionVelocityY = velocityY;
        _motionAccelerationX = accelerationX;
        _motionAccelerationY = accelerationY;
    }

#if DEBUG
    public string DebugExpressionState => $"{_emotion}/{_expression}/blink={_blink}; " +
        string.Join(",", _parts.Where(item => item.Part.Slot?.Equals("eyes", StringComparison.OrdinalIgnoreCase) == true)
            .Select(item => $"{item.Part.Name}:{item.Image.Visibility}"));
#endif

    private void SetTarget(string name, double angle = 0, double x = 0, double y = 0, double scaleX = 1, double scaleY = 1)
    {
        if (!_joints.TryGetValue(name, out var joint)) return;
        joint.Target = new JointPose(Math.Clamp(angle, joint.Definition.MinAngle, joint.Definition.MaxAngle), x, y, scaleX, scaleY);
    }

    private static void StepJoint(JointState joint, double dt)
    {
        var c = joint.Current;
        var t = joint.Target;
        var s = joint.Definition.Stiffness;
        var d = joint.Definition.Damping;
        joint.Current = new JointPose(
            Spring(c.Angle, t.Angle, ref joint.AngleVelocity, s, d, dt),
            Spring(c.X, t.X, ref joint.XVelocity, s, d, dt),
            Spring(c.Y, t.Y, ref joint.YVelocity, s, d, dt),
            Spring(c.ScaleX, t.ScaleX, ref joint.ScaleXVelocity, s, d, dt),
            Spring(c.ScaleY, t.ScaleY, ref joint.ScaleYVelocity, s, d, dt));
    }

    private void UpdateVisuals()
    {
        var unresolved = new HashSet<string>(_joints.Keys, StringComparer.OrdinalIgnoreCase);
        while (unresolved.Count > 0)
        {
            var progressed = false;
            foreach (var name in unresolved.ToArray())
            {
                var joint = _joints[name];
                var parentName = joint.Definition.Parent;
                if (parentName is not null && unresolved.Contains(parentName)) continue;
                var pose = joint.Current;
                var matrix = Matrix.Identity;
                matrix.ScaleAt(pose.ScaleX, pose.ScaleY, joint.Definition.PivotX, joint.Definition.PivotY);
                matrix.RotateAt(pose.Angle, joint.Definition.PivotX, joint.Definition.PivotY);
                matrix.Translate(pose.X, pose.Y);
                if (parentName is not null) matrix.Append(_joints[parentName].World);
                joint.World = matrix;
                unresolved.Remove(name);
                progressed = true;
            }
            if (!progressed) throw new InvalidDataException("Cutout rig contains a cyclic joint hierarchy.");
        }
        foreach (var visual in _parts)
        {
            var joint = _joints[visual.Part.Joint];
            visual.Image.RenderTransform = new MatrixTransform(GetExpressionMatrix(visual.Part.Name, joint.World));
            Canvas.SetZIndex(visual.Image, GetDynamicZIndex(visual.Part, joint.Current.Angle));
            var expressionVisible = IsExpressionPartVisible(visual.Part);
            var ruleVisible = visual.Part.VisibilityRule switch
            {
                "unless-left-inward" => !IsArmReachingInward("arm-left", _joints["arm-left"].Current.Angle),
                "unless-right-inward" => !IsArmReachingInward("arm-right", _joints["arm-right"].Current.Angle),
                _ => true
            };
            visual.Image.Visibility = expressionVisible && ruleVisible ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_joints.TryGetValue("head", out var head))
        {
            _blushEffects.RenderTransform = new MatrixTransform(head.World);
            _tearEffects.RenderTransform = new MatrixTransform(head.World);
        }
        _blushEffects.Visibility = _emotion is "blushing" or "drunk" ? Visibility.Visible : Visibility.Collapsed;
        _tearEffects.Visibility = _emotion is "sadness" or "wounded" ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool IsExpressionPartVisible(CutoutPartDefinition part)
    {
        if (part.Slot?.Equals("eyes", StringComparison.OrdinalIgnoreCase) == true)
            return _expression.Equals("blink", StringComparison.OrdinalIgnoreCase)
                ? part.Expression?.Equals("blink", StringComparison.OrdinalIgnoreCase) == true
                : part.Expression is null;

        if (part.Slot?.Equals("mouth", StringComparison.OrdinalIgnoreCase) == true)
        {
            var hasRequestedMouth = _parts.Any(item => item.Part.Slot?.Equals("mouth", StringComparison.OrdinalIgnoreCase) == true &&
                item.Part.Expression?.Equals(_expression, StringComparison.OrdinalIgnoreCase) == true);
            return hasRequestedMouth
                ? part.Expression?.Equals(_expression, StringComparison.OrdinalIgnoreCase) == true
                : part.Expression is null;
        }

        return part.Expression is null || part.Expression.Equals(_expression, StringComparison.OrdinalIgnoreCase);
    }

    private ExpressionStyle GetExpressionStyle() =>
        ExpressionStyles.TryGetValue(_emotion, out var style) ? style : ExpressionStyles["neutral"];

    private Matrix GetExpressionMatrix(string partName, Matrix world)
    {
        var style = GetExpressionStyle();
        var local = Matrix.Identity;
        var screenLeft = partName.EndsWith("-r", StringComparison.OrdinalIgnoreCase);
        if (partName.StartsWith("eyewhite-", StringComparison.OrdinalIgnoreCase) ||
            partName.StartsWith("eyelash-", StringComparison.OrdinalIgnoreCase) ||
            partName.StartsWith("irides-", StringComparison.OrdinalIgnoreCase))
        {
            var centerX = screenLeft ? 119 : 188;
            var scaleY = Math.Max(.2, style.EyeScaleY + (screenLeft ? style.EyeScaleDifference : -style.EyeScaleDifference));
            local.ScaleAt(1, scaleY, centerX, 160);
            local.Translate(0, style.EyeY);
            if (partName.StartsWith("irides-", StringComparison.OrdinalIgnoreCase))
            {
                local.ScaleAt(style.IrisScale, style.IrisScale, centerX, 164);
                local.Translate(style.IrisX + (screenLeft ? style.IrisDivergence : -style.IrisDivergence), style.IrisY);
            }
        }
        else if (partName.StartsWith("eyebrow-", StringComparison.OrdinalIgnoreCase))
        {
            var centerX = screenLeft ? 123 : 182;
            local.RotateAt(screenLeft ? style.BrowLeftAngle : style.BrowRightAngle, centerX, 130);
            local.Translate(0, screenLeft ? style.BrowLeftY : style.BrowRightY);
        }
        else if (partName.StartsWith("mouth", StringComparison.OrdinalIgnoreCase))
        {
            var isNeutralMouth = partName.Equals("mouth", StringComparison.OrdinalIgnoreCase);
            var centerX = isNeutralMouth ? 153 : 169;
            var centerY = isNeutralMouth ? 188 : 198;
            local.ScaleAt(style.MouthScaleX, style.MouthScaleY, centerX, centerY);
            local.RotateAt(style.MouthAngle, centerX, centerY);
            // The two authored variant bitmaps were exported 16 px to the right
            // of the actual face centre. Normalize them before expression offsets.
            local.Translate((isNeutralMouth ? 0 : -16) + style.MouthX, style.MouthY);
        }
        local.Append(world);
        return local;
    }

    private static void AddFaceEffect(Canvas canvas, double left, double top, double width, double height, System.Windows.Media.Color color)
    {
        var ellipse = new WpfEllipse { Width = width, Height = height, Fill = new SolidColorBrush(color), IsHitTestVisible = false };
        Canvas.SetLeft(ellipse, left);
        Canvas.SetTop(ellipse, top);
        canvas.Children.Add(ellipse);
    }

    private static int GetDynamicZIndex(CutoutPartDefinition part, double angle)
    {
        if (IsArmReachingInward(part.Joint, angle) && part.ActiveZIndex is { } activeZ) return activeZ;
        if (IsArmReachingOutward(part.Joint, angle) && part.OutwardZIndex is { } outwardZ) return outwardZ;
        return part.ZIndex;
    }

    private static bool IsArmReachingInward(string jointName, double angle) =>
        jointName.Equals("arm-left", StringComparison.OrdinalIgnoreCase) ? angle < -8 :
        jointName.Equals("arm-right", StringComparison.OrdinalIgnoreCase) && angle > 8;

    private static bool IsArmReachingOutward(string jointName, double angle) =>
        jointName.Equals("arm-left", StringComparison.OrdinalIgnoreCase) ? angle > 8 :
        jointName.Equals("arm-right", StringComparison.OrdinalIgnoreCase) && angle < -8;

    private void ValidateHierarchy()
    {
        foreach (var joint in _joints.Values)
            if (joint.Definition.Parent is { } parent && !_joints.ContainsKey(parent))
                throw new InvalidDataException($"Joint '{joint.Name}' references missing parent '{parent}'.");
        UpdateVisuals();
    }

    private static double Spring(double value, double target, ref double velocity, double stiffness, double damping, double dt)
    {
        velocity += ((target - value) * stiffness - velocity * damping) * dt;
        return value + velocity * dt;
    }

    private static BitmapImage LoadBitmap(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(path, UriKind.Absolute);
        image.EndInit();
        image.Freeze();
        return image;
    }
}
