using System.Collections.Generic;
using Godot;

namespace Drive3D;

/// 같은 메시를 구역별 MultiMesh로 묶어, 시야 밖이나 먼 구역은 통째로 건너뛰게 한다. range가 0이면 거리 제한이 없다.
public sealed class Instancer(float tileSize, float range, bool shadow)
{
    private readonly Dictionary<(Mesh, Vector2I), List<(Transform3D At, Color Custom)>> _tiles = new();

    public void Add(Mesh mesh, Transform3D at, Color custom = default)
    {
        var key = (mesh, new Vector2I(Mathf.FloorToInt(at.Origin.X / tileSize), Mathf.FloorToInt(at.Origin.Z / tileSize)));
        if (!_tiles.TryGetValue(key, out var list)) _tiles[key] = list = new();
        list.Add((at, custom));
    }

    public void AddTo(Node3D root)
    {
        foreach (var ((mesh, tile), items) in _tiles)
        {
            var origin = new Vector3((tile.X + 0.5f) * tileSize, items[0].At.Origin.Y, (tile.Y + 0.5f) * tileSize);
            var multi = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh, InstanceCount = items.Count,
            };
            for (int i = 0; i < items.Count; i++)
            {
                multi.SetInstanceTransform(i, items[i].At.Translated(-origin));
                multi.SetInstanceCustomData(i, items[i].Custom);
            }
            root.AddChild(new MultiMeshInstance3D
            {
                Multimesh = multi,
                Position = origin,
                VisibilityRangeEnd = range > 0 ? range + tileSize * 0.7f : 0,
                CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }
}
