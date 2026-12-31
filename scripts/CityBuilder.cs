using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Drive3D;

/// 도로를 따라 필지를 나누고 건물, 간판, 가로 시설을 세운다. 배치는 씨앗이 고정되어 늘 같다.
public sealed class CityBuilder
{
    private const float FrontLine = 11.4f, StreetHalf = 6;

    private static readonly Color[] Neons =
    {
        new(1f, 0.10f, 0.42f), new(0.06f, 0.72f, 1f), new(1f, 0.42f, 0.08f), new(0.42f, 0.16f, 1f), new(1f, 0.07f, 0.09f), new(0.22f, 1f, 0.42f),
    };

    /// 건물 앞면 가운데를 원점으로, X는 앞면을 따라, Z는 거리 쪽으로 향하는 자리.
    private readonly record struct Site(Vector3 Origin, Basis Basis)
    {
        public Transform3D Box(float x, float y, float z, float sx, float sy, float sz) =>
            new(new Basis(Basis.X * sx, Basis.Y * sy, Basis.Z * sz), Origin + Basis * new Vector3(x, y, z));

        public Transform3D Turned(float x, float y, float z, float yaw, float scale = 1) =>
            new((Basis * new Basis(Vector3.Up, yaw)).Scaled(Vector3.One * scale), Origin + Basis * new Vector3(x, y, z));
    }

    private readonly City _city;
    private readonly Node3D _root;
    private readonly Random _random = new(2077);
    private readonly Instancer _towers = new(120, 0, false), _details = new(60, 170, false), _signs = new(80, 330, false), _people = new(40, 80, false);
    private readonly List<float> _junctions = new();

    public CityBuilder(City city, Node3D root) => (_city, _root) = (city, root);

    public void Build()
    {
        FindJunctions();
        Pave();
        foreach (int side in new[] { -1, 1 }) LineRoad(side);
        foreach (float s in _junctions) OpenSideStreets(s);
        FillSkyline();
        PlaceStreetFurniture();
        PlaceSkybridges();
        FlyCars();
        ReleaseKoi();
        foreach (var group in new[] { _towers, _details, _signs, _people }) group.AddTo(_root);
    }

    private float Next(float from, float to) => from + (to - from) * _random.NextSingle();
    private bool Chance(float p) => _random.NextSingle() < p;
    private Color Neon() => Neons[_random.Next(Neons.Length)];
    private Color Facade(float lit) => new(_random.NextSingle(), _random.NextSingle(), _random.NextSingle(), lit);

    private Vector2 RightAt(float s)
    {
        var t = _city.Track.TangentAt(s);
        return new Vector2(-t.Y, t.X);
    }

    /// side가 1이면 진행 방향 오른쪽 보도에서 도로를 바라보는 자리.
    private Site Beside(float s, int side, float distance)
    {
        var right = RightAt(s);
        var p = _city.Track.PointAt(s) + right * side * distance;
        var toRoad = new Vector3(-right.X * side, 0, -right.Y * side);
        return new Site(new Vector3(p.X, _city.HeightAt(p.X, p.Y), p.Y), new Basis(Vector3.Up.Cross(toRoad), Vector3.Up, toRoad));
    }

    private void FindJunctions()
    {
        var track = _city.Track;
        for (float s = 60; s < track.Length - 60; s += 6)
        {
            if (_junctions.Count > 0 && s - _junctions[^1] < 115) continue;
            bool straight = true;
            for (float d = -26; d <= 26; d += 4) straight &= MathF.Abs(track.CurvatureAt(s + d)) < 0.002f;
            if (straight) _junctions.Add(s);
        }
    }

    // ── 바닥 ──

