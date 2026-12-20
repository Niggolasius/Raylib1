using System.Numerics;
using Arpg.Core;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static Arpg.Client.Gfx;
using Mm = Arpg.Client.Renderer.Mm;

namespace Arpg.Client;

/// <summary>
/// Visual feedback built from simulation events: particles, debris, ice shards, lightning beams, ground rings,
/// decals, short-lived lights and damage numbers. Fixed pools, no allocations per frame.
/// </summary>
sealed class Fx
{
    const int MaxP = 6000;
    readonly float[] px = new float[MaxP], py = new float[MaxP], pz = new float[MaxP], vx = new float[MaxP], vy = new float[MaxP], vz = new float[MaxP],
        life = new float[MaxP], max = new float[MaxP], size = new float[MaxP], rot = new float[MaxP], spin = new float[MaxP], grav = new float[MaxP];
    readonly Color[] col = new Color[MaxP];
    readonly byte[] kind = new byte[MaxP];
    int pn;
    public int Particles => pn;

    struct Beam { public Vector3 A, B; public float Life, Max; public Color C; public int Seed; }
    readonly Beam[] beams = new Beam[256]; int bn;
    struct RingFx { public float X, Y, R0, R1, Life, Max, Thick; public Color C; public bool Add; }
    readonly RingFx[] rings = new RingFx[256]; int rn;
    struct Decal { public float X, Y, R, Life, Max; public Color C; }
    readonly Decal[] decals = new Decal[200]; int dn;
    struct Lt { public float X, Y, Z, R, I, Life, Max; public Color C; }
    readonly Lt[] lights = new Lt[96]; int ln;
    public struct Num { public float X, Y, Z, V, Life, Vx; public bool Crit; public Elem E; public bool Player; }
    public readonly Num[] Nums = new Num[160]; public int NumN;
    struct Corpse { public float X, Y, R, A, Life; public Color C, D; public byte Kind; }
    readonly Corpse[] corpses = new Corpse[160]; int cn;

    readonly Random rng = new();
    float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    public static Color ElemCol(Elem e) => e switch { Elem.Lightning => C(0x9fe8ffff), Elem.Cold => C(0xbfe6ffff), Elem.Fire => C(0xffa040ff), _ => C(0xffffffff) };
    public static Color ElemDeep(Elem e) => e switch { Elem.Lightning => C(0x4aa8ffff), Elem.Cold => C(0x5cb8ffff), Elem.Fire => C(0xff5a1eff), _ => C(0xd0d0d0ff) };

    public void Clear() { pn = bn = rn = dn = ln = NumN = cn = 0; }

    // ---------------- spawners ----------------
    public void P(byte k, float x, float y, float z, float vX, float vY, float vZ, float lf, float sz, Color c, float g = 0)
    {
        if (pn >= MaxP) return;
        int i = pn++;
        kind[i] = k; px[i] = x; py[i] = y; pz[i] = z; vx[i] = vX; vy[i] = vY; vz[i] = vZ; life[i] = max[i] = lf; size[i] = sz; col[i] = c; grav[i] = g;
        rot[i] = R(0, MathF.Tau); spin[i] = R(-12, 12);
    }

    public void Burst(byte k, float x, float y, float z, int n, float speed, float up, float lf, float sz, Color c, float g = 0)
    {
        for (int j = 0; j < n; j++)
        {
            float a = R(0, MathF.Tau), s = R(0.3f, 1) * speed;
            P(k, x, y, z, MathF.Cos(a) * s, MathF.Sin(a) * s, R(0.2f, 1) * up, lf * R(0.6f, 1.2f), sz * R(0.6f, 1.3f), c, g);
        }
    }

    public void Ring(float x, float y, float r0, float r1, float lf, float thick, Color c, bool add = true)
    { if (rn < rings.Length) rings[rn++] = new RingFx { X = x, Y = y, R0 = r0, R1 = r1, Life = lf, Max = lf, Thick = thick, C = c, Add = add }; }

