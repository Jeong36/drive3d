using System;
using System.Collections.Generic;
using Godot;

namespace Drive3D;

/// 스캔한 나무, 풀, 바위로 채운 숲. 나무는 가까우면 메시, 멀면 8방향 그림으로 그린다.
public static class ForestScenery
{
    private const float MeshRange = 38, ImpostorTile = 48;

    private sealed record Tree(string Name, float Width, float Height, float Scale, bool HasMesh, Color Tint);

    // 폭과 높이는 bake_foliage.py가 출력한 IMPOSTOR 값.
    private static readonly Color FirTint = new(0.66f, 0.80f, 0.62f), LeafTint = new(0.60f, 0.66f, 0.36f);
    private static readonly Tree[] Firs =
    {
        new("fir_a", 9.626f, 19.252f, 1, true, FirTint),
        new("fir_b", 7.135f, 14.271f, 1.1f, true, FirTint),
        new("fir_c", 7.371f, 14.741f, 1.1f, true, FirTint),
    };
    private static readonly Tree[] Saplings =
    {
        new("sapling_a", 6.009f, 12.017f, 0.8f, true, FirTint),
        new("sapling_b", 5.805f, 11.611f, 0.7f, true, FirTint),
        new("sapling_c", 4.952f, 9.903f, 0.7f, true, FirTint),
    };
    private static readonly Tree Broadleaf = new("broadleaf", 5.908f, 11.817f, 2f, false, LeafTint);

    private static readonly Dictionary<string, Material> Materials = new();
    private static readonly Dictionary<string, Mesh> Meshes = new();

    public static Node3D Build(Forest forest)
    {
        var root = new Node3D { Name = "ForestScenery" };
        PlantTrees(root, forest);

        var grass = new[] { Load("foliage/grass_a.glb"), Load("foliage/grass_b.glb"), Load("foliage/grass_c.glb") };
        var ferns = LoadAll("rocks/fern_02/fern_02.gltf");
        var rocks = LoadAll("rocks/rock_moss_set_01/rock_moss_set_01.gltf");
        var shrubs = new[] { Load("foliage/shrub_a.glb"), Load("foliage/shrub_b.glb"), Load("foliage/shrub_c.glb"), Load("foliage/shrub_d.glb") };

        Scatter(root, forest, 0.72f, 14, 12, 40, false, (d, density, r) =>
        {
            if (d < 0.3f) return r < 0.4f ? (grass, 0.55f) : null;
            if (d < 2.3f) return null;
            float amount = d < 3.6f ? 0.85f : 0.55f + 0.4f * density;
            return r < amount ? (grass, d < 3 ? 0.8f : 1.25f) : null;
        });
        Scatter(root, forest, 1.9f, 30, 24, 70, true, (d, density, r) =>
            d < 3.4f ? null : r < 0.20f - 0.15f * density ? (ferns, 1.3f) : r > 0.90f ? (shrubs, 1.2f) : null);
        Scatter(root, forest, 3.1f, 40, 32, 110, true, (d, density, r) =>
            d < 3.1f ? null : r < 0.07f ? (rocks, d < 6 ? 0.7f : 1.6f) : null, solidRadius: 1.1f);
        return root;
    }

    private static void PlantTrees(Node3D root, Forest forest)
    {
        var far = new Instancer(ImpostorTile, 420, true);
        const float spacing = 5.2f;
        const int n = (int)(440 / spacing);
        for (int i = -n; i < n; i++)
            for (int j = -n; j < n; j++)
            {
                float x = (i + Noise.Hash(i, j, 71)) * spacing, z = (j + Noise.Hash(i, j, 72)) * spacing;
                var road = forest.Track.Nearest(x, z);
                float d = road.Distance, density = Noise.Value(x * 0.02f, z * 0.02f, 41), r = Noise.Hash(i, j, 73);
                if (d < 5.2f || d > 260 || r > (d < 9 ? 0.35f : 0.42f) + 0.4f * density) continue;

                float kind = Noise.Hash(i, j, 74), pick = Noise.Hash(i, j, 75);
                var tree = kind < 0.5f ? Firs[(int)(pick * 3)] : kind < 0.82f || d < 16 ? Saplings[(int)(pick * 3)] : Broadleaf;
                float scale = tree.Scale * (0.8f + 0.45f * Noise.Hash(i, j, 76));
                var at = new Transform3D(new Basis(Vector3.Up, Noise.Hash(i, j, 77) * Mathf.Tau).Scaled(Vector3.One * scale),
                    new Vector3(x, forest.HeightAt(x, z, road) - 0.12f, z));

                forest.Solids.Add(new Obstacle(new Vector2(x, z), 0.35f * scale));

                if (d < MeshRange + 6 && tree.HasMesh)
                {
                    root.AddChild(new MeshInstance3D { Mesh = Load($"foliage/{tree.Name}.glb"), Transform = at, VisibilityRangeEnd = MeshRange });
                    root.AddChild(new MeshInstance3D { Mesh = Impostor(tree), Transform = at, VisibilityRangeBegin = MeshRange });
                    continue;
                }
                far.Add(Impostor(tree), at);
            }
        far.AddTo(root);
    }

