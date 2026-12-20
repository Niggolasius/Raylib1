using System.Numerics;
using Arpg.Core;
using Raylib_cs;
using static Arpg.Client.Gfx;
using Mm = Arpg.Client.Renderer.Mm;

namespace Arpg.Client;

/// <summary>Placeholder-primitive models for the mage and the monsters, with squash and stretch, hit flash and ailment tints.</summary>
static class Characters
{
    public static string MobName(Biome b, byte kind) => b == Biome.SunlitTemple
        ? kind switch { MobKind.Husk => "Sandstone Husk", MobKind.Caster => "Sun Acolyte", MobKind.Brute => "Temple Warden", _ => "The Gilded Colossus" }
        : kind switch { MobKind.Husk => "Crystal Crawler", MobKind.Caster => "Shard Seer", MobKind.Brute => "Geode Brute", _ => "The Hollow Matriarch" };

    public static (Color body, Color dark) MobColors(Biome b, byte kind, Rarity r)
    {
        (Color, Color) c = b == Biome.SunlitTemple
            ? kind switch
            {
                MobKind.Husk => (C(0xb59a74ff), C(0x7a634aff)),
                MobKind.Caster => (C(0xe08a3cff), C(0x8a4a22ff)),
                MobKind.Brute => (C(0xa8a290ff), C(0x6a6658ff)),
                _ => (C(0xe2b64aff), C(0x8a6a22ff)),
            }
            : kind switch
            {
                MobKind.Husk => (C(0x7a5aa8ff), C(0x463066ff)),
                MobKind.Caster => (C(0x3c4a6aff), C(0x222a40ff)),
                MobKind.Brute => (C(0x6a6478ff), C(0x403a4eff)),
                _ => (C(0x9a4ab8ff), C(0x4a2060ff)),
            };
        if (r == Rarity.Magic) c = (Lerp(c.Item1, C(0x7aa8ffff), 0.25f), c.Item2);
        if (r == Rarity.Rare) c = (Lerp(c.Item1, C(0xffe27aff), 0.18f), c.Item2);
        return c;
    }

