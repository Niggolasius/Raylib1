namespace Arpg.Core;

public struct Bomb { public float X, Y, T, Life, Radius; public int Slot; public sbyte Meta; }
public struct CometStrike { public float X, Y, T, Delay, Radius; public int Slot; public sbyte Meta; public bool Ult; }
public struct Slam { public float X, Y, R, T, Dur, Dmg; public int Mob; }
public struct Loot { public float X, Y, Z, VZ, Age; public byte Kind; public Rarity Rar; public SupportId Sup; public int Amount; public bool Alive, Skip; }

public static class MobKind { public const byte Husk = 0, Caster = 1, Brute = 2, Boss = 3; }
public static class Affix { public const byte None = 0, Hasted = 1, Armoured = 2; }
public static class LootKind { public const byte Gold = 0, Gear = 1, Support = 2, SkillGem = 3, Jeweller = 4; }

/// <summary>
/// The whole simulation of one area: the mage (who plays itself), monsters, spells, ailments and loot.
/// Fixed 60 Hz step, no Raylib, no allocations during play (pools and fixed arrays).
/// </summary>
public sealed partial class World
{
    public const float Dt = 1 / 60f;
    public Map Map = null!;
    public readonly Build Build;
    public Rng Rng;
    public float Time;
    public readonly List<GameEvent> Events = new(4096);

    // ---------------- mage ----------------
    public float X, Y, PX, PY, Face, Hp, MaxHp = 320, Mana, MaxMana = 150, CastT = -1, CastDur, Sq, SqA, HitFlash;
    public int CastSlot = -1, CastMob = -1; public float CastTx, CastTy;
    public float FlaskCharges = 3, FlaskT, Ult, DeadT; public bool Dead, Cleared; public float ClearT;
    public float MoveX, MoveY; // last movement, for animation
    public const float MageR = 13, MageSpeed = 205;
    public string Intent = "";
    public int Gold, Kills, ItemsFound; public readonly int[] ItemsByRarity = new int[4];
    public int RoomsVisited;

    // ---------------- monsters (struct of arrays) ----------------
    public const int MaxMobs = 400;
    public readonly float[] MX = new float[MaxMobs], MY = new float[MaxMobs], MPX = new float[MaxMobs], MPY = new float[MaxMobs],
        MVX = new float[MaxMobs], MVY = new float[MaxMobs], MR = new float[MaxMobs], MHp = new float[MaxMobs], MMaxHp = new float[MaxMobs],
        MFace = new float[MaxMobs], MSpeed = new float[MaxMobs], MDmg = new float[MaxMobs], MAtkT = new float[MaxMobs], MAtkCd = new float[MaxMobs],
        MShock = new float[MaxMobs], MFreeze = new float[MaxMobs], MFreezeBuild = new float[MaxMobs], MFreezeImmune = new float[MaxMobs],
        MChill = new float[MaxMobs], MIgniteT = new float[MaxMobs], MIgniteDps = new float[MaxMobs], MHitStop = new float[MaxMobs],
        MFlash = new float[MaxMobs], MSq = new float[MaxMobs], MSqA = new float[MaxMobs], MThink = new float[MaxMobs];
    public readonly byte[] MKind = new byte[MaxMobs], MAffix = new byte[MaxMobs], MAtkMode = new byte[MaxMobs];
    public readonly Rarity[] MRar = new Rarity[MaxMobs];
    public readonly bool[] MAlive = new bool[MaxMobs], MAggro = new bool[MaxMobs];
    public readonly int[] MPack = new int[MaxMobs];
    public int MobHi, MobsAlive, BossIndex = -1;

    // ---------------- player projectiles ----------------
    public const int MaxBolts = 600;
    public readonly float[] BX = new float[MaxBolts], BY = new float[MaxBolts], BPX = new float[MaxBolts], BPY = new float[MaxBolts],
        BVX = new float[MaxBolts], BVY = new float[MaxBolts], BLife = new float[MaxBolts], BAge = new float[MaxBolts];
    public readonly int[] BSlot = new int[MaxBolts], BChains = new int[MaxBolts], BForks = new int[MaxBolts], BHitA = new int[MaxBolts], BHitB = new int[MaxBolts];
    public readonly sbyte[] BMeta = new sbyte[MaxBolts];
    public int BN;

    // ---------------- enemy projectiles ----------------
    public const int MaxShots = 300;
    public readonly float[] SX = new float[MaxShots], SY = new float[MaxShots], SPX = new float[MaxShots], SPY = new float[MaxShots],
        SVX = new float[MaxShots], SVY = new float[MaxShots], SLife = new float[MaxShots], SDmg = new float[MaxShots];
    public int SN;

