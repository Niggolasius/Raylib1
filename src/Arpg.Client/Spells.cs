using System.Numerics;
using Arpg.Core;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static Arpg.Client.Gfx;
using Mm = Arpg.Client.Renderer.Mm;

namespace Arpg.Client;

/// <summary>Spell objects, telegraphs, enemy shots and loot (with light pillars) drawn from simulation state.</summary>
static class Spells
{
    static readonly Random rng = new();
    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    /// <summary>Per-frame trails and ambient motes.</summary>
    public static void Trails(World w, Fx fx, float dt, in Rectangle view, float time)
    {
        for (int k = 0; k < w.BN; k++)
        {
            var id = w.Build.Slots[w.BSlot[k]].Id;
            float x = w.BX[k], y = w.BY[k];
            if (id == SkillId.Spark)
            {
                if (rng.NextDouble() < dt * 40) fx.P(0, x, y, 16, R(-20, 20), R(-20, 20), R(-10, 30), 0.2f, 2.4f, C(0x9fe8ffff));
            }
            else
            {
                if (rng.NextDouble() < dt * 70) fx.P(0, x + R(-4, 4), y + R(-4, 4), 18, R(-30, 30), R(-30, 30), R(20, 60), 0.35f, 4.5f, C(0xff8a30ff));
                if (rng.NextDouble() < dt * 25) fx.P(0, x, y, 20, R(-10, 10), R(-10, 10), R(40, 80), 0.6f, 6, new Color(80, 60, 50, 90));
            }
        }
        for (int c = 0; c < w.CometN; c++)
        {
            ref var o = ref w.Comets[c];
            if (o.T < 0) continue;
            var p = CometPos(o);
            if (rng.NextDouble() < dt * 80) fx.P(0, p.X + R(-6, 6), p.Z + R(-6, 6), p.Y, R(-20, 20), R(-20, 20), R(-10, 30), 0.4f, 7, C(0xcfeeffff));
        }
        for (int i = 0; i < w.MobHi; i++)
        {
            if (!w.MAlive[i] || w.MIgniteT[i] <= 0) continue;
            if (rng.NextDouble() < dt * 14) fx.P(0, w.MX[i] + R(-8, 8), w.MY[i] + R(-8, 8), w.MR[i] * 1.2f, 0, 0, R(40, 90), 0.5f, 3, C(0xff8a30ff));
        }
        // ambience: sun motes in the temple, drifting spores in the caves
        bool sun = w.Map.Biome == Biome.SunlitTemple;
        if (rng.NextDouble() < dt * 20)
        {
            float x = view.X + R(0, view.Width), y = view.Y + R(0, view.Height);
            if (!w.Map.SolidAt(x, y))
                fx.P(0, x, y, R(10, 60), R(-8, 8), R(-8, 8), R(4, 14), 3.5f, 1.6f, sun ? new Color(255, 240, 200, 120) : new Color(140, 255, 220, 140));
        }
    }

    static Vector3 CometPos(in CometStrike o)
    {
        // falls in from high up and slightly behind, so it reads as a comet rather than a dropped rock
        float u = M.Clamp01(o.T / o.Delay);
        float h = 520 * (1 - u);
        return new Vector3(o.X - 260 * (1 - u), h + 10, o.Y - 180 * (1 - u));
    }