    /// solidRadius는 크기 1일 때 차를 막는 반지름. 0이면 밟고 지나간다.
    private static void Scatter(Node3D root, Forest forest, float spacing, float reach, float tileSize, float range, bool shadow,
        Func<float, float, float, (Mesh[] Meshes, float Scale)?> pick, float solidRadius = 0)
    {
        var items = new Instancer(tileSize, range, shadow);
        int n = (int)(290 / spacing), seed = (int)(spacing * 100);
        for (int i = -n; i < n; i++)
            for (int j = -n; j < n; j++)
            {
                float x = (i + Noise.Hash(i, j, seed)) * spacing, z = (j + Noise.Hash(i, j, seed + 1)) * spacing;
                var road = forest.Track.Nearest(x, z);
                if (road.Distance > reach) continue;
                float density = Noise.Value(x * 0.05f, z * 0.05f, 42);
                if (pick(road.Distance, density, Noise.Hash(i, j, seed + 2)) is not { } choice) continue;
                var mesh = choice.Meshes[(int)(Noise.Hash(i, j, seed + 3) * choice.Meshes.Length)];
                float scale = choice.Scale * (0.7f + 0.6f * Noise.Hash(i, j, seed + 4));
                if (solidRadius > 0) forest.Solids.Add(new Obstacle(new Vector2(x, z), solidRadius * scale));
                items.Add(mesh, new Transform3D(new Basis(Vector3.Up, Noise.Hash(i, j, seed + 5) * Mathf.Tau).Scaled(Vector3.One * scale),
                    new Vector3(x, forest.HeightAt(x, z, road) - 0.02f, z)));
            }
        items.AddTo(root);
    }

    private static Mesh Impostor(Tree tree)
    {
        if (Meshes.TryGetValue(tree.Name + "#", out var cached)) return cached;
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/impostor.gdshader") };
        material.SetShaderParameter("albedo_tex", GD.Load<Texture2D>($"res://assets/foliage/{tree.Name}_albedo.png"));
        material.SetShaderParameter("normal_tex", GD.Load<Texture2D>($"res://assets/foliage/{tree.Name}_normal.png"));
        material.SetShaderParameter("tint", new Vector3(tree.Tint.R, tree.Tint.G, tree.Tint.B));
        float w = tree.Width, h = tree.Height;
        return Meshes[tree.Name + "#"] = new QuadMesh
        {
            Size = new Vector2(w, h),
            CenterOffset = new Vector3(0, h / 2, 0),
            Material = material,
            // 판이 카메라를 따라 돌아도 잘리지 않도록 컬링 범위를 넓힌다.
            CustomAabb = new Aabb(new Vector3(-w / 2, 0, -w / 2), new Vector3(w, h, w)),
        };
    }

    private static Mesh Load(string path) => LoadAll(path)[0];

    private static Mesh[] LoadAll(string path)
    {
        var scene = GD.Load<PackedScene>($"res://assets/{path}").Instantiate();
        var result = new List<Mesh>();
        foreach (var node in scene.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = ((MeshInstance3D)node).Mesh;
            string id = $"{path}:{node.Name}";
            if (!Meshes.ContainsKey(id))
            {
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                    if (mesh.SurfaceGetMaterial(s) is BaseMaterial3D m) mesh.SurfaceSetMaterial(s, Restyle(m, path));
                Meshes[id] = mesh;
            }
            result.Add(Meshes[id]);
        }
        scene.Free();
        return result.ToArray();
    }

    /// 투명 잎이 있는 재질을 바람과 투과광이 있는 셰이더로 바꾼다. 이름이 같은 재질은 함께 쓴다.
    private static Material Restyle(BaseMaterial3D source, string path)
    {
        if (path.Contains("rock_moss")) return source;
        string name = source.ResourceName;
        if (Materials.TryGetValue(name, out var done)) return done;

        bool grass = path.Contains("grass"), fir = path.Contains("fir") || path.Contains("sapling");
        bool leafy = !name.Contains("bark") && !name.Contains("trunk") && !name.Contains("dead") && !name.EndsWith("branches");
        var tint = !leafy ? new Vector3(0.9f, 0.85f, 0.8f)
            : fir ? new Vector3(FirTint.R, FirTint.G, FirTint.B)
            : grass ? new Vector3(1.75f, 1.95f, 0.95f) : new Vector3(1.2f, 1.3f, 0.85f);
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/foliage.gdshader") };
        material.SetShaderParameter("albedo_tex", source.AlbedoTexture);
        material.SetShaderParameter("tint", tint);
        material.SetShaderParameter("translucency", leafy ? tint * (fir ? 0.5f : 0.8f) : Vector3.Zero);
        material.SetShaderParameter("recolor", new Vector3(0.115f, 0.175f, 0.036f));
        material.SetShaderParameter("recolor_amount", fir && leafy ? 0.8f : 0f);
        material.SetShaderParameter("soft_normal", leafy ? 1.2f : 0f);
        material.SetShaderParameter("wind", fir ? 0.006f : grass ? 0.10f : 0.03f);
        material.SetShaderParameter("shrink_end", grass ? 40f : 0f);
        return Materials[name] = material;
    }
}
