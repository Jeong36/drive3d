using System;
using Godot;

namespace Drive3D;

/// 눌림과 뗌뿐인 키를 발과 손의 움직임처럼 서서히 바뀌는 페달과 핸들로 옮긴다.
/// 왼손은 핸들과 변속 레버, 오른손은 실제 페달처럼 왼쪽이 브레이크, 오른쪽이 엑셀이다.
public static class KeyboardDriver
{
    public static Controls Drive(Vehicle vehicle, float dt)
    {
        var now = vehicle.Controls;
        float speed = MathF.Abs(vehicle.Speed);
        return new Controls(
            Pedal(now.Throttle, Input.IsPhysicalKeyPressed(Key.L), 1.6f, dt),
            Pedal(now.Brake, Input.IsPhysicalKeyPressed(Key.K), 2.2f, dt),
            Steer(now.Steer, (Input.IsPhysicalKeyPressed(Key.D) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.A) ? 1 : 0), speed, dt));
    }

    private static float Pedal(float now, bool held, float press, float dt) => Mathf.MoveToward(now, held ? 1 : 0, (held ? press : 5) * dt);

    private static float Steer(float now, int turn, float speed, float dt)
    {
        // 키는 살짝 꺾을 수 없으므로, 빠를수록 끝까지 꺾어도 핸들이 적게 돌게 한다.
        float limit = MathF.Min(Vehicle.MaxSteer, MathF.Atan(Vehicle.WheelBase * 4.5f / MathF.Max(speed * speed, 0.01f)));
        if (turn == 0)
            // 손을 놓으면 굴러가는 바퀴가 핸들을 되돌린다. 서 있으면 그대로 있다.
            return Mathf.MoveToward(now, 0, MathF.Max(limit, MathF.Abs(now)) * 2 * MathF.Min(speed / 3, 1) * dt);
        float rate = MathF.Max(limit, MathF.Abs(now)) * (now * turn < 0 ? 2.5f : 1.3f);
        return Mathf.MoveToward(now, turn * limit, rate * dt);
    }
}
