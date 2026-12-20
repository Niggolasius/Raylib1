namespace Slices.Core;

/// <summary>
/// Fixed-step battle simulation. Units live in struct-of-arrays, neighbours are found through a
/// counting-sort spatial grid that is rebuilt every step. No physics engine, no allocations per step.
/// </summary>
public sealed class Sim
{
    public const float Step = 1f / 60f;
    public const int Max = 12000;
    public const byte Flee = 1, Hunt = 2;
    public const float Wind = 0.12f, AtkEnd = 0.32f;

    // ---- unit storage (struct of arrays) ----
    public readonly float[] X = new float[Max], Y = new float[Max], PX = new float[Max], PY = new float[Max],
        VX = new float[Max], VY = new float[Max], KX = new float[Max], KY = new float[Max],
        Hp = new float[Max], MaxHp = new float[Max], Cd = new float[Max], Flash = new float[Max], Stop = new float[Max],
        Sq = new float[Max], SqV = new float[Max], SqA = new float[Max], Face = new float[Max], Atk = new float[Max],
        GX = new float[Max], GY = new float[Max], R = new float[Max], Aggro = new float[Max], Charge = new float[Max],
        SpdMul = new float[Max], OX = new float[Max], OY = new float[Max];
    readonly float[] sepX = new float[Max], sepY = new float[Max];
    public readonly byte[] Team = new byte[Max], Type = new byte[Max], Mode = new byte[Max];
    public readonly bool[] Alive = new bool[Max], Struck = new bool[Max], Sel = new bool[Max];
    public readonly int[] Tgt = new int[Max], TgtUid = new int[Max], Uid = new int[Max], Bt = new int[Max];
    public readonly short[] Grp = new short[Max];
    readonly int[] freeList = new int[Max];
    int freeCount;
    int uidCounter = 1;
    public int Hi;
    public readonly int[] Count = new int[2];
    public readonly int[] Kills = new int[2];
    public int StepN;
    public float WW = 2000, WH = 1400;

    public readonly Random Rng = new();
    public float Rnd(float a, float b) => a + (float)Rng.NextDouble() * (b - a);

    public readonly List<Building> Blds = new(512);
    public readonly List<FxEvent> Fx = new(8192);
    public Slice S = null!;
    public InputState In;

    // ---- spatial grid ----
    public const int CS = 32;
    public int GC = 1, GR = 1;
    int[] gStart = new int[2], gCnt = new int[1];
    readonly int[] gItems = new int[Max], cell = new int[Max];
    public readonly int[] Scratch = new int[Max];

    // ---- projectiles ----
    public const int PM = 4000;
    public int PN;
    public readonly float[] PSx = new float[PM], PSy = new float[PM], PTx = new float[PM], PTy = new float[PM],
        PT = new float[PM], PD = new float[PM], PH = new float[PM], PDmg = new float[PM], PSh = new float[PM];
    public readonly byte[] PTeam = new byte[PM];
    public readonly int[] PTg = new int[PM], PTu = new int[PM], PB = new int[PM];

    public void Reset(Slice s)
    {
        Array.Clear(Alive); Hi = 0; freeCount = 0; Count[0] = Count[1] = 0; Kills[0] = Kills[1] = 0;
        StepN = 0; PN = 0; Blds.Clear(); Fx.Clear(); S = s; s.Sim = this;
        s.Init();
        GC = (int)MathF.Ceiling(WW / CS) + 1; GR = (int)MathF.Ceiling(WH / CS) + 1;
        gStart = new int[GC * GR + 1]; gCnt = new int[GC * GR];
        GridBuild();
    }

    public void Emit(FxKind k, float x, float y, float nx = 0, float ny = 0, float a = 0, float b = 0, byte team = 0, byte type = 0, int index = -1)
        => Fx.Add(new FxEvent { Kind = k, X = x, Y = y, Nx = nx, Ny = ny, A = a, B = b, Team = team, Type = type, Index = index });

