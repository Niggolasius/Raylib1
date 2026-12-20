namespace Slices.Core;

public sealed class Camp
{
    public float X, Y, R;
    public int Index, Total, Alive;
    public bool Awake, Cleared, Fortress;
    public string Name = "";
}

public sealed class Ability
{
    public required string Id, Name, Key;
    public float Cooldown, Cd;
    public int Level;
    public bool Ready => Cd <= 0;
}

/// <summary>
/// Warlord, second slice: raid enemy camps across a big map, loot silver and gold, spend it between
/// fights on troops and on the warlord. Rendered in 3D with an angled camera by the client.
/// </summary>
public sealed class Raid : Slice
{
    public override string Id => "raid";
    public override string Name => "Warlord: Raids";
    public override string Ref => "Warlord direction, 3D, angled camera";
    public override string Pitch => "Raid enemy camps with your warband, smash groups with four abilities, loot silver and gold, then recruit and upgrade between fights. Kill the warchief in his fortress.";
    public override string Judge => "Judge: does the raid, loot and upgrade loop make you want one more camp?";
    public override string Help => "WASD: move. Mouse: aim. LMB: cleave. RMB or Space: dash. Q: war stomp. E: whirlwind. 1: army follows. 2: army charges to cursor. Tab: war camp. V: camera. Wheel: zoom.";
    public override uint Ground => 0x3a3528ff;
    public override bool NoWasdPan => true;

    public const float SweepR = 62, SweepHalf = 1.2f, SwingWind = 0.07f, SwingEnd = 0.28f, MagnetR = 150, SafeR = 400;
    public int Hero, Chief;
    public int ArmyMode;
    public float ChargeX, ChargeY, Aim, Spin, WhirlT, StompT, Silver, Gold;
    public int ArmyDmgLevel, HpLevel;
    public readonly Ability Cleave = new() { Id = "cleave", Name = "Cleave", Key = "LMB", Cooldown = 0.42f };
    public readonly Ability Dash = new() { Id = "dash", Name = "Dash", Key = "RMB", Cooldown = 1.1f };
    public readonly Ability Stomp = new() { Id = "stomp", Name = "War Stomp", Key = "Q", Cooldown = 6 };
    public readonly Ability Whirl = new() { Id = "whirl", Name = "Whirlwind", Key = "E", Cooldown = 9 };
    public readonly Ability[] Abilities;
    public Raid() { Abilities = new[] { Cleave, Dash, Stomp, Whirl }; }
    public readonly List<Camp> Camps = new();
    public bool ShopOpen;
    public readonly List<(float a, float t, int n)> Sweeps = new();
    float dash, ddx, ddy, lastHurt, whirlTick, warbandT = 80;
    bool queued, won;
    readonly HashSet<int> dashHit = new();
    readonly int[] campOf = new int[Sim.Max];

    // ---- loot (pure simulation state; the client only draws it) ----
    public const int LM = 3000;
    public int LN;
    public readonly float[] LX = new float[LM], LY = new float[LM], LZ = new float[LM], LVX = new float[LM], LVY = new float[LM], LVZ = new float[LM], LAge = new float[LM];
    public readonly byte[] LKind = new byte[LM]; // 0 silver, 1 gold
    public readonly int[] LVal = new int[LM];

    public override void Init()
    {
        var s = Sim; s.WW = 4200; s.WH = 2400;
        Array.Fill(campOf, -1);
        Hero = s.Spawn(UT.Warlord, 0, 380, 1200);
        s.Hp[Hero] = s.MaxHp[Hero] = 1000;
        for (int k = 0; k < 60; k++) AddTroop(UT.Infantry, k);
        for (int k = 0; k < 20; k++) AddTroop(UT.Archer, k);
        // camps get bigger and nastier toward the east
        var rng = new Random(7);
        float[] xs = { 950, 1250, 1500, 1850, 2100, 2450, 2750, 3050, 3350 };
        for (int c = 0; c < xs.Length; c++)
        {
            float y = 350 + (float)rng.NextDouble() * 1700;
            int n = 30 + c * 14;
            MakeCamp(xs[c], y, n, c >= 2 ? 1 + c / 3 : 0, c >= 5 ? 1 : 0, false, CampNames[c]);
        }
        MakeCamp(3900, 1200, 150, 4, 2, true, "The Warchief's Hold");
        CamX = 380; CamY = 1200; CamZ = 1;
        Buttons.Add(new ActionButton { Id = "follow", Label = "Follow", Key = "1", On = () => { ArmyMode = 0; Toast("Warband: follow me"); return true; }, Active = () => ArmyMode == 0 });
        Buttons.Add(new ActionButton { Id = "charge", Label = "Charge", Key = "2", On = () =>
        {
            ArmyMode = 1; ChargeX = Sim.In.Wx; ChargeY = Sim.In.Wy; Sim.Emit(FxKind.Ring, ChargeX, ChargeY, 0, 0, 34); return true;
        }, Active = () => ArmyMode == 1 });
    }