    // ---------------- mage ----------------
    public static void DrawMage(Renderer r, World w, float al, float time)
    {
        float x = w.PX + (w.X - w.PX) * al, y = w.PY + (w.Y - w.PY) * al, f = w.Face;
        bool moving = w.MoveX * w.MoveX + w.MoveY * w.MoveY > 100;
        float bob = moving ? MathF.Abs(MathF.Sin(time * 11)) * 2.2f : MathF.Sin(time * 2.2f) * 0.6f;
        float sq = w.Sq;
        float cast = w.CastT >= 0 ? M.Clamp01(w.CastT / MathF.Max(0.05f, w.CastDur)) : 0;
        var sc = Matrix4x4.CreateScale(1 - sq * 0.5f + cast * 0.05f, 1 + sq * 0.8f - cast * 0.06f, 1 - sq * 0.5f + cast * 0.05f);
        var tilt = Matrix4x4.Identity;
        if (moving) tilt = Matrix4x4.CreateRotationZ(-0.12f);
        var baseM = sc * tilt * Matrix4x4.CreateRotationY(-f) * Matrix4x4.CreateTranslation(x, bob, y);
        bool flash = w.HitFlash > 0;
        Color robe = flash ? Color.White : C(0x2c4f9aff), robeDark = flash ? Color.White : C(0x1f3570ff), trim = C(0xe9c86aff), skin = flash ? Color.White : C(0xf0cfa8ff);
        if (w.Dead) { robe = C(0x3a3f55ff); robeDark = C(0x2a2e40ff); }

        r.Add(Mm.Disc, new Color(0, 0, 0, 90), Renderer.T(16, 1, 16, 0, x + 2, 0.5f, y + 2));
        Part(r, Mm.Cone, robe, 13, 30, 13, 0, 0, 0, baseM);                 // robe
        Part(r, Mm.Torus, trim, 5.6f, 3, 5.6f, 0, 1.5f, 0, baseM);           // hem trim
        Part(r, Mm.Cyl, robeDark, 6.5f, 10, 6.5f, 0, 18, 0, baseM);          // chest
        Part(r, Mm.Sphere, skin, 6, 6, 6, 1, 32, 0, baseM);                  // head
        Part(r, Mm.Cone, robe, 8.5f, 14, 8.5f, -0.5f, 35.5f, 0, baseM);      // hat
        Part(r, Mm.Torus, trim, 3.6f, 3, 3.6f, -0.5f, 36, 0, baseM);         // hat band
        // staff in the right hand, raised while casting
        float raise = cast * 10 + (w.CastT < 0 ? 0 : MathF.Sin(cast * MathF.PI) * 4);
        float sxl = 7, szl = 10;
        Part(r, Mm.Cyl, C(0x6a4a2eff), 1.2f, 44, 1.2f, sxl, -2 + raise, szl, baseM, 0, -0.12f - cast * 0.25f);
        var orbLocal = new Vector3(sxl + 5 + cast * 3, 44 + raise, szl);
        var orbW = Vector3.Transform(orbLocal, baseM);
        var oc = w.CastSlot >= 0 ? Fx.ElemCol(w.Build.S[w.CastSlot].Elem) : C(0x9fdcffff);
        float glow = 0.55f + cast * 0.8f + MathF.Sin(time * 5) * 0.08f;
        r.Glow(Mm.Sphere, A(oc, M.Clamp01(glow)), Renderer.T(4.5f + cast * 3, 4.5f + cast * 3, 4.5f + cast * 3, 0, orbW.X, orbW.Y, orbW.Z));
        r.Glow(Mm.Sphere, A(oc, 0.25f * glow), Renderer.T(9 + cast * 6, 9 + cast * 6, 9 + cast * 6, 0, orbW.X, orbW.Y, orbW.Z));
        r.Add(Mm.Sphere, Color.White, Renderer.T(2.4f, 2.4f, 2.4f, 0, orbW.X, orbW.Y, orbW.Z));
        // the mage carries light: decisive in caves, a soft rim in the temple
        bool cave = w.Map.Biome == Biome.CrystalHollow;
        r.Light(x, 70, y, cave ? 520 : 200, C(0xffe8c8ff), cave ? 1.25f : 0.12f, 10);
        r.Light(orbW.X, orbW.Y, orbW.Z, 140 + cast * 120, oc, 0.6f + cast * 1.4f, 9);
        // selection ring
        r.RingAt(x, y, 17, 19.5f, A(C(0x9fdcffff), 0.55f), true);
    }

    static void Part(Renderer r, Mm mesh, Color c, float sx, float sy, float sz, float lx, float ly, float lz, in Matrix4x4 baseM, float yaw = 0, float roll = 0)
    {
        var local = Matrix4x4.CreateScale(sx, sy, sz);
        if (roll != 0) local *= Matrix4x4.CreateRotationZ(roll);
        local *= Matrix4x4.CreateTranslation(lx, ly, lz);
        if (yaw != 0) local *= Matrix4x4.CreateRotationY(yaw);
        r.AddN(mesh, c, local * baseM);
    }