    public readonly Bomb[] Bombs = new Bomb[48]; public int BombN;
    public readonly CometStrike[] Comets = new CometStrike[64]; public int CometN;
    public readonly Slam[] Slams = new Slam[64]; public int SlamN;
    public readonly Loot[] Loots = new Loot[400]; public int LootHi;

    // fields
    public readonly int[] ToMage = new int[Map.W * Map.H], ToGoal = new int[Map.W * Map.H];
    float fieldT, goalT; int goalKind = -1; float goalX, goalY;

    public World(Build build, int seed) { Build = build; Rng = new Rng(seed); }

    // ======================================================================================
    public void StartArea(int seed, Biome biome, int tier)
    {
        Map = Map.Generate(seed, biome, tier);
        Rng = new Rng(seed * 31 + 7);
        Array.Clear(MAlive); MobHi = 0; MobsAlive = 0; BossIndex = -1;
        BN = 0; SN = 0; BombN = 0; CometN = 0; SlamN = 0; LootHi = 0; Array.Clear(Loots);
        Events.Clear();
        var start = Map.Rooms[0];
        X = PX = start.Cx; Y = PY = start.Cy; Face = 0;
        Hp = MaxHp; Mana = MaxMana; CastT = -1; CastSlot = -1; Dead = false; DeadT = 0; Cleared = false; ClearT = 0;
        FlaskCharges = 3; FlaskT = 0; RoomsVisited = 0; Time = 0; fieldT = 0; goalT = 0; goalKind = -1;
        foreach (var r in Map.Rooms) r.Visited = false;
        start.Visited = true;
        foreach (var s in Build.Slots) s.Cd = 0;
        foreach (var m in Build.Metas) m.Energy = 0;
        SpawnMonsters(tier);
        Map.Field(ToMage, X, Y);
    }

    void SpawnMonsters(int tier)
    {
        int pack = 0;
        foreach (var room in Map.Rooms)
        {
            if (room.Start) continue;
            if (room.Boss)
            {
                BossIndex = SpawnMob(MobKind.Boss, Rarity.Boss, room.Cx + 60, room.Cy, tier, pack);
                for (int k = 0; k < 5; k++) SpawnMob(MobKind.Husk, Rarity.Normal, room.Cx + Rng.R(-160, 120), room.Cy + Rng.R(-130, 130), tier, pack);
                pack++;
                continue;
            }
            int packs = room.W * room.H > 150 ? 2 : 1;
            for (int p = 0; p < packs; p++, pack++)
            {
                float px = (room.X + room.W * Rng.R(0.3f, 0.7f)) * Map.Tile, py = (room.Y + room.H * Rng.R(0.3f, 0.7f)) * Map.Tile;
                bool magic = Rng.Chance(0.22f), rare = !magic && Rng.Chance(0.35f);
                int n = Rng.I(5, 10);
                for (int k = 0; k < n; k++)
                {
                    byte kind = Rng.Chance(0.62f) ? MobKind.Husk : Rng.Chance(0.6f) ? MobKind.Caster : MobKind.Brute;
                    float a = Rng.R(0, MathF.Tau), d = Rng.R(0, 90);
                    float x = px + MathF.Cos(a) * d, y = py + MathF.Sin(a) * d;
                    if (!Map.Free(x, y, 24)) { x = px; y = py; }
                    SpawnMob(kind, magic ? Rarity.Magic : Rarity.Normal, x, y, tier, pack);
                }
                if (rare) SpawnMob(Rng.Chance(0.5f) ? MobKind.Brute : MobKind.Husk, Rarity.Rare, px, py, tier, pack);
            }
        }
    }

    int SpawnMob(byte kind, Rarity rar, float x, float y, int tier, int pack)
    {
        int i = -1;
        for (int k = 0; k < MaxMobs; k++) if (!MAlive[k]) { i = k; break; }
        if (i < 0) return -1;
        if (!Map.Free(x, y, 14)) return -1;
        float hp = kind switch { MobKind.Husk => 55, MobKind.Caster => 40, MobKind.Brute => 170, _ => 2600 };
        float r = kind switch { MobKind.Husk => 13, MobKind.Caster => 12, MobKind.Brute => 22, _ => 40 };
        float sp = kind switch { MobKind.Husk => 148, MobKind.Caster => 112, MobKind.Brute => 92, _ => 84 };
        float dmg = kind switch { MobKind.Husk => 14, MobKind.Caster => 15, MobKind.Brute => 40, _ => 62 };
        float scaleHp = MathF.Pow(1.24f, tier), scaleDmg = MathF.Pow(1.14f, tier);
        if (rar == Rarity.Magic) { hp *= 1.9f; sp *= 1.08f; dmg *= 1.2f; }
        if (rar == Rarity.Rare) { hp *= 5f; r *= 1.3f; dmg *= 1.5f; }
        MX[i] = MPX[i] = x; MY[i] = MPY[i] = y; MVX[i] = MVY[i] = 0; MR[i] = r;
        MHp[i] = MMaxHp[i] = hp * scaleHp; MSpeed[i] = sp; MDmg[i] = dmg * scaleDmg;
        MFace[i] = Rng.R(0, MathF.Tau); MAtkT[i] = -1; MAtkCd[i] = Rng.R(0.3f, 1.2f);
        MShock[i] = MFreeze[i] = MFreezeBuild[i] = MFreezeImmune[i] = MChill[i] = MIgniteT[i] = MIgniteDps[i] = MHitStop[i] = MFlash[i] = MSq[i] = 0;
        MThink[i] = Rng.R(0, 0.25f);
        MKind[i] = kind; MRar[i] = rar; MAlive[i] = true; MAggro[i] = false; MPack[i] = pack;
        MAffix[i] = rar == Rarity.Rare ? (Rng.Chance(0.5f) ? Affix.Hasted : Affix.Armoured) : Affix.None;
        if (MAffix[i] == Affix.Hasted) MSpeed[i] *= 1.3f;
        if (i >= MobHi) MobHi = i + 1;
        MobsAlive++;
        return i;
    }