    public static void Draw(Renderer r, World w, Fx fx, float al, in Rectangle view, float time)
    {
        // player bolts
        for (int k = 0; k < w.BN; k++)
        {
            var id = w.Build.Slots[w.BSlot[k]].Id;
            float x = w.BPX[k] + (w.BX[k] - w.BPX[k]) * al, y = w.BPY[k] + (w.BY[k] - w.BPY[k]) * al;
            if (id == SkillId.Spark)
            {
                float fl = 0.8f + 0.4f * MathF.Sin(time * 50 + k);
                r.Glow(Mm.Sphere, A(C(0x3a9cffff), 0.65f), Renderer.T(13 * fl, 13 * fl, 13 * fl, 0, x, 16, y));
                r.Core(Mm.Sphere, C(0xd8f6ffff), Renderer.T(3.6f, 3.6f, 3.6f, 0, x, 16, y));
                r.Core(Mm.Sphere, C(0x2a7cffff), Renderer.T(5f, 5f, 5f, 0, x, 16, y - 0.01f));
                r.Light(x, 18, y, 110, C(0x7fd4ffff), 0.9f, 2);
            }
            else
            {
                float a = MathF.Atan2(w.BVY[k], w.BVX[k]);
                r.GlowN(Mm.Sphere, A(C(0xff6a1eff), 0.7f), Matrix4x4.CreateScale(14, 9, 9) * Matrix4x4.CreateRotationY(-a) * Matrix4x4.CreateTranslation(x, 18, y));
                r.Core(Mm.Sphere, C(0xffe8a8ff), Renderer.T(5.5f, 5.5f, 5.5f, 0, x, 18, y));
                r.CoreN(Mm.Sphere, C(0xff5a14ff), Matrix4x4.CreateScale(10, 7, 7) * Matrix4x4.CreateRotationY(-a) * Matrix4x4.CreateTranslation(x - MathF.Cos(a) * 3, 18, y - MathF.Sin(a) * 3));
                r.Light(x, 20, y, 170, C(0xff8a30ff), 1.4f, 3);
            }
        }
        // enemy shots
        for (int k = 0; k < w.SN; k++)
        {
            float x = w.SPX[k] + (w.SX[k] - w.SPX[k]) * al, y = w.SPY[k] + (w.SY[k] - w.SPY[k]) * al;
            var c = w.Map.Biome == Biome.SunlitTemple ? C(0xff9a3aff) : C(0xd06affff);
            r.Glow(Mm.Sphere, A(c, 0.6f), Renderer.T(9, 9, 9, 0, x, 20, y));
            r.Core(Mm.Sphere, Lerp(c, Color.White, 0.5f), Renderer.T(4f, 4f, 4f, 0, x, 20, y));
            r.Light(x, 22, y, 90, c, 0.7f);
        }
        // frost bombs: a pulsing crystal and a ring that fills as the fuse burns
        for (int b = 0; b < w.BombN; b++)
        {
            ref var o = ref w.Bombs[b];
            float u = o.T / o.Life, pulse = 1 + 0.12f * MathF.Sin(o.T * 22);
            r.AddN(Mm.Cube, C(0xd8f2ffff), Matrix4x4.CreateScale(7 * pulse, 12 * pulse, 7 * pulse) * Matrix4x4.CreateRotationX(0.6f) * Matrix4x4.CreateRotationY(o.T * 4) * Matrix4x4.CreateTranslation(o.X, 18, o.Y));
            r.Glow(Mm.Sphere, A(C(0x6ab8ffff), 0.4f + u * 0.4f), Renderer.T(14 * pulse, 14 * pulse, 14 * pulse, 0, o.X, 18, o.Y));
            r.RingAt(o.X, o.Y, o.Radius - 3, o.Radius, A(C(0xbfe6ffff), 0.65f), true, 0, MathF.Tau, 56);
            r.RingAt(o.X, o.Y, 0, o.Radius * u, A(C(0x5cb8ffff), 0.18f), true, 0, MathF.Tau, 56);
            r.Light(o.X, 30, o.Y, o.Radius * 2.2f, C(0x8fd0ffff), 0.8f + u, 4);
        }
        // comets: shrinking target ring and the falling comet
        for (int c = 0; c < w.CometN; c++)
        {
            ref var o = ref w.Comets[c];
            if (o.T < 0) continue;
            float u = M.Clamp01(o.T / o.Delay);
            r.RingAt(o.X, o.Y, o.Radius - 4, o.Radius, A(C(0xcfeeffff), 0.5f + u * 0.4f), true, 0, MathF.Tau, 56);
            r.RingAt(o.X, o.Y, 0, o.Radius * (1 - u), A(C(0x8fd0ffff), 0.15f), true, 0, MathF.Tau, 56);
            var p = CometPos(o);
            r.AddN(Mm.Sphere, C(0x9aa4c0ff), Matrix4x4.CreateScale(13) * Matrix4x4.CreateRotationX(o.T * 6) * Matrix4x4.CreateTranslation(p));
            r.Glow(Mm.Sphere, A(C(0x8fd0ffff), 0.55f), Renderer.T(26, 26, 26, 0, p.X, p.Y, p.Z));
            r.Glow(Mm.Sphere, A(C(0xdaf3ffff), 0.35f), Renderer.T(40, 40, 40, 0, p.X, p.Y, p.Z));
            r.Light(p.X, p.Y, p.Z, 380, C(0xbfe6ffff), 1.6f, 4);
        }
        // enemy slam telegraphs: a red disc that fills toward the edge, readable without any screen effect
        for (int s = 0; s < w.SlamN; s++)
        {
            ref var o = ref w.Slams[s];
            float u = M.Clamp01(o.T / o.Dur);
            r.RingAt(o.X, o.Y, o.R - 3, o.R, A(C(0xff4a3aff), 0.8f), false, 0, MathF.Tau, 48);
            r.RingAt(o.X, o.Y, 0, o.R * u, A(C(0xff4a3aff), 0.28f), false, 0, MathF.Tau, 48);
        }
        // loot on the ground
        for (int k = 0; k < w.LootHi; k++)
        {
            ref var l = ref w.Loots[k];
            if (!l.Alive || l.X < view.X || l.X > view.X + view.Width || l.Y < view.Y || l.Y > view.Y + view.Height) continue;
            var c = LootColor(l);
            float z = l.Z + 4;
            switch (l.Kind)
            {
                case LootKind.Gold:
                    for (int j = 0; j < 3; j++) r.Add(Mm.Cyl, C(0xf2c652ff), Renderer.T(3.2f, 1.2f, 3.2f, 0, l.X + (j - 1) * 3, z - 3 + j * 1.3f, l.Y + (j % 2) * 2));
                    break;
                case LootKind.Gear:
                    r.AddN(Mm.Cube, Lerp(c, C(0x6a6a6aff), 0.3f), Matrix4x4.CreateScale(10, 3, 6) * Matrix4x4.CreateRotationY(k) * Matrix4x4.CreateTranslation(l.X, z, l.Y));
                    break;
                default:
                    r.AddN(Mm.Cube, c, Matrix4x4.CreateScale(5) * Matrix4x4.CreateRotationX(0.7f) * Matrix4x4.CreateRotationZ(0.7f) * Matrix4x4.CreateRotationY(time * 2 + k) * Matrix4x4.CreateTranslation(l.X, z + 6 + MathF.Sin(time * 3 + k) * 2, l.Y));
                    r.Glow(Mm.Sphere, A(c, 0.5f), Renderer.T(8, 8, 8, 0, l.X, z + 6, l.Y));
                    break;
            }
            // light pillars for anything worth a look
            bool pillar = l.Kind is LootKind.Support or LootKind.SkillGem or LootKind.Jeweller || (l.Kind == LootKind.Gear && l.Rar >= Rarity.Rare);
            if (pillar)
            {
                float rise = M.Clamp01(l.Age * 2.5f), pulse = 0.85f + 0.15f * MathF.Sin(time * 3 + k);
                r.Glow(Mm.Cyl, A(c, 0.16f * pulse), Renderer.T(6, 420 * rise, 6, 0, l.X, 0, l.Y));
                r.Glow(Mm.Cyl, A(c, 0.35f * pulse), Renderer.T(2.2f, 420 * rise, 2.2f, 0, l.X, 0, l.Y));
                r.RingAt(l.X, l.Y, 10, 13, A(c, 0.6f * pulse), true);
                r.Light(l.X, 30, l.Y, 150, c, 0.9f, 3);
            }
            else if (l.Kind == LootKind.Gear && l.Rar == Rarity.Magic) r.RingAt(l.X, l.Y, 8, 10, A(c, 0.5f), true);
        }
    }