    public void Flash(float x, float y, float z, float r, Color c, float i, float lf)
    { if (ln < lights.Length) lights[ln++] = new Lt { X = x, Y = y, Z = z, R = r, I = i, Life = lf, Max = lf, C = c }; }

    public void DecalAt(float x, float y, float r, Color c, float lf)
    { if (dn < decals.Length) decals[dn++] = new Decal { X = x, Y = y, R = r, C = c, Life = lf, Max = lf }; else { Array.Copy(decals, 1, decals, 0, dn - 1); decals[dn - 1] = new Decal { X = x, Y = y, R = r, C = c, Life = lf, Max = lf }; } }

    public void BeamAt(Vector3 a, Vector3 b, Color c, float lf)
    { if (bn < beams.Length) beams[bn++] = new Beam { A = a, B = b, C = c, Life = lf, Max = lf, Seed = rng.Next() }; }

    public void Number(float x, float y, float z, float v, bool crit, Elem e, bool player = false)
    {
        if (NumN >= Nums.Length) { Array.Copy(Nums, 1, Nums, 0, NumN - 1); NumN--; }
        Nums[NumN++] = new Num { X = x + R(-6, 6), Y = y, Z = z, V = v, Life = 0, Vx = R(-30, 30), Crit = crit, E = e, Player = player };
    }

    public void CorpseAt(float x, float y, float r, float a, Color c, Color d, byte k)
    { if (cn < corpses.Length) corpses[cn++] = new Corpse { X = x, Y = y, R = r, A = a, C = c, D = d, Kind = k, Life = 0 }; }

