using System.Collections.Generic;
using Godot;

namespace Drive3D;

/// 차가 뚫고 지나갈 수 없는, 위에서 본 원.
public readonly record struct Obstacle(Vector2 Center, float Radius, Vector2 Velocity = default);

/// 움직이지 않는 장애물을 칸마다 나누어 담아 가까운 것만 빨리 찾는다.
public sealed class ObstacleGrid
{
    private const float CellSize = 8;
    private readonly Dictionary<Vector2I, List<Obstacle>> _cells = new();

    public void Add(Obstacle o)
    {
        var cell = CellOf(o.Center);
        if (!_cells.TryGetValue(cell, out var list)) _cells[cell] = list = new List<Obstacle>();
        list.Add(o);
    }

    /// 중심이 within 안에 있는 장애물.
    public IEnumerable<Obstacle> Near(Vector2 at, float within)
    {
        Vector2I lo = CellOf(at - Vector2.One * within), hi = CellOf(at + Vector2.One * within);
        for (int x = lo.X; x <= hi.X; x++)
            for (int y = lo.Y; y <= hi.Y; y++)
                if (_cells.TryGetValue(new Vector2I(x, y), out var list))
                    foreach (var o in list)
                        if (o.Center.DistanceSquaredTo(at) < within * within) yield return o;
    }

    private static Vector2I CellOf(Vector2 p) => (Vector2I)(p / CellSize).Floor();
}
