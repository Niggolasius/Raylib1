using System.Numerics;
using Raylib_cs;
using Slices.Core;
using static Raylib_cs.Raylib;
using static Slices.Client.Gfx;

namespace Slices.Client;

/// <summary>Slice-specific drawing: build ghosts, order previews, regiment banners, sword sweeps.</summary>
static class Overlays
{
    public static void Under(Slice slice, Sim s, double time)
    {
        if (slice is Front f)
        {
            for (int tm = 0; tm < 2; tm++)
            {
                var o = s.Blds[f.Statue[tm]];
                float mx = tm == 1 ? s.WW - 90 : 90;
                foreach (float my in new[] { 250f, 750f })
                {
                    Ellipse(mx, my, 34, 22, 0, C(0x6b5e3cff), 20);
                    for (int k = 0; k < 5; k++) Rect(mx - 18 + k * 8, my - 6 + (k % 2) * 6, 4, 4, C(0xe3c160ff));
                }
                for (int k = 0; k < f.Miners[tm]; k++)
                {
                    float my = k % 2 == 1 ? 750 : 250;
                    float u = (MathF.Sin((float)time * .9f + k * 1.7f) + 1) / 2;
                    float x = o.Cx + (mx - o.Cx) * u * .8f, y = o.Cy + (my - o.Cy) * u;
                    Ellipse(x, y, 4, 4, 0, tm == 1 ? Red : Blue, 10);
                    if (u < .5f) Rect(x + 3, y - 5, 3, 3, C(0xe3c160ff));
                }
            }
            for (float y = 0; y < s.WH; y += 24) Line(s.WW / 2, y, s.WW / 2, y + 10, 2, new Color(255, 255, 255, 13));
        }
    }

    public static void Over(Slice slice, Sim s, Camera2D cam)
    {
        float lw = 1.5f / cam.Zoom;
        switch (slice)
        {
            case Colony c:
            {
                if (c.Tool != null)
                {
                    var (tx, ty, w) = c.GhostAt(s.In.Wx, s.In.Wy);
                    bool ok = c.CanPlace(tx, ty, w, w) && c.Gold >= (w == 1 ? Colony.WallCost : Colony.TowerCost);
                    Rect(tx * Colony.TS, ty * Colony.TS, w * Colony.TS, w * Colony.TS, ok ? new Color(143, 209, 106, 90) : new Color(255, 100, 90, 90));
                    if (c.Tool == "tower") DrawCircleLinesV(new Vector2((tx + 1) * Colony.TS, (ty + 1) * Colony.TS), 210, new Color(143, 209, 106, 90));
                }
                var rc = new Color(140, 200, 255, 130);
                Line(c.RallyX - 6, c.RallyY, c.RallyX + 6, c.RallyY, lw, rc); Line(c.RallyX, c.RallyY - 6, c.RallyX, c.RallyY + 6, lw, rc);
                break;
            }
            case Command cm:
            {
                foreach (var m in cm.Markers) Line(m.x0, m.y0, m.x1, m.y1, 2 / cam.Zoom, A(C(0x8cc8ffff), 1 - m.t / .6f));
                if (cm.RDragging && s.In.R)
                {
                    var sel = cm.SelectedRegs();
                    float moved = MathF.Sqrt((s.In.Sx - cm.DragSx) * (s.In.Sx - cm.DragSx) + (s.In.Sy - cm.DragSy) * (s.In.Sy - cm.DragSy));
                    if (sel.Count > 0 && moved >= 10)
                        foreach (var (g, cx, cy, face, files) in cm.LinePlan(sel, cm.DragX, cm.DragY, s.In.Wx, s.In.Wy))
                        {
                            int n = g.Alive, fl = Math.Max(3, Math.Min(files, n)), rows = (n + fl - 1) / fl; float sp = Command.SpacingOf(g.Type), fc = MathF.Cos(face), fs = MathF.Sin(face);
                            for (int r = 0; r < rows; r++)
                                for (int k = 0; k < fl && r * fl + k < n; k++)
                                {
                                    float lx = (k - (fl - 1) / 2f) * sp, ly = -r * sp;
                                    Rect(cx - fs * lx + fc * ly - 1.5f, cy + fc * lx + fs * ly - 1.5f, 3, 3, new Color(140, 200, 255, 130));
                                }
                        }
                }
                break;
            }
            case WarlordSlice w:
            {
                int h = w.Hero;
                if (s.Alive[h])
                {
                    float x = s.X[h], y = s.Y[h];
                    foreach (var sw in w.Sweeps)
                    {
                        float u = sw.t / .16f, a0 = (sw.a - WarlordSlice.SweepHalf + u * .3f) * 180 / MathF.PI, a1 = (sw.a + WarlordSlice.SweepHalf * (.4f + u * .6f)) * 180 / MathF.PI;
                        DrawRing(new Vector2(x, y), WarlordSlice.SweepR - 16 * (1 - u) - 4, WarlordSlice.SweepR, a0, a1, 24, A(new Color(255, 248, 225, 255), .55f * (1 - u)));
                    }
                    float fa = s.Face[h];
                    DrawRingLines(new Vector2(x, y), WarlordSlice.SweepR, WarlordSlice.SweepR, (fa - WarlordSlice.SweepHalf) * 180 / MathF.PI, (fa + WarlordSlice.SweepHalf) * 180 / MathF.PI, 24, new Color(255, 248, 225, 46));
                    float swr = s.Atk[h] >= 0 ? (s.Atk[h] < WarlordSlice.SwingWind ? -1.3f : 1.3f) : .5f;
                    Line(x + MathF.Cos(fa + swr) * 6, y + MathF.Sin(fa + swr) * 6, x + MathF.Cos(fa + swr) * 26, y + MathF.Sin(fa + swr) * 26, 2.6f, C(0xefe6cfff));
                    if (w.ArmyMode == 1) DrawCircleLinesV(new Vector2(w.ChargeX, w.ChargeY), 40, new Color(140, 200, 255, 115));
                }
                break;
            }
        }
    }