    static readonly string[] CampNames = { "Mudwater Camp", "Rook Hollow", "Ashford Pickets", "Saltmarsh Band", "Grey Ridge", "Black Pines", "Iron Ford", "Hangman's Rise", "Red Gate" };

    void AddTroop(byte type, int k)
    {
        var s = Sim;
        var h = s.Alive[Hero] ? (s.X[Hero], s.Y[Hero]) : (380f, 1200f);
        int i = s.Spawn(type, 0, h.Item1 - 60 + Rnd(-30, 30), h.Item2 + Rnd(-40, 40));
        if (i < 0) return;
        int n = s.Count[0];
        if (type == UT.Archer) { float a = Rnd(2.3f, 4.0f), d = Rnd(95, 135); s.OX[i] = MathF.Cos(a) * d; s.OY[i] = MathF.Sin(a) * d; }
        else { float a = n * 2.399f, d = 16 + 5.4f * MathF.Sqrt(n); s.OX[i] = MathF.Cos(a) * d - 34; s.OY[i] = MathF.Sin(a) * d; }
    }

    void MakeCamp(float x, float y, int n, int captains, int brutes, bool fortress, string name)
    {
        var s = Sim; var c = new Camp { X = x, Y = y, R = 60 + MathF.Sqrt(n) * 9, Index = Camps.Count, Fortress = fortress, Name = name };
        Camps.Add(c);
        void Put(byte type, float d0, float d1)
        {
            float a = Rnd(0, MathF.Tau), d = Rnd(d0, d1);
            int i = s.Spawn(type, 1, x + MathF.Cos(a) * d, y + MathF.Sin(a) * d);
            if (i < 0) return;
            s.GX[i] = s.X[i]; s.GY[i] = s.Y[i]; s.Aggro[i] = 0; s.Face[i] = Rnd(0, MathF.Tau);
            campOf[i] = c.Index; c.Total++; c.Alive++;
        }
        for (int k = 0; k < n; k++) Put(k % 5 == 4 ? UT.Archer : UT.Infantry, 10, c.R);
        for (int k = 0; k < captains; k++) Put(UT.Captain, 0, c.R * 0.5f);
        for (int k = 0; k < brutes; k++) Put(UT.Giant, 0, c.R * 0.6f);
        if (fortress) { Chief = s.Spawn(UT.Warchief, 1, x, y); s.GX[Chief] = x; s.GY[Chief] = y; s.Aggro[Chief] = 0; campOf[Chief] = c.Index; c.Total++; c.Alive++; }
    }

    void Wake(Camp c)
    {
        if (c.Awake || c.Cleared) return;
        c.Awake = true;
        var s = Sim;
        for (int i = 0; i < s.Hi; i++)
            if (s.Alive[i] && campOf[i] == c.Index) { s.Mode[i] = Sim.Hunt; s.Aggro[i] = s.Type[i] == UT.Archer ? 220 : 140; }
        Toast(c.Fortress ? "The Hold is roused" : $"{c.Name} is alerted", c.Fortress ? "The warchief comes for you" : $"{c.Alive} raiders");
    }

    // ---------------- hero ----------------
    public override bool CamFollow(out float x, out float y)
    {
        var s = Sim; x = y = 0;
        if (!s.Alive[Hero]) return false;
        x = s.X[Hero] + (s.In.Wx - s.X[Hero]) * 0.15f; y = s.Y[Hero] + (s.In.Wy - s.Y[Hero]) * 0.15f;
        return true;
    }

    public override void Key(string k, bool ctrl)
    {
        if (k == "space") Use(Dash);
        else if (k == "q") Use(Stomp);
        else if (k == "e") Use(Whirl);
        else if (k == "tab") ToggleShop();
    }

    public override void PointerDown(int button, float wx, float wy, bool shift)
    {
        if (ShopOpen) return;
        if (button == 0) queued = true;
        if (button == 1) Use(Dash);
    }