    // ---------------- events ----------------
    public void Handle(World w, in GameEvent e, Audio audio)
    {
        float x = e.X, y = e.Y;
        switch (e.Type)
        {
            case Ev.Hit:
            case Ev.Crit:
            {
                bool crit = e.Type == Ev.Crit;
                var c = ElemCol(e.E);
                Burst(0, x, y, 16, crit ? 10 : 5, crit ? 260 : 170, 120, 0.25f, crit ? 4.5f : 3.2f, c);
                if (e.E == Elem.Cold) Burst(2, x, y, 14, crit ? 6 : 3, 150, 160, 0.5f, 2.6f, C(0xd8f2ffff), 600);
                if (e.E == Elem.Fire) Burst(0, x, y, 14, 4, 90, 140, 0.45f, 3, C(0xffd27aff));
                Flash(x, 18, y, crit ? 170 : 90, c, crit ? 1.5f : 0.8f, crit ? 0.14f : 0.08f);
                if (crit) Ring(x, y, 6, 46, 0.18f, 5, C(0xfff4d0ff));
                Number(x, y, 40, e.A, crit, e.E);
                audio.Add(crit ? Audio.S.Crit : Audio.S.Hit, 1);
                break;
            }
            case Ev.Kill:
            {
                var (body, dark) = Characters.MobColors(w.Map.Biome, e.B, (Rarity)(int)e.Y2);
                float r = e.X2;
                CorpseAt(x, y, r, e.A, body, dark, e.B);
                Burst(1, x, y, r, 6 + (int)(r / 4), 160, 260, 0.9f, r * 0.28f, dark, 900);
                Burst(1, x, y, r, 4, 120, 200, 0.7f, r * 0.22f, body, 900);
                Ring(x, y, r * 0.5f, r * 2.4f, 0.3f, 4, A(C(0xfff0d0ff), 0.5f));
                audio.Add(Audio.S.Death, 1);
                break;
            }
            case Ev.Shatter:
            {
                float r = e.X2;
                // frozen enemies burst into ice: lots of shards, a cold flash, no corpse
                Burst(2, x, y, r, 16 + (int)r, 300, 360, 0.9f, r * 0.26f, C(0xcdeeffff), 1000);
                Burst(2, x, y, r, 8, 200, 300, 0.8f, r * 0.18f, C(0x8fd0ffff), 1000);
                Burst(0, x, y, r, 12, 200, 80, 0.3f, 5, C(0xbfe6ffff));
                Ring(x, y, r * 0.6f, r * 3.2f, 0.32f, 6, C(0xbfe6ffff));
                Flash(x, 20, y, 220, C(0x9fdcffff), 2.2f, 0.22f);
                DecalAt(x, y, r * 1.4f, A(C(0xdff4ffff), 0.3f), 3);
                audio.Add(Audio.S.Shatter, 1);
                break;
            }
            case Ev.Freeze:
                Burst(2, x, y, 20, 8, 120, 200, 0.5f, 3, C(0xe8f8ffff), 700);
                Ring(x, y, 4, e.A * 2.2f, 0.25f, 4, C(0xbfe6ffff));
                audio.Add(Audio.S.Frost, 0.6f);
                break;
            case Ev.Shock:
                Burst(0, x, y, 24, 6, 120, 200, 0.18f, 2.5f, C(0xfff7a0ff));
                break;
            case Ev.Ignite:
                Burst(0, x, y, 20, 6, 80, 160, 0.4f, 3, C(0xff8a30ff));
                break;
            case Ev.Explosion:
            {
                float r = e.A; var c = ElemCol(e.E); var deep = ElemDeep(e.E);
                Ring(x, y, r * 0.2f, r, 0.28f, 10, c);
                Ring(x, y, r * 0.1f, r * 0.8f, 0.4f, 18, A(deep, 0.6f));
                Burst(0, x, y, 20, 26, r * 3.2f, 260, 0.38f, 5.5f, c);
                Burst(0, x, y, 20, 10, r * 1.5f, 380, 0.6f, 7, deep);
                if (e.E == Elem.Fire) { Burst(1, x, y, 10, 8, 240, 320, 0.8f, 3.2f, C(0x4a3a30ff), 900); DecalAt(x, y, r * 0.55f, new Color(30, 20, 14, 80), 4); }
                else Burst(2, x, y, 10, 12, 260, 340, 0.8f, 3.2f, C(0xd8f2ffff), 900);
                Flash(x, 30, y, r * 3.2f, c, 2.4f, 0.24f);
                audio.Add(Audio.S.Boom, e.B == 1 ? 0.7f : 1);
                break;
            }
            case Ev.FrostBombBlast:
            {
                float r = e.A;
                Ring(x, y, r * 0.15f, r * 1.05f, 0.32f, 14, C(0xcfeeffff));
                Ring(x, y, r * 0.1f, r * 0.85f, 0.5f, 26, A(C(0x5cb8ffff), 0.5f));
                Burst(2, x, y, 12, 30, r * 3.5f, 420, 0.9f, 4.2f, C(0xdaf3ffff), 900);
                Burst(0, x, y, 16, 22, r * 2.4f, 200, 0.4f, 6, C(0xa8dcffff));
                Flash(x, 30, y, r * 3.5f, C(0x8fd0ffff), 2.6f, 0.3f);
                DecalAt(x, y, r * 0.8f, A(C(0xe2f6ffff), 0.22f), 4);
                audio.Add(Audio.S.Frost, 1); audio.Add(Audio.S.Boom, 0.5f);
                break;
            }
            case Ev.CometImpact:
            {
                float r = e.A;
                bool ult = e.B == 1;
                Ring(x, y, r * 0.1f, r * 1.15f, 0.35f, 16, C(0xffffffff));
                Ring(x, y, r * 0.2f, r * 1.6f, 0.6f, 10, A(C(0x8fd0ffff), 0.6f));
                Burst(1, x, y, 10, 22, r * 3.5f, 520, 1.1f, 6, C(0x6a6f86ff), 1100);
                Burst(2, x, y, 12, 26, r * 3.8f, 600, 1.1f, 5, C(0xdaf3ffff), 1100);
                Burst(0, x, y, 30, 34, r * 3.2f, 420, 0.5f, 8, C(0xcfeeffff));
                Flash(x, 50, y, r * 4.5f, C(0xbfe6ffff), ult ? 3.2f : 3.6f, 0.4f);
                DecalAt(x, y, r * 0.55f, new Color(26, 30, 44, 110), 6);
                audio.Add(Audio.S.CometImpact, 1);
                break;
            }
            case Ev.Chain:
                BeamAt(new Vector3(x, 18, y), new Vector3(e.X2, 18, e.Y2), ElemCol(e.E), 0.16f);
                Flash(e.X2, 18, e.Y2, 120, ElemCol(e.E), 1.2f, 0.1f);
                audio.Add(Audio.S.Chain, 1);
                break;
            case Ev.Fork:
                Burst(0, x, y, 18, 8, 200, 60, 0.2f, 3, ElemCol(e.E));
                break;
            case Ev.Cast:
            {
                var c = ElemCol(e.E);
                float sx = w.X + MathF.Cos(w.Face) * 14 + MathF.Cos(w.Face + 1.2f) * 9, sy = w.Y + MathF.Sin(w.Face) * 14 + MathF.Sin(w.Face + 1.2f) * 9;
                Burst(0, sx, sy, 44, 10, 120, 80, 0.25f, 3.5f, c);
                Flash(sx, 44, sy, 160, c, 1.6f, 0.15f);
                Ring(w.X, w.Y, 8, 38, 0.22f, 3, A(c, 0.8f));
                var id = w.Build.Slots[e.I].Id;
                audio.Add(id switch { SkillId.Spark => Audio.S.Zap, SkillId.Fireball => Audio.S.Fire, SkillId.Comet => Audio.S.Comet, _ => Audio.S.Frost }, 0.7f);
                break;
            }
            case Ev.Trigger:
            {
                // a rune circle at the trigger point so a chain reads as "that caused this"
                Ring(x, y, 30, 46, 0.5f, 4, C(0xf2d27aff));
                Ring(x, y, 4, 60, 0.35f, 3, A(C(0xfff2c0ff), 0.7f));
                Burst(0, x, y, 30, 14, 90, 300, 0.6f, 3.5f, C(0xf8dc8aff));
                Flash(x, 40, y, 200, C(0xf2d27aff), 1.8f, 0.3f);
                audio.Add(Audio.S.Trigger, 1);
                var id = w.Build.Slots[e.I].Id;
                audio.Add(id switch { SkillId.Spark => Audio.S.Zap, SkillId.Fireball => Audio.S.Fire, SkillId.Comet => Audio.S.Comet, _ => Audio.S.Frost }, 0.7f);
                break;
            }
            case Ev.LootDrop:
            {
                byte k = (byte)e.X2; var rar = (Rarity)e.B;
                if (k == LootKind.Gold) { audio.Add(Audio.S.Coin, 0.5f); break; }
                if (k is LootKind.Support or LootKind.SkillGem or LootKind.Jeweller) { audio.Add(Audio.S.LootGem, 1); Flash(x, 30, y, 200, C(0x7affd8ff), 2f, 0.6f); }
                else if (rar == Rarity.Boss) { audio.Add(Audio.S.LootUnique, 1); Flash(x, 30, y, 240, C(0xff9a3cff), 2.4f, 0.8f); }
                else if (rar == Rarity.Rare) { audio.Add(Audio.S.LootRare, 1); Flash(x, 30, y, 200, C(0xffe066ff), 2f, 0.6f); }
                else if (rar == Rarity.Magic) audio.Add(Audio.S.LootMagic, 0.6f);
                break;
            }
            case Ev.LootPickup:
                Burst(0, x, y, 12, 6, 80, 160, 0.3f, 2.5f, (byte)e.X2 == LootKind.Gold ? C(0xffd86aff) : C(0xffffffff));
                if ((byte)e.X2 == LootKind.Gold) audio.Add(Audio.S.Coin, 1);
                break;
            case Ev.PlayerHit:
                Burst(0, x, y, 24, 6, 120, 120, 0.25f, 3, C(0xff5a4aff));
                Number(x, y, 54, e.A, false, Elem.Physical, true);
                audio.Add(Audio.S.PlayerHit, 1);
                break;
            case Ev.Slam:
                Ring(x, y, e.A * 0.3f, e.A, 0.3f, 10, A(C(0xffd0a0ff), 0.7f), false);
                Burst(1, x, y, 6, 14, e.A * 2.2f, 260, 0.7f, 4, C(0x8a7a62ff), 900);
                DecalAt(x, y, e.A * 0.4f, new Color(60, 48, 36, 45), 2.5f);
                audio.Add(Audio.S.Slam, 1);
                break;
            case Ev.EnemyCast:
                audio.Add(Audio.S.EnemyCast, 0.5f);
                break;
            case Ev.Dodge:
                Burst(0, x, y, 6, 8, 80, 30, 0.3f, 3.5f, A(C(0xc8d8ffff), 0.8f));
                break;
            case Ev.Flask:
                Ring(x, y, 6, 50, 0.5f, 4, C(0xff6a6aff));
                Burst(0, x, y, 20, 16, 60, 180, 0.8f, 3, C(0xff8a8aff));
                audio.Add(Audio.S.Flask, 1);
                break;
            case Ev.Ultimate:
                Ring(x, y, 10, 520, 0.7f, 18, C(0xcfeeffff));
                Flash(x, 80, y, 700, C(0xbfe6ffff), 2.5f, 0.6f);
                Burst(0, x, y, 40, 40, 300, 500, 0.9f, 5, C(0xdaf3ffff));
                audio.Add(Audio.S.Ult, 1);
                break;
            case Ev.AreaClear:
                audio.Add(Audio.S.Clear, 1);
                break;
            case Ev.Death:
                Burst(0, x, y, 24, 30, 200, 300, 0.9f, 4, C(0x6a8aff80));
                audio.Add(Audio.S.Death, 1); audio.Add(Audio.S.Slam, 0.6f);
                break;
        }
    }

