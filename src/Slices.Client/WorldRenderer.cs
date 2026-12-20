using System.Numerics;
using Raylib_cs;
using Slices.Core;
using static Raylib_cs.Raylib;
using static Slices.Client.Gfx;

namespace Slices.Client;

/// <summary>Draws the battlefield: ground with persistent decals, units, buildings, arrows and particles.
/// Turns simulation feedback events into particles and sound.</summary>
sealed class WorldRenderer
{
    RenderTexture2D ground;
    bool hasGround;
    readonly Random rng = new();
    float Rnd(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    // ---- particles (render-side only, never touch the simulation) ----
    const int QM = 12000;
    int qn;
    readonly float[] qx = new float[QM], qy = new float[QM], qz = new float[QM], qvx = new float[QM], qvy = new float[QM], qvz = new float[QM],
        qs = new float[QM], qa = new float[QM], ql = new float[QM];
    readonly byte[] qk = new byte[QM];
    readonly Color[] qc = new Color[QM], qc2 = new Color[QM];
    public int Particles => qn;
    // read access for the 3D renderer
    public int QN => qn;
    public float[] QX => qx; public float[] QY => qy; public float[] QZ => qz; public float[] QS => qs; public float[] QA => qa; public float[] QL => ql;
    public byte[] QK => qk; public Color[] QC => qc;
    public Texture2D GroundTexture => ground.Texture;
    /// <summary>In 3D the ground texture is sampled bottom-up, so decals are stamped mirrored.</summary>
    public bool FlipY;
    float worldH;
    /// <summary>Events the HUD reacts to (ability ready, refused, loot picked up).</summary>
    public readonly List<FxEvent> UiEvents = new(64);

    // ---- decals waiting to be stamped into the ground texture ----
    struct Stamp { public byte Kind; public float X, Y, S, A; public Color C, C2; }
    readonly List<Stamp> stamps = new(4096);

    public void Reset(Sim sim, uint groundRgba)
    {
        qn = 0; stamps.Clear(); UiEvents.Clear(); worldH = sim.WH;
        if (hasGround) UnloadRenderTexture(ground);
        ground = LoadRenderTexture((int)sim.WW, (int)sim.WH); hasGround = true;
        SetTextureFilter(ground.Texture, TextureFilter.Bilinear);
        BeginTextureMode(ground);
        ClearBackground(C(groundRgba));
        int n = (int)(sim.WW * sim.WH / 2500);
        for (int k = 0; k < n; k++)
            Ellipse(Rnd(0, sim.WW), Rnd(0, sim.WH), Rnd(10, 70), Rnd(6, 40), Rnd(0, 3), rng.NextDouble() < 0.5 ? new Color(255, 255, 255, 6) : new Color(0, 0, 0, 13), 16);
        n = (int)(sim.WW * sim.WH / 900);
        for (int k = 0; k < n; k++)
            Rect(Rnd(0, sim.WW), Rnd(0, sim.WH), Rnd(1, 2.5f), Rnd(1, 2), rng.NextDouble() < 0.5 ? new Color(255, 255, 255, 13) : new Color(0, 0, 0, 30));
        EndTextureMode();
    }

    void Part(float x, float y, float vx, float vy, float vz, float s, Color c, byte k, float a = 0, Color c2 = default)
    {
        if (qn >= QM) return;
        int n = qn++;
        qx[n] = x; qy[n] = y; qz[n] = k == 2 ? 0 : 2; qvx[n] = vx; qvy[n] = vy; qvz[n] = vz; qs[n] = s; qc[n] = c; qk[n] = k; qa[n] = a; ql[n] = 0; qc2[n] = c2;
    }

    static Color ChipOf(Building o) => o.Kind switch { "wall" => C(0x9a907cff), "core" => C(0x9a8a6cff), "statue" => o.Team == 0 ? C(0x7d9cc0ff) : C(0xc07d7bff), _ => C(0x8b8170ff) };

    /// <summary>Consume the simulation's feedback events.</summary>
    public void Consume(Sim sim, Audio audio, in Rectangle view)
    {
        foreach (var e in sim.Fx)
        {
            bool vis = e.X > view.X - 80 && e.X < view.X + view.Width + 80 && e.Y > view.Y - 80 && e.Y < view.Y + view.Height + 80;
            switch (e.Kind)
            {
                case FxKind.Hit:
                case FxKind.Heavy:
                    Part(e.X, e.Y, e.Nx * Rnd(80, 160) + Rnd(-40, 40), e.Ny * Rnd(80, 160) + Rnd(-40, 40), 0, e.Kind == FxKind.Heavy ? 2.4f : 1.6f, C(0xfff7e0ff), 1);
                    if (vis) audio.Add(e.Kind == FxKind.Heavy ? Audio.S.Heavy : Audio.S.Hit, 1);
                    break;
                case FxKind.Death:
                {
                    var col = Cols[e.Team, e.Type]; float r = e.B, sp = MathF.Min(260, e.A * 0.9f + 50);
                    Part(e.X, e.Y, e.Nx * sp + Rnd(-20, 20), e.Ny * sp + Rnd(-20, 20), 0, r, col.Dark, 2, MathF.Atan2(e.Ny, e.Nx) + Rnd(-.4f, .4f), col.Blood);
                    int n = 3 + (int)(r / 2);
                    for (int q = 0; q < n; q++) { float s2 = Rnd(.4f, 1.1f) * sp; Part(e.X, e.Y, e.Nx * s2 + Rnd(-70, 70), e.Ny * s2 + Rnd(-70, 70), Rnd(70, 190), Rnd(1.5f, 3) * (r / 5), q % 2 == 1 ? col.Body : col.Blood, 0); }
                    if (vis) audio.Add(Audio.S.Death, r > 9 ? 3 : 1);
                    break;
                }
                case FxKind.BldHit:
                {
                    var o = sim.Blds[e.Index]; float d = MathF.Max(1, MathF.Sqrt(e.Nx * e.Nx + e.Ny * e.Ny));
                    for (int k = 0; k < 3; k++) Part(e.X, e.Y, Rnd(-60, 60) + e.Nx / d * 50, Rnd(-60, 60) + e.Ny / d * 50, Rnd(40, 110), Rnd(1.5f, 3), ChipOf(o), 0);
                    if (vis) audio.Add(Audio.S.Thud, 1 + e.A / 30);
                    break;
                }
                case FxKind.BldDead:
                {
                    var o = sim.Blds[e.Index];
                    for (int k = 0; k < 26; k++) Part(Rnd(o.X, o.X + o.W), Rnd(o.Y, o.Y + o.H), Rnd(-90, 90), Rnd(-90, 90), Rnd(60, 200), Rnd(2, 4.5f), ChipOf(o), 0);
                    stamps.Add(new Stamp { Kind = 3, X = o.Cx, Y = o.Cy, S = MathF.Max(o.W, o.H) * 0.6f, C = new Color(20, 16, 12, 120) });
                    if (vis) audio.Add(Audio.S.Slam, 3);
                    break;
                }
                case FxKind.ArrowStuck:
                    stamps.Add(new Stamp { Kind = 2, X = e.X, Y = e.Y, A = MathF.Atan2(e.Ny, e.Nx), C = new Color(40, 32, 22, 200) });
                    Part(e.X, e.Y, Rnd(-20, 20), Rnd(-20, 20), Rnd(20, 50), 1.5f, C(0x6b604bff), 0);
                    break;
                case FxKind.Slam:
                    if (e.A > 0)
                    {
                        Part(e.X, e.Y, 0, 0, 0, e.A, new Color(235, 220, 190, 130), 3);
                        for (int q = 0; q < 10; q++) { float a = q / 10f * MathF.Tau; Part(e.X, e.Y, MathF.Cos(a) * 120, MathF.Sin(a) * 120, Rnd(30, 70), 2.5f, C(0x6b604bff), 0); }
                    }
                    if (vis) audio.Add(Audio.S.Slam, e.B);
                    break;
                case FxKind.Bow: if (vis) audio.Add(Audio.S.Bow, .6f); break;
                case FxKind.Swing: if (vis) audio.Add(Audio.S.Swing, 1); break;
                case FxKind.Ring: Part(e.X, e.Y, 0, 0, 0, e.A, e.B == 1 ? new Color(124, 192, 255, 130) : new Color(140, 200, 255, 230), 3); break;
                case FxKind.Placed: Part(e.X, e.Y, 0, 0, 0, e.A, new Color(235, 220, 190, 150), 3); audio.Ui(true); break;
                case FxKind.Shock:
                    Part(e.X, e.Y, 0, 0, 0, e.A * 1.1f, new Color(255, 236, 200, 220), 3);
                    Part(e.X, e.Y, 0, 0, 0, e.A * 0.7f, new Color(235, 220, 190, 160), 3);
                    for (int q = 0; q < 28; q++) { float a = q / 28f * MathF.Tau; Part(e.X + MathF.Cos(a) * 14, e.Y + MathF.Sin(a) * 14, MathF.Cos(a) * Rnd(140, 260), MathF.Sin(a) * Rnd(140, 260), Rnd(60, 160), Rnd(2, 3.5f), C(0x6b604bff), 0); }
                    stamps.Add(new Stamp { Kind = 3, X = e.X, Y = e.Y, S = e.A * 0.42f, C = new Color(20, 16, 12, 26) });
                    for (int q = 0; q < 9; q++) stamps.Add(new Stamp { Kind = 4, X = e.X, Y = e.Y, S = e.A * Rnd(0.3f, 0.62f), A = q / 9f * MathF.Tau + Rnd(-0.25f, 0.25f), C = new Color(28, 22, 15, 80) });
                    if (vis) audio.Add(Audio.S.Slam, e.B);
                    break;
                case FxKind.Pickup: audio.Add(e.B == 1 ? Audio.S.CoinGold : Audio.S.Coin, 1); UiEvents.Add(e); break;
                case FxKind.Ready: audio.Add(Audio.S.Ready, 1); UiEvents.Add(e); break;
                case FxKind.Denied: audio.Ui(false); UiEvents.Add(e); break;
            }
        }
        sim.Fx.Clear();
    }

    public void StepParticles(float dt)
    {
        for (int n = 0; n < qn; n++)
        {
            ql[n] += dt; byte k = qk[n]; bool dead = false;
            if (k == 1) { qx[n] += qvx[n] * dt; qy[n] += qvy[n] * dt; qvx[n] *= 0.9f; qvy[n] *= 0.9f; if (ql[n] > .18f) dead = true; }
            else if (k == 3) { if (ql[n] > .35f) dead = true; }
            else if (k == 2)
            {
                float f = MathF.Exp(-7 * dt); qvx[n] *= f; qvy[n] *= f; qx[n] += qvx[n] * dt; qy[n] += qvy[n] * dt;
                if (ql[n] > .45f) { stamps.Add(new Stamp { Kind = 1, X = qx[n], Y = qy[n], S = qs[n], A = qa[n], C = qc[n], C2 = qc2[n] }); dead = true; }
            }
            else
            {
                qvz[n] -= 520 * dt; qz[n] += qvz[n] * dt; qx[n] += qvx[n] * dt; qy[n] += qvy[n] * dt;
                if (qz[n] <= 0)
                {
                    qz[n] = 0;
                    if (MathF.Abs(qvz[n]) < 60 || ql[n] > 1.2f) { stamps.Add(new Stamp { Kind = 0, X = qx[n], Y = qy[n], S = qs[n], C = qc[n] }); dead = true; }
                    else { qvz[n] *= -.35f; qvx[n] *= .5f; qvy[n] *= .5f; }
                }
            }
            if (dead)
            {
                qn--;
                qx[n] = qx[qn]; qy[n] = qy[qn]; qz[n] = qz[qn]; qvx[n] = qvx[qn]; qvy[n] = qvy[qn]; qvz[n] = qvz[qn];
                qs[n] = qs[qn]; qa[n] = qa[qn]; ql[n] = ql[qn]; qk[n] = qk[qn]; qc[n] = qc[qn]; qc2[n] = qc2[qn];
                n--;
            }
        }
    }

    /// <summary>Bodies and debris stay on the ground as cheap texture, not as entities.</summary>
    public void FlushStamps()
    {
        if (stamps.Count == 0) return;
        BeginTextureMode(ground);
        foreach (var s0 in stamps)
        {
            var s = s0;
            if (FlipY) { s.Y = worldH - s.Y; s.A = -s.A; }
            switch (s.Kind)
            {
                case 0: Rect(s.X - s.S / 2, s.Y - s.S / 2, s.S, s.S * .8f, A(s.C, .85f)); break;
                case 1:
                    if (s.C2.A > 0) Ellipse(s.X + MathF.Cos(s.A) * s.S * .6f, s.Y + MathF.Sin(s.A) * s.S * .6f, s.S * 1.5f, s.S * 1.1f, s.A, A(s.C2, .55f), 14);
                    Ellipse(s.X, s.Y, s.S * 1.25f, s.S * .7f, s.A, A(s.C, .9f), 14);
                    break;
                case 2: Line(s.X, s.Y, s.X - MathF.Cos(s.A) * 5, s.Y - MathF.Sin(s.A) * 5, 1, s.C); break;
                case 3: Ellipse(s.X, s.Y, s.S, FlipY ? s.S : s.S * .8f, 0, s.C, 24); break;
                case 4:
                    {   // ground crack: two jagged segments, thinning out
                        float mx = s.X + MathF.Cos(s.A) * s.S * .5f, my = s.Y + MathF.Sin(s.A) * s.S * .5f, b = s.A + (((int)(s.X * 7 + s.S) & 1) == 0 ? .35f : -.35f);
                        Line(s.X, s.Y, mx, my, 1.7f, s.C);
                        Line(mx, my, mx + MathF.Cos(b) * s.S * .5f, my + MathF.Sin(b) * s.S * .5f, 1.1f, A(s.C, .7f));
                        break;
                    }
            }
        }
        EndTextureMode();
        stamps.Clear();
    }

    public void DrawGround(Sim sim)
    {
        var tex = ground.Texture;
        DrawTexturePro(tex, new Rectangle(0, 0, tex.Width, -tex.Height), new Rectangle(0, 0, sim.WW, sim.WH), Vector2.Zero, 0, Color.White);
    }

    // ---------------- units ----------------
    public void DrawUnits(Sim s, float al, in Rectangle view)
    {
        float vx0 = view.X - 30, vy0 = view.Y - 30, vx1 = view.X + view.Width + 30, vy1 = view.Y + view.Height + 30;
        var shadow = new Color(0, 0, 0, 72);
        // pass 1: shadows and selection rings (under everything)
        for (int i = 0; i < s.Hi; i++)
        {
            if (!s.Alive[i]) continue;
            float x = s.PX[i] + (s.X[i] - s.PX[i]) * al, y = s.PY[i] + (s.Y[i] - s.PY[i]) * al;
            if (x < vx0 || x > vx1 || y < vy0 || y > vy1) continue;
            float r = s.R[i];
            Ellipse(x + 1.5f, y + 2.5f, r * 1.1f, r * .8f, 0, shadow, 10);
            if (s.Sel[i]) Ellipse(x, y, r + 2.6f, r + 2.6f, 0, new Color(235, 240, 255, 215), 12);
        }
        // pass 2: bodies with outline, flash and weapon
        for (int i = 0; i < s.Hi; i++)
        {
            if (!s.Alive[i]) continue;
            float x = s.PX[i] + (s.X[i] - s.PX[i]) * al, y = s.PY[i] + (s.Y[i] - s.PY[i]) * al;
            if (x < vx0 || x > vx1 || y < vy0 || y > vy1) continue;
            byte ty = s.Type[i], tm = s.Team[i];
            float r = s.R[i], f = s.Face[i], fc = MathF.Cos(f), fs = MathF.Sin(f);
            // anticipation (pull back) then strike (lunge forward)
            float off = 0, wa = 0, a = s.Atk[i];
            if (a >= 0)
            {
                if (a < Sim.Wind) { off = -a / Sim.Wind * 1.8f; wa = -a / Sim.Wind; }
                else { float u = (a - Sim.Wind) / (Sim.AtkEnd - Sim.Wind); off = 3.2f * (1 - u) * (1 - u) * (u < .1f ? u * 10 : 1); wa = -1 + 2.2f * MathF.Min(1, (a - Sim.Wind) / .05f) - .6f * u; }
            }
            float ox = x + fc * off, oy = y + fs * off;
            float sq = s.Sq[i], rx = r * (1 + sq), ry = r * (1 - sq * .7f), rot = s.SqA[i];
            if (ty == UT.Cavalry) { rx = r * 1.45f * (1 + sq * .5f); ry = r * .8f * (1 - sq * .4f); rot = f; }
            var col = Cols[tm, ty];
            int seg = r > 9 ? 22 : 12;
            if (s.Flash[i] > 0) Ellipse(ox, oy, rx + .6f, ry + .6f, rot, Color.White, seg);
            else { Ellipse(ox, oy, rx + 1.2f, ry + 1.2f, rot, col.Dark, seg); Ellipse(ox, oy, rx, ry, rot, col.Body, seg); }
            float wang = f + wa, wc = MathF.Cos(wang), ws = MathF.Sin(wang);
            if (ty == UT.Giant || ty == UT.Brute || ty == UT.Warchief) Line(ox + wc * r * .7f, oy + ws * r * .7f, ox + wc * (r + 9), oy + ws * (r + 9), 3.2f, C(0x8a7458ff));
            else if (ty == UT.Zombie || ty == UT.Runner)
            {
                float ax = -fs * r * .6f, ay = fc * r * .6f; var c2 = C(0xcfc3b0ff);
                Line(ox + fc * r * .5f + ax, oy + fs * r * .5f + ay, ox + fc * (r + 3) + ax, oy + fs * (r + 3) + ay, 1.4f, c2);
                Line(ox + fc * r * .5f - ax, oy + fs * r * .5f - ay, ox + fc * (r + 3) - ax, oy + fs * (r + 3) - ay, 1.4f, c2);
            }
            else if (ty != UT.Warlord)
            {
                float wl = ty == UT.Archer ? r + 2 : ty == UT.Spearman ? r + 9 : r + 4.5f;
                Line(ox + wc * r * .4f, oy + ws * r * .4f, ox + wc * wl, oy + ws * wl, 1.5f, tm == 0 ? Weapon : C(0xcfc3b0ff));
            }
            if (ty == UT.Warlord || ty == UT.Warchief)
                DrawRing(new Vector2(x, y), r + 2.2f, r + 4f, 0, 360, 32, ty == UT.Warlord ? C(0xf0d27aff) : C(0xffb36bff));
            if ((ty == UT.Warlord || ty == UT.Giant || ty == UT.Brute || ty == UT.Warchief) && s.Hp[i] < s.MaxHp[i])
            {
                float w = r * 2.4f;
                Rect(x - w / 2, y - r - 9, w, 3.5f, new Color(0, 0, 0, 150));
                Rect(x - w / 2, y - r - 9, w * MathF.Max(0, s.Hp[i] / s.MaxHp[i]), 3.5f, tm == 1 ? Bad : Good);
            }
        }
    }

    public void DrawBuildings(Sim s)
    {
        foreach (var o in s.Blds)
        {
            if (!o.Alive) continue;
            float sy = 1 + o.Sq, sx = 1 - o.Sq * .6f, w = o.W * sx, h = o.H * sy, x = o.Cx - w / 2, y = o.Cy - h / 2;
            Color body, edge;
            switch (o.Kind)
            {
                case "core": body = C(0x6d6250ff); edge = C(0x2a241bff); break;
                case "wall": body = C(0x7a705fff); edge = C(0x3a342aff); break;
                case "tower": body = C(0x5b5244ff); edge = C(0x2a241bff); break;
                default: body = o.Team == 0 ? C(0x4d6f99ff) : C(0x9a4d4bff); edge = o.Team == 0 ? C(0x1f3249ff) : C(0x4a1f1eff); break;
            }
            Rect(x + 3, y + 4, w, h, new Color(0, 0, 0, 76));
            Rect(x, y, w, h, edge);
            Rect(x + 1.5f, y + 1.5f, w - 3, h - 3, body);
            if (o.Kind == "core") { Rect(o.Cx - 18 * sx, o.Cy - 18 * sy, 36 * sx, 36 * sy, C(0x4e4536ff)); Rect(o.Cx - 6, o.Cy - 6, 12, 12, Blue); }
            if (o.Kind == "tower") { DrawCircleV(new Vector2(o.Cx, o.Cy), 11, C(0x3e372dff)); Rect(o.Cx - 3, o.Cy - 3, 6, 6, Blue); }
            if (o.Kind == "statue") { Rect(o.Cx - 14 * sx, o.Y + 14, 28 * sx, h - 28, A(edge, .6f)); }
            if (o.Flash > 0) Rect(x, y, w, h, A(Color.White, o.Flash / .05f * .55f));
            bool showHp = o.Kind == "wall" ? o.Hp < o.MaxHp * .6f : o.Hp < o.MaxHp;
            if (showHp)
            {
                float bw = MathF.Max(18, o.W);
                Rect(o.Cx - bw / 2, o.Y - 8, bw, 3.5f, new Color(0, 0, 0, 150));
                Rect(o.Cx - bw / 2, o.Y - 8, bw * MathF.Max(0, o.Hp / o.MaxHp), 3.5f, o.Team == 1 ? Bad : Good);
            }
        }
    }

    public void DrawArrows(Sim s)
    {
        var sh = new Color(0, 0, 0, 76); var ar = C(0xefe6cfff);
        for (int k = 0; k < s.PN; k++)
        {
            float u = MathF.Min(1, s.PT[k] / s.PD[k]);
            float x = s.PSx[k] + (s.PTx[k] - s.PSx[k]) * u, y = s.PSy[k] + (s.PTy[k] - s.PSy[k]) * u;
            float h = 4 * s.PH[k] * u * (1 - u) + s.PSh[k] * (1 - u);
            float dx = s.PTx[k] - s.PSx[k], dy = s.PTy[k] - s.PSy[k], dd = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
            float rise = 4 * s.PH[k] * (1 - 2 * u) / MathF.Max(1, dd); // slope of the arc, tilts the arrow
            float ux = dx / dd, uy = dy / dd - rise, ul = MathF.Max(0.001f, MathF.Sqrt(ux * ux + uy * uy));
            Line(x, y, x - dx / dd * 5, y - dy / dd * 5, 1.2f, sh);
            Line(x, y - h, x - ux / ul * 7, y - h - uy / ul * 7, 1.4f, ar);
        }
    }

    public void DrawParticles()
    {
        for (int n = 0; n < qn; n++)
        {
            byte k = qk[n]; float x = qx[n], y = qy[n], s = qs[n];
            if (k == 1) Rect(x - s / 2, y - s / 2, s, s, A(qc[n], 1 - ql[n] / .18f));
            else if (k == 3)
            {
                float u = ql[n] / .35f, rr = s * (.4f + u * .9f), w = 3 * (1 - u) + .5f;
                DrawRing(new Vector2(x, y), MathF.Max(0, rr - w), rr, 0, 360, 40, A(qc[n], (1 - u) * qc[n].A / 255f));
            }
            else if (k == 2) { float u = MathF.Min(1, ql[n] / .3f); Ellipse(x, y, s * (1 + u * .25f), s * (1 - u * .3f), qa[n], qc[n], 14); }
            else
            {
                if (qz[n] > 2) Rect(x - s / 2, y - s / 3, s, s * .6f, new Color(0, 0, 0, 64));
                Rect(x - s / 2, y - s / 2 - qz[n], s, s, qc[n]);
            }
        }
    }
}
