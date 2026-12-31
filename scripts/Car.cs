using System;
using Godot;

namespace Drive3D;

/// 운전하는 차의 몸체와 뒷좌석 카메라. 움직임은 Vehicle이 계산한다. 앞쪽은 -Z.
public partial class Car : Node3D
{
    private const float WheelSide = 0.8f;
    /// 앞좌석 사이로 몸을 내민 뒷좌석 승객의 눈.
    private static readonly Vector3 Eye = new(0.05f, 1.58f, 0.54f);

    /// 감쇠 스프링. 차체의 출렁임과 머리의 흔들림에 쓴다.
    private struct Spring
    {
        public float Value, Velocity;

        public void Step(float target, float frequency, float damping, float dt)
        {
            Velocity += (frequency * frequency * (target - Value) - 2 * damping * frequency * Velocity) * dt;
            Value += Velocity * dt;
        }
    }

    private readonly Camera3D _camera = new()
    {
        Fov = 54, Near = 0.05f, Far = 900, Current = true, CullMask = Layers.World | Layers.WorldOutline,
    };
    private readonly Cabin _cabin = new();
    private readonly Node3D _headlights = new();
    private Place _place = null!;
    private Vehicle _vehicle = null!;
    private float _grade;
    private Spring _heave, _pitch, _roll, _headX, _headY, _headTurn, _headDown;
    private Vector2 _look;
    private bool _dragging;

    /// 자동 주행의 속도 배율.
    public float SpeedScale { get; set; } = 1;
    public bool Automatic { get; private set; }
    public RoadPoint Road { get; private set; }
    public float SpeedKmh => MathF.Abs(_vehicle.Speed) * 3.6f;
    public Gear Gear => _vehicle.Gear;
    public Controls Controls => _vehicle.Controls;

    public string Telemetry =>
        $"along={Road.Along:F0} lateral={Road.Lateral:F2} gear={Gear} speed={_vehicle.Speed:F2} throttle={Controls.Throttle:F2} brake={Controls.Brake:F2} "
        + $"steer={Mathf.RadToDeg(Controls.Steer):F1} grade={_grade * 100:F1}% pitch={Mathf.RadToDeg(_pitch.Value):F1} roll={Mathf.RadToDeg(_roll.Value):F1} "
        + $"eyeAboveGround={_camera.GlobalPosition.Y - _place.HeightAt(_camera.GlobalPosition.X, _camera.GlobalPosition.Z):F2}";

    /// 차로 위 along 근처의 빈자리에 차를 세운다.
    public void Enter(Place place, float along)
    {
        _place = place;
        for (float tried = 0; tried < place.Track.Length && !HasRoom(along); tried += 5) along += 5;
        var p = place.Track.LanePoint(along, place.LaneOffset);
        _vehicle = new Vehicle(p, place.Track.TangentAt(along)) { Gear = Automatic ? Gear.D : Gear.P };
        Road = place.Track.Nearest(p.X, p.Y);
        _grade = 0;
        _heave = new Spring { Value = place.HeightAt(p.X, p.Y) };
        _pitch = _roll = _headX = _headY = _headTurn = _headDown = default;
        _headlights.Visible = place.Headlights;
        _cabin.InstrumentGlow = place.InstrumentGlow;
    }

    private bool HasRoom(float along)
    {
        for (float d = -12; d <= 12; d += 3)
            if (_place.LaneBlocked(along + d)) return false;
        return true;
    }

    public void ReturnToRoad() => Enter(_place, Road.Along);

    /// 레버를 P-R-N-D 순서로 한 칸 옮긴다. 옮기지 못하면 까닭을 돌려준다.
    public string? MoveLever(int notch)
    {
        if (Automatic) return "자동 주행 중입니다. Tab을 누르면 직접 운전합니다";
        var to = Gear + notch;
        return Enum.IsDefined(to) ? _vehicle.Shift(to) : null;
    }

    public void ToggleAutomatic()
    {
        Automatic = !Automatic;
        if (!Automatic) return;
        bool onLane = MathF.Abs(Road.Lateral - _place.LaneOffset) < 3 && _vehicle.Forward.Dot(_place.Track.TangentAt(Road.Along)) > 0.5f;
        if (!onLane) ReturnToRoad();
        _vehicle.Gear = Gear.D;
    }