    public static Color LootColor(in Loot l) => l.Kind switch
    {
        LootKind.Gold => C(0xf2c652ff),
        LootKind.Support => C(0x5affb4ff),
        LootKind.SkillGem => C(0x5fe3ffff),
        LootKind.Jeweller => C(0xe8ecf4ff),
        _ => l.Rar switch { Rarity.Normal => C(0xe8e4d8ff), Rarity.Magic => C(0x7aa8ffff), Rarity.Rare => C(0xffe066ff), _ => C(0xff9a3cff) },
    };

    public static string LootName(in Loot l) => l.Kind switch
    {
        LootKind.Gold => $"{l.Amount} Gold",
        LootKind.Support => "Support Gem: " + Gems.Support(l.Sup).Name,
        LootKind.SkillGem => "Uncut Skill Gem",
        LootKind.Jeweller => "Jeweller's Orb",
        _ => l.Rar switch { Rarity.Normal => "Worn Gear", Rarity.Magic => "Magic Gear", Rarity.Rare => "Rare Gear", _ => "Unique Gear" },
    };

    /// <summary>Loot labels like an ARPG ground filter: only for things worth reading.</summary>
    public static void DrawLabels(World w, Camera3D cam, int sw, int sh)
    {
        for (int k = 0; k < w.LootHi; k++)
        {
            ref var l = ref w.Loots[k];
            if (!l.Alive || l.Kind == LootKind.Gold || (l.Kind == LootKind.Gear && l.Rar == Rarity.Normal)) continue;
            var p = GetWorldToScreen(new Vector3(l.X, 26, l.Y), cam);
            if (p.X < 0 || p.X > sw || p.Y < 0 || p.Y > sh) continue;
            var c = LootColor(l);
            string s = LootName(l);
            float tw = Measure(Cond, s, 15) + 12;
            Round(p.X - tw / 2, p.Y - 26, tw, 20, 3, new Color(12, 11, 9, 210));
            RoundLine(p.X - tw / 2, p.Y - 26, tw, 20, 3, 1, A(c, 0.7f));
            TextC(Cond, s, p.X, p.Y - 24, 15, c);
        }
    }
}
