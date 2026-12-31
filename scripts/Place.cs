using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Drive3D;

/// 차가 달리는 장소. 도로와 땅의 높이, 보이는 것, 빛, 색, 다닐 수 있는 범위를 한데 정한다.
public abstract class Place
{
    private Godot.Environment? _environment;

    public abstract string Name { get; }

    /// `assets/palettes`에 있는 바깥 팔레트 이름. 실내용은 뒤에 `_cabin`이 붙는다.
    public abstract string Palette { get; }

    public abstract Track Track { get; }
    public Godot.Environment Environment => _environment ??= BuildEnvironment();

    /// 자동 주행이 직선에서 내는 속도(m/s)와 굽은 길에서 허용하는 횡가속도(m/s²).
    public abstract float CruiseSpeed { get; }
    public abstract float CornerGrip { get; }

    /// 도로 중심선에서 차가 달리는 차로까지의 거리. 오른쪽이 양수.
    public virtual float LaneOffset => 0;

    /// 도로 중심선에서 이만큼 벗어나면 더 나아가지 못한다.
    public abstract float DriveLimit { get; }

    /// 차 안에 고루 퍼지는 빛과, 계기와 오디오 화면이 스스로 내는 빛의 배율.
    public abstract Color CabinAmbient { get; }
    public virtual float CabinAmbientEnergy => Environment.AmbientLightEnergy;
    public virtual float InstrumentGlow => 1;
    public virtual bool Headlights => false;

    public abstract float HeightAt(float x, float z);

    /// 중심이 at에서 within 안에 있는 장애물.
    public abstract IEnumerable<Obstacle> Obstacles(Vector2 at, float within);

    public bool LaneBlocked(float along) => Obstacles(Track.LanePoint(along, LaneOffset), 1.8f).Any();

    /// 이 장소에 보이는 모든 것. 교통처럼 차를 따라 움직이는 것은 car의 위치를 본다.
    public abstract Node3D Build(Car car);
    public abstract void SetSun(DirectionalLight3D sun);
    protected abstract Godot.Environment BuildEnvironment();
}