    private void Pave()
    {
        float[] columns = { -20, -HalfWalk, -City.HalfRoad, -City.HalfRoad, -3.5f, 0, 3.5f, City.HalfRoad, City.HalfRoad, HalfWalk, 20 };
        var track = _city.Track;
        int n = Mathf.RoundToInt(track.Length / 1.5f);
        const int perTile = 40;
        for (int start = 0; start < n; start += perTile)
        {
            var strip = new Strip();
            for (int i = start; i <= Math.Min(start + perTile, n); i++)
            {
                float s = track.Length * i / n;
                float gap = _junctions.Min(j => MathF.Abs(j - s));
                var mark = new Color(gap < StreetHalf + 0.2f ? 1 : 0, gap is > 6.3f and < 10.2f ? 1 : 0, 0);
                var p = track.PointAt(s);
                var right = RightAt(s);
                strip.Row(columns.Length);
                for (int c = 0; c < columns.Length; c++)
                {
                    var at = p + right * columns[c];
                    // 교차로에서는 보도의 턱을 낮춰 옆길과 잇는다.
                    float lift = c is <= 2 or >= 8 && mark.R < 0.5f ? City.Curb : 0;
                    strip.Add(new Vector3(at.X, track.Nearest(p.X, p.Y).Height + lift, at.Y), new Vector2(columns[c], s), mark);
                }
            }
            _root.AddChild(new MeshInstance3D { Mesh = strip.Build() });
        }
        // 건물 틈으로 바닥 없는 허공이 보이지 않게 받친다.
        var floor = new QuadMesh { Size = new Vector2(1600, 1600), Orientation = PlaneMesh.OrientationEnum.Y, Material = CityKit.Find("metal") };
        _root.AddChild(new MeshInstance3D { Mesh = floor, Position = new Vector3(0, -9, 0) });
    }

    private const float HalfWalk = 10.8f;

    /// 줄 단위로 꼭짓점을 받아 띠 모양 바닥을 만든다.
    private sealed class Strip
    {
        private readonly List<Vector3> _positions = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<Color> _colors = new();
        private readonly List<int> _indices = new();
        private int _width;

        public void Row(int width) => _width = width;

        public void Add(Vector3 p, Vector2 uv, Color color)
        {
            int i = _positions.Count;
            _positions.Add(p);
            _normals.Add(Vector3.Up);
            _uvs.Add(uv);
            _colors.Add(color);
            if (i >= _width && i % _width > 0) _indices.AddRange(new[] { i, i - _width - 1, i - 1, i, i - _width, i - _width - 1 });
        }

        public ArrayMesh Build() => CityKit.Surface(_positions, _normals, _uvs, _colors, _indices, CityKit.Find("ground"));
    }

    // ── 건물 ──

    private void LineRoad(int side)
    {
        for (int row = 0; row < 2; row++)
        {
            float s = 0;
            while (s < _city.Track.Length - 6)
            {
                float width = row == 0 ? Next(11, 23) : Next(18, 30);
                if (_junctions.FirstOrDefault(j => s + width > j - StreetHalf - 4 && s < j + StreetHalf + 4, -1) is var j2 and >= 0)
                {
                    width = j2 - StreetHalf - 4 - s;
                    if (width < 7) { s = j2 + StreetHalf + 4; continue; }
                }
                float setback = row == 0 ? Next(0, 0.8f) : 19;
                var site = Beside(s + width / 2, side, FrontLine + setback);
                float depth = row == 0 ? Next(13, 18) : Next(18, 26);
                if (Clear(site, width, depth, FrontLine - 2.2f))
                {
                    if (row == 0) RaiseShopHouse(site, width, depth);
                    else RaiseTower(site, width + 2, depth, Next(38, 95));
                }
                s += width;
            }
        }
    }

    /// 건물이 놓일 네 귀퉁이가 모두 도로에서 충분히 떨어졌는지 본다.
    private bool Clear(Site site, float width, float depth, float distance)
    {
        foreach (float x in new[] { -0.5f, 0, 0.5f })
            foreach (float z in new[] { 0f, 0.5f, 1f })
            {
                var p = site.Origin + site.Basis * new Vector3(x * width, 0, -z * depth);
                if (_city.Track.Nearest(p.X, p.Z).Distance < distance) return false;
            }
        return true;
    }

