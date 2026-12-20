namespace Arpg.Core;

public enum Biome : byte { SunlitTemple, CrystalHollow }

public sealed class Room
{
    public int X, Y, W, H, Index;
    public bool Round, Boss, Visited, Start;
    public float Cx => (X + W * 0.5f) * Map.Tile;
    public float Cy => (Y + H * 0.5f) * Map.Tile;
    public bool Contains(float wx, float wy) { float tx = wx / Map.Tile, ty = wy / Map.Tile; return tx >= X && tx < X + W && ty >= Y && ty < Y + H; }
}

/// <summary>Decoration that does not block movement (the client decides how it looks per biome).</summary>
public struct Prop { public float X, Y, S, Rot; public byte Kind; }

/// <summary>
/// Tile map built from procedurally placed rooms (rectangles, rounds, pillared halls) joined by winding corridors.
/// 0 = solid, 1 = floor. One BFS distance field toward the mage (for monsters) and one toward the mage's goal.
/// </summary>
public sealed class Map
{
    public const float Tile = 32f;
    public const int W = 150, H = 150;
    public readonly byte[] Cells = new byte[W * H];
    public readonly List<Room> Rooms = new();
    public readonly List<Prop> Props = new();
    public Biome Biome;
    public int Seed, Tier;
    public string Name = "";

    public bool Solid(int tx, int ty) => tx < 0 || ty < 0 || tx >= W || ty >= H || Cells[ty * W + tx] == 0;
    public bool SolidAt(float x, float y) => Solid((int)MathF.Floor(x / Tile), (int)MathF.Floor(y / Tile));

    static readonly string[] TempleNames = { "Sunlit Cloister", "Gilded Terraces", "Temple of the Dawn Choir", "Amber Colonnade", "Courts of the Noon Sun" };
    static readonly string[] CaveNames = { "Crystal Hollow", "Glimmering Deep", "Geode Warrens", "The Shardveins", "Veiled Grotto" };

    public static Map Generate(int seed, Biome biome, int tier)
    {
        var m = new Map { Seed = seed, Biome = biome, Tier = tier };
        var r = new Rng(seed);
        m.Name = biome == Biome.SunlitTemple ? TempleNames[r.I(0, TempleNames.Length)] : CaveNames[r.I(0, CaveNames.Length)];
        int target = 9 + r.I(0, 3);
        for (int attempt = 0; attempt < 40 && m.Rooms.Count < target; attempt++)
        {
            m.Rooms.Clear(); Array.Clear(m.Cells);
            m.Build(ref r, target);
        }
        m.Decorate(ref r);
        return m;
    }

    void Build(ref Rng r, int target)
    {
        var start = new Room { X = 8, Y = H / 2 - 5, W = 11, H = 11, Start = true, Round = true };
        Rooms.Add(start);
        int fails = 0;
        while (Rooms.Count < target && fails < 400)
        {
            // grow mostly from the newest room (a main path), sometimes branch from an older one
            var from = r.Chance(0.72f) ? Rooms[^1] : Rooms[r.I(0, Rooms.Count)];
            bool boss = Rooms.Count == target - 1;
            int w = boss ? 19 : r.I(9, 17), h = boss ? 17 : r.I(9, 15);
            // bias the map to flow left to right
            float ang = r.Chance(0.6f) ? r.R(-0.9f, 0.9f) : r.R(0, MathF.Tau);
            float d = r.R(15, 22) + (w + h) * 0.25f;
            int cx = (int)(from.X + from.W / 2 + MathF.Cos(ang) * d), cy = (int)(from.Y + from.H / 2 + MathF.Sin(ang) * d);
            var room = new Room { X = cx - w / 2, Y = cy - h / 2, W = w, H = h, Boss = boss, Round = !boss && r.Chance(0.35f) };
            if (room.X < 3 || room.Y < 3 || room.X + w > W - 3 || room.Y + h > H - 3 || Overlaps(room)) { fails++; continue; }
            room.Index = Rooms.Count;
            Rooms.Add(room);
            Corridor(ref r, from, room);
        }
        foreach (var room in Rooms) Carve(ref r, room);
    }