    // ---------------- monsters ----------------
    public static void DrawMobs(Renderer r, World w, float al, in Rectangle view, float time)
    {
        var biome = w.Map.Biome;
        for (int i = 0; i < w.MobHi; i++)
        {
            if (!w.MAlive[i]) continue;
            float x = w.MPX[i] + (w.MX[i] - w.MPX[i]) * al, y = w.MPY[i] + (w.MY[i] - w.MPY[i]) * al;
            if (x < view.X || x > view.X + view.Width || y < view.Y || y > view.Y + view.Height) continue;
            byte kind = w.MKind[i]; var rar = w.MRar[i];
            float rad = w.MR[i], f = w.MFace[i];
            var (body, dark) = MobColors(biome, kind, rar);
            bool frozen = w.MFreeze[i] > 0;
            if (frozen) { body = C(0xcfeeffff); dark = C(0x8fc8f0ff); }
            else
            {
                if (w.MIgniteT[i] > 0) body = Lerp(body, C(0xff7a2aff), 0.3f + 0.2f * MathF.Sin(time * 20 + i));
                if (w.MShock[i] > 0 && ((int)(time * 14 + i) % 5 == 0)) body = Lerp(body, C(0xfff7a0ff), 0.7f);
                if (w.MChill[i] > 0) body = Lerp(body, C(0xbfe6ffff), 0.3f);
            }
            if (w.MFlash[i] > 0) { body = Color.White; dark = Color.White; }

            // attack anticipation: lean back during windup, snap forward on release (squash value goes negative)
            float wind = w.MAtkT[i] >= 0 ? w.MAtkT[i] : 0, lean = 0;
            if (w.MAtkT[i] >= 0) lean = -MathF.Min(1, wind / 0.4f) * 0.3f;
            float sq = w.MSq[i];
            var sc = Matrix4x4.CreateScale(1 - sq * 0.45f, 1 + sq * 0.7f, 1 - sq * 0.45f);
            var tilt = Matrix4x4.Identity;
            if (MathF.Abs(sq) > 0.02f)
            {
                var axis = new Vector3(MathF.Sin(w.MSqA[i]), 0, -MathF.Cos(w.MSqA[i]));
                tilt = Matrix4x4.CreateFromAxisAngle(axis, -sq * 0.5f);
            }
            float bob = frozen ? 0 : MathF.Abs(MathF.Sin(time * 9 + i)) * 1.5f;
            var baseM = sc * tilt * Matrix4x4.CreateRotationZ(lean) * Matrix4x4.CreateRotationY(-f) * Matrix4x4.CreateTranslation(x, bob, y);
            r.Add(Mm.Disc, new Color(0, 0, 0, 80), Renderer.T(rad * 1.2f, 1, rad * 1.2f, 0, x + 2, 0.5f, y + 2));
            if (biome == Biome.SunlitTemple) Temple(r, kind, rad, body, dark, baseM, time, i);
            else Cave(r, kind, rad, body, dark, baseM, time, i);

            if (frozen)
            {
                // an ice shell around the frozen monster
                float s = rad * 1.25f;
                r.Glow(Mm.Cube, A(C(0x8fd0ffff), 0.28f), Renderer.T(s * 1.6f, s * 2.4f, s * 1.6f, i * 0.7f, x, s * 1.1f, y));
            }
            if (rar == Rarity.Magic) r.RingAt(x, y, rad + 3, rad + 5.5f, A(C(0x6a9cffff), 0.8f), true);
            if (rar == Rarity.Rare) { r.RingAt(x, y, rad + 3, rad + 7, A(C(0xffd84aff), 0.85f), true); r.Light(x, 30, y, rad * 5, C(0xffd84aff), 0.4f); }
            if (rar == Rarity.Boss) { r.RingAt(x, y, rad + 4, rad + 9, A(C(0xff8a3aff), 0.85f), true); r.Light(x, 60, y, 260, C(0xffa04aff), 0.8f, 5); }
            if (w.MAffix[i] == Affix.Hasted && !frozen) r.RingAt(x, y, rad + 9, rad + 10.5f, A(C(0x9affd8ff), 0.6f), true, time * 6, time * 6 + 2.5f, 16);
        }
    }

    static void P(Renderer r, Mm m, Color c, float sx, float sy, float sz, float lx, float ly, float lz, in Matrix4x4 b, float roll = 0) => Part(r, m, c, sx, sy, sz, lx, ly, lz, b, 0, roll);

