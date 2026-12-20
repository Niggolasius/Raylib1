namespace Slices.Core;

/// <summary>Direction 1: colony defense against zombie waves (They Are Billions style).</summary>
public sealed class Colony : Slice
{
    public override string Id => "colony";
    public override string Name => "Hold the Line";
    public override string Ref => "Like They Are Billions";
    public override string Pitch => "Build walls and towers around your colony core, then survive six waves of zombie hordes, each bigger than the last.";
    public override string Judge => "Judge: is planning a defense and watching a huge horde break on it the fantasy you want?";
    public override string Help => "Pick Wall or Tower, then click to build (drag for walls). Right-click: cancel or move soldiers. WASD / arrows: pan. Wheel: zoom.";
    public override uint Ground => 0x3a3427ff;

    public const int TS = 20, TC = 100, TR = 70;
    public const int WallCost = 5, TowerCost = 60, SquadCost = 60, Waves = 6;
    public static readonly int[] Sizes = { 90, 200, 380, 650, 1100, 2200 };
    static readonly (int dx, int dy, float c)[] NB = { (1, 0, 1), (-1, 0, 1), (0, 1, 1), (0, -1, 1), (1, 1, 1.414f), (1, -1, 1.414f), (-1, 1, 1.414f), (-1, -1, 1.414f) };

    public readonly int[] Own = new int[TC * TR];
    readonly float[] dist = new float[TC * TR];
    readonly sbyte[] dir = new sbyte[TC * TR];
    public float Gold = 300, Next = 40, WarnT;
    public int Wave, Queue, Core;
    public string? Tool;
    public float RallyX, RallyY;
    public readonly List<string> Sides = new();
    float qRate, qAcc;
    int lastTile = -1;

    public override void Init()
    {
        Sim.WW = 2000; Sim.WH = 1400;
        Array.Fill(Own, -1);
        Core = Place("core", 48, 33, 3, 3, 2500);
        RallyX = 50 * TS; RallyY = 40 * TS;
        for (int k = 0; k < 14; k++) AddSoldier();
        Flow();
        CamX = 50 * TS; CamY = 35 * TS; CamZ = 1.1f;
        Buttons.Add(new ActionButton { Id = "wall", Label = "Wall", Key = "1", Cost = WallCost.ToString(), On = () => { Tool = Tool == "wall" ? null : "wall"; return true; }, Active = () => Tool == "wall" });
        Buttons.Add(new ActionButton { Id = "tower", Label = "Tower", Key = "2", Cost = TowerCost.ToString(), On = () => { Tool = Tool == "tower" ? null : "tower"; return true; }, Active = () => Tool == "tower" });
        Buttons.Add(new ActionButton { Id = "squad", Label = "Recruit 10 soldiers", Key = "3", Cost = SquadCost.ToString(), On = () =>
        {
            if (Gold < SquadCost) return false;
            Gold -= SquadCost; for (int k = 0; k < 10; k++) AddSoldier(); return true;
        } });
        Buttons.Add(new ActionButton { Id = "now", Label = "Call next wave", Key = "n", On = () =>
        {
            if (Wave >= Waves || Queue > 0) return false;
            Gold += MathF.Round(Next * 2); Next = 0; return true;
        } });
    }

    int Place(string kind, int tx, int ty, int w, int h, float hp)
    {
        var o = new Building { Kind = kind, Tx = tx, Ty = ty, Tw = w, Th = h, X = tx * TS, Y = ty * TS, W = w * TS, H = h * TS, Hp = hp };
        int b = Sim.AddBld(o);
        for (int y = ty; y < ty + h; y++) for (int x = tx; x < tx + w; x++) Own[y * TC + x] = b;
        return b;
    }

    void AddSoldier()
    {
        var c = Sim.Blds[Core];
        int i = Sim.Spawn(UT.Infantry, 0, c.Cx + Rnd(-30, 30), c.Y + c.H + 12 + Rnd(0, 8));
        if (i < 0) return;
        int n = Sim.Count[0];
        float a = n * 2.399f, d = 6 * MathF.Sqrt(n);
        Sim.GX[i] = RallyX + MathF.Cos(a) * d; Sim.GY[i] = RallyY + MathF.Sin(a) * d;
    }