    /// <summary>Triggers an ability; refused when cooling down (the client nudges the slot).</summary>
    public bool Use(Ability a)
    {
        var s = Sim;
        if (!s.Alive[Hero] || ShopOpen) return false;
        if (!a.Ready) { s.Emit(FxKind.Denied, 0, 0, 0, 0, 0, 0, 0, 0, Array.IndexOf(Abilities, a)); return false; }
        if (a == Dash)
        {
            if (StompT > 0) return false;
            float dx = (s.In.D ? 1 : 0) - (s.In.A ? 1 : 0), dy = (s.In.S ? 1 : 0) - (s.In.W ? 1 : 0);
            if (dx == 0 && dy == 0) { dx = s.In.Wx - s.X[Hero]; dy = s.In.Wy - s.Y[Hero]; }
            float d = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
            ddx = dx / d; ddy = dy / d; dash = 0.17f; dashHit.Clear(); s.Emit(FxKind.Swing, s.X[Hero], s.Y[Hero]);
        }
        else if (a == Stomp) { StompT = 0.2f; s.SqV[Hero] = 4; } // crouch, then slam
        else if (a == Whirl) { WhirlT = 1.8f; whirlTick = 0; }
        a.Cd = a.Cooldown;
        return true;
    }

    public override bool Control(int i)
    {
        if (i != Hero) return false;
        var s = Sim; int h = i; float dt = Sim.Step;
        foreach (var a in Abilities) if (a.Cd > 0) { a.Cd -= dt; if (a.Cd <= 0 && a != Cleave && a != Dash) s.Emit(FxKind.Ready, s.X[h], s.Y[h], 0, 0, 0, 0, 0, 0, Array.IndexOf(Abilities, a)); }
        float dx = (s.In.D ? 1 : 0) - (s.In.A ? 1 : 0), dy = (s.In.S ? 1 : 0) - (s.In.W ? 1 : 0), d = MathF.Sqrt(dx * dx + dy * dy);
        if (d > 0) { dx /= d; dy /= d; }
        if (ShopOpen) dx = dy = 0;
        s.Face[h] = MathF.Atan2(s.In.Wy - s.Y[h], s.In.Wx - s.X[h]);

        if (dash > 0)
        {
            dash -= dt; s.VX[h] = ddx * 560; s.VY[h] = ddy * 560;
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
            float sp = Defs.T[UT.Warlord].Spd * (s.Atk[h] >= 0 ? 0.45f : 1) * (WhirlT > 0 ? 0.8f : 1) * (StompT > 0 ? 0.2f : 1);
            s.VX[h] += (dx * sp - s.VX[h]) * 0.3f; s.VY[h] += (dy * sp - s.VY[h]) * 0.3f;
        }

        // War stomp: anticipation crouch, then a ring of force that throws and stuns
        if (StompT > 0)
        {
            StompT -= dt;
            if (StompT <= 0)
            {
                float rad = 115 * (1 + 0.2f * Stomp.Level);
                int n = s.FoesIn(s.X[h], s.Y[h], 0, rad);
                for (int q = 0; q < n; q++)
                {
                    int k = s.Scratch[q];
                    float ex = s.X[k] - s.X[h], ey = s.Y[k] - s.Y[h], dd = MathF.Max(0.001f, MathF.Sqrt(ex * ex + ey * ey));
                    s.Hit(h, k, 40, ex / dd, ey / dd, 430 * (1.1f - 0.5f * dd / rad), 1);
                    if (s.Alive[k]) s.Stop[k] = MathF.Max(s.Stop[k], 0.35f + 0.25f * (1 - dd / rad));
                }
                s.SqV[h] = -14; s.Stop[h] = 0.09f;
                s.Emit(FxKind.Shock, s.X[h], s.Y[h], 0, 0, rad, 3);
            }
        }

        // Whirlwind: spin, hitting everything around several times
        if (WhirlT > 0)
        {
            WhirlT -= dt; Spin += dt * 22; whirlTick -= dt;
            if (whirlTick <= 0)
            {
                whirlTick = 0.15f;
                int n = s.FoesIn(s.X[h], s.Y[h], 0, 56);
                for (int q = 0; q < n; q++)
                {
                    int k = s.Scratch[q];
                    float ex = s.X[k] - s.X[h], ey = s.Y[k] - s.Y[h], dd = MathF.Max(0.001f, MathF.Sqrt(ex * ex + ey * ey));
                    float nx = ex / dd * 0.7f - ey / dd * 0.7f, ny = ey / dd * 0.7f + ex / dd * 0.7f; // outward spiral
                    s.Hit(h, k, 24 * (1 + 0.2f * Cleave.Level), nx, ny, 230, 0.7f);
                }
                s.Emit(FxKind.Swing, s.X[h], s.Y[h]);
            }
        }
        else if (s.Atk[h] < 0 && Cleave.Ready && StompT <= 0 && (queued || (s.In.L && !ShopOpen)))
        {
            queued = false; s.Atk[h] = 0; s.Struck[h] = false; Cleave.Cd = Cleave.Cooldown; Aim = s.Face[h];
            s.Emit(FxKind.Swing, s.X[h], s.Y[h]);
        }
        if (s.Atk[h] >= 0)
        {
            s.Atk[h] += dt;
            if (!s.Struck[h] && s.Atk[h] >= SwingWind) { s.Struck[h] = true; DoCleave(h); }
            if (s.Atk[h] >= SwingEnd) s.Atk[h] = -1;
        }
        if (T - lastHurt > 3 && s.Hp[h] < s.MaxHp[h]) s.Hp[h] = MathF.Min(s.MaxHp[h], s.Hp[h] + dt * 25);
        s.KX[h] *= 0.8f; s.KY[h] *= 0.8f;
        s.X[h] = Math.Clamp(s.X[h] + (s.VX[h] + s.KX[h]) * dt, 4, s.WW - 4);
        s.Y[h] = Math.Clamp(s.Y[h] + (s.VY[h] + s.KY[h]) * dt, 4, s.WH - 4);
        return true;
    }