    // ---------------- update ----------------
    public void Update(float dt)
    {
        for (int i = 0; i < pn; i++)
        {
            life[i] -= dt;
            if (life[i] <= 0) { int l = --pn; Swap(i, l); i--; continue; }
            vz[i] -= grav[i] * dt;
            px[i] += vx[i] * dt; py[i] += vy[i] * dt; pz[i] += vz[i] * dt;
            float drag = kind[i] == 0 ? MathF.Exp(-4 * dt) : MathF.Exp(-1.2f * dt);
            vx[i] *= drag; vy[i] *= drag; if (kind[i] == 0) vz[i] *= drag;
            rot[i] += spin[i] * dt;
            if (pz[i] < size[i] * 0.4f && grav[i] > 0)
            {
                pz[i] = size[i] * 0.4f;
                if (vz[i] < -60) { vz[i] = -vz[i] * 0.35f; vx[i] *= 0.6f; vy[i] *= 0.6f; spin[i] *= 0.5f; }
                else { vz[i] = 0; vx[i] *= 0.85f; vy[i] *= 0.85f; spin[i] = 0; }
            }
        }
        for (int i = 0; i < bn; i++) { beams[i].Life -= dt; if (beams[i].Life <= 0) { beams[i--] = beams[--bn]; } }
        for (int i = 0; i < rn; i++) { rings[i].Life -= dt; if (rings[i].Life <= 0) { rings[i--] = rings[--rn]; } }
        for (int i = 0; i < dn; i++) { decals[i].Life -= dt; if (decals[i].Life <= 0) { Array.Copy(decals, i + 1, decals, i, dn - i - 1); dn--; i--; } }
        for (int i = 0; i < ln; i++) { lights[i].Life -= dt; if (lights[i].Life <= 0) { lights[i--] = lights[--ln]; } }
        for (int i = 0; i < NumN; i++) { Nums[i].Life += dt; if (Nums[i].Life > (Nums[i].Crit ? 1.0f : 0.7f)) { Array.Copy(Nums, i + 1, Nums, i, NumN - i - 1); NumN--; i--; } }
        for (int i = 0; i < cn; i++) { corpses[i].Life += dt; if (corpses[i].Life > 2.2f) { corpses[i--] = corpses[--cn]; } }
    }

