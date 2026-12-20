namespace Slices.Core;

public sealed class Regiment
{
    public int Team; public byte Type;
    public readonly List<int> Ids = new();
    public int N0, Files, Alive;
    public float Cx, Cy, Face, Ccx, Ccy, Fcx, Fcy;
    public bool Moving, Rout, Selected, Charging;
}

/// <summary>Direction 2: command regiments in a field battle (Total War style, top-down).</summary>
public sealed class Command : Slice
{
    public override string Id => "command";
    public override string Name => "Field Command";
    public override string Ref => "Like Total War, top-down";
    public override string Pitch => "Two armies of regiments meet on an open field. Select regiments, drag out battle lines, flank with cavalry and break the enemy.";
    public override string Judge => "Judge: is moving formations and timing a cavalry charge more fun than building?";
    public override string Help => "Left-drag: select regiments. Right-click: move. Right-drag: draw a battle line. C: charge. H: halt. Ctrl+A: select all. Wheel: zoom.";
    public override uint Ground => 0x2f3826ff;

    public const float Spc = 11;
    public readonly List<Regiment> Regs = new();
    public bool Dragging, RDragging;
    public float DragX, DragY, DragSx, DragSy;
    bool dragAdd;
    float aiT;
    public readonly List<(float x0, float y0, float x1, float y1, float t)> Markers = new();

    public static float SpacingOf(byte type) => Spc * (Defs.T[type].R > 6 ? 1.5f : 1);

    public override void Init()
    {
        Sim.WW = 2400; Sim.WH = 1500;
        Mk(0, UT.Infantry, 120, 700, 560, 24); Mk(0, UT.Infantry, 120, 700, 760, 24); Mk(0, UT.Infantry, 120, 700, 960, 24); Mk(0, UT.Spearman, 100, 640, 1160, 20);
        Mk(0, UT.Archer, 80, 560, 660, 20); Mk(0, UT.Archer, 80, 560, 880, 20); Mk(0, UT.Cavalry, 50, 600, 340, 10); Mk(0, UT.Cavalry, 50, 600, 1300, 10);
        Mk(1, UT.Infantry, 125, 1700, 540, 25); Mk(1, UT.Infantry, 125, 1700, 760, 25); Mk(1, UT.Infantry, 125, 1700, 980, 25); Mk(1, UT.Infantry, 105, 1700, 1180, 21);
        Mk(1, UT.Archer, 85, 1820, 650, 22); Mk(1, UT.Archer, 85, 1820, 900, 22); Mk(1, UT.Cavalry, 52, 1780, 330, 11); Mk(1, UT.Cavalry, 52, 1780, 1320, 11);
        CamX = 1150; CamY = 800; CamZ = 0.75f;
        Buttons.Add(new ActionButton { Id = "all", Label = "Select all", Key = "", On = () => { SelectAll(); return true; } });
        Buttons.Add(new ActionButton { Id = "charge", Label = "Charge", Key = "c", On = CmdCharge });
        Buttons.Add(new ActionButton { Id = "halt", Label = "Halt", Key = "h", On = CmdHalt });
    }

    void Mk(int team, byte type, int n, float x, float y, int files)
    {
        var g = new Regiment { Team = team, Type = type, N0 = n, Files = files, Cx = x, Cy = y, Ccx = x, Ccy = y, Face = team == 1 ? MathF.PI : 0, Alive = n };
        int id = Regs.Count; Regs.Add(g);
        for (int k = 0; k < n; k++) { int i = Sim.Spawn(type, (byte)team, x, y); Sim.Grp[i] = (short)id; g.Ids.Add(i); }
        Form(g, x, y, g.Face, files, true);
    }

