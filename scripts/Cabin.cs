using System.Collections.Generic;
using Godot;

namespace Drive3D;

/// Blender에서 만든 차량 내부. 재질 이름에 맞춰 소재를 입히고 룸미러와 후방카메라 화면을 단다.
public partial class Cabin : Node3D
{
    /// 보통은 소재의 결만 쓰고 색은 Tint로 칠한다. Photo면 소재 사진의 색에 Tint를 곱한다.
    private sealed record Finish(string? Texture, string Tint, float Size = 0.5f, float Rough = 1, float Bump = 1,
        float Metal = 0, float Coat = 0, float Glow = 0, bool Photo = false);

    private static readonly Dictionary<string, Finish> Finishes = new()
    {
        ["leather"] = new("fabric_leather_02", "343436", 0.7f, 0.8f),
        ["leather_dark"] = new("brown_leather", "272729", 0.6f, 0.85f),
        ["piping"] = new(null, "c9ab7c", Rough: 0.7f),
        ["visor"] = new("denim_fabric", "38383a", 0.25f, 1, 0.4f),
        ["vinyl"] = new("brown_leather", "2b2b2d", 0.3f, 0.75f),
        ["stitch"] = new(null, "8c7656", Rough: 0.8f),
        ["gap"] = new(null, "0c0b0b", Rough: 0.9f),
        ["frit"] = new(null, "0e0e10", Rough: 0.4f),
        ["mirror_glass"] = new(null, "5d7380", Rough: 0.15f),
        ["dash"] = new("brown_leather", "363637", 0.35f, 0.8f),
        ["plastic"] = new("dirty_carpet", "303032", 0.12f, 0.62f, 0.25f),
        ["trim"] = new("dirty_carpet", "39393b", 0.12f, 0.7f, 0.2f),
        ["headliner"] = new("denim_fabric", "3c3c3e", 0.25f, 1, 0.5f),
        ["carpet"] = new("dirty_carpet", "2a2a2b", 0.5f),
        ["belt"] = new("denim_fabric", "4a4a48", 0.08f, 0.8f),
        ["paint"] = new(null, "39493a", Rough: 0.42f, Coat: 0.8f),
        ["chrome"] = new(null, "c4c2bc", Rough: 0.22f, Metal: 1),
        ["rubber"] = new(null, "1b1a19", Rough: 0.85f),
        ["wood"] = new("brown_leather", "e0a878", 1.5f, 0.35f, 0.1f, Coat: 0.6f, Photo: true),
        ["dial"] = new(null, "101010", Rough: 0.35f),
        ["needle"] = new(null, "e0451f", Glow: 0.4f),
        ["mark"] = new(null, "e6dfcc", Glow: 0.15f),
        ["display"] = new(null, "e39a3a", Rough: 0.3f, Glow: 0.7f),
        ["lens"] = new(null, "e8e4d8", Rough: 0.3f),
        ["jacket"] = new("denim_fabric", "a9a18a", 0.45f, 1, 1.2f, Photo: true),
        ["skin"] = new(null, "b98263", Rough: 0.6f),
        ["hair"] = new("dirty_carpet", "4a3a30", 0.06f, 0.8f, 1.5f),
        ["cap"] = new("denim_fabric", "6d6a4c", 0.2f, 1, 0.8f),
        ["glove"] = new("brown_leather", "8d7a6c", 0.3f, 1, Photo: true),
    };

    private readonly SubViewport _mirrorView = new() { Size = new Vector2I(512, 144), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
    private readonly Camera3D _mirrorCamera = new() { Fov = 17, Near = 0.3f, Far = 260, Current = true, CullMask = Layers.World };

    private const float RearCameraHeight = 1.0f, RearCameraTilt = 0.45f, RearCameraFov = 80;
    private static readonly Vector2 ScreenSize = new(0.216f, 0.122f);
    private readonly SubViewport _rearView = new() { Size = new Vector2I(256, 144), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
    private readonly Camera3D _rearCamera = new() { Fov = RearCameraFov, Near = 0.1f, Far = 120, Current = true, CullMask = Layers.World };
    private readonly ShaderMaterial _screen = new();
    private bool _reversing;

    private Node3D _steering = null!;
    private Node3D _mirror = null!;

    private readonly List<(ShaderMaterial Material, float Glow)> _lit = new();

    /// 계기와 화면이 스스로 내는 빛의 배율.
    public float InstrumentGlow
    {
        set { foreach (var (material, glow) in _lit) material.SetShaderParameter("glow", glow * value); }
    }

    public float SteeringAngle { set => _steering.Rotation = new Vector3(-0.42f, 0, value); }

    public override void _Ready()
    {
        var ao = GD.Load<Texture2D>("res://assets/cabin/cabin_ao.png");
        AddChild(new MeshInstance3D { Mesh = LoadMesh("cabin", ao), Layers = Layers.Cabin });
        _steering = new MeshInstance3D { Mesh = LoadMesh("wheel", null), Layers = Layers.Cabin, Position = new Vector3(-0.37f, 1.115f, -0.375f) };
        AddChild(_steering);

        _mirrorView.World3D = GetViewport().FindWorld3D();
        _mirrorView.AddChild(_mirrorCamera);
        AddChild(_mirrorView);
        var glass = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/mirror.gdshader") };
        glass.SetShaderParameter("view", _mirrorView.GetTexture());
        // build_cabin.py의 MIRROR와 같은 자리와 기울기.
        var mirrorBasis = Basis.FromEuler(new Vector3(0.10f, 0.10f, 0));
        _mirror = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(0.242f, 0.062f), Material = glass },
            Layers = Layers.Cabin,
            Position = new Vector3(0, 1.722f, -0.500f) + mirrorBasis * new Vector3(0, 0, 0.0105f),
            Basis = mirrorBasis,
        };
        AddChild(_mirror);
        AddRearScreen();
    }

