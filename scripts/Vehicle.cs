using System;
using Godot;

namespace Drive3D;

/// 변속 레버에 놓인 순서와 같다.
public enum Gear { P, R, N, D }

/// 운전자가 차에 주는 입력. 페달은 0..1, Steer는 앞바퀴 각도(rad)이고 오른쪽이 양수.
public readonly record struct Controls(float Throttle, float Brake, float Steer);

/// 자동변속기 차의 움직임. 방향은 기어가 정하고, 엑셀은 그쪽으로 밀고, 브레이크는 멈추기만 한다.
public sealed class Vehicle
{
    public const float WheelBase = 2.6f, HalfLength = 2.3f, MaxSteer = 0.5f, BrakePower = 8.5f;
    /// 앞바퀴가 1도 꺾일 때 핸들이 도는 각도와, 손으로 핸들을 돌리는 가장 빠른 속도(초당 220도).
    public const float SteeringRatio = 13;
    private const float HandSpeed = 3.84f;
    private const float Gravity = 9.8f, BodyRadius = 0.95f, RollingDrag = 0.15f, AirDrag = 0.0012f;
    /// 페달에서 발을 떼도 D와 R에서 차가 슬금슬금 나아가는 힘과, 그 힘이 사라지는 속도.
    private const float CreepForce = 1f, CreepSpeed = 1.9f;
    private const float ReverseLimit = 9, ParkingHold = 9, TireGrip = 7;

    public Vector2 Position { get; private set; }
    public Vector2 Forward { get; private set; }
    public Gear Gear { get; set; } = Gear.P;
    public Controls Controls { get; private set; }

    /// 차가 바라보는 쪽의 속도(m/s). 뒤로 가면 음수.
    public float Speed { get; private set; }
    /// 앞바퀴가 가리키는 길의 곡률(1/m). 오른쪽으로 굽으면 양수.
    public float Curvature => MathF.Tan(Controls.Steer) / WheelBase;
    /// 오른쪽으로 도는 각속도(rad/s).
    public float YawRate { get; private set; }

    public Vehicle(Vector2 position, Vector2 forward) => (Position, Forward) = (position, forward);

    /// 엑셀을 끝까지 밟았을 때의 가속도. 출발할 때는 토크가, 빨라지면 출력이 한계가 된다.
    public static float EnginePull(float speed) => MathF.Min(4.2f, 45 / MathF.Max(speed, 1));

    /// 레버를 옮긴다. 실제 차의 잠금장치에 걸리면 옮기지 않고 까닭을 돌려준다.
    public string? Shift(Gear to)
    {
        string? refusal = to switch
        {
            _ when Gear == Gear.P && to != Gear.P && Controls.Brake < 0.1f => "브레이크를 밟아야 P에서 뺄 수 있습니다",
            Gear.P when MathF.Abs(Speed) > 0.5f => "차를 완전히 세운 뒤 P에 넣으세요",
            Gear.R when Speed > 1.5f => "앞으로 가는 동안에는 R에 넣을 수 없습니다",
            Gear.D when Speed < -1.5f => "뒤로 가는 동안에는 D에 넣을 수 없습니다",
            _ => null,
        };
        if (refusal == null) Gear = to;
        return refusal;
    }

    /// grade는 차가 바라보는 쪽의 오르막 기울기(높이/거리).
    public void Step(Controls controls, float grade, float dt)
    {
        controls = controls with { Steer = Mathf.MoveToward(Controls.Steer, controls.Steer, HandSpeed / SteeringRatio * dt) };
        Controls = controls;
        float push = -Gravity * grade / MathF.Sqrt(1 + grade * grade) - AirDrag * Speed * MathF.Abs(Speed);
        float resist = RollingDrag + controls.Brake * BrakePower;
        if (Gear == Gear.P) resist += ParkingHold;
        if (Gear is Gear.D or Gear.R)
        {
            float way = Gear == Gear.D ? 1 : -1, along = Speed * way;
            float pull = controls.Throttle * EnginePull(along);
            if (Gear == Gear.R) pull *= Math.Clamp(ReverseLimit - along, 0, 1);
            push += way * (pull + CreepForce * Math.Clamp(1 - along / CreepSpeed, 0, 1));
            // 엔진 브레이크
            resist += 0.7f * (1 - controls.Throttle) * Math.Clamp((along - CreepSpeed) / 3, 0, 1);
        }
        // 저항은 차를 멈출 뿐 반대로 밀지 않는다. 그래서 브레이크를 아무리 밟아도 후진하지 않는다.
        Speed = Mathf.MoveToward(Speed + push * dt, 0, resist * dt);

        float yawLimit = TireGrip / MathF.Max(MathF.Abs(Speed), 0.1f);
        YawRate = Math.Clamp(Speed * Curvature, -yawLimit, yawLimit);
        // 뒷바퀴는 옆으로 구르지 않으므로 뒷차축을 앞뒤로만 옮기고 앞을 돌린다.
        var rear = Position + Forward * (Speed * dt - WheelBase / 2);
        Forward = Forward.Rotated(YawRate * dt).Normalized();
        Position = rear + Forward * WheelBase / 2;
    }

    /// 차체와 겹친 장애물과 다닐 수 있는 범위의 끝에서 차를 밀어내고, 부딪친 만큼 속도를 줄인다.
    public void Collide(Place place)
    {
        foreach (float offset in new[] { -1.35f, 0, 1.35f })
        {
            foreach (var o in place.Obstacles(Position + Forward * offset, 4))
            {
                var away = Position + Forward * offset - o.Center;
                float overlap = o.Radius + BodyRadius - away.Length();
                if (overlap > 0) PushOut(offset, away.Normalized(), overlap, o.Velocity);
            }
            var body = Position + Forward * offset;
            var road = place.Track.Nearest(body.X, body.Y);
            if (road.Distance > place.DriveLimit)
                PushOut(offset, -MathF.Sign(road.Lateral) * place.Track.RightAt(road.Along), road.Distance - place.DriveLimit, Vector2.Zero);
        }
    }

    /// offset은 차 가운데에서 부딪친 자리까지의 앞쪽 거리. 끝이 밀리면 차체가 돌아 벽을 타고 미끄러진다.
    private void PushOut(float offset, Vector2 normal, float depth, Vector2 velocity)
    {
        Position += normal * depth;
        Forward = Forward.Rotated(offset * Forward.Cross(normal) * depth / (offset * offset + 1)).Normalized();
        float closing = (Forward * Speed - velocity).Dot(normal);
        if (closing < 0) Speed -= closing * Forward.Dot(normal);
    }
}