    public int Spawn(byte type, byte team, float x, float y)
    {
        int i = freeCount > 0 ? freeList[--freeCount] : (Hi < Max ? Hi++ : -1);
        if (i < 0) return -1;
        var t = Defs.T[type];
        X[i] = PX[i] = x; Y[i] = PY[i] = y; VX[i] = VY[i] = KX[i] = KY[i] = 0;
        Hp[i] = MaxHp[i] = t.Hp; Cd[i] = (float)Rng.NextDouble() * t.Cd; Flash[i] = Stop[i] = Sq[i] = SqV[i] = SqA[i] = 0;
        Face[i] = team == 1 ? MathF.PI : 0; Atk[i] = -1; GX[i] = x; GY[i] = y; R[i] = t.R * Rnd(0.95f, 1.05f);
        Aggro[i] = t.Aggro; Charge[i] = 0; SpdMul[i] = Rnd(0.92f, 1.08f); OX[i] = OY[i] = 0;
        Team[i] = team; Type[i] = type; Alive[i] = true; Mode[i] = 0; Struck[i] = false; Sel[i] = false;
        Tgt[i] = -1; TgtUid[i] = 0; Uid[i] = uidCounter++; Grp[i] = -1; Bt[i] = -1;
        Count[team]++;
        return i;
    }

    public void Despawn(int i)
    {
        if (!Alive[i]) return;
        Alive[i] = false; freeList[freeCount++] = i; Count[Team[i]]--;
    }

    // ================= grid =================
    int CellOf(float x, float y)
    {
        int cx = Math.Clamp((int)(x / CS), 0, GC - 1), cy = Math.Clamp((int)(y / CS), 0, GR - 1);
        return cy * GC + cx;
    }

    void GridBuild()
    {
        Array.Clear(gCnt);
        for (int i = 0; i < Hi; i++) if (Alive[i]) { int c = CellOf(X[i], Y[i]); cell[i] = c; gCnt[c]++; }
        int s = 0;
        for (int c = 0; c < gCnt.Length; c++) { gStart[c] = s; s += gCnt[c]; gCnt[c] = gStart[c]; }
        gStart[gCnt.Length] = s;
        for (int i = 0; i < Hi; i++) if (Alive[i]) gItems[gCnt[cell[i]]++] = i;
    }

    /// <summary>Nearest unit not on <paramref name="team"/> within radius, or -1.</summary>
    public int NearestFoe(float x, float y, int team, float rad, bool skipFlee = false)
    {
        int r = (int)MathF.Ceiling(rad / CS), cx = Math.Clamp((int)(x / CS), 0, GC - 1), cy = Math.Clamp((int)(y / CS), 0, GR - 1);
        int best = -1; float bd = rad * rad;
        int y0 = Math.Max(0, cy - r), y1 = Math.Min(GR - 1, cy + r), x0 = Math.Max(0, cx - r), x1 = Math.Min(GC - 1, cx + r);
        for (int gy = y0; gy <= y1; gy++)
            for (int gx = x0; gx <= x1; gx++)
            {
                int c = gy * GC + gx;
                for (int k = gStart[c]; k < gStart[c + 1]; k++)
                {
                    int j = gItems[k];
                    if (!Alive[j] || Team[j] == team) continue;
                    if (skipFlee && Mode[j] == Flee) continue;
                    float dx = X[j] - x, dy = Y[j] - y, d = dx * dx + dy * dy;
                    if (d < bd) { bd = d; best = j; }
                }
            }
        return best;
    }