    static void Temple(Renderer r, byte kind, float rad, Color body, Color dark, in Matrix4x4 b, float time, int i)
    {
        switch (kind)
        {
            case MobKind.Husk:
                P(r, Mm.Cyl, body, rad * .75f, rad * 1.6f, rad * .75f, 0, 0, 0, b);
                P(r, Mm.Sphere, dark, rad * .55f, rad * .55f, rad * .55f, rad * .15f, rad * 2.0f, 0, b);
                P(r, Mm.Cube, body, rad * 1.2f, rad * .3f, rad * .3f, rad * .7f, rad * 1.2f, rad * .6f, b, -0.3f);
                P(r, Mm.Cube, body, rad * 1.2f, rad * .3f, rad * .3f, rad * .7f, rad * 1.2f, -rad * .6f, b, -0.3f);
                break;
            case MobKind.Caster:
                P(r, Mm.Cone, body, rad, rad * 2.4f, rad, 0, 0, 0, b);
                P(r, Mm.Sphere, C(0xf0cfa8ff), rad * .45f, rad * .45f, rad * .45f, 0, rad * 2.4f, 0, b);
                P(r, Mm.Cone, dark, rad * .55f, rad * .7f, rad * .55f, 0, rad * 2.65f, 0, b);
                var orb = Vector3.Transform(new Vector3(rad * 1.2f, rad * 2.2f + MathF.Sin(time * 4 + i) * 3, 0), b);
                r.Glow(Mm.Sphere, A(C(0xffa040ff), 0.85f), Renderer.T(5, 5, 5, 0, orb.X, orb.Y, orb.Z));
                r.Light(orb.X, orb.Y, orb.Z, 110, C(0xffa040ff), 0.5f);
                break;
            case MobKind.Brute:
                P(r, Mm.Cube, body, rad * 1.5f, rad * 1.5f, rad * 1.7f, 0, rad * .9f, 0, b);
                P(r, Mm.Cube, dark, rad * .8f, rad * .7f, rad * .8f, rad * .2f, rad * 1.95f, 0, b);
                P(r, Mm.Cube, body, rad * .6f, rad * 1.5f, rad * .6f, rad * .3f, rad * .9f, rad * 1.2f, b);
                P(r, Mm.Cube, body, rad * .6f, rad * 1.5f, rad * .6f, rad * .3f, rad * .9f, -rad * 1.2f, b);
                var eyeB = Vector3.Transform(new Vector3(rad * .62f, rad * 2.0f, 0), b);
                r.Glow(Mm.Sphere, A(C(0x7affe0ff), 0.9f), Renderer.T(2.5f, 2.5f, 2.5f, 0, eyeB.X, eyeB.Y, eyeB.Z));
                break;
            default:
            {
                P(r, Mm.Cube, body, rad * 1.4f, rad * 1.4f, rad * 1.6f, 0, rad * .9f, 0, b);
                P(r, Mm.Cube, dark, rad * .9f, rad * .7f, rad * .9f, rad * .1f, rad * 1.95f, 0, b);
                P(r, Mm.Cone, body, rad * .3f, rad * .6f, rad * .3f, 0, rad * 2.3f, rad * .4f, b);
                P(r, Mm.Cone, body, rad * .3f, rad * .6f, rad * .3f, 0, rad * 2.3f, -rad * .4f, b);
                P(r, Mm.Cube, body, rad * .5f, rad * 1.6f, rad * .5f, rad * .3f, rad * .9f, rad * 1.1f, b);
                P(r, Mm.Cube, body, rad * .5f, rad * 1.6f, rad * .5f, rad * .3f, rad * .9f, -rad * 1.1f, b);
                var eye = Vector3.Transform(new Vector3(rad * .55f, rad * 2.0f, 0), b);
                r.Glow(Mm.Sphere, A(C(0xffe27aff), 0.9f), Renderer.T(5, 3, 9, 0, eye.X, eye.Y, eye.Z));
                break;
            }
        }
    }

