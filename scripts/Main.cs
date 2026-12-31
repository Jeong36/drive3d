using System;
using System.Globalization;
using System.Linq;
using Godot;

namespace Drive3D;

public partial class Main : Node
{
    /// 화면 세로를 몇 개의 도트로 나누는지와 점묘의 세기. 실내는 바깥보다 고운 도트로 그린다.
    private readonly record struct Dots(int Rows, float Dither);

    private static readonly Dots WorldDots = new(240, 0.07f), CabinDots = new(360, 0.045f);

    private readonly Place[] _places = { new Forest(), new City() };
    private readonly Node3D?[] _built;
    private readonly ShaderMaterial _worldPost = new(), _cabinPost = new();
    private readonly CabinOverlay _cabinOverlay = new();
    private readonly Label _hud = new() { Position = new Vector2(16, 12) };
    private readonly WorldEnvironment _environment = new();
    private readonly DirectionalLight3D _sun = new() { ShadowEnabled = true };
    private readonly SubViewport _world = new() { OwnWorld3D = true };
    private readonly Car _car = new();
    private SubViewportContainer _screen = null!;
    private int _current;
    private bool _logTelemetry;
    private string? _notice;
    private double _noticeLeft;

    public Main() => _built = new Node3D?[_places.Length];

    public override void _Ready()
    {
        _worldPost.Shader = _cabinPost.Shader = GD.Load<Shader>("res://shaders/pixel_post.gdshader");
        _worldPost.SetShaderParameter("dither", WorldDots.Dither);
        _cabinPost.SetShaderParameter("dither", CabinDots.Dither);
        _screen = new SubViewportContainer
        {
            Stretch = true,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Material = _worldPost,
        };
        _screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_screen);
        _screen.AddChild(_world);

        _world.AddChild(_environment);
        _world.AddChild(_sun);
        int first = (int)Argument("place", 1) - 1;
        _car.Enter(_places[first], Argument("start", 0));
        _world.AddChild(_car);
        _cabinOverlay.Material = _cabinPost;
        AddChild(_cabinOverlay);
        _cabinOverlay.Setup(_world.FindWorld3D(), _car.Camera);

        _hud.AddThemeColorOverride("font_outline_color", Colors.Black);
        _hud.AddThemeConstantOverride("outline_size", 6);
        AddChild(_hud);

        GetWindow().SizeChanged += ApplyResolution;
        ApplyResolution();
        Show(first);
        _logTelemetry = Argument("log", 0) > 0;
        GD.Print($"[track] {_places[first].Track.Describe()} ready={Time.GetTicksMsec()}ms");
    }

    public override void _Process(double delta)
    {
        if (_logTelemetry) GD.Print($"[car] {_car.Telemetry}");
        _noticeLeft -= delta;
        _hud.Text = $"{_current + 1}. {_places[_current].Name}   {Engine.GetFramesPerSecond()} fps\n"
                    + (_car.Automatic ? "↑ ↓: 속도    Tab: 직접 운전" : "왼손  A D: 핸들    W S: 변속 레버      오른손  K: 브레이크    L: 엑셀      Tab: 자동 주행")
                    + $"\n1~{_places.Length}: 장소    Backspace: 도로로 돌아가기    마우스 드래그: 둘러보기    H: 글자 숨기기\n\n"
                    + $"{Lever(_car.Gear)}   {_car.SpeedKmh:F0} km/h{(_car.Automatic ? "   자동 주행" : "")}\n"
                    + $"브레이크 {_car.Controls.Brake * 100:F0}%   엑셀 {_car.Controls.Throttle * 100:F0}%\n"
                    + (_noticeLeft > 0 ? _notice : "");
    }

    private static string Lever(Gear at) => string.Join(" ", Enum.GetValues<Gear>().Select(g => g == at ? $"[{g}]" : $" {g} "));

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key) return;
        int number = (int)(key.PhysicalKeycode - Key.Key1);
        if (number >= 0 && number < _places.Length && number != _current)
        {
            _car.Enter(_places[number], 0);
            Show(number);
        }
        else if (_car.Automatic && key.PhysicalKeycode == Key.Up) _car.SpeedScale = MathF.Min(_car.SpeedScale + 0.1f, 2);
        else if (_car.Automatic && key.PhysicalKeycode == Key.Down) _car.SpeedScale = MathF.Max(_car.SpeedScale - 0.1f, 0.3f);
        else if (key.Echo) return;
        else if (key.PhysicalKeycode == Key.W) Notify(_car.MoveLever(-1));
        else if (key.PhysicalKeycode == Key.S) Notify(_car.MoveLever(1));
        else if (key.PhysicalKeycode == Key.Tab) _car.ToggleAutomatic();
        else if (key.PhysicalKeycode == Key.Backspace) _car.ReturnToRoad();
        else if (key.PhysicalKeycode == Key.H) _hud.Visible = !_hud.Visible;
    }

    private void Notify(string? notice) => (_notice, _noticeLeft) = (notice, 2.5);

    private void Show(int index)
    {
        _current = index;
        var place = _places[index];
        if (_built[index] == null) _world.AddChild(_built[index] = place.Build(_car));
        for (int i = 0; i < _built.Length; i++)
        {
            if (_built[i] is not { } node) continue;
            node.Visible = i == index;
            node.ProcessMode = i == index ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        }
        _environment.Environment = place.Environment;
        place.SetSun(_sun);
        _cabinOverlay.UseLighting(place, _sun);
        UsePalette(_worldPost, place.Palette);
        UsePalette(_cabinPost, place.Palette + "_cabin");
    }

    private static void UsePalette(ShaderMaterial post, string name)
    {
        string path = $"res://assets/palettes/{name}.png";
        // 팔레트를 새로 뽑을 때는 `--raw=1`로 색을 줄이지 않은 화면을 캡처한다.
        if (Argument("raw", 0) > 0) return;
        var palette = GD.Load<Texture2D>(path);
        post.SetShaderParameter("palette", palette);
        post.SetShaderParameter("palette_size", palette.GetWidth());
    }

    private void ApplyResolution()
    {
        _screen.StretchShrink = DotSize(WorldDots);
        _cabinOverlay.StretchShrink = DotSize(CabinDots);
    }

    private int DotSize(Dots dots) => Math.Max(1, Mathf.RoundToInt(GetWindow().Size.Y / (float)dots.Rows));

    /// `-- --place=2 --start=300`처럼 넘긴 값. 특정 장면을 바로 띄울 때 쓴다.
    private static float Argument(string name, float fallback)
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith($"--{name}=")) return float.Parse(arg[(name.Length + 3)..], CultureInfo.InvariantCulture);
        return fallback;
    }
}