    /// <summary>Writes the foes whose body overlaps the circle into <see cref="Scratch"/>; returns the count.</summary>
    public int FoesIn(float x, float y, int team, float rad)
    {
        int r = (int)MathF.Ceiling((rad + 18) / CS), cx = Math.Clamp((int)(x / CS), 0, GC - 1), cy = Math.Clamp((int)(y / CS), 0, GR - 1);
        int n = 0;
        int y0 = Math.Max(0, cy - r), y1 = Math.Min(GR - 1, cy + r), x0 = Math.Max(0, cx - r), x1 = Math.Min(GC - 1, cx + r);
        for (int gy = y0; gy <= y1; gy++)
            for (int gx = x0; gx <= x1; gx++)
            {
                int c = gy * GC + gx;
                for (int k = gStart[c]; k < gStart[c + 1]; k++)
                {
                    int j = gItems[k];
                    if (!Alive[j] || Team[j] == team) continue;
                    float dx = X[j] - x, dy = Y[j] - y;
                    float rr = rad + R[j];
                    if (dx * dx + dy * dy < rr * rr) Scratch[n++] = j;
                }
            }
        return n;
    }

    // ================= buildings =================
    public int AddBld(Building o)
    {
        o.MaxHp = o.Hp; o.Alive = true; Blds.Add(o);
        return Blds.Count - 1;
    }

    public void HitBld(int a, int b, float dmg)
    {
        var o = Blds[b];
        if (!o.Alive) return;
        o.Hp -= dmg; o.Flash = 0.05f; o.SqV -= 4 + MathF.Min(6, dmg * 0.15f);
        float ax = a >= 0 ? X[a] : o.Cx, ay = a >= 0 ? Y[a] : o.Cy;
        Emit(FxKind.BldHit, ax + (o.Cx - ax) * 0.6f, ay + (o.Cy - ay) * 0.6f, ax - o.Cx, ay - o.Cy, dmg, 0, 0, 0, b);
        if (a >= 0) Stop[a] = MathF.Max(Stop[a], 0.03f);
        if (o.Hp <= 0)
        {
            o.Alive = false;
            Emit(FxKind.BldDead, o.Cx, o.Cy, 0, 0, 0, 0, 0, 0, b);
            S.OnBldDead(b);
        }
    }

    // ================= projectiles =================
    public void Fire(float sx, float sy, float sh, int team, int j, float dmg, int b = -1)
    {
        if (PN >= PM) return;
        float tx, ty;
        if (j >= 0)
        {
            float d0 = MathF.Sqrt((X[j] - sx) * (X[j] - sx) + (Y[j] - sy) * (Y[j] - sy));
            float dur0 = d0 / 330 + 0.18f;
            tx = X[j] + (VX[j] + KX[j] * 0.3f) * dur0 * 0.8f + Rnd(-6, 6);
            ty = Y[j] + (VY[j] + KY[j] * 0.3f) * dur0 * 0.8f + Rnd(-6, 6);
        }
        else
        {
            var o = Blds[b];
            tx = Rnd(o.X + 4, o.X + o.W - 4); ty = Rnd(o.Y + 4, o.Y + o.H - 4);
        }
        float d = MathF.Sqrt((tx - sx) * (tx - sx) + (ty - sy) * (ty - sy));
        int k = PN++;
        PSx[k] = sx; PSy[k] = sy; PTx[k] = tx; PTy[k] = ty; PT[k] = 0; PD[k] = d / 330 + 0.18f; PH[k] = MathF.Min(70, d * 0.2f);
        PDmg[k] = dmg; PTeam[k] = (byte)team; PTg[k] = j; PTu[k] = j >= 0 ? Uid[j] : 0; PB[k] = b; PSh[k] = sh;
        Emit(FxKind.Bow, sx, sy);
    }

