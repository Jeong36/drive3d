using System;
using System.Collections.Generic;
using Godot;

namespace Drive3D;

/// 도심을 오가는 다른 차들. 주인공 차와 같은 차로의 앞뒤 차는 간격을 지키며 함께 달린다.
public partial class Traffic : Node3D
{
    private static readonly string[] Paints = { "0d0e14", "8d1230", "c7cad2", "d9a514", "123c5c", "2a1a46", "0f5a50", "5b5f68" };

    private sealed class Vehicle
    {
        public required Node3D Node;
        public float Along, Speed, Lane;
        /// 0이 아니면 주인공 차에서 이만큼 떨어진 자리를 지킨다.
        public float Gap;
    }

    private readonly City _city;
    private readonly Car _player;
    private readonly List<Vehicle> _vehicles = new();
    private float _time;

    public Traffic(City city, Car player)
    {
        (_city, _player) = (city, player);
        var random = new Random(7);
        void Add(float lane, float speed, float along, float gap = 0)
        {
            var node = new MeshInstance3D { Mesh = CityKit.Model(random.NextSingle() < 0.72f ? "car" : "van"), VisibilityRangeEnd = 260 };
            node.SetInstanceShaderParameter("paint", new Color(Paints[random.Next(Paints.Length)]));
            AddChild(node);
            _vehicles.Add(new Vehicle { Node = node, Lane = lane, Speed = speed, Along = along, Gap = gap });
        }
        Add(City.LaneWidth * 0.5f, 0, 0, 30);
        Add(City.LaneWidth * 0.5f, 0, 0, -19);
        // 차로마다 속도가 같아 서로 부딪치지 않는다.
        foreach (var (lane, speed, spacing) in new[] { (1.5f, 9.5f, 62f), (-0.5f, -13f, 55f), (-1.5f, -10.5f, 70f) })
            for (float s = 0; s < city.Track.Length - spacing * 0.7f; s += spacing * (0.7f + 0.6f * random.NextSingle()))
                Add(lane * City.LaneWidth, speed, s);
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += (float)delta;
        var track = _city.Track;
        foreach (var v in _vehicles)
        {
            v.Along = v.Gap == 0
                ? Mathf.PosMod(v.Along + v.Speed * (float)delta, track.Length)
                : _player.Along + v.Gap + 4 * MathF.Sin(_time * 0.21f + v.Gap);
            var forward = track.TangentAt(v.Along);
            var right = new Vector2(-forward.Y, forward.X);
            var p = track.PointAt(v.Along) + right * v.Lane;
            float ahead = track.Nearest(p.X + forward.X * 2, p.Y + forward.Y * 2).Height, behind = track.Nearest(p.X - forward.X * 2, p.Y - forward.Y * 2).Height;
            float turn = v.Speed < 0 ? Mathf.Pi : 0, pitch = MathF.Atan2(ahead - behind, 4) * (v.Speed < 0 ? -1 : 1);
            v.Node.Transform = new Transform3D(
                new Basis(Vector3.Up, MathF.Atan2(-forward.X, -forward.Y) + turn) * new Basis(Vector3.Right, pitch), new Vector3(p.X, (ahead + behind) / 2, p.Y));
        }
    }
}