    private void RaiseShopHouse(Site site, float width, float depth)
    {
        const float shop = 4.4f;
        float height = Chance(0.25f) ? Next(34, 60) : Next(13, 32);
        // 경사진 길에서도 바닥이 뜨지 않도록 받침을 묻는다.
        _towers.Add(CityKit.Box("metal"), site.Box(0, -6, -depth / 2, width, 6, depth));
        _towers.Add(CityKit.Box("facade"), site.Box(0, 0, -depth / 2, width, shop, depth), new Color(_random.NextSingle(), 0, _random.NextSingle(), -1));
        _details.Add(CityKit.Box("metal"), site.Box(0, shop - 0.45f, 0.55f, width - 0.4f, 0.14f, 1.1f));

        float bodyWidth = width - Next(0.1f, 0.8f), bodyDepth = depth - 0.6f, split = Chance(0.5f) ? Next(0.5f, 0.75f) : 1;
        _towers.Add(CityKit.Box("facade"), site.Box(0, shop, -depth / 2 - 0.3f, bodyWidth, (height - shop) * split, bodyDepth), Facade(Next(0.16f, 0.42f)));
        if (split < 1)
            _towers.Add(CityKit.Box("facade"), site.Box(Next(-1, 1), shop + (height - shop) * split, -depth / 2 - 1.5f, bodyWidth * 0.72f, (height - shop) * (1 - split), bodyDepth * 0.7f), Facade(Next(0.2f, 0.5f)));
        CrownRoof(site, width, depth, height);
        HangSigns(site, width, height * split);
        FurnishFront(site, width);
        for (int i = 0; i < width / 4; i++)
        {
            float x = Next(-width / 2 + 1, width / 2 - 1), y = shop + 3 * _random.Next(1, Math.Max(2, (int)((height * split - shop) / 3)));
            _details.Add(CityKit.Box("metal"), site.Box(x, y, 0.2f, 1.1f, 0.75f, 0.55f));
        }
        for (int i = 0; i < 2; i++)
            _details.Add(CityKit.Box("metal"), site.Box(Next(-width / 2 + 0.3f, width / 2 - 0.3f), shop, -0.2f, 0.18f, (height - shop) * split, 0.18f));
    }

    private void RaiseTower(Site site, float width, float depth, float height)
    {
        float y = -8, w = width, d = depth, left = height + 8;
        int steps = Chance(0.6f) ? 3 : 2;
        for (int i = 0; i < steps; i++)
        {
            float h = i == steps - 1 ? left : left * Next(0.45f, 0.7f);
            _towers.Add(CityKit.Box("facade"), site.Box(0, y, -depth / 2, w, h, d), Facade(Next(0.18f, 0.5f)));
            y += h;
            left -= h;
            w *= Next(0.62f, 0.85f);
            d *= Next(0.62f, 0.85f);
        }
        _towers.Add(CityKit.Box("metal"), site.Box(0, y, -depth / 2, 0.5f, Next(6, 16), 0.5f));
        _towers.Add(CityKit.Box("beacon"), site.Box(0, y + 6, -depth / 2, 0.9f, 0.9f, 0.9f));
        if (Chance(0.4f)) _signs.Add(CityKit.Box("screen"), site.Box(0, Next(16, height * 0.45f), 0.3f, MathF.Min(width * 0.7f, 13), Next(12, 20), 0.6f), Screen());
    }

    private void CrownRoof(Site site, float width, float depth, float height)
    {
        for (int i = 0; i < 3; i++)
            _towers.Add(CityKit.Box("metal"), site.Box(Next(-width / 3, width / 3), height - 0.5f, Next(-depth * 0.7f, -depth * 0.3f), Next(1.5f, 4), Next(1.5f, 3.5f), Next(1.5f, 4)));
        _towers.Add(CityKit.Box("metal"), site.Box(Next(-width / 3, width / 3), height, -depth / 2, 0.22f, Next(4, 9), 0.22f));
    }