    void StepProj()
    {
        for (int k = 0; k < PN; k++)
        {
            PT[k] += Step;
            if (PT[k] < PD[k]) continue;
            float tx = PTx[k], ty = PTy[k]; int team = PTeam[k], j = PTg[k], hit = -1;
            if (PB[k] >= 0) HitBld(-1, PB[k], PDmg[k]);
            else
            {
                if (j >= 0 && Alive[j] && Uid[j] == PTu[k] && Dist(X[j], Y[j], tx, ty) < R[j] + 5) hit = j;
                else { int n = NearestFoe(tx, ty, team, 9); if (n >= 0) hit = n; }
                float dx = tx - PSx[k], dy = ty - PSy[k], dd = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
                if (hit >= 0) Hit(-1, hit, PDmg[k], dx / dd, dy / dd, 45, 0.6f);
                else Emit(FxKind.ArrowStuck, tx, ty, dx / dd, dy / dd);
            }
            // swap-remove
            PN--;
            PSx[k] = PSx[PN]; PSy[k] = PSy[PN]; PTx[k] = PTx[PN]; PTy[k] = PTy[PN]; PT[k] = PT[PN]; PD[k] = PD[PN];
            PH[k] = PH[PN]; PDmg[k] = PDmg[PN]; PTeam[k] = PTeam[PN]; PTg[k] = PTg[PN]; PTu[k] = PTu[PN]; PB[k] = PB[PN]; PSh[k] = PSh[PN];
            k--;
        }
    }

    // ================= combat =================
    public static float Dist(float ax, float ay, float bx, float by) => MathF.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

    public void Hit(int a, int v, float dmg, float nx, float ny, float kn, float stopScale = 1)
    {
        if (!Alive[v]) return;
        dmg *= S.DmgMul(a, v);
        Hp[v] -= dmg; Flash[v] = 0.075f;
        float m = Defs.T[Type[v]].Mass, k = kn / MathF.Sqrt(m);
        KX[v] += nx * k; KY[v] += ny * k;
        SqV[v] -= 7 + MathF.Min(9, dmg * 0.12f); SqA[v] = MathF.Atan2(ny, nx);
        Stop[v] = MathF.Max(Stop[v], 0.045f * stopScale);
        if (a >= 0) Stop[a] = MathF.Max(Stop[a], 0.032f * stopScale);
        Emit(dmg >= 30 ? FxKind.Heavy : FxKind.Hit, X[v] - nx * R[v], Y[v] - ny * R[v], nx, ny, dmg);
        if (Hp[v] <= 0) Kill(v, nx, ny, k, a);
        else if (a >= 0 && Tgt[v] < 0 && Mode[v] != Flee && Aggro[v] > 0) { Tgt[v] = a; TgtUid[v] = Uid[a]; }
        S.OnHit(a, v, dmg);
    }

    void Kill(int v, float nx, float ny, float force, int a)
    {
        Kills[1 - Team[v]]++;
        Alive[v] = false; freeList[freeCount++] = v; Count[Team[v]]--;
        Emit(FxKind.Death, X[v], Y[v], nx, ny, force, R[v], Team[v], Type[v], v);
        S.OnDeath(v, a);
    }

    void Strike(int i)
    {
        var t = Defs.T[Type[i]];
        int j = Tgt[i];
        bool valid = j >= 0 && Alive[j] && Uid[j] == TgtUid[i];
        if (!valid && Bt[i] >= 0)
        {
            var o = Blds[Bt[i]];
            if (o.Alive) { if (t.Ranged) Fire(X[i], Y[i], 4, Team[i], -1, t.Dmg, Bt[i]); else HitBld(i, Bt[i], t.Dmg); }
            return;
        }
        if (!valid) return;
        if (t.Ranged) { Fire(X[i], Y[i], 4, Team[i], j, t.Dmg); return; }
        float dx = X[j] - X[i], dy = Y[j] - Y[i], d = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
        if (t.Aoe > 0)
        {
            float cx = X[i] + dx / d * (R[i] + t.Aoe * 0.5f), cy = Y[i] + dy / d * (R[i] + t.Aoe * 0.5f);
            int n = FoesIn(cx, cy, Team[i], t.Aoe);
            for (int q = 0; q < n; q++)
            {
                int k = Scratch[q];
                float ex = X[k] - cx, ey = Y[k] - cy, dd = MathF.Max(0.001f, MathF.Sqrt(ex * ex + ey * ey));
                Hit(i, k, t.Dmg, ex / dd, ey / dd, t.Knock * MathF.Max(0.2f, 1 - dd / (t.Aoe * 1.6f)), 1.5f);
            }
            Emit(FxKind.Slam, cx, cy, 0, 0, t.Aoe, 2);
            Stop[i] = MathF.Max(Stop[i], 0.07f + MathF.Min(0.05f, n * 0.006f));
            return;
        }
        if (d - R[i] - R[j] > t.Rng + 5) return;
        float dmg = t.Dmg, kn = t.Knock, ss = 1;
        if (t.Charge && Charge[i] > 0) { dmg *= 2.4f; kn = 300; ss = 1.6f; Charge[i] = 0; }
        if (t.AntiCavalry && Type[j] == UT.Cavalry) { dmg *= 2.5f; kn *= 1.5f; }
        Hit(i, j, dmg, dx / d, dy / d, kn, ss);
    }

