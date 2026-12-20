namespace Slices.Core;

/// <summary>Direction 4: you are a hero fighting inside the mass battle, your army follows or charges.</summary>
public sealed class WarlordSlice : Slice
{
    public override string Id => "warlord";
    public override string Name => "Warlord";
    public override string Ref => "Hero inside a mass battle";
    public override string Pitch => "You are the warlord. Cut through the enemy horde yourself while your army follows or charges where you point. Kill the enemy warchief.";
    public override string Judge => "Judge: does fighting in the mass yourself beat commanding from above?";
    public override string Help => "WASD: move. Mouse: aim. Left-click: sweep attack. Space or right-click: dash. Q: army follows. E: army charges to cursor. Wheel: zoom.";
    public override uint Ground => 0x33302aff;
    public override bool NoWasdPan => true;

    public const float SweepR = 62, SweepHalf = 1.2f, SwingWind = 0.07f, SwingEnd = 0.28f;
    public int Hero, Chief;
    public int ArmyMode; // 0 follow, 1 charge
    public float ChargeX, ChargeY, DashCd, Aim;
    float dash, lastHurt, waveT = 22, ddx, ddy;
    bool queued, won;
    readonly HashSet<int> dashHit = new();
    public readonly List<(float a, float t, int n)> Sweeps = new();

    public override void Init()
    {
        var s = Sim; s.WW = 2600; s.WH = 1600;
        Hero = s.Spawn(UT.Warlord, 0, 420, 800);
        for (int k = 0; k < 280; k++)
        {
            int i = s.Spawn(UT.Infantry, 0, Rnd(250, 400), Rnd(650, 950));
            float a = k * 2.399f, d = 14 + 5.2f * MathF.Sqrt(k);
            s.OX[i] = MathF.Cos(a) * d - 30; s.OY[i] = MathF.Sin(a) * d;
        }
        for (int k = 0; k < 70; k++)
        {
            int i = s.Spawn(UT.Archer, 0, Rnd(200, 300), Rnd(700, 900));
            float a = Rnd(2.2f, 4.1f), d = Rnd(110, 150);
            s.OX[i] = MathF.Cos(a) * d; s.OY[i] = MathF.Sin(a) * d;
        }
        for (int k = 0; k < 420; k++)
        {
            int b = k % 6; float bx = 1350 + (b % 3) * 260, by = 450 + (b / 3) * 650, a = Rnd(0, 6.28f), d = Rnd(0, 75);
            int i = s.Spawn(UT.Infantry, 1, bx + MathF.Cos(a) * d, by + MathF.Sin(a) * d);
            s.GX[i] = s.X[i]; s.GY[i] = s.Y[i]; s.Aggro[i] = 110;
        }
        for (int k = 0; k < 70; k++) { int i = s.Spawn(UT.Archer, 1, Rnd(1900, 2150), Rnd(500, 1100)); s.GX[i] = s.X[i]; s.GY[i] = s.Y[i]; }
        Chief = s.Spawn(UT.Warchief, 1, 2350, 800); s.GX[Chief] = 2350; s.GY[Chief] = 800;
        for (int k = 0; k < 90; k++)
        {
            float a = Rnd(0, 6.28f), d = Rnd(40, 110);
            int i = s.Spawn(UT.Infantry, 1, 2350 + MathF.Cos(a) * d, 800 + MathF.Sin(a) * d);
            s.GX[i] = s.X[i]; s.GY[i] = s.Y[i]; s.Aggro[i] = 120;
        }
        CamX = 420; CamY = 800; CamZ = 1.15f;
        Buttons.Add(new ActionButton { Id = "f", Label = "Follow me", Key = "q", On = () => { ArmyMode = 0; Toast("Army: follow"); return true; }, Active = () => ArmyMode == 0 });
        Buttons.Add(new ActionButton { Id = "c", Label = "Charge", Key = "e", On = () =>
        {
            ArmyMode = 1; ChargeX = Sim.In.Wx; ChargeY = Sim.In.Wy; Sim.Emit(FxKind.Ring, ChargeX, ChargeY, 0, 0, 30); return true;
        }, Active = () => ArmyMode == 1 });
    }

    public override bool CamFollow(out float x, out float y)
    {
        var s = Sim; x = y = 0;
        if (!s.Alive[Hero]) return false;
        x = s.X[Hero] + (s.In.Wx - s.X[Hero]) * 0.18f; y = s.Y[Hero] + (s.In.Wy - s.Y[Hero]) * 0.18f;
        return true;
    }

    public override void Key(string k, bool ctrl) { if (k == "space") DoDash(); }