    private Color Screen() => new(_random.NextSingle(), _random.NextSingle(), _random.NextSingle(), _random.Next(32));

    private Color Lettering(bool tall, out Color neon)
    {
        neon = Neon();
        return new Color(neon.R, neon.G, neon.B, _random.Next(32) + (tall ? 32 : 0) + (Chance(0.22f) ? 0.5f : 0));
    }

    private void HangSigns(Site site, float width, float height)
    {
        // 상점 위의 가로 간판
        float w = MathF.Min(width - 1.5f, Next(6, 9));
        _signs.Add(CityKit.Box("sign"), site.Box(Next(-1, 1) * (width - w) / 2, 4.55f, 0.35f, w, w / 4, 0.3f), Lettering(false, out var glow));
        AddLight(site.Origin + site.Basis * new Vector3(0, 4.2f, 2.8f), glow, 2.4f, 13);

        // 길 쪽으로 튀어나온 세로 간판. 넓은 면이 달려오는 차를 향한다.
        int blades = width > 15 ? 2 : 1;
        for (int i = 0; i < blades; i++)
        {
            if (height < 12 || Chance(0.12f)) continue;
            float tall = MathF.Min(Next(5, 11), height - 7), x = blades == 1 ? Next(-0.4f, 0.4f) * width : (i - 0.5f) * width * 0.8f;
            float y = Next(6.2f, MathF.Max(6.3f, MathF.Min(height - tall, 13)));
            _signs.Add(CityKit.Box("sign"), site.Box(x, y, 0.35f + tall / 8, 0.32f, tall, tall / 4), Lettering(true, out glow));
            _details.Add(CityKit.Box("metal"), site.Box(x, y + tall * 0.8f, 0.3f, 0.12f, 0.12f, 1));
        }
        if (width > 13 && height > 20 && Chance(0.45f))
        {
            float sw = Next(6, width * 0.6f);
            _signs.Add(CityKit.Box("screen"), site.Box(0, Next(8, 11), 0.35f, sw, sw * Next(0.6f, 1.2f), 0.5f), Screen());
        }
    }

    private void FurnishFront(Site site, float width)
    {
        if (Chance(0.45f))
            for (int i = 0, n = _random.Next(1, 4); i < n; i++)
            {
                float x = -width / 2 + 1.2f + i * 1.15f;
                _details.Add(CityKit.Box("metal"), site.Box(x, 0, 0.45f, 1.05f, 1.95f, 0.8f));
                _details.Add(CityKit.Box("vending"), site.Box(x, 0.75f, 0.86f, 0.85f, 0.95f, 0.06f));
            }
        string[] coats = { "2b2f3d", "5a2436", "1f4650", "6a5a2c", "3c3c46", "7a2f1e" };
        for (int i = _random.Next(0, 5); i > 0; i--)
            _people.Add(CityKit.Model("person", coats[_random.Next(coats.Length)]),
                site.Turned(Next(-width / 2, width / 2), 0, Next(1.2f, 3.4f), Next(0, Mathf.Tau), Next(0.93f, 1.06f)));
    }

    private void AddLight(Vector3 at, Color color, float energy, float range) => _root.AddChild(new OmniLight3D
    {
        Position = at, LightColor = color, LightEnergy = energy, OmniRange = range, OmniAttenuation = 1.2f,
        // 실내 카메라는 자기 레이어의 빛만 받으므로, 스치는 네온이 차 안에도 들도록 두 레이어에 둔다.
        Layers = Layers.World | Layers.Cabin,
        DistanceFadeEnabled = true, DistanceFadeBegin = 85, DistanceFadeLength = 25,
    });

    // ── 옆길과 먼 풍경 ──