    void Emit(Ev t, float x, float y, float a = 0, int i = 0, Elem e = Elem.Physical, byte b = 0, float x2 = 0, float y2 = 0)
    {
        if (Events.Count < Events.Capacity) Events.Add(new GameEvent { Type = t, X = x, Y = y, A = a, I = i, E = e, B = b, X2 = x2, Y2 = y2 });
    }

    // ======================================================================================
    public void Step()
    {
        Time += Dt;
        PX = X; PY = Y;
        for (int i = 0; i < MobHi; i++) { MPX[i] = MX[i]; MPY[i] = MY[i]; }
        for (int k = 0; k < BN; k++) { BPX[k] = BX[k]; BPY[k] = BY[k]; }
        for (int k = 0; k < SN; k++) { SPX[k] = SX[k]; SPY[k] = SY[k]; }

        RebuildGrid();
        fieldT -= Dt;
        if (fieldT <= 0) { fieldT = 0.2f; Map.Field(ToMage, X, Y); }

        if (!Dead) UpdateMage(); else { DeadT += Dt; }
        UpdateMobs();
        UpdateBolts();
        UpdateShots();
        UpdateBombs();
        UpdateComets();
        UpdateSlams();
        UpdateLoot();

        if (!Cleared && BossIndex >= 0 && !MAlive[BossIndex])
        {
            Cleared = true; Emit(Ev.AreaClear, X, Y);
        }
        if (Cleared) ClearT += Dt;
    }

    // ---------------- spatial grid for monsters ----------------
    const float Cell = 64; public const int GW = (int)(Map.W * Map.Tile / Cell), GH = (int)(Map.H * Map.Tile / Cell);
    readonly int[] cellStart = new int[GW * GH + 1], cellItems = new int[MaxMobs], cellOf = new int[MaxMobs];

    void RebuildGrid()
    {
        Array.Clear(cellStart);
        for (int i = 0; i < MobHi; i++)
        {
            if (!MAlive[i]) { cellOf[i] = -1; continue; }
            int cx = Math.Clamp((int)(MX[i] / Cell), 0, GW - 1), cy = Math.Clamp((int)(MY[i] / Cell), 0, GH - 1);
            cellOf[i] = cy * GW + cx; cellStart[cellOf[i] + 1]++;
        }
        for (int c = 0; c < GW * GH; c++) cellStart[c + 1] += cellStart[c];
        Array.Copy(cellStart, cursor, GW * GH);
        for (int i = 0; i < MobHi; i++)
        {
            int c = cellOf[i]; if (c < 0) continue;
            cellItems[cursor[c]++] = i;
        }
    }
    readonly int[] cursor = new int[GW * GH];

    /// <summary>Visits monsters whose cell overlaps the circle. Callback-free: fills a scratch list.</summary>
    public int Query(float x, float y, float r, int[] outIdx)
    {
        int n = 0;
        int x0 = Math.Max(0, (int)((x - r) / Cell)), x1 = Math.Min(GW - 1, (int)((x + r) / Cell));
        int y0 = Math.Max(0, (int)((y - r) / Cell)), y1 = Math.Min(GH - 1, (int)((y + r) / Cell));
        for (int cy = y0; cy <= y1; cy++)
            for (int cx = x0; cx <= x1; cx++)
            {
                int c = cy * GW + cx;
                for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                {
                    int i = cellItems[k];
                    if (!MAlive[i]) continue;
                    if (n < outIdx.Length) outIdx[n++] = i;
                }
            }
        return n;
    }
    readonly int[] q1 = new int[MaxMobs], q2 = new int[MaxMobs], q3 = new int[MaxMobs];
}