    /// 가운데 송풍구와 오디오 앞에 덧단 화면.
    private void AddRearScreen()
    {
        _rearView.World3D = GetViewport().FindWorld3D();
        _rearView.AddChild(_rearCamera);
        AddChild(_rearView);
        _screen.Shader = GD.Load<Shader>("res://shaders/rear_camera.gdshader");
        _screen.SetShaderParameter("view", _rearView.GetTexture());
        _screen.SetShaderParameter("camera_height", RearCameraHeight);
        _screen.SetShaderParameter("camera_tilt", RearCameraTilt);
        float extent = Mathf.Tan(Mathf.DegToRad(RearCameraFov / 2));
        _screen.SetShaderParameter("view_extent", new Vector2(extent * _rearView.Size.X / _rearView.Size.Y, extent));

        var mount = new Node3D { Position = new Vector3(0, 1.022f, -0.452f), Rotation = new Vector3(-0.2f, 0, 0) };
        mount.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(ScreenSize.X + 0.014f, ScreenSize.Y + 0.014f, 0.014f), Material = Material("plastic") },
            Layers = Layers.Cabin,
        });
        mount.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = ScreenSize, Material = _screen }, Layers = Layers.Cabin, Position = new Vector3(0, 0, 0.0075f) });
        AddChild(mount);
    }

    public void ShowRearCamera(bool reversing, float curvature)
    {
        _reversing = reversing;
        _screen.SetShaderParameter("on", reversing);
        _screen.SetShaderParameter("curvature", curvature);
    }

    public override void _Process(double delta)
    {
        // 거울과 후방 화면은 작아서 번갈아 두 프레임에 한 번만 그려도 티가 나지 않는다.
        if (!Visible) return;
        if (Engine.GetProcessFrames() % 2 != 0)
        {
            if (!_reversing) return;
            _rearView.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            _rearCamera.GlobalTransform = GlobalTransform * new Transform3D(
                new Basis(Vector3.Up, Mathf.Pi) * new Basis(Vector3.Right, -RearCameraTilt), new Vector3(0, RearCameraHeight, Vehicle.HalfLength));
            return;
        }
        _mirrorView.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        // 실제 거울처럼 뒤를 본다. 좌우 반전은 mirror.gdshader가 맡는다.
        _mirrorCamera.GlobalTransform = GlobalTransform * new Transform3D(new Basis(Vector3.Up, Mathf.Pi) * new Basis(Vector3.Right, -0.10f), new Vector3(0, 1.70f, 1.0f));
    }

    private Mesh LoadMesh(string name, Texture2D? ao)
    {
        var scene = GD.Load<PackedScene>($"res://assets/cabin/{name}.glb").Instantiate();
        var mesh = ((MeshInstance3D)scene.FindChildren("*", "MeshInstance3D", true, false)[0]).Mesh;
        scene.Free();
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            mesh.SurfaceSetMaterial(s, Material(mesh.SurfaceGetMaterial(s).ResourceName, ao));
        }
        return mesh;
    }

    private ShaderMaterial Material(string name, Texture2D? ao = null)
    {
        var f = Finishes[name];
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/cabin.gdshader") };
        if (f.Texture is { } t)
        {
            if (f.Photo)
                m.SetShaderParameter("albedo_tex", GD.Load<Texture2D>($"res://assets/cabin/{t}_diffuse.jpg"));
            m.SetShaderParameter("normal_tex", GD.Load<Texture2D>($"res://assets/cabin/{t}_nor_gl.jpg"));
            m.SetShaderParameter("arm_tex", GD.Load<Texture2D>($"res://assets/cabin/{t}_arm.jpg"));
        }
        if (ao != null) m.SetShaderParameter("ao_tex", ao);
        m.SetShaderParameter("tint", new Color(f.Tint));
        m.SetShaderParameter("texture_size", f.Size);
        m.SetShaderParameter("roughness", f.Rough);
        m.SetShaderParameter("bump", f.Bump);
        m.SetShaderParameter("metallic", f.Metal);
        m.SetShaderParameter("clearcoat", f.Coat);
        m.SetShaderParameter("glow", f.Glow);
        if (f.Glow > 0) _lit.Add((m, f.Glow));
        m.SetShaderParameter("outdoors", name is "paint" or "mirror_glass");
        return m;
    }
}