    void DoDash()
    {
        var s = Sim;
        if (DashCd > 0 || !s.Alive[Hero]) return;
        float dx = (s.In.D ? 1 : 0) - (s.In.A ? 1 : 0), dy = (s.In.S ? 1 : 0) - (s.In.W ? 1 : 0);
        if (dx == 0 && dy == 0) { dx = s.In.Wx - s.X[Hero]; dy = s.In.Wy - s.Y[Hero]; }
        float d = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
        ddx = dx / d; ddy = dy / d; dash = 0.17f; DashCd = 1.1f; dashHit.Clear();
        s.Emit(FxKind.Swing, s.X[Hero], s.Y[Hero]);
    }

    public override void PointerDown(int button, float wx, float wy, bool shift)
    {
        if (button == 0) queued = true;
        if (button == 1) DoDash();
    }

    public override bool Control(int i)
    {
        if (i != Hero) return false;
        var s = Sim; int h = i;
        DashCd -= Sim.Step; s.Cd[h] -= Sim.Step;
        float dx = (s.In.D ? 1 : 0) - (s.In.A ? 1 : 0), dy = (s.In.S ? 1 : 0) - (s.In.W ? 1 : 0), d = MathF.Sqrt(dx * dx + dy * dy);
        if (d > 0) { dx /= d; dy /= d; }
        s.Face[h] = MathF.Atan2(s.In.Wy - s.Y[h], s.In.Wx - s.X[h]);
        if (dash > 0)
        {
            dash -= Sim.Step; s.VX[h] = ddx * 560; s.VY[h] = ddy * 560;
            int n = s.FoesIn(s.X[h], s.Y[h], 0, s.R[h] + 4);
            for (int q = 0; q < n; q++)
            {
                int k = s.Scratch[q];
                if (!dashHit.Add(s.Uid[k])) continue;
                float ex = s.X[k] - s.X[h], ey = s.Y[k] - s.Y[h], sx = -ddy, sy = ddx, side = ex * sx + ey * sy >= 0 ? 1 : -1;
                s.Hit(h, k, 30, sx * side * 0.8f + ddx * 0.6f, sy * side * 0.8f + ddy * 0.6f, 280, 0.6f);
            }
            if (s.StepN % 2 == 0) s.Emit(FxKind.Ring, s.X[h], s.Y[h], 0, 0, s.R[h] * 1.4f, 1);
        }
        else
        {
            float sp = Defs.T[UT.Warlord].Spd * (s.Atk[h] >= 0 ? 0.45f : 1);
            s.VX[h] += (dx * sp - s.VX[h]) * 0.3f; s.VY[h] += (dy * sp - s.VY[h]) * 0.3f;
        }
        if (s.Atk[h] < 0 && s.Cd[h] <= 0 && (queued || s.In.L))
        {
            queued = false; s.Atk[h] = 0; s.Struck[h] = false; s.Cd[h] = Defs.T[UT.Warlord].Cd; Aim = s.Face[h];
            s.Emit(FxKind.Swing, s.X[h], s.Y[h]);
        }
        if (s.Atk[h] >= 0)
        {
            s.Atk[h] += Sim.Step;
            if (!s.Struck[h] && s.Atk[h] >= SwingWind) { s.Struck[h] = true; Sweep(h); }
            if (s.Atk[h] >= SwingEnd) s.Atk[h] = -1;
        }
        if (T - lastHurt > 3 && s.Hp[h] < s.MaxHp[h]) s.Hp[h] = MathF.Min(s.MaxHp[h], s.Hp[h] + Sim.Step * 22);
        s.KX[h] *= 0.8f; s.KY[h] *= 0.8f;
        s.X[h] = Math.Clamp(s.X[h] + (s.VX[h] + s.KX[h]) * Sim.Step, 4, s.WW - 4);
        s.Y[h] = Math.Clamp(s.Y[h] + (s.VY[h] + s.KY[h]) * Sim.Step, 4, s.WH - 4);
        return true;
    }

    void Sweep(int h)
    {
        var s = Sim; int hits = 0;
        int n = s.FoesIn(s.X[h], s.Y[h], 0, SweepR);
        for (int q = 0; q < n; q++)
        {
            int k = s.Scratch[q];
            float ex = s.X[k] - s.X[h], ey = s.Y[k] - s.Y[h], d = MathF.Sqrt(ex * ex + ey * ey);
            if (Sim.AngDiff(Aim, MathF.Atan2(ey, ex)) > SweepHalf && d > s.R[h] + s.R[k] + 2) continue;
            d = MathF.Max(0.001f, d);
            s.Hit(h, k, s.Type[k] == UT.Warchief ? 70 : 58, ex / d, ey / d, Defs.T[UT.Warlord].Knock, 1.7f);
            hits++;
        }
        Sweeps.Add((Aim, 0, hits));
        if (hits > 0) s.Stop[h] = MathF.Min(0.11f, 0.035f + hits * 0.008f);
        if (hits >= 4) s.Emit(FxKind.Slam, s.X[h], s.Y[h], 0, 0, 0, 1);
    }

