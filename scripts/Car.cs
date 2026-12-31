using System;
using Godot;

namespace Drive3D;

/// 도로를 따라 스스로 달리는 차와 뒷좌석 카메라. 앞쪽은 -Z.
public partial class Car : Node3D
{
    private const float WheelBase = 2.6f;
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
    private float _along, _speed = 8;
    private Spring _heave, _pitch, _roll, _headX, _headY;
    private Vector2 _look;
    private bool _dragging;

    public float SpeedScale { get; set; } = 1;
    public float SpeedKmh => _speed * 3.6f;

    public string Telemetry =>
        $"along={_along:F0} kmh={SpeedKmh:F0} pitch={Mathf.RadToDeg(_pitch.Value):F1} roll={Mathf.RadToDeg(_roll.Value):F1} "
        + $"eyeAboveGround={_camera.GlobalPosition.Y - _place.HeightAt(_camera.GlobalPosition.X, _camera.GlobalPosition.Z):F2}";

    public float Along => _along;

    public void Enter(Place place, float along)
    {
        _place = place;
        _along = along;
        _speed = 8;
        var p = place.Track.PointAt(along);
        _heave = new Spring { Value = place.HeightAt(p.X, p.Y) };
        _pitch = _roll = _headX = _headY = default;
        _headlights.Visible = place.Headlights;
        _cabin.InstrumentGlow = place.InstrumentGlow;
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
        var track = _place.Track;

        float sharpest = 0.001f;
        for (float ahead = 0; ahead <= 24; ahead += 4)
            sharpest = MathF.Max(sharpest, MathF.Abs(track.CurvatureAt(_along + ahead)));
        float climb = MathF.Sin(_pitch.Value);
        float targetSpeed = Math.Clamp(MathF.Sqrt(_place.CornerGrip / sharpest), 5.5f, _place.CruiseSpeed) * (1 - 0.8f * climb) * SpeedScale;
        float accel = Math.Clamp((targetSpeed - _speed) * 0.8f, -3.5f, 1.8f);
        _speed += accel * dt;
        _along = Mathf.PosMod(_along + _speed * dt, track.Length);

        var forward = track.TangentAt(_along);
        var right = new Vector2(-forward.Y, forward.X);
        var center = track.PointAt(_along) + right * _place.LaneOffset;
        float curvature = track.CurvatureAt(_along);
        float lateral = curvature * _speed * _speed;

        float Wheel(float f, float r)
        {
            var p = center + forward * f * WheelBase / 2 + right * r * WheelSide;
            return _place.HeightAt(p.X, p.Y);
        }
        float fl = Wheel(1, -1), fr = Wheel(1, 1), rl = Wheel(-1, -1), rr = Wheel(-1, 1);

        _heave.Step((fl + fr + rl + rr) / 4, 12, 0.4f, dt);
        _pitch.Step((fl + fr - rl - rr) / 2 / WheelBase + accel * 0.008f, 10, 0.35f, dt);
        _roll.Step((fr + rr - fl - rl) / 2 / (2 * WheelSide) + lateral * 0.012f, 9, 0.3f, dt);

        float yaw = MathF.Atan2(-forward.X, -forward.Y);
        Position = new Vector3(center.X, _heave.Value, center.Y);
        Basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, _pitch.Value) * new Basis(Vector3.Back, _roll.Value);

        float correction = 0.12f * Noise.Value(_along * 0.15f, 0, 61);
        float steering = -(MathF.Atan(WheelBase * curvature) * 13 + correction);
        _cabin.SteeringAngle = steering;

        MoveHead(forward, lateral, dt);
    }

    private void MoveHead(Vector2 forward, float lateral, float dt)
    {
        _headX.Step(-lateral * 0.012f, 7, 0.5f, dt);
        _headY.Step(-_heave.Velocity * 0.02f, 14, 0.4f, dt);
        _camera.Position = Eye + new Vector3(_headX.Value, _headY.Value, 0);

        if (!_dragging) _look = _look.Lerp(Vector2.Zero, 1 - MathF.Exp(-3 * dt));
        float intoCurve = forward.AngleTo(_place.Track.TangentAt(_along + 12)) * 0.3f;
        _camera.Rotation = new Vector3(-0.06f - _pitch.Value * 0.25f + _look.Y, -intoCurve + _look.X, -_roll.Value * 0.4f);
    }
}
