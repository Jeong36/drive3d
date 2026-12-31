using Godot;

namespace Drive3D;

/// 여러 스레드에서 동시에 불러도 되는 순수 함수 노이즈.
public static class Noise
{
    public static float Hash(int x, int y, int seed = 0)
    {
        uint h = unchecked((uint)(x * 374761393 + y * 668265263 + seed * 1274126177));
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0x1000000;
    }

    /// 반환 범위는 -1..1.
    public static float Value(float x, float y, int seed = 0)
    {
        int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        float a = Mathf.Lerp(Hash(ix, iy, seed), Hash(ix + 1, iy, seed), fx);
        float b = Mathf.Lerp(Hash(ix, iy + 1, seed), Hash(ix + 1, iy + 1, seed), fx);
        return Mathf.Lerp(a, b, fy) * 2 - 1;
    }
}