    void DoCleave(int h)
    {
        var s = Sim; int hits = 0;
        int n = s.FoesIn(s.X[h], s.Y[h], 0, SweepR);
        for (int q = 0; q < n; q++)
        {
            int k = s.Scratch[q];
            float ex = s.X[k] - s.X[h], ey = s.Y[k] - s.Y[h], d = MathF.Sqrt(ex * ex + ey * ey);
            if (Sim.AngDiff(Aim, MathF.Atan2(ey, ex)) > SweepHalf && d > s.R[h] + s.R[k] + 2) continue;
            d = MathF.Max(0.001f, d);
            s.Hit(h, k, 58 * (1 + 0.2f * Cleave.Level), ex / d, ey / d, Defs.T[UT.Warlord].Knock, 1.7f);
            hits++;
        }
        Sweeps.Add((Aim, 0, hits));
        if (hits > 0) s.Stop[h] = MathF.Min(0.11f, 0.035f + hits * 0.008f);
        if (hits >= 4) s.Emit(FxKind.Slam, s.X[h], s.Y[h], 0, 0, 0, 1);
    }

    public override float DmgMul(int a, int v)
    {
        var s = Sim;
        if (v == Hero) { lastHurt = T; return 0.55f; }
        if (a >= 0 && a != Hero && s.Team[a] == 0) return 1 + 0.15f * ArmyDmgLevel;
        return 1;
    }

    // ---------------- army and enemies ----------------
    public override void Goal(int i)
    {
        var s = Sim;
        if (s.Team[i] == 0)
        {
            if (ArmyMode == 0) { s.GX[i] = s.X[Hero] + s.OX[i]; s.GY[i] = s.Y[Hero] + s.OY[i]; }
            else { s.GX[i] = ChargeX + s.OX[i] * 0.7f; s.GY[i] = ChargeY + s.OY[i] * 0.7f; }
            s.Aggro[i] = s.Type[i] == UT.Archer ? 220 : ArmyMode == 1 ? 150 : 85;
            s.Gsp = Sim.Dist(s.GX[i], s.GY[i], s.X[i], s.Y[i]) > 60 ? 2.3f : 1;
            s.DefaultGoal(i); return;
        }
        if (s.Mode[i] == Sim.Hunt && s.Alive[Hero]) { s.GX[i] = s.X[Hero]; s.GY[i] = s.Y[Hero]; }
        s.DefaultGoal(i);
    }

    public override bool Leash(int i, int j)
    {
        var s = Sim;
        if (s.Team[i] == 0 && ArmyMode == 0 && s.Type[i] != UT.Archer) return Sim.Dist(s.X[i], s.Y[i], s.X[Hero], s.Y[Hero]) < 280;
        return true;
    }

    public override void OnHit(int a, int v, float dmg)
    {
        int c = campOf[v];
        if (c >= 0 && !Camps[c].Awake) Wake(Camps[c]);
    }