    bool Overlaps(Room n)
    {
        foreach (var o in Rooms)
            if (n.X < o.X + o.W + 4 && n.X + n.W + 4 > o.X && n.Y < o.Y + o.H + 4 && n.Y + n.H + 4 > o.Y) return true;
        return false;
    }

    void Set(int x, int y, byte v) { if (x > 0 && y > 0 && x < W - 1 && y < H - 1) Cells[y * W + x] = v; }

    void Carve(ref Rng r, Room room)
    {
        float rx = room.W / 2f, ry = room.H / 2f, ccx = room.X + rx, ccy = room.Y + ry;
        for (int y = room.Y; y < room.Y + room.H; y++)
            for (int x = room.X; x < room.X + room.W; x++)
            {
                if (room.Round)
                {
                    float dx = (x + 0.5f - ccx) / rx, dy = (y + 0.5f - ccy) / ry;
                    // slightly ragged edge so rounds read as natural chambers
                    if (dx * dx + dy * dy > 1 + (r.F() - 0.5f) * 0.12f) continue;
                }
                Set(x, y, 1);
            }
        // pillared halls: solid 2x2 columns inside big rectangular rooms (sparks bounce off them)
        if (!room.Round && !room.Start && room.W >= 12 && room.H >= 11)
        {
            int px0 = room.X + 3, px1 = room.X + room.W - 5, py0 = room.Y + 3, py1 = room.Y + room.H - 5;
            int[] xs = room.Boss ? new[] { px0, px1, (px0 + px1) / 2 } : new[] { px0, px1 };
            foreach (int px in xs)
                foreach (int py in new[] { py0, py1 })
                    for (int k = 0; k < 4; k++) Set(px + k % 2, py + k / 2, 0);
        }
    }

    void Corridor(ref Rng r, Room a, Room b)
    {
        int x = a.X + a.W / 2, y = a.Y + a.H / 2, tx = b.X + b.W / 2, ty = b.Y + b.H / 2;
        int width = r.I(2, 4);
        bool horizFirst = r.Chance(0.5f);
        int guard = 0;
        while ((x != tx || y != ty) && guard++ < 1000)
        {
            bool moveX = x != tx && (y == ty || (horizFirst ? r.Chance(0.8f) : r.Chance(0.35f)));
            if (moveX) x += Math.Sign(tx - x); else y += Math.Sign(ty - y);
            for (int oy = -width / 2; oy <= width / 2; oy++)
                for (int ox = -width / 2; ox <= width / 2; ox++) Set(x + ox, y + oy, 1);
        }
    }

    void Decorate(ref Rng r)
    {
        Props.Clear();
        for (int y = 1; y < H - 1; y++)
            for (int x = 1; x < W - 1; x++)
            {
                if (Cells[y * W + x] == 0) continue;
                int walls = 0;
                for (int k = 0; k < 4; k++) if (Solid(x + (k == 0 ? 1 : k == 1 ? -1 : 0), y + (k == 2 ? 1 : k == 3 ? -1 : 0))) walls++;
                float p = walls > 0 ? 0.22f : 0.035f;
                if (!r.Chance(p)) continue;
                Props.Add(new Prop
                {
                    X = (x + r.R(0.15f, 0.85f)) * Tile, Y = (y + r.R(0.15f, 0.85f)) * Tile,
                    S = r.R(0.6f, 1.4f) * (walls > 0 ? 1.3f : 0.8f), Rot = r.R(0, MathF.Tau), Kind = (byte)(walls > 0 ? r.I(0, 3) : 3 + r.I(0, 2)),
                });
            }
    }