    private void OpenSideStreets(float s)
    {
        foreach (int side in new[] { -1, 1 })
        {
            var mouth = Beside(s, side, 19);
            float length = 0;
            while (length < 150)
            {
                var p = mouth.Origin - mouth.Basis.Z * (length + 12);
                if (_city.Track.Nearest(p.X, p.Z).Distance < 31 && length > 0) break;
                length += 6;
            }
            float y = mouth.Origin.Y - City.Curb;
            var strip = new Strip();
            for (int i = 0; i <= 1; i++)
            {
                strip.Row(2);
                foreach (float x in new[] { -StreetHalf - 1, StreetHalf + 1 })
                {
                    var p = mouth.Origin + mouth.Basis * new Vector3(x * (i == 0 ? 1 : 1), 0, 2 - i * (length + 2));
                    strip.Add(new Vector3(p.X, y, p.Z), new Vector2(x, i * length), new Color(0, 0, 0));
                }
            }
            _root.AddChild(new MeshInstance3D { Mesh = strip.Build() });

            foreach (int wall in new[] { -1, 1 })
                for (float z = 14; z < length;)
                {
                    float width = Next(12, 20);
                    var toStreet = mouth.Basis.X * -wall;
                    var origin = mouth.Origin + mouth.Basis * new Vector3(wall * (StreetHalf + 1.2f), 0, -z - width / 2);
                    var site = new Site(origin, new Basis(Vector3.Up.Cross(toStreet), Vector3.Up, toStreet));
                    if (Clear(site, width, 14, 26)) RaiseShopHouse(site, width, 14);
                    z += width;
                }
            var end = new Site(mouth.Origin - mouth.Basis.Z * (length + 4), mouth.Basis);
            if (Clear(end, 26, 20, 28)) RaiseTower(end, 26, 20, Next(70, 130));
        }
        // 교차로 위를 가로지르는 고가 철도
        if (_junctions.IndexOf(s) % 3 != 1) return;
        var over = Beside(s, 1, 0);
        const float deck = 9.5f, reach = 260;
        _towers.Add(CityKit.Box("metal"), over.Box(0, deck, 0, 5.4f, 1.1f, reach));
        foreach (int edge in new[] { -1, 1 }) _towers.Add(CityKit.Box("accent"), over.Box(edge * 2.72f, deck + 0.35f, 0, 0.08f, 0.16f, reach));
        foreach (float z in new[] { -34f, -9.5f, 9.5f, 34f }) _towers.Add(CityKit.Box("metal"), over.Box(0, -3, z, 1.5f, deck + 3, 1.5f));
        AddFlyer(over.Box(-1.2f, deck + 1.2f, 0, 2.5f, 3, 46), 20, 420);
        AddFlyer(over.Box(1.4f, deck + 1.2f, 0, -2.5f, 3, -46), 17, 520);
    }

    private void FillSkyline()
    {
        const float spacing = 38;
        for (int i = -13; i < 13; i++)
            for (int j = -13; j < 13; j++)
            {
                float x = (i + Next(0.2f, 0.8f)) * spacing, z = (j + Next(0.2f, 0.8f)) * spacing;
                float d = _city.Track.Nearest(x, z).Distance;
                if (d < 72 || d > 250) continue;
                float yaw = Next(0, Mathf.Tau), size = Next(20, 34);
                bool landmark = Chance(0.10f);
                var site = new Site(new Vector3(x, 0, z), new Basis(Vector3.Up, yaw));
                RaiseTower(site, size, size, landmark ? Next(170, 240) : Next(55, 130));
            }
    }

    // ── 거리 시설 ──