    /// <summary>Assigns every living soldier a slot in a ranks-and-files block whose front centre is (cx, cy).</summary>
    void Form(Regiment g, float cx, float cy, float face, int files, bool instant = false)
    {
        var s = Sim;
        g.Ids.RemoveAll(i => !s.Alive[i]);
        int n = g.Ids.Count;
        files = Math.Max(3, Math.Min(files, Math.Max(3, n)));
        g.Files = files; g.Cx = cx; g.Cy = cy; g.Face = face;
        float fc = MathF.Cos(face), fs = MathF.Sin(face), rx = -fs, ry = fc, sp = SpacingOf(g.Type);
        // order soldiers by their current position so they don't cross each other on the way
        var proj = g.Ids.Select(i => (i, side: (s.X[i] - g.Ccx) * rx + (s.Y[i] - g.Ccy) * ry, fwd: (s.X[i] - g.Ccx) * fc + (s.Y[i] - g.Ccy) * fs))
            .OrderByDescending(p => p.fwd).ToArray();
        int rows = (int)MathF.Ceiling(n / (float)files);
        float fx = 0, fy = 0;
        for (int r = 0; r < rows; r++)
        {
            var row = proj.Skip(r * files).Take(files).OrderBy(p => p.side).ToArray();
            for (int c = 0; c < row.Length; c++)
            {
                int i = row[c].i;
                float lx = (c - (row.Length - 1) / 2f) * sp, ly = -r * sp;
                s.GX[i] = cx + rx * lx + fc * ly; s.GY[i] = cy + ry * lx + fs * ly;
                fx += s.GX[i]; fy += s.GY[i];
                if (instant) { s.X[i] = s.PX[i] = s.GX[i] + Rnd(-1, 1); s.Y[i] = s.PY[i] = s.GY[i] + Rnd(-1, 1); s.Face[i] = face; }
            }
        }
        g.Fcx = n > 0 ? fx / n : cx; g.Fcy = n > 0 ? fy / n : cy;
    }

    void SyncSel()
    {
        var s = Sim;
        for (int i = 0; i < s.Hi; i++) if (s.Alive[i] && s.Grp[i] >= 0) s.Sel[i] = Regs[s.Grp[i]].Selected;
    }

    void SelectAll() { foreach (var g in Regs) g.Selected = g.Team == 0 && !g.Rout && g.Alive > 0; SyncSel(); }

    int RegAt(float wx, float wy)
    {
        var s = Sim; int best = -1; float bd = 14 * 14;
        for (int i = 0; i < s.Hi; i++)
            if (s.Alive[i] && s.Team[i] == 0 && s.Grp[i] >= 0)
            {
                float d = (s.X[i] - wx) * (s.X[i] - wx) + (s.Y[i] - wy) * (s.Y[i] - wy);
                if (d < bd) { bd = d; best = s.Grp[i]; }
            }
        return best;
    }

    public List<Regiment> SelectedRegs() => Regs.Where(g => g.Selected && !g.Rout && g.Alive > 0).ToList();

    public override void PointerDown(int button, float wx, float wy, bool shift)
    {
        if (button == 0) { Dragging = true; DragX = wx; DragY = wy; DragSx = Sim.In.Sx; DragSy = Sim.In.Sy; dragAdd = shift; }
        if (button == 1) { RDragging = true; DragX = wx; DragY = wy; DragSx = Sim.In.Sx; DragSy = Sim.In.Sy; }
    }

    public override void PointerUp(int button, float wx, float wy)
    {
        var s = Sim;
        float moved = MathF.Sqrt((s.In.Sx - DragSx) * (s.In.Sx - DragSx) + (s.In.Sy - DragSy) * (s.In.Sy - DragSy));
        if (button == 0 && Dragging)
        {
            Dragging = false;
            if (!dragAdd) foreach (var r in Regs) r.Selected = false;
            if (moved < 6)
            {
                int g = RegAt(wx, wy);
                if (g >= 0 && !Regs[g].Rout) Regs[g].Selected = !dragAdd || !Regs[g].Selected;
            }
            else
            {
                float x0 = MathF.Min(DragX, wx), x1 = MathF.Max(DragX, wx), y0 = MathF.Min(DragY, wy), y1 = MathF.Max(DragY, wy);
                for (int i = 0; i < s.Hi; i++)
                    if (s.Alive[i] && s.Team[i] == 0 && s.Grp[i] >= 0 && s.X[i] >= x0 && s.X[i] <= x1 && s.Y[i] >= y0 && s.Y[i] <= y1 && !Regs[s.Grp[i]].Rout)
                        Regs[s.Grp[i]].Selected = true;
            }
            SyncSel();
        }
        if (button == 1 && RDragging)
        {
            RDragging = false;
            var sel = SelectedRegs();
            if (sel.Count == 0) return;
            if (moved < 10) OrderMove(sel, wx, wy); else OrderLine(sel, DragX, DragY, wx, wy);
        }
    }