    /// <summary>Dijkstra flow field toward the core. Walls and towers are passable at high cost, so the horde breaks through when going around is too long.</summary>
    void Flow()
    {
        Array.Fill(dist, 1e9f); Array.Fill(dir, (sbyte)-1);
        var pq = new PriorityQueue<int, float>();
        for (int t = 0; t < Own.Length; t++) if (Own[t] == Core) { dist[t] = 0; pq.Enqueue(t, 0); }
        while (pq.TryDequeue(out int t, out float d))
        {
            if (d > dist[t]) continue;
            int x = t % TC, y = t / TC;
            foreach (var (dx, dy, c) in NB)
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= TC || ny >= TR) continue;
                int n = ny * TC + nx;
                float cost = Own[n] >= 0 && Own[n] != Core ? (Sim.Blds[Own[n]].Kind == "wall" ? 10 : 14) : 1;
                float nd = d + c * cost;
                if (nd < dist[n]) { dist[n] = nd; pq.Enqueue(n, nd); }
            }
        }
        for (int t = 0; t < Own.Length; t++)
        {
            if (dist[t] == 0) continue;
            int x = t % TC, y = t / TC; float best = dist[t]; int bi = -1;
            for (int k = 0; k < 8; k++)
            {
                var (dx, dy, _) = NB[k];
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= TC || ny >= TR) continue;
                if (k >= 4 && (Own[y * TC + nx] >= 0 || Own[ny * TC + x] >= 0)) continue;
                int n = ny * TC + nx;
                if (dist[n] < best) { best = dist[n]; bi = k; }
            }
            dir[t] = (sbyte)bi;
        }
    }

    static int TileAt(float x, float y) => Math.Clamp((int)(y / TS), 0, TR - 1) * TC + Math.Clamp((int)(x / TS), 0, TC - 1);

    public override void Goal(int i)
    {
        var s = Sim;
        if (s.Team[i] == 0) { s.DefaultGoal(i); return; }
        int t = TileAt(s.X[i], s.Y[i]); int d = dir[t];
        if (d < 0) { s.Gdx = s.Gdy = 0; return; }
        int tx = t % TC + NB[d].dx, ty = t / TC + NB[d].dy, n = ty * TC + tx;
        float cx = (tx + 0.5f) * TS, cy = (ty + 0.5f) * TS, ex = cx - s.X[i], ey = cy - s.Y[i], dd = MathF.Max(0.001f, MathF.Sqrt(ex * ex + ey * ey));
        s.Gdx = ex / dd; s.Gdy = ey / dd;
        int b = Own[n];
        if (b >= 0 && s.Blds[b].Alive)
        {
            float qx = Math.Clamp(s.X[i], tx * TS, tx * TS + TS), qy = Math.Clamp(s.Y[i], ty * TS, ty * TS + TS);
            if (Sim.Dist(qx, qy, s.X[i], s.Y[i]) < s.R[i] + 3) { s.GAtkB = b; s.Gdx *= 0.2f; s.Gdy *= 0.2f; }
        }
    }

    public override void Collide(int i)
    {
        var s = Sim;
        int t = TileAt(s.X[i], s.Y[i]);
        if (Own[t] < 0) return;
        if (Own[TileAt(s.X[i], s.PY[i])] < 0) { s.Y[i] = s.PY[i]; return; }
        if (Own[TileAt(s.PX[i], s.Y[i])] < 0) { s.X[i] = s.PX[i]; return; }
        if (Own[TileAt(s.PX[i], s.PY[i])] < 0) { s.X[i] = s.PX[i]; s.Y[i] = s.PY[i]; return; }
        int tx = t % TC, ty = t / TC; float cx = (tx + 0.5f) * TS, cy = (ty + 0.5f) * TS, dx = s.X[i] - cx, dy = s.Y[i] - cy;
        if (MathF.Abs(dx) > MathF.Abs(dy)) s.X[i] = cx + (dx >= 0 ? 1 : -1) * (TS * 0.5f + 1);
        else s.Y[i] = cy + (dy >= 0 ? 1 : -1) * (TS * 0.5f + 1);
    }

    public override bool Leash(int i, int j) => Sim.Team[i] != 0 || Sim.Dist(Sim.X[i], Sim.Y[i], Sim.GX[i], Sim.GY[i]) < 160;
    public override void OnDeath(int v, int a) { if (Sim.Team[v] == 1) Gold += 1; }

    public override void OnBldDead(int b)
    {
        var o = Sim.Blds[b];
        for (int y = o.Ty; y < o.Ty + o.Th; y++) for (int x = o.Tx; x < o.Tx + o.Tw; x++) Own[y * TC + x] = -1;
        if (b == Core) End(false, $"The colony fell during wave {Wave} of {Waves}. Zombies destroyed: {Sim.Kills[0]}.");
        else Flow();
    }

    public bool CanPlace(int tx, int ty, int w, int h)
    {
        if (tx < 0 || ty < 0 || tx + w > TC || ty + h > TR) return false;
        for (int y = ty; y < ty + h; y++) for (int x = tx; x < tx + w; x++) if (Own[y * TC + x] >= 0) return false;
        var s = Sim;
        for (int i = 0; i < s.Hi; i++)
            if (s.Alive[i] && s.X[i] > tx * TS - s.R[i] && s.X[i] < (tx + w) * TS + s.R[i] && s.Y[i] > ty * TS - s.R[i] && s.Y[i] < (ty + h) * TS + s.R[i]) return false;
        return true;
    }

    public (int tx, int ty, int w) GhostAt(float wx, float wy) =>
        Tool == "wall" ? ((int)(wx / TS), (int)(wy / TS), 1) : ((int)MathF.Round(wx / TS - 1), (int)MathF.Round(wy / TS - 1), 2);

    public event Action<string>? Denied;

    void TryBuild(float wx, float wy)
    {
        var (tx, ty, w) = GhostAt(wx, wy);
        if (Tool == "wall")
        {
            int t = ty * TC + tx; if (t == lastTile) return; lastTile = t;
            if (Gold < WallCost) { Denied?.Invoke("wall"); return; }
            if (!CanPlace(tx, ty, 1, 1)) return;
            Gold -= WallCost; Placed(Place("wall", tx, ty, 1, 1, 220));
        }
        else if (Tool == "tower")
        {
            if (Gold < TowerCost || !CanPlace(tx, ty, 2, 2)) { Denied?.Invoke("tower"); return; }
            Gold -= TowerCost; Placed(Place("tower", tx, ty, 2, 2, 450));
        }
    }

    void Placed(int b)
    {
        Flow();
        var o = Sim.Blds[b]; o.SqV = 5;
        Sim.Emit(FxKind.Placed, o.Cx, o.Cy, 0, 0, o.W * 0.9f);
    }

    public override void PointerDown(int button, float wx, float wy, bool shift)
    {
        if (button == 0 && Tool != null) { lastTile = -1; TryBuild(wx, wy); }
        if (button != 1) return;
        if (Tool != null) { Tool = null; return; }
        RallyX = wx; RallyY = wy;
        var s = Sim; int n = 0;
        for (int i = 0; i < s.Hi; i++)
            if (s.Alive[i] && s.Team[i] == 0)
            {
                float a = n * 2.399f, d = 6 * MathF.Sqrt(n);
                s.GX[i] = wx + MathF.Cos(a) * d; s.GY[i] = wy + MathF.Sin(a) * d; s.Tgt[i] = -1; n++;
            }
        s.Emit(FxKind.Ring, wx, wy, 0, 0, 26);
    }

    public override void PointerMove(float wx, float wy) { if (Sim.In.L && Tool == "wall") TryBuild(wx, wy); }

    void StartWave()
    {
        Wave++;
        int n = Sizes[Wave - 1];
        string[] all = { "north", "east", "south", "west" };
        Sides.Clear();
        int k = Wave >= 4 ? 2 : 1;
        while (Sides.Count < k) { var s = all[Sim.Rng.Next(4)]; if (!Sides.Contains(s)) Sides.Add(s); }
        Queue = n; qRate = n / 7f; qAcc = 0; WarnT = 6;
        Toast($"Wave {Wave} of {Waves}", $"{n} zombies from the {string.Join(" and ", Sides)}");
    }

    public override void PreStep()
    {
        T += Sim.Step; Gold += Sim.Step * 5; if (WarnT > 0) WarnT -= Sim.Step;
        if (Wave < Waves && Queue <= 0) { Next -= Sim.Step; if (Next <= 0) { StartWave(); Next = Wave < Waves ? 36 : 0; } }
        if (Queue > 0)
        {
            qAcc += qRate * Sim.Step;
            while (qAcc >= 1 && Queue > 0)
            {
                qAcc--; Queue--;
                string side = Sides[Sim.Rng.Next(Sides.Count)];
                float x, y, W = Sim.WW, H = Sim.WH;
                if (side == "north") { x = Rnd(100, W - 100); y = 4; }
                else if (side == "south") { x = Rnd(100, W - 100); y = H - 4; }
                else if (side == "west") { x = 4; y = Rnd(100, H - 100); }
                else { x = W - 4; y = Rnd(100, H - 100); }
                float r = (float)Sim.Rng.NextDouble();
                byte ty = Wave >= 3 && r < 0.025f ? UT.Brute : Wave >= 2 && r < 0.22f ? UT.Runner : UT.Zombie;
                Sim.Spawn(ty, 1, x, y);
            }
        }
        foreach (var o in Sim.Blds)
        {
            if (!o.Alive || o.Kind != "tower") continue;
            o.Cd -= Sim.Step;
            if (o.Cd > 0) continue;
            int j = Sim.NearestFoe(o.Cx, o.Cy, 0, 210);
            if (j >= 0) { Sim.Fire(o.Cx, o.Cy - 12, 14, 0, j, 14); o.Cd = 0.42f; o.SqV -= 1.5f; }
            else o.Cd = 0.1f;
        }
        if (Wave >= Waves && Queue <= 0 && Sim.Count[1] == 0) End(true, $"The colony survived all {Waves} waves. Zombies destroyed: {Sim.Kills[0]}.");
    }

    public override void Hud(List<Chip> c)
    {
        var core = Sim.Blds[Core];
        c.Add(new("Gold", ((int)Gold).ToString(), 0xe8c872ff));
        c.Add(new("Wave", $"{Wave}/{Waves}"));
        if (Queue > 0) c.Add(new("", "Horde arriving", 0xff7a66ff));
        else if (Wave < Waves) c.Add(new("Next wave in", $"{MathF.Ceiling(Next)}s"));
        else c.Add(new("", "Final wave"));
        c.Add(new("Core", Math.Max(0, (int)core.Hp).ToString()));
        c.Add(new("Soldiers", Sim.Count[0].ToString(), 0x8cc8ffff));
        c.Add(new("Zombies", Sim.Count[1].ToString(), 0xb5c98aff));
    }
}