    private void PlaceStreetFurniture()
    {
        int side = 1;
        for (float s = 10; s < _city.Track.Length; s += 24, side = -side)
        {
            if (_junctions.Any(j => MathF.Abs(j - s) < StreetHalf + 5)) continue;
            var site = Beside(s, side, City.HalfRoad + 0.7f);
            _details.Add(CityKit.Box("metal"), site.Box(0, 0, 0, 0.16f, 7.4f, 0.16f));
            _details.Add(CityKit.Box("metal"), site.Box(0, 7.3f, 1.4f, 0.12f, 0.12f, 3));
            _details.Add(CityKit.Box("lamp"), site.Box(0, 7.18f, 2.2f, 0.28f, 0.1f, 1.3f));
            AddLight(site.Origin + site.Basis * new Vector3(0, 6.6f, 2.2f), new Color("ffc98a"), 2.6f, 15);
        }
        for (float s = 30; s < _city.Track.Length; s += Next(45, 95))
        {
            var site = Beside(s, 1, Next(-6, 6));
            _root.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(3.4f, 6), CenterOffset = new Vector3(0, 3, 0), Material = CityKit.Find("steam") },
                Position = site.Origin, VisibilityRangeEnd = 120,
            });
        }
    }

    /// 길 위를 가로지르는 구름다리. 달려오는 차를 향해 큰 간판을 단다.
    private void PlaceSkybridges()
    {
        for (int i = 0; i < _junctions.Count; i++)
        {
            float s = _junctions[i] + 52;
            if (MathF.Abs(_city.Track.CurvatureAt(s)) > 0.006f) continue;
            var site = Beside(s, 1, 0);
            float y = Next(9, 15);
            _towers.Add(CityKit.Box("facade"), site.Box(0, y, 0, 4, 4, 28), new Color(_random.NextSingle(), 0.6f, _random.NextSingle(), 0.8f));
            foreach (int face in new[] { -1, 1 })
                _signs.Add(CityKit.Box("sign"), site.Box(face * 2.2f, y - 0.4f, 0, 0.3f, 3.6f, 14.4f), Lettering(false, out _));
        }
    }

    private void FlyCars()
    {
        // 앞유리로 올려다보이는 높이에서 길을 따라 오가는 차선
        foreach (float s in _junctions)
            foreach (int way in new[] { -1, 1 })
            {
                var lane = Beside(s, way, 5);
                var ahead = lane.Basis.X;
                var basis = new Basis(Vector3.Up.Cross(-ahead), Vector3.Up, -ahead);
                float ground = lane.Origin.Y, speed = Next(13, 20);
                for (int i = 0; i < 4; i++)
                    AddFlyer(new Transform3D(basis * Basis.FromScale(new Vector3(2, 1.2f, 4.6f)), new Vector3(lane.Origin.X, ground + Next(12, 17), lane.Origin.Z)), speed, 250);
            }
    }

    private void AddFlyer(Transform3D at, float speed, float travel)
    {
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = CityKit.Box("flyer"), InstanceCount = 1 };
        multi.SetInstanceTransform(0, new Transform3D(at.Basis, Vector3.Zero));
        multi.SetInstanceCustomData(0, new Color(_random.NextSingle(), speed, _random.NextSingle(), travel));
        // 셰이더가 멀리 옮기므로 컬링 범위를 오가는 거리만큼 넓힌다.
        multi.CustomAabb = new Aabb(Vector3.One * -travel / 2, Vector3.One * travel);
        _root.AddChild(new MultiMeshInstance3D { Multimesh = multi, Position = at.Origin, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private void ReleaseKoi()
    {
        for (int i = 0; i < _junctions.Count; i += 2)
        {
            float s = _junctions[i];
            var site = Beside(s, 1, 0);
            var forward = _city.Track.TangentAt(s);
            _root.AddChild(new MeshInstance3D
            {
                Mesh = CityKit.Model("koi"),
                Transform = new Transform3D(new Basis(Vector3.Up, MathF.Atan2(-forward.X, -forward.Y) + 1.9f).Scaled(Vector3.One * 14), site.Origin - site.Basis.Z * 7 + Vector3.Up * 7),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 6,
            });
        }
    }
}