    public List<(Regiment g, float cx, float cy, float face, int files)> LinePlan(List<Regiment> sel, float x0, float y0, float x1, float y1)
    {
        float L = MathF.Max(1, Sim.Dist(x0, y0, x1, y1)), ux = (x1 - x0) / L, uy = (y1 - y0) / L, fx = -uy, fy = ux;
        float gx = sel.Average(g => g.Ccx), gy = sel.Average(g => g.Ccy), mx = (x0 + x1) / 2, my = (y0 + y1) / 2;
        float dot = (mx - gx) * fx + (my - gy) * fy;
        if (MathF.Abs(dot) < 20) dot = Regs.Where(g => g.Team == 1 && !g.Rout).Sum(g => (g.Ccx - mx) * fx + (g.Ccy - my) * fy);
        if (dot < 0) { fx = -fx; fy = -fy; }
        float tot = sel.Sum(g => g.Alive), acc = 0, face = MathF.Atan2(fy, fx);
        var outp = new List<(Regiment, float, float, float, int)>();
        foreach (var g in sel.OrderBy(g => (g.Ccx - x0) * ux + (g.Ccy - y0) * uy))
        {
            float seg = L * g.Alive / tot, c = acc + seg / 2; acc += seg;
            outp.Add((g, x0 + ux * c, y0 + uy * c, face, Math.Max(4, (int)MathF.Round(seg / SpacingOf(g.Type)))));
        }
        return outp;
    }

    void OrderLine(List<Regiment> sel, float x0, float y0, float x1, float y1)
    {
        foreach (var (g, cx, cy, face, files) in LinePlan(sel, x0, y0, x1, y1)) { g.Charging = false; g.Moving = true; Form(g, cx, cy, face, files); }
        Markers.Add((x0, y0, x1, y1, 0));
        Sim.Emit(FxKind.Ring, x0, y0, 0, 0, 22);
    }

    void OrderMove(List<Regiment> sel, float wx, float wy)
    {
        float gx = sel.Average(g => g.Ccx), gy = sel.Average(g => g.Ccy), face = MathF.Atan2(wy - gy, wx - gx);
        bool near = Sim.Dist(wx, wy, gx, gy) < 30;
        foreach (var g in sel)
        {
            g.Charging = false; g.Moving = true;
            float f = sel.Count > 1 ? face : MathF.Atan2(wy - g.Ccy, wx - g.Ccx);
            Form(g, wx + g.Ccx - gx, wy + g.Ccy - gy, near ? g.Face : f, g.Files);
        }
        Sim.Emit(FxKind.Ring, wx, wy, 0, 0, 22);
    }

    bool CmdCharge()
    {
        var sel = SelectedRegs(); if (sel.Count == 0) return false;
        foreach (var g in sel) { g.Charging = true; g.Moving = true; }
        return true;
    }

    bool CmdHalt()
    {
        var sel = SelectedRegs(); if (sel.Count == 0) return false;
        foreach (var g in sel) { g.Charging = false; Form(g, g.Ccx + MathF.Cos(g.Face) * 4, g.Ccy + MathF.Sin(g.Face) * 4, g.Face, g.Files); }
        return true;
    }

    public override void Key(string k, bool ctrl) { if (k == "a" && ctrl) SelectAll(); }

    Regiment? NearestReg(Regiment g, Func<Regiment, bool>? filter = null)
    {
        Regiment? best = null; float bd = float.MaxValue;
        foreach (var h in Regs)
        {
            if (h.Team == g.Team || h.Rout || h.Alive <= 0) continue;
            if (filter != null && !filter(h)) continue;
            float d = (h.Ccx - g.Ccx) * (h.Ccx - g.Ccx) + (h.Ccy - g.Ccy) * (h.Ccy - g.Ccy);
            if (d < bd) { bd = d; best = h; }
        }
        return best;
    }