    public override void OnDeath(int v, int a)
    {
        var s = Sim;
        if (v == Hero) { End(false, $"The warlord fell. Camps raided: {Camps.Count(c => c.Cleared)}. Silver {Silver:0}, gold {Gold:0}."); return; }
        if (s.Team[v] == 1)
        {
            byte t = s.Type[v];
            int silver = t == UT.Archer || t == UT.Infantry ? (s.Rng.NextDouble() < 0.55 ? 1 : 0) : t == UT.Captain ? 6 : t == UT.Giant ? 8 : 0;
            int gold = t == UT.Captain ? 2 : t == UT.Giant ? 2 : t == UT.Warchief ? 10 : 0;
            for (int k = 0; k < silver; k++) Drop(s.X[v], s.Y[v], 0, 1 + (s.Rng.NextDouble() < 0.3 ? 1 : 0));
            for (int k = 0; k < gold; k++) Drop(s.X[v], s.Y[v], 1, 1);
        }
        int c = campOf[v];
        if (c >= 0)
        {
            campOf[v] = -1;
            var camp = Camps[c]; camp.Alive--;
            if (camp.Alive <= 0 && !camp.Cleared)
            {
                camp.Cleared = true;
                for (int k = 0; k < 12; k++) Drop(camp.X, camp.Y, 0, 2);
                Drop(camp.X, camp.Y, 1, 1); Drop(camp.X, camp.Y, 1, 1);
                Toast($"{camp.Name} raided", "Loot is yours. Tab opens the war camp.");
            }
        }
        if (v == Chief && !won)
        {
            won = true; Toast("The warchief is dead", "His horde breaks");
            for (int i = 0; i < s.Hi; i++) if (s.Alive[i] && s.Team[i] == 1) s.Mode[i] = Sim.Flee;
            End(true, $"You slew the warchief. Camps raided: {Camps.Count(c => c.Cleared)}. Enemies slain: {s.Kills[0]}.");
        }
    }

    void Drop(float x, float y, byte kind, int val)
    {
        if (LN >= LM) return;
        int n = LN++;
        float a = Rnd(0, MathF.Tau), sp = Rnd(30, 110);
        LX[n] = x; LY[n] = y; LZ[n] = 4; LVX[n] = MathF.Cos(a) * sp; LVY[n] = MathF.Sin(a) * sp; LVZ[n] = Rnd(150, 240); LAge[n] = 0; LKind[n] = kind; LVal[n] = val;
    }

    void StepLoot()
    {
        var s = Sim; float dt = Sim.Step; int h = Hero; bool heroAlive = s.Alive[h];
        for (int n = 0; n < LN; n++)
        {
            LAge[n] += dt;
            float dx = heroAlive ? s.X[h] - LX[n] : 0, dy = heroAlive ? s.Y[h] - LY[n] : 0, d = MathF.Sqrt(dx * dx + dy * dy);
            if (heroAlive && LAge[n] > 0.45f && d < MagnetR)
            {
                // magnet: accelerate toward the warlord, rising a little
                float pull = 900 + (MagnetR - d) * 12;
                LVX[n] += dx / MathF.Max(1, d) * pull * dt; LVY[n] += dy / MathF.Max(1, d) * pull * dt;
                LVX[n] *= 0.9f; LVY[n] *= 0.9f; LZ[n] += (10 - LZ[n]) * 0.2f; LVZ[n] = 0;
                if (d < 12)
                {
                    if (LKind[n] == 1) Gold += LVal[n]; else Silver += LVal[n];
                    s.Emit(FxKind.Pickup, LX[n], LY[n], 0, 0, LVal[n], LKind[n]);
                    LN--; Copy(LN, n); n--; continue;
                }
            }
            else
            {
                LVZ[n] -= 620 * dt; LZ[n] += LVZ[n] * dt;
                if (LZ[n] <= 0) { LZ[n] = 0; if (MathF.Abs(LVZ[n]) > 50) LVZ[n] *= -0.42f; else LVZ[n] = 0; LVX[n] *= 0.55f; LVY[n] *= 0.55f; }
            }
            LX[n] += LVX[n] * dt; LY[n] += LVY[n] * dt;
        }
    }

    void Copy(int from, int to)
    {
        LX[to] = LX[from]; LY[to] = LY[from]; LZ[to] = LZ[from]; LVX[to] = LVX[from]; LVY[to] = LVY[from]; LVZ[to] = LVZ[from];
        LAge[to] = LAge[from]; LKind[to] = LKind[from]; LVal[to] = LVal[from];
    }