    public override void _Ready()
    {
        AddChild(_cabin);
        foreach (float x in new[] { -0.65f, 0.65f })
            _headlights.AddChild(new SpotLight3D
            {
                Position = new Vector3(x, 0.85f, -2.2f), RotationDegrees = new Vector3(-7, 0, 0),
                SpotRange = 32, SpotAngle = 30, LightEnergy = 2.2f, LightSpecular = 0.2f, LightColor = new Color("fff0d2"),
                LightCullMask = Layers.World,
            });
        AddChild(_headlights);
        AddChild(_camera);
        _camera.AddChild(OutlineQuad(Layers.WorldOutline));
    }

    public Camera3D Camera => _camera;

    public static MeshInstance3D OutlineQuad(uint layer)
    {
        // 불투명한 물체만 담긴 화면을 다시 칠하므로, 김이나 홀로그램 같은 반투명 물체보다 먼저 그려야 한다.
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/outline.gdshader"), RenderPriority = -100 };
        material.SetShaderParameter("cut_empty", layer == Layers.CabinOutline);
        return new MeshInstance3D
        {
            Mesh = new QuadMesh { Material = material },
            Position = new Vector3(0, 0, -1),
            ExtraCullMargin = 1000,
            Layers = layer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } button) _dragging = button.Pressed;
        else if (e is InputEventMouseMotion motion && _dragging)
        {
            _look -= motion.ScreenRelative * 0.004f;
            _look = new Vector2(Math.Clamp(_look.X, -2.6f, 2.6f), Math.Clamp(_look.Y, -0.7f, 0.7f));
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        float speedBefore = _vehicle.Speed;
        _vehicle.Step(Automatic ? Autopilot.Drive(_vehicle, _place, Road.Along, _grade, SpeedScale) : KeyboardDriver.Drive(_vehicle, dt), _grade, dt);
        _vehicle.Collide(_place);
        float accel = Math.Clamp((_vehicle.Speed - speedBefore) / dt, -10, 10);
        float lateral = _vehicle.Speed * _vehicle.YawRate;

        var center = _vehicle.Position;
        var forward = _vehicle.Forward;
        var right = new Vector2(-forward.Y, forward.X);
        Road = _place.Track.Nearest(center.X, center.Y);

        float Wheel(float f, float r)
        {
            var p = center + forward * f * Vehicle.WheelBase / 2 + right * r * WheelSide;
            return _place.HeightAt(p.X, p.Y);
        }
        float fl = Wheel(1, -1), fr = Wheel(1, 1), rl = Wheel(-1, -1), rr = Wheel(-1, 1);

        _grade = (fl + fr - rl - rr) / 2 / Vehicle.WheelBase;
        _heave.Step((fl + fr + rl + rr) / 4, 12, 0.4f, dt);
        _pitch.Step(_grade + accel * 0.008f, 10, 0.35f, dt);
        _roll.Step((fr + rr - fl - rl) / 2 / (2 * WheelSide) + lateral * 0.012f, 9, 0.3f, dt);

        float yaw = MathF.Atan2(-forward.X, -forward.Y);
        Position = new Vector3(center.X, _heave.Value, center.Y);
        Basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, _pitch.Value) * new Basis(Vector3.Back, _roll.Value);

        _cabin.SteeringAngle = -Controls.Steer * Vehicle.SteeringRatio;
        _cabin.ShowRearCamera(Gear == Gear.R, _vehicle.Curvature);

        MoveHead(lateral, dt);
    }

    private void MoveHead(float lateral, float dt)
    {
        _headX.Step(-lateral * 0.012f, 7, 0.5f, dt);
        _headY.Step(-_heave.Velocity * 0.02f, 14, 0.4f, dt);
        _camera.Position = Eye + new Vector3(_headX.Value, _headY.Value, 0);

        if (!_dragging) _look = _look.Lerp(Vector2.Zero, 1 - MathF.Exp(-3 * dt));
        // 핸들을 꺾은 쪽을 미리 바라보고, 후진할 때는 후방 화면을 내려다본다.
        bool reversing = Gear == Gear.R;
        _headTurn.Step(reversing ? 0 : Math.Clamp(_vehicle.Curvature * 3.6f, -0.3f, 0.3f), 4, 1, dt);
        _headDown.Step(reversing ? 0.14f : 0, 5, 1, dt);
        _camera.Rotation = new Vector3(-0.06f - _headDown.Value - _pitch.Value * 0.25f + _look.Y, -_headTurn.Value + _look.X, -_roll.Value * 0.4f);
    }
}