    public override void PreStep()
    {
        var s = Sim; T += Sim.Step;
        for (int k = Markers.Count - 1; k >= 0; k--) { var m = Markers[k]; m.t += Sim.Step; if (m.t > 0.6f) Markers.RemoveAt(k); else Markers[k] = m; }
        if (s.StepN % 15 == 0)
        {
            foreach (var g in Regs)
            {
                g.Ids.RemoveAll(i => !s.Alive[i]);
                float sx = 0, sy = 0; foreach (int i in g.Ids) { sx += s.X[i]; sy += s.Y[i]; }
                g.Alive = g.Ids.Count;
                if (g.Alive > 0) { g.Ccx = sx / g.Alive; g.Ccy = sy / g.Alive; }
                if (!g.Rout && g.Alive > 0 && g.Alive < g.N0 * 0.28f)
                {
                    g.Rout = true; g.Selected = false;
                    foreach (int i in g.Ids) { s.Mode[i] = Sim.Flee; s.Sel[i] = false; }
                    string nm = Defs.T[g.Type].Name.ToLowerInvariant();
                    Toast(g.Team == 1 ? $"Enemy {nm} are routing" : $"Your {nm} are routing");
                }
                if (g.Moving && Sim.Dist(g.Ccx, g.Ccy, g.Fcx, g.Fcy) < 25) g.Moving = false;
                if (g.Charging && !g.Rout)
                {
                    var h = NearestReg(g);
                    if (h != null) { g.Cx = h.Ccx; g.Cy = h.Ccy; foreach (int i in g.Ids) { s.GX[i] = h.Ccx; s.GY[i] = h.Ccy; } }
                }
                var t = Defs.T[g.Type];
                float ag = g.Charging ? 140 : t.Ranged ? (g.Moving ? 0 : 230) : (g.Moving ? 18 : 55);
                foreach (int i in g.Ids) s.Aggro[i] = ag;
            }
            bool a0 = Regs.Any(g => g.Team == 0 && !g.Rout && g.Alive > 0), a1 = Regs.Any(g => g.Team == 1 && !g.Rout && g.Alive > 0);
            if (!a1) End(true, $"The enemy army broke. Enemy losses: {s.Kills[0]}, yours: {s.Kills[1]}.");
            else if (!a0) End(false, $"Your army broke. Enemy losses: {s.Kills[0]}, yours: {s.Kills[1]}.");
        }
        aiT -= Sim.Step;
        if (aiT <= 0 && T > 5)
        {
            aiT = 1.6f;
            foreach (var g in Regs)
            {
                if (g.Team != 1 || g.Rout || g.Alive <= 0) continue;
                if (g.Type == UT.Archer)
                {
                    var h = NearestReg(g); if (h == null) continue;
                    float d = Sim.Dist(h.Ccx, h.Ccy, g.Ccx, g.Ccy);
                    if (d > 230) { float a = MathF.Atan2(h.Ccy - g.Ccy, h.Ccx - g.Ccx); Form(g, g.Ccx + MathF.Cos(a) * (d - 200), g.Ccy + MathF.Sin(a) * (d - 200), a, g.Files); g.Moving = true; }
                }
                else if (g.Type == UT.Cavalry) { if (T >= 14) g.Charging = true; }
                else
                {
                    var h = NearestReg(g, h => h.Type != UT.Cavalry) ?? NearestReg(g); if (h == null) continue;
                    float d = Sim.Dist(h.Ccx, h.Ccy, g.Ccx, g.Ccy);
                    if (d < 120) g.Charging = true;
                    else { float a = MathF.Atan2(h.Ccy - g.Ccy, h.Ccx - g.Ccx); Form(g, h.Ccx - MathF.Cos(a) * 20, h.Ccy - MathF.Sin(a) * 20, a, g.Files); g.Moving = true; }
                }
            }
        }
    }

    public override bool Leash(int i, int j)
    {
        var s = Sim; if (s.Grp[i] < 0) return true;
        var g = Regs[s.Grp[i]];
        return g.Charging || Sim.Dist(s.X[i], s.Y[i], s.GX[i], s.GY[i]) < 90;
    }

    public override void Hud(List<Chip> c)
    {
        int a = Regs.Where(g => g.Team == 0 && !g.Rout).Sum(g => g.Alive), b = Regs.Where(g => g.Team == 1 && !g.Rout).Sum(g => g.Alive), sel = Regs.Count(g => g.Selected);
        c.Add(new("Your army", a.ToString(), 0x8cc8ffff));
        c.Add(new("Enemy", b.ToString(), 0xff8a7aff));
        c.Add(new("Selected", sel == 1 ? "1 regiment" : $"{sel} regiments"));
    }
}
