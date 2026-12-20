namespace Slices.Core;

/// <summary>Direction 3: economy plus army stance on one big front (Stick War, seen from above).</summary>
public sealed class Front : Slice
{
    public override string Id => "front";
    public override string Name => "Push the Front";
    public override string Ref => "Like Stick War, top-down";
    public override string Pitch => "Mine gold, spawn squads, and decide when your whole army defends, holds the middle or storms the enemy statue.";
    public override string Judge => "Judge: do you like the simple macro loop of spending and timing the big push?";
    public override string Help => "Spend gold on squads (1-3) and miners (4). Stance: Z defend, X hold, C attack. A/D or arrows: pan. Wheel: zoom.";
    public override uint Ground => 0x3b3428ff;

    public readonly float[] Gold = { 160, 160 };
    public readonly int[] Miners = { 2, 2 }, Stance = { 0, 0 };
    public readonly int[] Statue = new int[2];
    float aiT, enemyInc = 1;
    const int CostSw = 60, CostAr = 70, CostGi = 250, CostMi = 100;

    public override void Init()
    {
        Sim.WW = 2800; Sim.WH = 1000;
        Statue[0] = Sim.AddBld(new Building { Kind = "statue", X = 110, Y = 440, W = 60, H = 120, Hp = 3000, Team = 0 });
        Statue[1] = Sim.AddBld(new Building { Kind = "statue", X = Sim.WW - 170, Y = 440, W = 60, H = 120, Hp = 3000, Team = 1 });
        for (int k = 0; k < 5; k++) { Squad(0, UT.Infantry, 6); Squad(1, UT.Infantry, 6); }
        for (int k = 0; k < 3; k++) { Squad(0, UT.Archer, 4); Squad(1, UT.Archer, 4); }
        CamX = 700; CamY = 500; CamZ = 0.8f;
        Buttons.Add(new ActionButton { Id = "sw", Label = "6 Swordsmen", Key = "1", Cost = CostSw.ToString(), On = () => Buy(0, "sw") });
        Buttons.Add(new ActionButton { Id = "ar", Label = "4 Archers", Key = "2", Cost = CostAr.ToString(), On = () => Buy(0, "ar") });
        Buttons.Add(new ActionButton { Id = "gi", Label = "Giant", Key = "3", Cost = CostGi.ToString(), On = () => Buy(0, "gi") });
        Buttons.Add(new ActionButton { Id = "mi", Label = "Miner", Key = "4", Cost = CostMi.ToString(), On = () => Buy(0, "mi") });
        Buttons.Add(new ActionButton { Id = "s0", Label = "Defend", Key = "z", On = () => { Stance[0] = 0; return true; }, Active = () => Stance[0] == 0 });
        Buttons.Add(new ActionButton { Id = "s1", Label = "Hold", Key = "x", On = () => { Stance[0] = 1; return true; }, Active = () => Stance[0] == 1 });
        Buttons.Add(new ActionButton { Id = "s2", Label = "Attack", Key = "c", On = () => { Stance[0] = 2; return true; }, Active = () => Stance[0] == 2 });
    }

    bool Buy(int tm, string what)
    {
        int c = what switch { "sw" => CostSw, "ar" => CostAr, "gi" => CostGi, _ => CostMi };
        if (Gold[tm] < c) return false;
        if (what == "mi" && Miners[tm] >= 10) return false;
        if (what != "mi" && Sim.Count[tm] > 2200) return false;
        Gold[tm] -= c;
        if (what == "sw") Squad(tm, UT.Infantry, 6);
        else if (what == "ar") Squad(tm, UT.Archer, 4);
        else if (what == "gi") Squad(tm, UT.Giant, 1);
        else Miners[tm]++;
        return true;
    }

    void Squad(int tm, byte ty, int n)
    {
        var o = Sim.Blds[Statue[tm]];
        float x = tm == 1 ? o.X - 20 : o.X + o.W + 20, ly = Rnd(140, 860);
        for (int k = 0; k < n; k++)
        {
            int i = Sim.Spawn(ty, (byte)tm, x + Rnd(-10, 10), o.Cy + Rnd(-50, 50));
            if (i < 0) return;
            Sim.OY[i] = Math.Clamp(ly + Rnd(-40, 40), 90, 910);
            Sim.OX[i] = Rnd(-70, 0) - (ty == UT.Archer ? 110 : 0) - (ty == UT.Giant ? 30 : 0);
        }
    }