    static void Cave(Renderer r, byte kind, float rad, Color body, Color dark, in Matrix4x4 b, float time, int i)
    {
        switch (kind)
        {
            case MobKind.Husk:
                P(r, Mm.Sphere, body, rad * 1.1f, rad * .7f, rad * .9f, 0, rad * .7f, 0, b);
                P(r, Mm.Cone, C(0xd8a8ffff), rad * .25f, rad * .9f, rad * .25f, -rad * .2f, rad * 1.1f, rad * .3f, b, 0.3f);
                P(r, Mm.Cone, C(0xd8a8ffff), rad * .22f, rad * .7f, rad * .22f, -rad * .5f, rad * 1.0f, -rad * .3f, b, 0.5f);
                P(r, Mm.Sphere, dark, rad * .45f, rad * .4f, rad * .45f, rad * .85f, rad * .75f, 0, b);
                break;
            case MobKind.Caster:
                P(r, Mm.Cone, body, rad, rad * 2.4f, rad, 0, 0, 0, b);
                P(r, Mm.Sphere, dark, rad * .45f, rad * .45f, rad * .45f, 0, rad * 2.4f, 0, b);
                var orbC = Vector3.Transform(new Vector3(rad * 1.2f, rad * 2.3f + MathF.Sin(time * 4 + i) * 3, 0), b);
                var orb = orbC;
                r.Glow(Mm.Cone, A(C(0x5fe3ffff), 0.9f), Renderer.T(3, 8, 3, time * 2, orb.X, orb.Y - 4, orb.Z));
                r.Light(orb.X, orb.Y, orb.Z, 120, C(0x5fe3ffff), 0.6f);
                break;
            case MobKind.Brute:
                P(r, Mm.Sphere, body, rad * 1.15f, rad * 1.05f, rad * 1.15f, 0, rad * 1.05f, 0, b);
                for (int k = 0; k < 4; k++)
                {
                    float a = k * 1.6f;
                    P(r, Mm.Cone, C(0x9affd8ff), rad * .22f, rad * .9f, rad * .22f, MathF.Cos(a) * rad * .5f, rad * 1.7f, MathF.Sin(a) * rad * .5f, b, (k - 1.5f) * 0.3f);
                }
                P(r, Mm.Sphere, dark, rad * .5f, rad * .5f, rad * .5f, rad * .9f, rad * 1.1f, rad * .9f, b);
                P(r, Mm.Sphere, dark, rad * .5f, rad * .5f, rad * .5f, rad * .9f, rad * 1.1f, -rad * .9f, b);
                break;
            default:
            {
                P(r, Mm.Sphere, body, rad * 1.1f, rad * .8f, rad * 1.0f, -rad * .2f, rad * .8f, 0, b);
                P(r, Mm.Sphere, dark, rad * .6f, rad * .55f, rad * .6f, rad * .8f, rad * 1.1f, 0, b);
                for (int k = 0; k < 6; k++)
                {
                    float a = k * MathF.Tau / 6 + 0.3f;
                    P(r, Mm.Cone, C(0xe0a0ffff), rad * .16f, rad * 1.1f, rad * .16f, -rad * .2f + MathF.Cos(a) * rad * .6f, rad * 1.2f, MathF.Sin(a) * rad * .6f, b, MathF.Cos(a) * 0.4f);
                }
                for (int leg = 0; leg < 6; leg++)
                {
                    float a = leg * MathF.Tau / 6, sw = MathF.Sin(time * 8 + leg) * 0.2f;
                    P(r, Mm.Cube, dark, rad * 1.1f, rad * .14f, rad * .14f, MathF.Cos(a + sw) * rad, rad * .3f, MathF.Sin(a + sw) * rad, b);
                }
                var eye = Vector3.Transform(new Vector3(rad * 1.25f, rad * 1.2f, 0), b);
                r.Glow(Mm.Sphere, A(C(0xff5aa8ff), 0.9f), Renderer.T(4, 4, 7, 0, eye.X, eye.Y, eye.Z));
                break;
            }
        }
    }
}