    void Swap(int i, int l)
    {
        kind[i] = kind[l]; px[i] = px[l]; py[i] = py[l]; pz[i] = pz[l]; vx[i] = vx[l]; vy[i] = vy[l]; vz[i] = vz[l]; life[i] = life[l]; max[i] = max[l];
        size[i] = size[l]; col[i] = col[l]; grav[i] = grav[l]; rot[i] = rot[l]; spin[i] = spin[l];
    }

    // ---------------- draw ----------------
    public void Draw(Renderer r, in Rectangle view)
    {
        for (int i = 0; i < dn; i++)
        {
            ref var d = ref decals[i];
            float a = M.Clamp01(d.Life / MathF.Min(1.2f, d.Max));
            r.RingAt(d.X, d.Y, 0, d.R, A(d.C, d.C.A / 255f * a));
        }
        for (int i = 0; i < rn; i++)
        {
            ref var g = ref rings[i];
            float u = 1 - g.Life / g.Max, e = 1 - (1 - u) * (1 - u);
            float rr = g.R0 + (g.R1 - g.R0) * e, th = g.Thick * (1 - u * 0.7f);
            r.RingAt(g.X, g.Y, rr - th, rr, A(g.C, g.C.A / 255f * (1 - u)), g.Add, 0, MathF.Tau, 48);
        }
        for (int i = 0; i < pn; i++)
        {
            float x = px[i], y = py[i];
            if (x < view.X || x > view.X + view.Width || y < view.Y || y > view.Y + view.Height) continue;
            float u = life[i] / max[i], s = size[i];
            switch (kind[i])
            {
                case 0: { float ss = s * (0.4f + 0.6f * u); r.Glow(Mm.Sphere, A(col[i], u * col[i].A / 255f), Renderer.T(ss, ss, ss, 0, x, pz[i], y)); break; }
                case 1: { float ss = s * MathF.Min(1, u * 3); r.AddN(Mm.Cube, col[i], Matrix4x4.CreateScale(ss) * Matrix4x4.CreateRotationX(rot[i]) * Matrix4x4.CreateRotationY(rot[i] * 0.7f) * Matrix4x4.CreateTranslation(x, pz[i], y)); break; }
                case 2:
                {
                    float ss = s * MathF.Min(1, u * 3);
                    var m = Matrix4x4.CreateScale(ss * 0.5f, ss * 1.8f, ss * 0.5f) * Matrix4x4.CreateRotationZ(rot[i]) * Matrix4x4.CreateRotationY(rot[i] * 1.3f) * Matrix4x4.CreateTranslation(x, pz[i], y);
                    r.AddN(Mm.Cube, col[i], m);
                    r.GlowN(Mm.Cube, A(C(0x6ab8ffff), 0.25f * u), m);
                    break;
                }
            }
        }
        for (int i = 0; i < bn; i++)
        {
            ref var b = ref beams[i];
            float u = b.Life / b.Max;
            var rnd = new Rng(b.Seed + (int)(b.Life * 40)); // re-jag a few times per beam life
            Vector3 prev = b.A;
            const int segs = 6;
            for (int k = 1; k <= segs; k++)
            {
                Vector3 p = Vector3.Lerp(b.A, b.B, k / (float)segs);
                if (k < segs) p += new Vector3(rnd.R(-9, 9), rnd.R(-3, 7), rnd.R(-9, 9));
                Seg(r, prev, p, 2.4f * u + 0.8f, A(b.C, u));
                Seg(r, prev, p, 7f * u, A(b.C, 0.25f * u));
                prev = p;
            }
        }
        for (int i = 0; i < ln; i++)
        {
            ref var l = ref lights[i];
            float u = l.Life / l.Max;
            r.Light(l.X, l.Y, l.Z, l.R, l.C, l.I * u * u, 1);
        }
        for (int i = 0; i < cn; i++)
        {
            ref var c = ref corpses[i];
            // topples away from the killing blow, rests, then sinks into the floor
            float t = c.Life, fall = MathF.Min(1, t / 0.28f), sink = MathF.Max(0, (t - 1.4f) / 0.8f);
            float tilt = fall * fall * MathF.PI * 0.5f;
            float h = c.Kind == MobKind.Husk ? 1.7f : c.Kind == MobKind.Caster ? 1.9f : 1.3f;
            var m = Matrix4x4.CreateScale(c.R * 0.8f, c.R * h, c.R * 0.8f) * Matrix4x4.CreateRotationZ(-tilt) * Matrix4x4.CreateRotationY(-c.A)
                    * Matrix4x4.CreateTranslation(c.X, c.R * 0.8f * fall - sink * c.R * 1.2f, c.Y);
            r.AddN(Mm.Cyl, c.D, m);
        }
    }

