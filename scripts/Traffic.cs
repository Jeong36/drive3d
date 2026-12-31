using System;
using System.Collections.Generic;
using Godot;

namespace Drive3D;

/// 도심을 오가는 다른 차들. 저마다 차로를 지키고, 같은 차로 앞쪽의 차와 주인공 차 뒤에서는 속도를 줄인다.
public partial class Traffic : Node3D
{
    private static readonly string[] Paints = { "0d0e14", "8d1230", "c7cad2", "d9a514", "123c5c", "2a1a46", "0f5a50", "5b5f68" };
    private const float HalfLength = 2.4f, HalfWidth = 1;

    private sealed class Rider
    {
        public required Node3D Node;
        /// Way는 도로 방향으로 달리면 1, 마주 오면 -1.
        public required float Lane, Cruise, Way;
        public float Along, Speed;
        public Vector2 Position, Forward;
    }

    private readonly City _city;
    private readonly Car _player;
    private readonly List<Rider> _vehicles = new();

    public Traffic(City city, Car player)
    {
        (_city, _player) = (city, player);
        var random = new Random(7);
        foreach (var (lane, cruise, way, spacing) in new[] { (0.5f, 12f, 1, 58f), (1.5f, 9.5f, 1, 62f), (-0.5f, 13f, -1, 55f), (-1.5f, 10.5f, -1, 70f) })
            for (float s = 0; s < city.Track.Length - spacing * 0.7f; s += spacing * (0.7f + 0.6f * random.NextSingle()))
            {
                float fromPlayer = MathF.Abs(Mathf.PosMod(s - player.Road.Along + city.Track.Length / 2, city.Track.Length) - city.Track.Length / 2);
                if (lane == 0.5f && fromPlayer < 28) continue;
                var node = new MeshInstance3D { Mesh = CityKit.Model(random.NextSingle() < 0.72f ? "car" : "van"), VisibilityRangeEnd = 260 };
                node.SetInstanceShaderParameter("paint", new Color(Paints[random.Next(Paints.Length)]));
                AddChild(node);
                var v = new Rider { Node = node, Lane = lane * City.LaneWidth, Cruise = cruise, Way = way, Along = s, Speed = cruise };
                Place(v);
                _vehicles.Add(v);
            }
    }

    public IEnumerable<Obstacle> Obstacles(Vector2 at, float within)
    {
        foreach (var v in _vehicles)
        {
            if (v.Position.DistanceTo(at) > within + HalfLength) continue;
            foreach (float offset in new[] { HalfWidth - HalfLength, 0, HalfLength - HalfWidth })
            {
                var center = v.Position + v.Forward * offset;
                if (center.DistanceTo(at) < within) yield return new Obstacle(center, HalfWidth, v.Forward * v.Speed);
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        foreach (var v in _vehicles)
        {
            float target = Math.Clamp((GapAhead(v) - 3) * 0.5f, 0, v.Cruise);
            v.Speed = Mathf.MoveToward(v.Speed, target, (target < v.Speed ? 8 : 2) * dt);
            v.Along = Mathf.PosMod(v.Along + v.Way * v.Speed * dt, _city.Track.Length);
            Place(v);
        }
    }

    /// 같은 차로에서 바로 앞에 있는 차의 뒤 범퍼까지의 거리.
    private float GapAhead(Rider v)
    {
        float Ahead(float along) => Mathf.PosMod((along - v.Along) * v.Way, _city.Track.Length);
        float gap = float.MaxValue;
        foreach (var other in _vehicles)
            if (other != v && other.Lane == v.Lane) gap = MathF.Min(gap, Ahead(other.Along) - 2 * HalfLength);
        if (MathF.Abs(_player.Road.Lateral - v.Lane) < 2.1f)
            gap = MathF.Min(gap, Ahead(_player.Road.Along) - HalfLength - Vehicle.HalfLength);
        return gap;
    }

    private void Place(Rider v)
    {
        var track = _city.Track;
        v.Position = track.LanePoint(v.Along, v.Lane);
        v.Forward = track.TangentAt(v.Along) * v.Way;
        Vector2 nose = v.Position + v.Forward * 2, tail = v.Position - v.Forward * 2;
        float ahead = track.Nearest(nose.X, nose.Y).Height, behind = track.Nearest(tail.X, tail.Y).Height;
        v.Node.Transform = new Transform3D(
            new Basis(Vector3.Up, MathF.Atan2(-v.Forward.X, -v.Forward.Y)) * new Basis(Vector3.Right, MathF.Atan2(ahead - behind, 4)),
            new Vector3(v.Position.X, (ahead + behind) / 2, v.Position.Y));
    }
}
