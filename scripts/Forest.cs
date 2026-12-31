using System;
using System.Collections.Generic;
using Godot;

namespace Drive3D;

/// 침엽수림 속의 비포장길.
public sealed class Forest : Place
{
    private const float RutOffset = 0.8f;

    /// 나무와 바위. ForestScenery가 심으면서 채운다.
    public ObstacleGrid Solids { get; } = new();

    public override string Name => "오프로드 숲길";
    public override string Palette => "forest";
    public override Track Track { get; } = new(Path, Hills);
    public override float CruiseSpeed => 13;
    public override float CornerGrip => 2.6f;
    public override float DriveLimit => 150;
    // 하늘의 파랑과 땅의 갈색이 검은 내장재를 물들이지 않도록 무채색 빛을 쓴다.
    public override Color CabinAmbient => new("b4b6ba");

    public override Node3D Build(Car car)
    {
        var root = new Node3D { Name = "Forest" };
        root.AddChild(ForestTerrain.Build(this));
        root.AddChild(ForestScenery.Build(this));
        return root;
    }

    /// 지형 메시, 소품 배치, 차 바퀴가 모두 이 높이를 쓴다.
    public override float HeightAt(float x, float z) => HeightAt(x, z, Track.Nearest(x, z));

    public float HeightAt(float x, float z, RoadPoint road)
    {
        float d = road.Distance;
        float bumps = 0.09f * Noise.Value(x * 0.35f, z * 0.35f, 11) + 0.05f * Noise.Value(x * 0.9f, z * 0.9f, 12);
        float rut = -0.12f * (1 - Mathf.SmoothStep(0.15f, 0.45f, MathF.Abs(d - RutOffset)));
        float surface = road.Height + bumps + rut;

        float ridge = 1 - MathF.Abs(Noise.Value(x * 0.011f, z * 0.011f, 5));
        float mountains = 60 * ridge * ridge * Mathf.SmoothStep(45, 190, d);
        float natural = Hills(x, z) + 0.8f * Noise.Value(x * 0.12f, z * 0.12f, 6) + mountains;
        return Mathf.Lerp(surface, natural, Mathf.SmoothStep(3f, 20f, d));
    }

    public override IEnumerable<Obstacle> Obstacles(Vector2 at, float within) => Solids.Near(at, within);

    public override void SetSun(DirectionalLight3D sun)
    {
        // 방위는 원래 하늘 사진을 따르고, 고도는 숲 바닥까지 빛이 들도록 10도에서 32도로 올렸다.
        var azimuth = new Vector2(-0.563f, 0.808f).Normalized();
        float elevation = Mathf.DegToRad(32);
        var toSun = new Vector3(azimuth.X * Mathf.Cos(elevation), Mathf.Sin(elevation), azimuth.Y * Mathf.Cos(elevation));
        sun.LookAtFromPosition(Vector3.Zero, -toSun);
        sun.LightColor = new Color("ffdcb0");
        sun.LightEnergy = 1.75f;
        sun.LightAngularDistance = 0.6f;
        sun.DirectionalShadowMaxDistance = 110;
    }

    protected override Godot.Environment BuildEnvironment() => new Godot.Environment
    {
        BackgroundMode = Godot.Environment.BGMode.Sky,
        Sky = new Sky
        {
            SkyMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/forest_sky.gdshader") },
            ProcessMode = Sky.ProcessModeEnum.Quality,
            RadianceSize = Sky.RadianceSizeEnum.Size128,
        },
        AmbientLightSource = Godot.Environment.AmbientSource.Sky,
        AmbientLightEnergy = 0.85f,
        TonemapMode = Godot.Environment.ToneMapper.Filmic,
        TonemapExposure = 1.0f,
        SsaoEnabled = true,
        SsaoRadius = 0.7f,
        SsaoIntensity = 1.6f,
        GlowEnabled = true,
        GlowIntensity = 0.35f,
        GlowBloom = 0.03f,
        FogEnabled = true,
        FogLightColor = new Color("c9d3cf"),
        FogDensity = 0.0034f,
        FogAerialPerspective = 0.6f,
        FogSunScatter = 0.12f,
        FogSkyAffect = 0,
        AdjustmentEnabled = true,
        AdjustmentContrast = 1.05f,
        AdjustmentSaturation = 1.08f,
    };

    private static Vector2 Path(float t)
    {
        float a = Mathf.Tau * t;
        float r = 200 + 35 * MathF.Sin(3 * a + 0.6f) + 21 * MathF.Sin(5 * a + 2.1f) + 5 * MathF.Sin(9 * a + 4f);
        return new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
    }

    private static float Hills(float x, float z) =>
        11 * Noise.Value(x * 0.009f, z * 0.009f, 1) + 1.8f * Noise.Value(x * 0.024f, z * 0.024f, 2);
}
