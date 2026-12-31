using System;
using Godot;

namespace Drive3D;

/// 차로를 따라 스스로 달리는 운전자. 사람과 똑같이 페달과 핸들만 쓴다.
public static class Autopilot
{
    public static Controls Drive(Vehicle vehicle, Place place, float along, float grade, float speedScale)
    {
        var track = place.Track;
        float speed = vehicle.Speed;

        float sharpest = 0.001f;
        for (float ahead = 0; ahead <= 24; ahead += 4)
            sharpest = MathF.Max(sharpest, MathF.Abs(track.CurvatureAt(along + ahead)));
        float target = Math.Clamp(MathF.Sqrt(place.CornerGrip / sharpest), 5.5f, place.CruiseSpeed) * (1 - 0.8f * grade) * speedScale;
        target = MathF.Min(target, MathF.Max(0, (ClearAhead(place, along) - 7) * 0.5f));

        float accel = Math.Clamp((target - speed) * 0.8f, -5, 1.8f) + 9.8f * grade + 0.2f;
        float throttle = Math.Clamp(accel / Vehicle.EnginePull(speed), 0, 1);
        float brake = target < 0.5f ? 0.5f : Math.Clamp(-accel / Vehicle.BrakePower, 0, 1);

        // 뒷차축에서 앞쪽 차로의 한 점을 지나는 원을 따라 핸들을 꺾는다.
        float reach = 4 + 0.4f * MathF.Abs(speed);
        var aim = track.LanePoint(along + reach, place.LaneOffset) - (vehicle.Position - vehicle.Forward * Vehicle.WheelBase / 2);
        float steer = MathF.Atan(2 * Vehicle.WheelBase * vehicle.Forward.Cross(aim) / aim.LengthSquared());
        return new Controls(throttle, brake, Math.Clamp(steer, -Vehicle.MaxSteer, Vehicle.MaxSteer));
    }

    private static float ClearAhead(Place place, float along)
    {
        const float sight = 45;
        for (float d = 4; d < sight; d += 1.5f)
            if (place.LaneBlocked(along + d)) return d;
        return sight;
    }
}
