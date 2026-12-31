using System;
using System.Collections.Generic;
using Godot;

namespace Drive3D;

/// 비가 갠 밤의 사이버펑크 도심. 왕복 4차로가 고층 건물 사이를 돈다.
public sealed class City : Place
{
    public const float LaneWidth = 3.5f, HalfRoad = 7, Curb = 0.15f;

    // 모퉁이를 둥글린 다각형이 도로 중심선이 된다.
    private static readonly Vector2[] Corners =
    {
        new(-230, -140), new(40, -205), new(255, -95), new(205, 95), new(45, 75), new(-45, 205), new(-255, 130),
    };
    private static readonly Vector2[] Outline = RoundedOutline(Corners, 58);

    private Traffic? _traffic;

    public override string Name => "사이버펑크 도심";
    public override string Palette => "city";
    public override Track Track { get; } = new(AlongOutline, (x, z) => 7 * Noise.Value(x * 0.0065f, z * 0.0065f, 91));
    public override float CruiseSpeed => 14.5f;
    public override float CornerGrip => 3f;
    /// 바퀴가 연석에 걸칠 수는 있어도 가로등과 행인이 있는 보도로는 올라가지 못한다.
    public override float DriveLimit => HalfRoad - 0.4f;
    public override float LaneOffset => LaneWidth / 2;
    public override Color CabinAmbient => new("6a5c96");
    public override float CabinAmbientEnergy => 1.5f;
    public override float InstrumentGlow => 2.2f;
    public override bool Headlights => true;

    public override Node3D Build(Car car)
    {
        var root = new Node3D { Name = "City" };
        new CityBuilder(this, root).Build();
        root.AddChild(_traffic = new Traffic(this, car));
        return root;
    }

    public override float HeightAt(float x, float z)
    {
        var road = Track.Nearest(x, z);
        return road.Height + 0.012f * Noise.Value(x * 0.7f, z * 0.7f, 92) + (road.Distance > HalfRoad ? Curb : 0);
    }

    public override IEnumerable<Obstacle> Obstacles(Vector2 at, float within) => _traffic?.Obstacles(at, within) ?? [];

    public override void SetSun(DirectionalLight3D sun) => sun.Visible = false;

    protected override Godot.Environment BuildEnvironment() => new()
    {
        BackgroundMode = Godot.Environment.BGMode.Sky,
        Sky = new Sky
        {
            SkyMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/city_sky.gdshader") },
            ProcessMode = Sky.ProcessModeEnum.Quality,
            RadianceSize = Sky.RadianceSizeEnum.Size128,
        },
        AmbientLightSource = Godot.Environment.AmbientSource.Sky,
        AmbientLightColor = new Color("5a4f9a"),
        AmbientLightSkyContribution = 0.4f,
        AmbientLightEnergy = 1.1f,
        TonemapMode = Godot.Environment.ToneMapper.Filmic,
        TonemapExposure = 1.1f,
        SsrEnabled = true,
        SsrMaxSteps = 96,
        SsrFadeIn = 0.1f,
        SsrFadeOut = 1.5f,
        SsrDepthTolerance = 0.8f,
        GlowEnabled = true,
        GlowIntensity = 0.7f,
        GlowBloom = 0.06f,
        GlowHdrThreshold = 0.9f,
        FogEnabled = true,
        FogLightColor = new Color("4a1f4e"),
        FogLightEnergy = 0.8f,
        FogDensity = 0.0052f,
        FogSkyAffect = 0,
        AdjustmentEnabled = true,
        AdjustmentContrast = 1.08f,
        AdjustmentSaturation = 1.12f,
    };

    private static Vector2 AlongOutline(float t)
    {
        float f = t * Outline.Length;
        int i = (int)f;
        return Outline[i % Outline.Length].Lerp(Outline[(i + 1) % Outline.Length], f - i);
    }

    /// 곧은 길에서 굽은 길로 곡률이 서서히 바뀌도록, 모퉁이마다 2차 곡선으로 잇고 간격을 고르게 나눈다.
    private static Vector2[] RoundedOutline(Vector2[] corners, float cut)
    {
        var points = new List<Vector2>();
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 c = corners[i], before = corners[(i + corners.Length - 1) % corners.Length], after = corners[(i + 1) % corners.Length];
            Vector2 a = c + (before - c).Normalized() * cut, b = c + (after - c).Normalized() * cut;
            if (points.Count > 0) AddLine(points, points[^1], a);
            for (int k = 0; k <= 60; k++) points.Add(a.Lerp(c, k / 60f).Lerp(c.Lerp(b, k / 60f), k / 60f));
        }
        AddLine(points, points[^1], points[0]);
        return points.ToArray();
    }

    private static void AddLine(List<Vector2> points, Vector2 from, Vector2 to)
    {
        int n = Math.Max(1, (int)from.DistanceTo(to));
        for (int k = 1; k < n; k++) points.Add(from.Lerp(to, k / (float)n));
    }
}