    static void Seg(Renderer r, Vector3 a, Vector3 b, float w, Color c)
    {
        var d = b - a; float len = d.Length(); if (len < 0.1f) return;
        float yaw = MathF.Atan2(d.Z, d.X), pitch = MathF.Asin(Math.Clamp(d.Y / len, -1, 1));
        var m = Matrix4x4.CreateScale(len, w, w) * Matrix4x4.CreateRotationZ(pitch) * Matrix4x4.CreateRotationY(-yaw) * Matrix4x4.CreateTranslation((a + b) / 2);
        r.GlowN(Mm.Cube, c, m);
    }

    /// <summary>Damage numbers in screen space, drawn after the 3D pass.</summary>
    public void DrawNumbers(Camera3D cam, int sw, int sh)
    {
        for (int i = 0; i < NumN; i++)
        {
            ref var n = ref Nums[i];
            float t = n.Life;
            var p = GetWorldToScreen(new Vector3(n.X + n.Vx * t, n.Z + t * 60, n.Y), cam);
            if (p.X < -50 || p.X > sw + 50 || p.Y < -50 || p.Y > sh + 50) continue;
            // crits pop in big and settle (spring-like overshoot), normal hits rise and fade
            float pop = n.Crit ? 1 + 0.6f * MathF.Exp(-t * 14) * MathF.Cos(t * 30) : 1;
            float size = (n.Crit ? 30 : n.Player ? 22 : 17) * pop;
            float a = M.Clamp01(1 - (t - (n.Crit ? 0.6f : 0.4f)) / 0.3f);
            var c = n.Player ? C(0xff6a5aff) : n.Crit ? C(0xffe27aff) : n.E switch { Elem.Fire => C(0xffc08aff), Elem.Cold => C(0xcdeeffff), Elem.Lightning => C(0xe6f7ffff), _ => C(0xf0ece0ff) };
            string s = ((int)MathF.Round(n.V)).ToString();
            var f = n.Crit ? Bold : Cond;
            float w = Measure(f, s, size);
            Text(f, s, p.X - w / 2 + 1.5f, p.Y + 1.5f, size, new Color(0, 0, 0, (int)(170 * a)));
            Text(f, s, p.X - w / 2, p.Y, size, A(c, a));
        }
    }
}
