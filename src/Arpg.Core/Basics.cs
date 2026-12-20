namespace Arpg.Core;

/// <summary>Small deterministic xorshift generator (no allocations, reproducible areas).</summary>
public struct Rng
{
    ulong s;
    public Rng(int seed) { s = (ulong)seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL; if (s == 0) s = 1; Next(); }
    public ulong Next() { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return s; }
    public float F() => (Next() >> 40) / (float)(1UL << 24);
    public float R(float a, float b) => a + F() * (b - a);
    public int I(int a, int bExclusive) => a + (int)(Next() % (ulong)Math.Max(1, bExclusive - a));
    public bool Chance(float p) => F() < p;
}

public static class M
{
    public static float Dist(float x0, float y0, float x1, float y1) { float dx = x1 - x0, dy = y1 - y0; return MathF.Sqrt(dx * dx + dy * dy); }
    public static float Dist2(float x0, float y0, float x1, float y1) { float dx = x1 - x0, dy = y1 - y0; return dx * dx + dy * dy; }
    public static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
    public static float AngDiff(float a, float b) { float d = (b - a) % MathF.Tau; if (d > MathF.PI) d -= MathF.Tau; if (d < -MathF.PI) d += MathF.Tau; return d; }
}

public enum Elem : byte { Lightning, Cold, Fire, Physical }

public enum Rarity : byte { Normal, Magic, Rare, Boss }

/// <summary>Things the client turns into particles, sound, light and hit-stop. Positions are world units.</summary>
public enum Ev : byte
{
    Hit, Crit, Kill, Shatter, Freeze, Shock, Ignite, Explosion, CometImpact, FrostBombBlast, Cast, Chain, Fork,
    Trigger, LootDrop, LootPickup, PlayerHit, EnemyCast, Slam, Dodge, Flask, AreaClear, Death, UltReady, Ultimate, NewSupport, RoomEnter
}

public struct GameEvent
{
    public Ev Type; public float X, Y, X2, Y2, A; public int I; public Elem E; public byte B;
}
