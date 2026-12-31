using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Drive3D;

/// 숲의 땅. 꼭짓점을 공유하는 매끈한 메시이며 UV.x에 도로까지의 거리를 담는다.
public static class ForestTerrain
{
    private const float TileSize = 64;
    private const int TileRadius = 7;

    private sealed class Tile
    {
        private readonly Forest _forest;
        private readonly List<Vector3> _positions = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<int> _indices = new();
        private readonly Dictionary<Vector2, int> _shared = new();

        public Tile(Forest forest, float x, float z)
        {
            _forest = forest;
            Emit(x, z, TileSize);
        }

        private void Emit(float x, float z, float size)
        {
            float d = _forest.Track.Nearest(x + size / 2, z + size / 2).Distance;
            if (Splits(d, size))
            {
                float h = size / 2;
                Emit(x, z, h);
                Emit(x + h, z, h);
                Emit(x, z + h, h);
                Emit(x + h, z + h, h);
                return;
            }
            int a = Vertex(x, z), b = Vertex(x + size, z), c = Vertex(x + size, z + size), e = Vertex(x, z + size);
            _indices.AddRange(new[] { a, b, c, a, c, e });
            Skirt(x, z, size, a, b, 0, -1);
            Skirt(x, z, size, b, c, 1, 0);
            Skirt(x, z, size, c, e, 0, 1);
            Skirt(x, z, size, e, a, -1, 0);
        }

        /// 옆 칸이 더 잘게 쪼개지는 경계에서만 틈을 막는다.
        private void Skirt(float x, float z, float size, int p, int q, int dx, int dz)
        {
            float nx = x + dx * size + size / 2, nz = z + dz * size + size / 2;
            bool onTileEdge = MathF.Floor(nx / TileSize) != MathF.Floor((x + size / 2) / TileSize)
                              || MathF.Floor(nz / TileSize) != MathF.Floor((z + size / 2) / TileSize);
            if (!onTileEdge && !Splits(_forest.Track.Nearest(nx, nz).Distance, size)) return;
            var down = Vector3.Down * size * 0.4f;
            int p2 = Push(_positions[p] + down, _normals[p], _uvs[p]), q2 = Push(_positions[q] + down, _normals[q], _uvs[q]);
            _indices.AddRange(new[] { p, p2, q, q, p2, q2 });
        }

        private int Vertex(float x, float z)
        {
            if (_shared.TryGetValue(new Vector2(x, z), out int i)) return i;
            var road = _forest.Track.Nearest(x, z);
            float eps = Math.Clamp(road.Distance * 0.05f, 0.12f, 3f);
            float h = _forest.HeightAt(x, z, road);
            var normal = new Vector3(h - _forest.HeightAt(x + eps, z), eps, h - _forest.HeightAt(x, z + eps)).Normalized();
            return _shared[new Vector2(x, z)] = Push(new Vector3(x, h, z), normal, new Vector2(road.Distance, 0));
        }

        private int Push(Vector3 p, Vector3 n, Vector2 uv)
        {
            _positions.Add(p);
            _normals.Add(n);
            _uvs.Add(uv);
            return _positions.Count - 1;
        }

        public ArrayMesh Build(Material material)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _positions.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = _uvs.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(0, material);
            return mesh;
        }
    }

    /// 도로에 가까울수록 칸을 잘게 쪼갠다.
    private static bool Splits(float roadDistance, float size) => roadDistance - size * 0.7f < size switch
    {
        > 8 => float.MaxValue,
        > 4 => 130,
        > 2 => 50,
        > 1 => 22,
        > 0.5f => 8,
        > 0.25f => 2.8f,
        _ => float.MinValue,
    };

    public static Node3D Build(Forest forest)
    {
        const int side = TileRadius * 2;
        var tiles = new Tile[side * side];
        Parallel.For(0, tiles.Length, i =>
            tiles[i] = new Tile(forest, (i % side - TileRadius) * TileSize, (i / side - TileRadius) * TileSize));

        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/forest_ground.gdshader") };
        foreach (var (slot, name) in new[]
                 {
                     ("dirt", "rocky_trail_02"), ("mud", "brown_mud_03"), ("moss", "forrest_ground_01"),
                     ("leaf", "brown_mud_leaves_01"),
                 })
            foreach (var (suffix, map) in new[] { ("a", "diffuse"), ("n", "nor_gl"), ("r", "arm") })
                material.SetShaderParameter($"{slot}_{suffix}", GD.Load<Texture2D>($"res://assets/ground/{name}_{map}.jpg"));
        material.SetShaderParameter("rock_a", GD.Load<Texture2D>("res://assets/ground/rock_face_03_diffuse.jpg"));

        var root = new Node3D { Name = "ForestTerrain" };
        foreach (var t in tiles) root.AddChild(new MeshInstance3D { Mesh = t.Build(material) });
        return root;
    }
}
