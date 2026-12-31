using System;
using Godot;

namespace Drive3D;

/// 평면상의 한 점을 도로 기준으로 나타낸 값. Along은 도로를 따라 잰 거리이고, Lateral은 진행 방향 오른쪽이 양수.
public readonly record struct RoadPoint(float Along, float Lateral, float Height)
{
    public float Distance => MathF.Abs(Lateral);
}

/// 닫힌 순환 도로의 중심선. 균일한 간격의 표본으로 저장한다.
public sealed class Track
{
    private const float Spacing = 2f;
    private const int CoarseStep = 4;

    private readonly Vector2[] _points;
    private readonly Vector2[] _tangents;
    private readonly float[] _heights;
    private readonly float[] _curvatures;
    private readonly float _step;

    public float Length { get; }

    /// path는 0..1을 받아 닫힌 중심선 위의 점을 돌려준다.
    public Track(Func<float, Vector2> path, Func<float, float, float> naturalHeight)
    {
        const int fine = 8000;
        var raw = new Vector2[fine + 1];
        var cumulative = new float[fine + 1];
        for (int i = 0; i <= fine; i++)
        {
            raw[i] = path(i / (float)fine);
            if (i > 0) cumulative[i] = cumulative[i - 1] + raw[i].DistanceTo(raw[i - 1]);
        }
        Length = cumulative[fine];

        int n = Mathf.RoundToInt(Length / Spacing);
        _step = Length / n;
        _points = new Vector2[n];
        for (int i = 0, j = 0; i < n; i++)
        {
            float target = i * _step;
            while (cumulative[j + 1] < target) j++;
            _points[i] = raw[j].Lerp(raw[j + 1], (target - cumulative[j]) / (cumulative[j + 1] - cumulative[j]));
        }

        _tangents = new Vector2[n];
        for (int i = 0; i < n; i++)
            _tangents[i] = (_points[Wrap(i + 1)] - _points[Wrap(i - 1)]).Normalized();

        _curvatures = new float[n];
        for (int i = 0; i < n; i++)
            _curvatures[i] = _tangents[Wrap(i - 1)].AngleTo(_tangents[Wrap(i + 1)]) / (2 * _step);

        // 자연 지형을 따라가되 깎고 메운 길처럼 완만해지도록 이동 평균을 낸다.
        _heights = new float[n];
        const int window = 15;
        for (int i = 0; i < n; i++)
        {
            float sum = 0;
            for (int k = -window; k <= window; k++)
            {
                var p = _points[Wrap(i + k)];
                sum += naturalHeight(p.X, p.Y);
            }
            _heights[i] = sum / (2 * window + 1);
        }
    }

    public Vector2 PointAt(float s) => Sample(_points, s, (a, b, t) => a.Lerp(b, t));
    public Vector2 TangentAt(float s) => Sample(_tangents, s, (a, b, t) => a.Lerp(b, t)).Normalized();
    public Vector2 RightAt(float s)
    {
        var t = TangentAt(s);
        return new Vector2(-t.Y, t.X);
    }
    public Vector2 LanePoint(float s, float lateral) => PointAt(s) + RightAt(s) * lateral;
    public float CurvatureAt(float s) => Sample(_curvatures, s, Mathf.Lerp);

    public RoadPoint Nearest(float x, float z)
    {
        var p = new Vector2(x, z);
        int best = 0;
        float bestSq = float.MaxValue;
        for (int i = 0; i < _points.Length; i += CoarseStep)
        {
            float d = p.DistanceSquaredTo(_points[i]);
            if (d < bestSq) { bestSq = d; best = i; }
        }

        bestSq = float.MaxValue;
        var result = default(RoadPoint);
        for (int k = best - CoarseStep; k < best + CoarseStep; k++)
        {
            int i = Wrap(k), j = Wrap(k + 1);
            var seg = _points[j] - _points[i];
            float t = Math.Clamp((p - _points[i]).Dot(seg) / seg.LengthSquared(), 0, 1);
            var off = p - (_points[i] + seg * t);
            float d = off.LengthSquared();
            if (d >= bestSq) continue;
            bestSq = d;
            float side = seg.Cross(off) >= 0 ? 1 : -1;
            result = new RoadPoint((i + t) * _step, side * MathF.Sqrt(d), Mathf.Lerp(_heights[i], _heights[j], t));
        }
        return result;
    }

    public string Describe()
    {
        float grade = 0, curve = 0, lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < _heights.Length; i++)
        {
            grade = MathF.Max(grade, MathF.Abs(_heights[Wrap(i + 1)] - _heights[i]) / _step);
            curve = MathF.Max(curve, MathF.Abs(_curvatures[i]));
            lo = MathF.Min(lo, _heights[i]);
            hi = MathF.Max(hi, _heights[i]);
        }
        return $"length={Length:F0}m maxGrade={grade * 100:F1}% minRadius={1 / curve:F0}m elevation={hi - lo:F1}m";
    }

    private int Wrap(int i) => Mathf.PosMod(i, _points.Length);

    private T Sample<T>(T[] values, float s, Func<T, T, float, T> lerp)
    {
        float f = Mathf.PosMod(s, Length) / _step;
        int i = (int)f;
        return lerp(values[Wrap(i)], values[Wrap(i + 1)], f - i);
    }
}
