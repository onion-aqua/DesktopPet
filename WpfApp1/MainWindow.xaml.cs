using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using WpfPoint = System.Windows.Point;
using WpfVector = System.Windows.Vector;

namespace WpfApp1;

public partial class MainWindow : Window
{
    private enum PetState { Idle, Walk, Climb, Held, Type, Eat, Sleep, Wave, Happy, Surprised, Emotion }
    private enum MovementView { Front, Side, Back }

    private readonly DispatcherTimer _animationTimer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly DispatcherTimer _behaviorTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _bubbleTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };
    private readonly List<Rect> _windowRects = [];
    private readonly FileSystemWatcher _desktopWatcher;
    private readonly Forms.NotifyIcon _trayIcon;
    private readonly NativeMethods.LowLevelKeyboardProc _keyboardProc;
    private IntPtr _keyboardHook;
    private PetState _state = PetState.Idle;
    private DateTime _lastInput = DateTime.MinValue;
    private DateTime _lastDelete = DateTime.MinValue;
    private DateTime? _stateUntil;
    private WpfPoint _target;
    private WpfPoint _dragOffset;
    private WpfPoint _dragStart;
    private WpfPoint _lastDragScreen;
    private WpfVector _dragMotion;
    private WpfPoint _lastMotionPosition;
    private WpfVector _motionVelocity;
    private WpfVector _motionAcceleration;
    private bool _motionInitialized;
    private int _animationTick;
    private int _blinkTick = 24;
    private bool _dragging;
    private bool _dragActivated;
    private double _heldFacingScale = 1;
    private MovementView _movementView = MovementView.Front;
    private string _selectedEmotion = "neutral";

    public MainWindow()
    {
        InitializeComponent();
        _desktopWatcher = new FileSystemWatcher(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))
        {
            EnableRaisingEvents = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
        };
        _desktopWatcher.Deleted += DesktopItemDeleted;
        _keyboardProc = KeyboardHookCallback;
        _trayIcon = CreateTrayIcon();
        Loaded += OnLoaded;
        Closed += OnClosed;
        _animationTimer.Tick += OnAnimationTick;
        _behaviorTimer.Tick += OnBehaviorTick;
        _bubbleTimer.Tick += (_, _) => StatusBubble.Visibility = Visibility.Collapsed;
        MouseMove += Pet_MouseMove;
        MouseLeftButtonUp += Pet_MouseLeftButtonUp;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        PetVisual.LoadModel(Path.Combine(AppContext.BaseDirectory, "Assets", "PetRig", "pet.rig.json"));
        Left = SystemParameters.WorkArea.Right - Width - 32;
        Top = SystemParameters.WorkArea.Bottom - Height - 8;
#if DEBUG
        var qaMode = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DESKTOP_PET_QA_DIRECTION")) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DESKTOP_PET_QA_POSE")) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DESKTOP_PET_QA_EMOTION"));
        if (!qaMode) _keyboardHook = NativeMethods.SetKeyboardHook(_keyboardProc);
#else
        _keyboardHook = NativeMethods.SetKeyboardHook(_keyboardProc);
#endif
        _animationTimer.Start();
        _behaviorTimer.Start();
#if DEBUG
        if (Environment.GetEnvironmentVariable("DESKTOP_PET_QA_BACKGROUND")?.Equals("pink", StringComparison.OrdinalIgnoreCase) == true)
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 190, 215));
        if (TryGetQaDirection(Environment.GetEnvironmentVariable("DESKTOP_PET_QA_DIRECTION"), out var qaDirection))
        {
            Left = SystemParameters.VirtualScreenLeft + (SystemParameters.VirtualScreenWidth - Width) / 2;
            Top = SystemParameters.VirtualScreenTop + (SystemParameters.VirtualScreenHeight - Height) / 2;
            _target = new WpfPoint(Left + qaDirection.X * 600, Top + qaDirection.Y * 600);
            SetState(PetState.Walk, TimeSpan.FromMinutes(5));
        }
        else if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DESKTOP_PET_QA_EMOTION")))
        {
            _selectedEmotion = Environment.GetEnvironmentVariable("DESKTOP_PET_QA_EMOTION")!;
            SetState(PetState.Emotion, TimeSpan.FromMinutes(5));
        }
        else if (Enum.TryParse<PetState>(Environment.GetEnvironmentVariable("DESKTOP_PET_QA_POSE"), true, out var qaState))
        {
            if (qaState == PetState.Type) _lastInput = DateTime.UtcNow;
            SetState(qaState, TimeSpan.FromMinutes(5));
        }