    // ================= steering =================
    public float Gdx, Gdy, Gsp = 1;
    public int GAtkB = -1;

    public void DefaultGoal(int i)
    {
        float dx = GX[i] - X[i], dy = GY[i] - Y[i], d = MathF.Sqrt(dx * dx + dy * dy);
        if (d < 3) { Gdx = Gdy = 0; return; }
        float s = d < 14 ? d / 14 : 1;
        Gdx = dx / d * s; Gdy = dy / d * s;
    }

    public static float AngLerp(float a, float b, float t)
    {
        float d = b - a;
        while (d > MathF.PI) d -= 2 * MathF.PI;
        while (d < -MathF.PI) d += 2 * MathF.PI;
        return a + d * t;
    }

    public static float AngDiff(float a, float b) => MathF.Abs(AngLerp(0, b - a, 1));

    public void StartAttack(int i, float cd)
    {
        Atk[i] = 0; Struck[i] = false; Cd[i] = cd * Rnd(0.85f, 1.15f);
    }

    void Think(int i)
    {
        var t = Defs.T[Type[i]];
        Cd[i] -= Step;
        if (Charge[i] > 0) Charge[i] -= Step;
        if (Atk[i] >= 0)
        {
            Atk[i] += Step;
            if (!Struck[i] && Atk[i] >= Wind) { Struck[i] = true; Strike(i); }
            if (Atk[i] >= AtkEnd) Atk[i] = -1;
        }
        float dx = 0, dy = 0, sp = t.Spd * SpdMul[i];
        if (Mode[i] == Flee)
        {
            S.Flee(i); dx = Gdx; dy = Gdy; sp *= 1.15f; Tgt[i] = -1;
        }
        else
        {
            if ((StepN + i) % 8 == 0 && Aggro[i] > 0)
            {
                int f = NearestFoe(X[i], Y[i], Team[i], Aggro[i], true);
                if (f >= 0) { Tgt[i] = f; TgtUid[i] = Uid[f]; } else Tgt[i] = -1;
            }
            int j = Tgt[i];
            if (j >= 0 && (!Alive[j] || Uid[j] != TgtUid[i] || !S.Leash(i, j))) { Tgt[i] = -1; j = -1; }
            if (j >= 0)
            {
                Bt[i] = -1;
                float ex = X[j] - X[i], ey = Y[j] - Y[i], d = MathF.Max(0.001f, MathF.Sqrt(ex * ex + ey * ey)), gap = d - R[i] - R[j];
                Face[i] = AngLerp(Face[i], MathF.Atan2(ey, ex), 0.3f);
                if (gap <= t.Rng) { if (Atk[i] < 0 && Cd[i] <= 0) StartAttack(i, t.Cd); }
                else if (Atk[i] < 0) { dx = ex / d; dy = ey / d; }
            }
            else if (Atk[i] < 0)
            {
                GAtkB = -1; Gsp = 1;
                S.Goal(i);
                dx = Gdx; dy = Gdy; sp *= Gsp;
                if (GAtkB >= 0) { Bt[i] = GAtkB; if (Cd[i] <= 0) StartAttack(i, t.Cd); }
                else Bt[i] = -1;
            }
        }
        if (Atk[i] >= 0) { dx *= 0.15f; dy *= 0.15f; }
        float ax = dx * sp, ay = dy * sp;
        VX[i] += (ax - VX[i]) * 0.18f; VY[i] += (ay - VY[i]) * 0.18f;
        float spd = MathF.Sqrt(VX[i] * VX[i] + VY[i] * VY[i]);
        if (t.Charge && spd > 90) Charge[i] = 0.45f;
        if (spd > 8 && Tgt[i] < 0 && Atk[i] < 0) Face[i] = AngLerp(Face[i], MathF.Atan2(VY[i], VX[i]), 0.15f);
    }