    // ---------------- distance fields ----------------
    readonly int[] queue = new int[W * H];
    static readonly int[] NX = { -1, 0, 1, -1, 1, -1, 0, 1 }, NY = { -1, -1, -1, 0, 0, 1, 1, 1 };

    /// <summary>8-way BFS in tile steps from (wx,wy). Unreached cells keep int.MaxValue.</summary>
    public void Field(int[] dist, float wx, float wy, int maxSteps = 9999)
    {
        Array.Fill(dist, int.MaxValue);
        int sx = (int)(wx / Tile), sy = (int)(wy / Tile);
        if (Solid(sx, sy)) return;
        int head = 0, tail = 0;
        dist[sy * W + sx] = 0; queue[tail++] = sy * W + sx;
        while (head < tail)
        {
            int c = queue[head++], cx = c % W, cy = c / W, nd = dist[c] + 1;
            if (nd > maxSteps) continue;
            for (int k = 0; k < 8; k++)
            {
                int dx = NX[k], dy = NY[k];
                int nx = cx + dx, ny = cy + dy;
                if (Solid(nx, ny)) continue;
                if (dx != 0 && dy != 0 && (Solid(cx + dx, cy) || Solid(cx, cy + dy))) continue; // no corner cutting
                int ni = ny * W + nx;
                if (dist[ni] <= nd) continue;
                dist[ni] = nd; queue[tail++] = ni;
            }
        }
    }

    /// <summary>Direction of steepest descent of a distance field at a world position (zero if none).</summary>
    public (float dx, float dy) Descend(int[] dist, float wx, float wy)
    {
        int cx = (int)(wx / Tile), cy = (int)(wy / Tile);
        if (cx < 0 || cy < 0 || cx >= W || cy >= H) return (0, 0);
        int best = dist[cy * W + cx]; int bx = 0, by = 0;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                int nx = cx + dx, ny = cy + dy;
                if (Solid(nx, ny)) continue;
                if (dx != 0 && dy != 0 && (Solid(cx + dx, cy) || Solid(cx, cy + dy))) continue;
                int v = dist[ny * W + nx];
                if (v < best) { best = v; bx = dx; by = dy; }
            }
        if (bx == 0 && by == 0) return (0, 0);
        // aim at the neighbour tile centre, which also pulls units off walls
        float tx = (cx + bx + 0.5f) * Tile - wx, ty = (cy + by + 0.5f) * Tile - wy, l = MathF.Sqrt(tx * tx + ty * ty);
        return l < 1e-3f ? (0, 0) : (tx / l, ty / l);
    }

    public int DistAt(int[] dist, float wx, float wy)
    {
        int cx = (int)(wx / Tile), cy = (int)(wy / Tile);
        if (cx < 0 || cy < 0 || cx >= W || cy >= H) return int.MaxValue;
        return dist[cy * W + cx];
    }

    /// <summary>Grid line of sight (samples every third of a tile).</summary>
    public bool Sight(float x0, float y0, float x1, float y1)
    {
        float d = M.Dist(x0, y0, x1, y1);
        int n = (int)(d / (Tile * 0.33f)) + 1;
        for (int i = 1; i < n; i++)
        {
            float t = i / (float)n;
            if (SolidAt(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t)) return false;
        }
        return true;
    }

    /// <summary>Is a circle of radius r free of solid tiles?</summary>
    public bool Free(float x, float y, float r) =>
        !SolidAt(x - r, y - r) && !SolidAt(x + r, y - r) && !SolidAt(x - r, y + r) && !SolidAt(x + r, y + r) &&
        !SolidAt(x, y - r) && !SolidAt(x, y + r) && !SolidAt(x - r, y) && !SolidAt(x + r, y);

    /// <summary>Moves a circle with axis-separated sliding along walls.</summary>
    public void Move(ref float x, ref float y, float dx, float dy, float r)
    {
        if (Free(x + dx, y, r)) x += dx;
        if (Free(x, y + dy, r)) y += dy;
    }
}