    public override float DmgMul(int a, int v)
    {
        if (v == Hero) { lastHurt = T; return 0.55f; }
        return 1;
    }

    public override void Goal(int i)
    {
        var s = Sim;
        if (s.Team[i] == 0)
        {
            if (ArmyMode == 0) { s.GX[i] = s.X[Hero] + s.OX[i]; s.GY[i] = s.Y[Hero] + s.OY[i]; }
            else { s.GX[i] = ChargeX + s.OX[i] * 0.7f; s.GY[i] = ChargeY + s.OY[i] * 0.7f; }
            s.Aggro[i] = s.Type[i] == UT.Archer ? 220 : ArmyMode == 1 ? 150 : 80;
            s.Gsp = Sim.Dist(s.GX[i], s.GY[i], s.X[i], s.Y[i]) > 60 ? 2.2f : 1;
            s.DefaultGoal(i); return;
        }
        if (s.Mode[i] == Sim.Hunt) { s.GX[i] = s.X[Hero]; s.GY[i] = s.Y[Hero]; s.Aggro[i] = 120; }
        s.DefaultGoal(i);
    }

    public override bool Leash(int i, int j)
    {
        var s = Sim;
        if (s.Team[i] == 0 && ArmyMode == 0 && s.Type[i] != UT.Archer) return Sim.Dist(s.X[i], s.Y[i], s.X[Hero], s.Y[Hero]) < 260;
        if (i == Chief) return Sim.Dist(s.X[i], s.Y[i], 2350, 800) < 320;
        return true;
    }

    public override void OnDeath(int v, int a)
    {
        var s = Sim;
        if (v == Hero) End(false, $"The warlord fell. Enemies slain: {s.Kills[0]}.");
        if (v == Chief && !won)
        {
            won = true; Toast("The warchief is dead", "The enemy army breaks");
            for (int i = 0; i < s.Hi; i++) if (s.Alive[i] && s.Team[i] == 1) s.Mode[i] = Sim.Flee;
            End(true, $"You killed the warchief. Enemies slain: {s.Kills[0]}.");
        }
    }

    public override void PreStep()
    {
        var s = Sim; T += Sim.Step;
        for (int k = Sweeps.Count - 1; k >= 0; k--) { var w = Sweeps[k]; w.t += Sim.Step; if (w.t > 0.16f) Sweeps.RemoveAt(k); else Sweeps[k] = w; }
        if (won) return;
        waveT -= Sim.Step;
        if (waveT <= 0 && s.Count[1] < 2500)
        {
            waveT = 24; float y0 = Rnd(300, 1300);
            for (int k = 0; k < 130; k++)
            {
                int i = s.Spawn(k < 110 ? UT.Infantry : UT.Archer, 1, s.WW - 6 - Rnd(0, 40), y0 + Rnd(-160, 160));
                if (i >= 0) { s.Mode[i] = Sim.Hunt; s.Aggro[i] = 120; }
            }
            Toast("Enemy reinforcements", "From the east");
        }
        if (s.StepN % 30 == 0 && s.Alive[Hero])
            for (int i = 0; i < s.Hi; i++)
                if (s.Alive[i] && s.Team[i] == 1 && s.Mode[i] == 0 && i != Chief && MathF.Abs(s.X[i] - s.X[Hero]) < 420 && MathF.Abs(s.Y[i] - s.Y[Hero]) < 420)
                    s.Mode[i] = Sim.Hunt;
    }

    public override void Hud(List<Chip> c)
    {
        var s = Sim;
        c.Add(new("Warlord", Math.Max(0, (int)s.Hp[Hero]).ToString(), s.Hp[Hero] < 300 ? 0xff7a66ffu : 0x8fd16aff));
        c.Add(new("Dash", DashCd > 0 ? $"{DashCd:0.0}s" : "ready"));
        c.Add(new("Army", (s.Count[0] - (s.Alive[Hero] ? 1 : 0)).ToString(), 0x8cc8ffff));
        c.Add(new("Enemy", s.Count[1].ToString(), 0xff8a7aff));
        c.Add(new("Warchief", s.Alive[Chief] ? Math.Max(0, (int)s.Hp[Chief]).ToString() : "slain"));
    }
}