    // ================= step =================
    public void Tick()
    {
        StepN++;
        GridBuild();
        S.PreStep();
        for (int i = 0; i < Hi; i++)
        {
            if (!Alive[i]) continue;
            PX[i] = X[i]; PY[i] = Y[i];
            if (Flash[i] > 0) Flash[i] -= Step;
            SqV[i] += (-320 * Sq[i] - 15 * SqV[i]) * Step;
            Sq[i] = Math.Clamp(Sq[i] + SqV[i] * Step, -0.45f, 0.45f);
            if (Stop[i] > 0) { Stop[i] -= Step; continue; }   // local hit-stop: only this unit freezes
            if (S.Control(i)) continue;
            Think(i);
            KX[i] *= 0.87f; KY[i] *= 0.87f;
            X[i] += (VX[i] + KX[i]) * Step; Y[i] += (VY[i] + KY[i]) * Step;
        }
        Separate();
        StepProj();
        foreach (var o in Blds)
        {
            if (!o.Alive) continue;
            if (o.Flash > 0) o.Flash -= Step;
            o.SqV += (-300 * o.Sq - 14 * o.SqV) * Step;
            o.Sq = Math.Clamp(o.Sq + o.SqV * Step, -0.2f, 0.2f);
        }
        S.PostStep();
    }

    void Separate()
    {
        for (int i = 0; i < Hi; i++)
        {
            sepX[i] = sepY[i] = 0;
            if (!Alive[i]) continue;
            int c = cell[i], cx = c % GC, cy = c / GC;
            float ri = R[i], mi = Defs.T[Type[i]].Mass, xi = X[i], yi = Y[i], ax = 0, ay = 0;
            int y0 = Math.Max(0, cy - 1), y1 = Math.Min(GR - 1, cy + 1), x0 = Math.Max(0, cx - 1), x1 = Math.Min(GC - 1, cx + 1);
            for (int gy = y0; gy <= y1; gy++)
                for (int gx = x0; gx <= x1; gx++)
                {
                    int cc = gy * GC + gx;
                    for (int k = gStart[cc]; k < gStart[cc + 1]; k++)
                    {
                        int j = gItems[k];
                        if (j == i || !Alive[j]) continue;
                        float dx = xi - X[j], dy = yi - Y[j], rr = ri + R[j], d2 = dx * dx + dy * dy;
                        if (d2 >= rr * rr) continue;
                        float w = Defs.T[Type[j]].Mass; w /= (mi + w);
                        if (d2 < 1e-6f) { ax += Rnd(-1, 1) * rr * w * 0.5f; ay += Rnd(-1, 1) * rr * w * 0.5f; continue; }
                        float d = MathF.Sqrt(d2), ov = (rr - d) * w * 0.55f / d;
                        ax += dx * ov; ay += dy * ov;
                    }
                }
            sepX[i] = ax; sepY[i] = ay;
        }
        for (int i = 0; i < Hi; i++)
        {
            if (!Alive[i]) continue;
            X[i] = Math.Clamp(X[i] + sepX[i], 2, WW - 2);
            Y[i] = Math.Clamp(Y[i] + sepY[i], 2, WH - 2);
            S.Collide(i);
        }
    }
}