    // ---------------- war camp (spending) ----------------
    public bool EnemiesNear()
    {
        var s = Sim;
        return s.Alive[Hero] && s.NearestFoe(s.X[Hero], s.Y[Hero], 0, SafeR) >= 0;
    }

    public void ToggleShop()
    {
        if (!ShopOpen && EnemiesNear()) { Toast("Enemies are too close", "Get clear of the fight to open the war camp"); return; }
        ShopOpen = !ShopOpen;
    }

    public sealed record Offer(string Id, string Name, string Desc, int Silver, int Gold, Func<bool> Can, Action Apply);

    public IEnumerable<Offer> Offers()
    {
        yield return new("inf", "Recruit 20 infantry", "Shield wall that follows you into the fight.", 40, 0, () => Sim.Count[0] < 900, () => { for (int k = 0; k < 20; k++) AddTroop(UT.Infantry, k); });
        yield return new("arc", "Recruit 12 archers", "Volleys from behind your line.", 60, 0, () => Sim.Count[0] < 900, () => { for (int k = 0; k < 12; k++) AddTroop(UT.Archer, k); });
        yield return new("arm", $"Sharpen blades ({ArmyDmgLevel}/5)", "+15% damage for the whole warband.", 0, 2, () => ArmyDmgLevel < 5, () => ArmyDmgLevel++);
        yield return new("hp", $"Iron hide ({HpLevel}/5)", "+150 health for the warlord.", 0, 3, () => HpLevel < 5, () => { HpLevel++; Sim.MaxHp[Hero] += 150; Sim.Hp[Hero] += 150; });
        yield return new("clv", $"Heavier cleave ({Cleave.Level}/5)", "+20% cleave and whirlwind damage.", 0, 3, () => Cleave.Level < 5, () => Cleave.Level++);
        yield return new("stp", $"Wider stomp ({Stomp.Level}/5)", "+20% war stomp radius.", 0, 3, () => Stomp.Level < 5, () => Stomp.Level++);
    }

    public bool Buy(Offer o)
    {
        if (!ShopOpen || Silver < o.Silver || Gold < o.Gold || !o.Can()) return false;
        Silver -= o.Silver; Gold -= o.Gold; o.Apply();
        return true;
    }

    // ---------------- step ----------------
    public override void PreStep()
    {
        var s = Sim; T += Sim.Step;
        for (int k = Sweeps.Count - 1; k >= 0; k--) { var w = Sweeps[k]; w.t += Sim.Step; if (w.t > 0.16f) Sweeps.RemoveAt(k); else Sweeps[k] = w; }
        if (ShopOpen && EnemiesNear()) { ShopOpen = false; Toast("Enemies approach", "The war camp closes"); }
        StepLoot();
        if (won) return;
        if (s.StepN % 15 == 0 && s.Alive[Hero])
        {
            foreach (var c in Camps)
            {
                if (c.Awake || c.Cleared) continue;
                if (Sim.Dist(c.X, c.Y, s.X[Hero], s.Y[Hero]) < c.R + 240) { Wake(c); continue; }
                int f = s.NearestFoe(c.X, c.Y, 1, c.R + 120);
                if (f >= 0) Wake(c);
            }
        }
        warbandT -= Sim.Step;
        if (warbandT <= 0 && s.Count[1] < 3000 && s.Alive[Hero])
        {
            warbandT = 75;
            float y0 = Math.Clamp(s.Y[Hero] + Rnd(-500, 500), 200, s.WH - 200);
            for (int k = 0; k < 36; k++)
            {
                int i = s.Spawn(k % 6 == 5 ? UT.Archer : UT.Infantry, 1, s.WW - 6 - Rnd(0, 40), y0 + Rnd(-90, 90));
                if (i >= 0) { s.Mode[i] = Sim.Hunt; s.Aggro[i] = 140; }
            }
            Toast("A warband hunts you", "From the east");
        }
    }

    public override void Hud(List<Chip> c)
    {
        var s = Sim;
        c.Add(new("Silver", ((int)Silver).ToString(), 0xd6dde6ff));
        c.Add(new("Gold", ((int)Gold).ToString(), 0xe8c872ff));
        c.Add(new("Warband", (s.Count[0] - (s.Alive[Hero] ? 1 : 0)).ToString(), 0x8cc8ffff));
        c.Add(new("Camps raided", $"{Camps.Count(x => x.Cleared)}/{Camps.Count}"));
        c.Add(new("Warchief", s.Alive[Chief] ? Math.Max(0, (int)s.Hp[Chief]).ToString() : "slain", 0xff8a7aff));
    }
}