#endif
        _lastMotionPosition = new WpfPoint(Left, Top);
        _motionInitialized = true;
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
#if DEBUG
        if (int.TryParse(Environment.GetEnvironmentVariable("DESKTOP_PET_QA_TICK"), out var qaTick))
            _animationTick = Math.Max(0, qaTick);
        else
            _animationTick++;
#else
        _animationTick++;
#endif
        if (!_dragging && (_state == PetState.Walk || _state == PetState.Climb)) MoveTowardTarget();
        UpdateMovementPhysics();
        UpdateFrameAndMotion();
        if (_state == PetState.Type && DateTime.UtcNow - _lastInput > TimeSpan.FromSeconds(1.8)) SetState(PetState.Idle);
        else if (_state == PetState.Eat && DateTime.UtcNow - _lastDelete > TimeSpan.FromSeconds(2.4)) SetState(PetState.Happy, TimeSpan.FromSeconds(1));
        else if (_stateUntil is { } until && DateTime.UtcNow >= until) SetState(PetState.Idle);
    }

    private void UpdateFrameAndMotion()
    {
        PetVisual.SetMotionPhysics(PhysicsVelocityX, PhysicsVelocityY, PhysicsAccelerationX, PhysicsAccelerationY);
        PetScale.ScaleX = PetScale.ScaleY = 1;
        PetRotate.Angle = PetMotion.X = PetMotion.Y = 0;
        PetVisual.SetBlink(false);
        switch (_state)
        {
            case PetState.Idle:
                var breath = Math.Sin(_animationTick / 8.0);
                PetMotion.Y = -Math.Abs(breath) * 1.5;
                PetVisual.SetView("front");
                PetVisual.UpdatePose(new PetPose(Squash: breath * .22, Tail: .28, Expression: "neutral"), .06);
                --_blinkTick;
                PetVisual.SetBlink(_blinkTick is 0 or 1);
                if (_blinkTick <= 0) _blinkTick = Random.Shared.Next(24, 55);
                break;
            case PetState.Walk:
                var walkPhase = _animationTick * Math.Tau / 10;
                var walkDirection = GetMovementDirection();
                ApplyMovementView(walkDirection);
                PetMotion.Y = -Math.Abs(Math.Sin(walkPhase)) * 3;
                PetMotion.X = Math.Sin(walkPhase * 2) * .45;
                PetRotate.Angle = walkDirection.X * 2.1 + Math.Sin(walkPhase) * .45;
                PetVisual.UpdatePose(new PetPose(Lean: Math.Sin(walkPhase) * .18, Squash: Math.Cos(walkPhase * 2) * .18,
                    Walk: 1, MoveX: walkDirection.X, MoveY: walkDirection.Y,
                    VelocityX: PhysicsVelocityX, VelocityY: PhysicsVelocityY,
                    AccelerationX: PhysicsAccelerationX, AccelerationY: PhysicsAccelerationY,
                    Step: Math.Sin(walkPhase), Tail: .9, Expression: "anticipation"), .06);
                break;
            case PetState.Climb:
                var climbPhase = _animationTick * Math.Tau / 12;
                var climbDirection = GetMovementDirection();
                ApplyMovementView(climbDirection);
                PetMotion.Y = -Math.Abs(Math.Sin(climbPhase)) * 3.5;
                PetRotate.Angle = climbDirection.X * 2.6 + Math.Sin(climbPhase) * .6;
                PetVisual.UpdatePose(new PetPose(Lean: Math.Sin(climbPhase) * .15, Squash: Math.Cos(climbPhase * 2) * .14,
                    Walk: 1, MoveX: climbDirection.X, MoveY: climbDirection.Y,
                    VelocityX: PhysicsVelocityX, VelocityY: PhysicsVelocityY,
                    AccelerationX: PhysicsAccelerationX, AccelerationY: PhysicsAccelerationY,
                    Step: Math.Sin(climbPhase), Tail: .65, Expression: "concentrating"), .06);
                break;
            case PetState.Held:
                PetVisual.SetView("side-held");
                var heldSway = Math.Clamp(_dragMotion.X / 18, -1, 1);
                if (Math.Abs(_dragMotion.X) > 2.5) _heldFacingScale = _dragMotion.X > 0 ? 1 : -1;
                PetScale.ScaleX = _heldFacingScale;
                PetRotate.Angle = heldSway * 3.2 + Math.Sin(_animationTick * .34) * 1.1;
                PetMotion.X = Math.Sin(_animationTick * .27) * .45;
                PetMotion.Y = 2 + Math.Abs(Math.Sin(_animationTick * .28)) * 1.2;
                PetVisual.UpdatePose(new PetPose(Grab: 1, MoveX: heldSway,
                    VelocityX: PhysicsVelocityX, VelocityY: PhysicsVelocityY,
                    AccelerationX: PhysicsAccelerationX, AccelerationY: PhysicsAccelerationY,
                    Surprise: .72, Tail: .45, Expression: "fear"), .06);
                _dragMotion *= .72;
                break;
            case PetState.Type:
                PetVisual.SetView("front");
                var typingPhase = _animationTick * Math.Tau / 9;
                PetMotion.Y = -Math.Max(0, Math.Sin(typingPhase * 2)) * .8;
                PetRotate.Angle = Math.Sin(typingPhase) * .45;
                PetVisual.UpdatePose(new PetPose(Type: 1, Lean: Math.Sin(typingPhase) * .045,
                    Squash: Math.Cos(typingPhase * 2) * .07, Tail: .32, Expression: "concentrating"), .06);
                break;
            case PetState.Eat:
                PetVisual.SetView("front");
                PetVisual.UpdatePose(new PetPose(Squash: Math.Sin(_animationTick * 1.6) * .35,
                    Tail: .8, Expression: "joy"), .06);
                break;
            case PetState.Wave:
                PetVisual.SetView("front");
                var wavePhase = _animationTick * .48;
                var waveLift = Math.Abs(Math.Sin(wavePhase));
                PetMotion.Y = -waveLift * 1.7;
                PetRotate.Angle = Math.Sin(wavePhase) * 1.8;
                PetVisual.UpdatePose(new PetPose(Wave: 1, Bounce: waveLift * .12,
                    Squash: Math.Cos(wavePhase * 2) * .11, Tail: .75, Lean: -.16,
                    Expression: "trust"), .06);
                break;
            case PetState.Happy:
                PetVisual.SetView("front");
                var jumpTime = _animationTick * .06;
                double crouch = 0, airborne = 0, landing = 0;
                if (jumpTime < .28)
                {
                    crouch = SmoothStep(jumpTime / .28);
                    PetMotion.Y = crouch * 3.2;
                }
                else if (jumpTime < .88)
                {
                    var progress = (jumpTime - .28) / .60;
                    airborne = Math.Sin(progress * Math.PI);
                    crouch = 1 - SmoothStep(Math.Min(1, progress / .18));
                    PetMotion.Y = 3.2 * (1 - progress) - airborne * 15;
                    PetRotate.Angle = Math.Sin(progress * Math.PI * 2) * 1.1;
                }
                else
                {
                    var progress = Math.Min(1, (jumpTime - .88) / .24);
                    landing = Math.Sin(progress * Math.PI);
                    PetMotion.Y = landing * 2;
                }
                PetVisual.UpdatePose(new PetPose(Crouch: crouch, Jump: airborne,
                    Squash: crouch * .55 + landing * .38, Tail: .85, Expression: "joy"), .06);
                break;
            case PetState.Surprised:
                PetVisual.SetView("front");
                PetVisual.UpdatePose(new PetPose(Surprise: 1, Squash: -.3, Tail: .15,
                    Expression: "surprise"), .06);
                break;
            case PetState.Emotion:
                PetVisual.SetView("front");
                PetVisual.UpdatePose(CreateEmotionPose(), .06);
                break;
            case PetState.Sleep:
                PetVisual.SetView("back");
                PetVisual.UpdatePose(new PetPose(Squash: Math.Sin(_animationTick / 11.0) * .22,
                    Expression: "unconscious"), .06);
                break;
        }
#if DEBUG
        Title = PetVisual.DebugExpressionState;
        if (Environment.GetEnvironmentVariable("DESKTOP_PET_QA_STATE_PATH") is { Length: > 0 } statePath)
            File.WriteAllText(statePath, PetVisual.DebugExpressionState);
#endif
    }

    private PetPose CreateEmotionPose()
    {
        var phase = _animationTick * .22;
        switch (_selectedEmotion)
        {
            case "joy":
                PetMotion.Y = -Math.Abs(Math.Sin(phase * 1.8)) * 2.2;
                return new PetPose(Bounce: .12, Squash: Math.Sin(phase * 2) * .16, Tail: .9, Expression: _selectedEmotion);
            case "fear":
                PetMotion.X = Math.Sin(phase * 5) * .8;
                return new PetPose(Lean: -.22, Squash: -.18, Tail: .08, Expression: _selectedEmotion);
            case "sadness":
                PetMotion.Y = 2.2;
                PetRotate.Angle = -1.8;
                return new PetPose(Lean: -.12, Squash: .18, Tail: .08, Expression: _selectedEmotion);
            case "disgust":
                PetRotate.Angle = -2.2;
                return new PetPose(Lean: -.18, Tail: .14, Expression: _selectedEmotion);
            case "anger":
                PetMotion.X = Math.Sin(phase * 7) * .35;
                return new PetPose(Lean: .24, Squash: -.12, Tail: .2, Expression: _selectedEmotion);
            case "anticipation":
                PetMotion.Y = -Math.Abs(Math.Sin(phase * 1.5)) * .8;
                return new PetPose(Lean: .16, Tail: .55, Expression: _selectedEmotion);
            case "drunk":
                PetRotate.Angle = Math.Sin(phase) * 4.2;
                PetMotion.X = Math.Sin(phase * .8) * 1.2;
                return new PetPose(Lean: Math.Sin(phase) * .22, Squash: .08, Tail: .25, Expression: _selectedEmotion);
            case "wounded":
                PetRotate.Angle = -3.5;
                PetMotion.Y = 2.5;
                return new PetPose(Lean: -.3, Squash: .22, Tail: .05, Expression: _selectedEmotion);
            case "blushing":
                PetRotate.Angle = -1.5;
                return new PetPose(Lean: -.08, Squash: .06, Tail: .35, Expression: _selectedEmotion);
            case "unconscious":
                PetRotate.Angle = 5.5;
                PetMotion.Y = 4;
                return new PetPose(Lean: .35, Squash: .28, Tail: 0, Expression: _selectedEmotion);
            case "thinking":
                PetRotate.Angle = -2.5;
                return new PetPose(Lean: -.08, Tail: .2, Expression: _selectedEmotion);
            case "eye-roll":
                return new PetPose(Squash: .04, Tail: .12, Expression: _selectedEmotion);
            case "concentrating":
                return new PetPose(Lean: .08, Squash: -.04, Tail: .08, Expression: _selectedEmotion);
            case "suspicious":
                PetRotate.Angle = 2.2;
                return new PetPose(Lean: -.14, Tail: .12, Expression: _selectedEmotion);
            case "smug":
                PetRotate.Angle = -1.4;
                return new PetPose(Lean: .08, Tail: .42, Expression: _selectedEmotion);
            case "confused":
                PetRotate.Angle = Math.Sin(phase * .7) * 3.5;
                return new PetPose(Lean: -.06, Tail: .18, Expression: _selectedEmotion);
            case "stealthy":
                PetMotion.Y = 4;
                return new PetPose(Crouch: .45, Lean: .18, Squash: .3, Tail: .05, Expression: _selectedEmotion);
            case "dying":
                PetRotate.Angle = 5;
                PetMotion.Y = 4.5;
                return new PetPose(Lean: .28, Squash: .3, Tail: 0, Expression: _selectedEmotion);
            case "trust":
                return new PetPose(Squash: Math.Sin(phase) * .08, Tail: .32, Expression: _selectedEmotion);
            case "surprise":
                return new PetPose(Squash: -.2, Tail: .12, Expression: _selectedEmotion);
            default:
                return new PetPose(Squash: Math.Sin(phase) * .06, Tail: .25, Expression: _selectedEmotion);
        }
    }

    private void OnBehaviorTick(object? sender, EventArgs e)
    {
        if (_dragging || _state is PetState.Type or PetState.Eat || _stateUntil is not null || DateTime.UtcNow - _lastInput < TimeSpan.FromSeconds(3)) return;
        RefreshWindowRects();
        var random = Random.Shared.Next(100);
        if (random < 34) SetState(PetState.Idle);
        else if (random < 64)
        {
            SetState(PetState.Walk);
            _target = new WpfPoint(Math.Clamp(Left + Random.Shared.Next(-300, 301), SystemParameters.VirtualScreenLeft,
                    SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width),
                Math.Clamp(Top + Random.Shared.Next(-230, 231), SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - Height));
        }
        else if (random < 78) SetState(PetState.Wave, TimeSpan.FromSeconds(1.8));
        else if (random < 88) SetState(PetState.Happy, TimeSpan.FromSeconds(1.4));
        else if (_windowRects.Count > 0)
        {
            var rect = _windowRects[Random.Shared.Next(_windowRects.Count)];
            SetState(PetState.Climb);
            _target = new WpfPoint(Math.Clamp(rect.Left + Random.Shared.NextDouble() * Math.Max(1, rect.Width - Width), rect.Left, rect.Right - Width),
                Math.Max(SystemParameters.VirtualScreenTop, rect.Top - Height + 8));
        }
    }

    private void MoveTowardTarget()
    {
        var delta = _target - new WpfPoint(Left, Top);
        if (delta.Length < 5) { SetState(PetState.Idle); return; }
        var movement = _state == PetState.Climb ? 1.5 : 2.15;
        delta.Normalize();
        Left += delta.X * movement;
        Top += delta.Y * movement;
    }

    private double PhysicsVelocityX => Math.Clamp(_motionVelocity.X / 2.4, -1, 1);
    private double PhysicsVelocityY => Math.Clamp(_motionVelocity.Y / 2.4, -1, 1);
    private double PhysicsAccelerationX => Math.Clamp(_motionAcceleration.X / 1.5, -1, 1);
    private double PhysicsAccelerationY => Math.Clamp(_motionAcceleration.Y / 1.5, -1, 1);

    private static double SmoothStep(double value)
    {
        var clamped = Math.Clamp(value, 0, 1);
        return clamped * clamped * (3 - 2 * clamped);
    }

    private void UpdateMovementPhysics()
    {
        var position = new WpfPoint(Left, Top);
        if (!_motionInitialized)
        {
            _lastMotionPosition = position;
            _motionInitialized = true;
            return;
        }
        var sample = position - _lastMotionPosition;
        var previousVelocity = _motionVelocity;
        _motionVelocity = _motionVelocity * .55 + sample * .45;
        _motionAcceleration = _motionAcceleration * .42 + (_motionVelocity - previousVelocity) * .58;
        _lastMotionPosition = position;
    }

    private WpfVector GetMovementDirection()
    {
        var direction = _target - new WpfPoint(Left, Top);
        if (direction.LengthSquared < .001) return new WpfVector(0, 1);
        direction.Normalize();
        return direction;
    }

    private void ApplyMovementView(WpfVector direction)
    {
        var horizontalRatio = Math.Abs(direction.X) / Math.Max(.001, Math.Abs(direction.Y));
        // Enter the side view only for clearly horizontal travel. The smaller
        // exit threshold adds hysteresis without trapping a 45-degree walk in
        // the side view after the direction changes.
        var sideThreshold = _movementView == MovementView.Side ? 1.08 : 1.35;
        _movementView = horizontalRatio >= sideThreshold
            ? MovementView.Side
            : direction.Y < 0 ? MovementView.Back : MovementView.Front;

        switch (_movementView)
        {
            case MovementView.Side:
                PetVisual.SetView("side-walk");
                // The source side view faces screen-left.
                PetScale.ScaleX = direction.X < 0 ? 1 : -1;
                break;
            case MovementView.Back:
                PetVisual.SetView("back-walk");
                PetScale.ScaleX = 1;
                break;
            default:
                PetVisual.SetView("front");
                PetScale.ScaleX = 1;
                break;
        }
    }

