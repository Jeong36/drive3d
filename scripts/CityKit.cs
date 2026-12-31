using System;
using System.Collections.Generic;
using Godot;

namespace Drive3D;

/// 도심을 짓는 부품. 늘려 쓰는 단위 상자와 Blender에서 만든 소품.
public static class CityKit
{
    private static readonly Dictionary<string, (string Tint, float Glow, float Rough)> Finishes = new()
    {
        ["paint"] = ("ffffff", 0, 0.25f), ["glass"] = ("07080d", 0, 0.12f), ["tyre"] = ("0a0a0b", 0, 0.9f), ["rim"] = ("55585f", 0, 0.4f),
        ["head"] = ("fff2d8", 3.2f, 0.4f), ["tail"] = ("ff0a18", 3.2f, 1), ["plate"] = ("8a7f58", 0.15f, 0.6f), ["accent"] = ("22d8ff", 2.2f, 0.4f),
        ["trousers"] = ("14151c", 0, 0.9f), ["coat"] = ("ffffff", 0, 0.7f), ["skin"] = ("a87a62", 0, 0.7f), ["hair"] = ("16121a", 0, 0.8f),
        ["metal"] = ("23252d", 0, 0.5f), ["lamp"] = ("ffd9a0", 3.5f, 0.5f), ["beacon"] = ("ff2020", 3f, 0.5f), ["vending"] = ("9fd8ff", 0.75f, 0.4f),
    };
    private static readonly Dictionary<string, Material> Materials = new();
    private static readonly Dictionary<string, Mesh> Meshes = new();

    /// 바닥 가운데가 원점인 1m 상자. 옆면의 UV는 밖에서 볼 때 왼쪽 위가 (0,0)이다.
    public static Mesh Box(string material)
    {
        if (Meshes.TryGetValue("box:" + material, out var done)) return done;
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<int>();
        foreach (var n in new[] { Vector3.Right, Vector3.Left, Vector3.Back, Vector3.Forward, Vector3.Up, Vector3.Down })
        {
            var up = MathF.Abs(n.Y) > 0.5f ? Vector3.Forward : Vector3.Up;
            var right = up.Cross(n);
            int i = positions.Count;
            foreach (var (u, v) in new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 1f) })
            {
                positions.Add(n * 0.5f + right * (u - 0.5f) + up * (0.5f - v) + Vector3.Up * 0.5f);
                normals.Add(n);
                uvs.Add(new Vector2(u, v));
            }
            indices.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        return Meshes["box:" + material] = Surface(positions, normals, uvs, null, indices, Find(material));
    }

    public static ArrayMesh Surface(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<Color>? colors, List<int> indices, Material material)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = positions.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        if (colors != null) arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    /// `assets/city`의 모형. variant가 다르면 색을 달리 칠할 수 있도록 메시를 따로 만든다.
    public static Mesh Model(string name, string? coat = null)
    {
        string id = name + coat;
        if (Meshes.TryGetValue(id, out var done)) return done;
        var scene = GD.Load<PackedScene>($"res://assets/city/{name}.glb").Instantiate();
        var mesh = (Mesh)((MeshInstance3D)scene.FindChildren("*", "MeshInstance3D", true, false)[0]).Mesh.Duplicate();
        scene.Free();
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            string part = mesh.SurfaceGetMaterial(s).ResourceName;
            mesh.SurfaceSetMaterial(s, part == "coat" && coat != null ? Paint(coat, 0, 0.7f) : Find(part));
        }
        return Meshes[id] = mesh;
    }

    public static Material Find(string name)
    {
        if (Materials.TryGetValue(name, out var done)) return done;
        if (Finishes.TryGetValue(name, out var f))
        {
            var paint = Paint(f.Tint, f.Glow, f.Rough);
            paint.SetShaderParameter("instance_tint", name == "paint");
            return Materials[name] = paint;
        }
        var m = new ShaderMaterial { Shader = GD.Load<Shader>($"res://shaders/city_{name switch { "koi" => "hologram", _ => name }}.gdshader") };
        if (name is "sign" or "screen") m.SetShaderParameter("signs", GD.Load<Texture2D>("res://assets/city/signs.png"));
        return Materials[name] = m;
    }

    private static ShaderMaterial Paint(string tint, float glow, float rough)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/city_prop.gdshader") };
        m.SetShaderParameter("tint", new Color(tint));
        m.SetShaderParameter("glow", glow);
        m.SetShaderParameter("roughness", rough);
        return m;
    }
}