    float GoalX(int tm, int st)
    {
        float s = tm == 1 ? -1 : 1;
        if (st == 0) return tm == 1 ? Sim.WW - 380 : 380;
        if (st == 1) return Sim.WW / 2 - s * 140;
        return tm == 1 ? Sim.Blds[Statue[0]].X + 60 : Sim.Blds[Statue[1]].X;
    }

    public override void Goal(int i)
    {
        var s = Sim; int tm = s.Team[i], st = Stance[tm]; float sg = tm == 1 ? -1 : 1;
        float gx = GoalX(tm, st) + s.OX[i] * sg, gy = s.OY[i];
        if (st == 2)
        {
            var o = s.Blds[Statue[1 - tm]];
            if (o.Alive)
            {
                bool near = MathF.Abs(s.X[i] - o.Cx) < 260;
                if (near) gy = Math.Clamp(s.OY[i], o.Y - 10, o.Y + o.H + 10);
                float qx = Math.Clamp(s.X[i], o.X, o.X + o.W), qy = Math.Clamp(s.Y[i], o.Y, o.Y + o.H);
                if (Sim.Dist(qx, qy, s.X[i], s.Y[i]) < s.R[i] + Defs.T[s.Type[i]].Rng + 3) { s.GAtkB = Statue[1 - tm]; s.Gdx = s.Gdy = 0; return; }
                if (near) gx = o.Cx;
            }
        }
        s.GX[i] = gx; s.GY[i] = gy; s.DefaultGoal(i);
    }

    public override void Collide(int i)
    {
        var s = Sim;
        foreach (int b in Statue)
        {
            var o = s.Blds[b]; if (!o.Alive) continue; float r = s.R[i];
            if (s.X[i] > o.X - r && s.X[i] < o.X + o.W + r && s.Y[i] > o.Y - r && s.Y[i] < o.Y + o.H + r)
            {
                float dl = s.X[i] - (o.X - r), dr = o.X + o.W + r - s.X[i], dt = s.Y[i] - (o.Y - r), db = o.Y + o.H + r - s.Y[i];
                float m = MathF.Min(MathF.Min(dl, dr), MathF.Min(dt, db));
                if (m == dl) s.X[i] = o.X - r; else if (m == dr) s.X[i] = o.X + o.W + r; else if (m == dt) s.Y[i] = o.Y - r; else s.Y[i] = o.Y + o.H + r;
            }
        }
    }

    public override void OnBldDead(int b)
    {
        if (b == Statue[1]) End(true, $"The enemy statue fell after {MathF.Round(T)} seconds.");
        else End(false, $"Your statue fell after {MathF.Round(T)} seconds.");
    }

    public override void PreStep()
    {
        T += Sim.Step;
        Gold[0] += Sim.Step * (8 + Miners[0] * 5);
        Gold[1] += Sim.Step * (8 + Miners[1] * 5) * enemyInc;
        enemyInc = 1 + T / 600;
        aiT -= Sim.Step;
        if (aiT > 0) return;
        aiT = 1.2f;
        float g = Gold[1], r = (float)Sim.Rng.NextDouble();
        if (Miners[1] < 7 && g >= CostMi && Sim.Rng.NextDouble() < 0.5) Buy(1, "mi");
        else if (r < 0.15f && g >= CostGi) Buy(1, "gi");
        else if (r < 0.5f && g >= CostAr) Buy(1, "ar");
        else if (g >= CostSw) Buy(1, "sw");
        int me = Sim.Count[1], you = Sim.Count[0];
        Stance[1] = me > you * 1.25f && me > 40 ? 2 : me < you * 0.75f ? 0 : 1;
    }

    static readonly string[] StanceNames = { "Defend", "Hold", "Attack" };

    public override void Hud(List<Chip> c)
    {
        c.Add(new("Gold", ((int)Gold[0]).ToString(), 0xe8c872ff));
        c.Add(new("Miners", Miners[0].ToString()));
        c.Add(new("Army", Sim.Count[0].ToString(), 0x8cc8ffff));
        c.Add(new("Enemy", Sim.Count[1].ToString(), 0xff8a7aff));
        c.Add(new("Enemy stance", StanceNames[Stance[1]]));
    }
}