#if DEBUG
    private static bool TryGetQaDirection(string? value, out WpfVector direction)
    {
        direction = value?.ToLowerInvariant() switch
        {
            "up" => new WpfVector(0, -1),
            "down" => new WpfVector(0, 1),
            "left" => new WpfVector(-1, 0),
            "right" => new WpfVector(1, 0),
            "up-left" => new WpfVector(-1, -1),
            "up-right" => new WpfVector(1, -1),
            "down-left" => new WpfVector(-1, 1),
            "down-right" => new WpfVector(1, 1),
            _ => default
        };
        return direction.LengthSquared > 0;
    }
#endif

    private void RefreshWindowRects()
    {
        _windowRects.Clear();
        var ownHandle = new WindowInteropHelper(this).Handle;
        NativeMethods.EnumWindows((handle, _) =>
        {
            if (handle == ownHandle || !NativeMethods.IsWindowVisible(handle) || NativeMethods.IsIconic(handle) || NativeMethods.GetWindowTextLength(handle) == 0) return true;
            if (NativeMethods.GetWindowRect(handle, out var rect) && rect.Width > 120 && rect.Height > 80)
                _windowRects.Add(new Rect(rect.Left, rect.Top, rect.Width, rect.Height));
            return true;
        }, IntPtr.Zero);
    }

    private IntPtr KeyboardHookCallback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && (wParam == (IntPtr)NativeMethods.WM_KEYDOWN || wParam == (IntPtr)NativeMethods.WM_SYSKEYDOWN))
            Dispatcher.BeginInvoke(() =>
            {
                _lastInput = DateTime.UtcNow;
                if (_state == PetState.Eat) return;
                if (_state != PetState.Type)
                {
                    SetState(PetState.Type);
                    ShowStatus("咔哒咔哒…");
                }
            });
        return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);
    }

    private void DesktopItemDeleted(object sender, FileSystemEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        _lastDelete = DateTime.UtcNow;
        SetState(PetState.Eat);
        ShowStatus($"吃掉了 {Path.GetFileName(e.Name)}");
    });

    private void SetState(PetState state, TimeSpan? duration = null)
    {
        _state = state;
        _stateUntil = duration is null ? null : DateTime.UtcNow + duration.Value;
        _animationTick = 0;
        KeyboardVisual.Visibility = state == PetState.Type ? Visibility.Visible : Visibility.Collapsed;
        UpdateFrameAndMotion();
    }

    private void PositionNearForegroundWindow()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == new WindowInteropHelper(this).Handle || !NativeMethods.GetWindowRect(foreground, out var rect)) return;
        Left = Math.Clamp(rect.Left + (rect.Width - Width) / 2.0, SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width);
        Top = Math.Clamp(rect.Bottom - Height - 12, SystemParameters.VirtualScreenTop, SystemParameters.WorkArea.Bottom - Height);
    }

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusBubble.Visibility = Visibility.Visible;
        _bubbleTimer.Stop();
        _bubbleTimer.Start();
    }

    private void Pet_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        _dragging = true;
        _dragOffset = e.GetPosition(this);
        _dragStart = PointToLogicalScreen(_dragOffset);
        _lastDragScreen = _dragStart;
        _dragMotion = default;
        _dragActivated = false;
        CaptureMouse();
        e.Handled = true;
    }

    private void Pet_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed) return;
        var screen = PointToLogicalScreen(e.GetPosition(this));
        if (!_dragActivated)
        {
            if ((screen - _dragStart).Length < 6) return;
            _dragActivated = true;
            // Keep the original pointer offset so the pet never jumps away or
            // appears to vanish when the held pose starts. The artwork conveys
            // the rear-neck grip without teleporting the window under the cursor.
            Cursor = System.Windows.Input.Cursors.Hand;
            SetState(PetState.Held);
        }
        _dragMotion = screen - _lastDragScreen;
        _lastDragScreen = screen;
        Left = Math.Clamp(screen.X - _dragOffset.X, SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width);
        Top = Math.Clamp(screen.Y - _dragOffset.Y, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - Height);
    }

    private void Pet_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        var end = PointToLogicalScreen(e.GetPosition(this));
        var wasDragged = _dragActivated || (end - _dragStart).Length >= 8;
        _dragging = false;
        _dragActivated = false;
        _dragMotion = default;
        Cursor = System.Windows.Input.Cursors.Arrow;
        ReleaseMouseCapture();
        if (wasDragged)
        {
            SetState(PetState.Idle);
            return;
        }
        var interactions = new[] { (PetState.Wave, "你好呀！"), (PetState.Happy, "今天也要开心～"), (PetState.Surprised, "哇！") };
        var interaction = interactions[Random.Shared.Next(interactions.Length)];
        SetState(interaction.Item1, TimeSpan.FromSeconds(1.6));
        ShowStatus(interaction.Item2);
    }

    private WpfPoint PointToLogicalScreen(WpfPoint localPoint)
    {
        var devicePoint = PointToScreen(localPoint);
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget?.TransformFromDevice.Transform(devicePoint) ?? devicePoint;
    }

    private Forms.NotifyIcon CreateTrayIcon()
    {
        var icon = new Forms.NotifyIcon { Visible = true, Text = "Desktop Pet", Icon = System.Drawing.SystemIcons.Application };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("互动", null, (_, _) => Dispatcher.BeginInvoke(() => SetState(PetState.Wave, TimeSpan.FromSeconds(1.8))));
        var emotionMenu = new Forms.ToolStripMenuItem("表情");
        var emotions = new (string Id, string Label)[]
        {
            ("neutral", "中性"), ("joy", "喜悦"), ("trust", "安心"), ("fear", "恐惧"),
            ("surprise", "惊讶"), ("sadness", "悲伤"), ("disgust", "厌恶"), ("anger", "愤怒"),
            ("anticipation", "期待"), ("drunk", "醉酒"), ("wounded", "受伤"), ("blushing", "害羞"),
            ("unconscious", "昏迷"), ("thinking", "思考"), ("eye-roll", "无语"),
            ("concentrating", "专注"), ("suspicious", "怀疑"), ("smug", "得意"),
            ("confused", "困惑"), ("stealthy", "潜行"), ("dying", "濒死")
        };
        foreach (var emotion in emotions)
        {
            var selected = emotion;
            emotionMenu.DropDownItems.Add(selected.Label, null, (_, _) => Dispatcher.BeginInvoke(() =>
            {
                _selectedEmotion = selected.Id;
                SetState(PetState.Emotion, TimeSpan.FromSeconds(4));
                ShowStatus(selected.Label);
            }));
        }
        menu.Items.Add(emotionMenu);
        menu.Items.Add("暂停动画", null, (_, _) => Dispatcher.BeginInvoke(() => { if (_animationTimer.IsEnabled) _animationTimer.Stop(); else _animationTimer.Start(); }));
        menu.Items.Add("退出", null, (_, _) => Dispatcher.BeginInvoke(Close));
        icon.ContextMenuStrip = menu;
        icon.DoubleClick += (_, _) => Dispatcher.BeginInvoke(() => { SetState(PetState.Happy, TimeSpan.FromSeconds(1.5)); ShowStatus("我在这里！"); });
        return icon;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _desktopWatcher.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        if (_keyboardHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(_keyboardHook);
    }
}

internal static class NativeMethods
{
    internal const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104, WH_KEYBOARD_LL = 13;
    internal delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    internal delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)] internal struct RECT
    {
        internal int Left, Top, Right, Bottom;
        internal int Width => Right - Left;
        internal int Height => Bottom - Top;
    }

    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc callback, IntPtr module, uint threadId);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? moduleName);

    internal static IntPtr SetKeyboardHook(LowLevelKeyboardProc callback)
    {
        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule!;
        return SetWindowsHookEx(WH_KEYBOARD_LL, callback, GetModuleHandle(module.ModuleName), 0);
    }
}