    public static void Screen(Slice slice, Sim s, Camera2D cam, int sw, int sh)
    {
        switch (slice)
        {
            case Colony c when c.Queue > 0 || c.WarnT > 0:
                foreach (var side in c.Sides)
                {
                    float x = sw / 2f, y = sh / 2f; Vector2 a, b, d;
                    if (side == "north") { y = 80; a = new(x, y - 10); b = new(x - 12, y + 8); d = new(x + 12, y + 8); }
                    else if (side == "south") { y = sh - 96; a = new(x, y + 10); b = new(x + 12, y - 8); d = new(x - 12, y - 8); }
                    else if (side == "west") { x = 30; a = new(x - 10, y); b = new(x + 8, y + 12); d = new(x + 8, y - 12); }
                    else { x = sw - 30; a = new(x + 10, y); b = new(x - 8, y - 12); d = new(x - 8, y + 12); }
                    DrawTriangle(a, b, d, A(Red, .9f)); DrawTriangle(a, d, b, A(Red, .9f));
                }
                break;
            case Command cm:
            {
                foreach (var g in cm.Regs)
                {
                    if (g.Alive <= 0) continue;
                    var p = GetWorldToScreen2D(new Vector2(g.Ccx, g.Ccy), cam);
                    if (p.X < -60 || p.X > sw + 60 || p.Y < -60 || p.Y > sh + 60) continue;
                    string label = g.Rout ? "Routing" : $"{Defs.T[g.Type].Name} {g.Alive}";
                    float w = Measure(Cond, label, 15) + 12, y = p.Y - 34 * MathF.Max(.6f, cam.Zoom);
                    var bg = g.Rout ? new Color(60, 60, 60, 204) : g.Team == 1 ? new Color(110, 30, 28, 217) : g.Selected ? new Color(40, 90, 150, 242) : new Color(25, 50, 80, 217);
                    Round(p.X - w / 2, y - 10, w, 19, 3, bg);
                    if (g.Selected) RoundLine(p.X - w / 2, y - 10, w, 19, 3, 1, C(0xcfe6ffff));
                    TextC(Cond, label, p.X, y - 8, 15, Ink);
                }
                if (cm.Dragging && s.In.L)
                {
                    float x0 = MathF.Min(cm.DragSx, s.In.Sx), y0 = MathF.Min(cm.DragSy, s.In.Sy), w = MathF.Abs(s.In.Sx - cm.DragSx), h = MathF.Abs(s.In.Sy - cm.DragSy);
                    if (w + h >= 6) { Rect(x0, y0, w, h, new Color(120, 180, 255, 26)); DrawRectangleLinesEx(new Rectangle(x0, y0, w, h), 1, new Color(200, 230, 255, 230)); }
                }
                break;
            }
        }
    }
}
