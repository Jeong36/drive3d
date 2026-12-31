using Godot;

namespace Drive3D;

/// 차량 내부만 바깥 풍경보다 고운 도트로 그려 위에 겹치는 화면.
public partial class CabinOverlay : SubViewportContainer
{
    private readonly SubViewport _view = new() { TransparentBg = true };
    private readonly Camera3D _camera = new() { Current = true, CullMask = Layers.Cabin | Layers.CabinOutline };
    /// 카메라는 자기 레이어의 빛만 받으므로 실내용 해를 따로 둔다. 차 안만 비추면 되어 그림자 범위가 짧다.
    private readonly DirectionalLight3D _sun = new()
    {
        Layers = Layers.CabinOutline,
        ShadowEnabled = true,
        DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
        DirectionalShadowMaxDistance = 5,
    };
    private Camera3D _source = null!;

    public void Setup(World3D world, Camera3D source)
    {
        _source = source;
        Stretch = true;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _view.World3D = world;
        (_camera.Fov, _camera.Near, _camera.Far) = (source.Fov, source.Near, 20);
        _camera.AddChild(Car.OutlineQuad(Layers.CabinOutline));
        _view.AddChild(_camera);
        _view.AddChild(_sun);
        AddChild(_view);
    }

    /// 하늘은 비워 두고 하늘에서 오는 빛만 받는다.
    public void UseLighting(Place place, DirectionalLight3D sun)
    {
        _sun.Basis = sun.Basis;
        _sun.Visible = sun.Visible;
        _sun.LightColor = sun.LightColor;
        _sun.LightEnergy = sun.LightEnergy;
        _sun.LightAngularDistance = sun.LightAngularDistance;
        var inside = (Godot.Environment)place.Environment.Duplicate();
        inside.BackgroundMode = Godot.Environment.BGMode.ClearColor;
        inside.ReflectedLightSource = Godot.Environment.ReflectionSource.Sky;
        inside.AmbientLightColor = place.CabinAmbient;
        inside.AmbientLightEnergy = place.CabinAmbientEnergy;
        inside.AmbientLightSkyContribution = 0;
        inside.FogEnabled = false;
        inside.GlowEnabled = false;
        inside.SsrEnabled = false;
        _camera.Environment = inside;
    }

    public override void _Process(double delta)
    {
        _camera.GlobalTransform = _source.GlobalTransform;
    }
}
