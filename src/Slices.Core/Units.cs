namespace Slices.Core;

/// <summary>Unit archetypes shared by all slices.</summary>
public static class UT
{
    public const byte Zombie = 0, Runner = 1, Brute = 2, Infantry = 3, Archer = 4, Cavalry = 5,
        Giant = 6, Warlord = 7, Warchief = 8, Spearman = 9, Captain = 10;
}

public sealed class UnitDef
{
    public required string Name;
    public float Hp, Spd, Dmg, Rng, Cd, R, Mass, Knock, Aggro, Aoe;
    public bool Ranged, Charge, AntiCavalry;
}

public static class Defs
{
    public static readonly UnitDef[] T =
    {
        new() { Name = "Zombie",   Hp = 28,   Spd = 34,  Dmg = 7,  Rng = 3,   Cd = 1.0f, R = 5,   Mass = 1,   Knock = 40,  Aggro = 70 },
        new() { Name = "Runner",   Hp = 14,   Spd = 80,  Dmg = 4,  Rng = 3,   Cd = 0.7f, R = 4.2f, Mass = 0.7f, Knock = 30, Aggro = 90 },
        new() { Name = "Brute",    Hp = 320,  Spd = 26,  Dmg = 30, Rng = 6,   Cd = 1.6f, R = 11,  Mass = 6,   Knock = 240, Aggro = 70, Aoe = 24 },
        new() { Name = "Infantry", Hp = 70,   Spd = 52,  Dmg = 13, Rng = 4,   Cd = 0.8f, R = 5.5f, Mass = 1.2f, Knock = 70, Aggro = 80 },
        new() { Name = "Archers",  Hp = 36,   Spd = 50,  Dmg = 10, Rng = 210, Cd = 1.5f, R = 5,   Mass = 1,   Knock = 35,  Aggro = 220, Ranged = true },
        new() { Name = "Cavalry",  Hp = 120,  Spd = 118, Dmg = 16, Rng = 4,   Cd = 0.9f, R = 7,   Mass = 3,   Knock = 110, Aggro = 70, Charge = true },
        new() { Name = "Giant",    Hp = 900,  Spd = 28,  Dmg = 42, Rng = 8,   Cd = 1.8f, R = 15,  Mass = 12,  Knock = 330, Aggro = 110, Aoe = 36 },
        new() { Name = "Warlord",  Hp = 900,  Spd = 138, Dmg = 55, Rng = 0,   Cd = 0.42f, R = 9,  Mass = 10,  Knock = 340, Aggro = 0 },
        new() { Name = "Warchief", Hp = 2600, Spd = 40,  Dmg = 60, Rng = 8,   Cd = 1.6f, R = 17,  Mass = 20,  Knock = 380, Aggro = 150, Aoe = 42 },
        new() { Name = "Spearmen", Hp = 85,   Spd = 46,  Dmg = 11, Rng = 9,   Cd = 0.9f, R = 5.5f, Mass = 1.6f, Knock = 90, Aggro = 70, AntiCavalry = true },
        new() { Name = "Captain",  Hp = 700,  Spd = 46,  Dmg = 34, Rng = 6,   Cd = 1.4f, R = 11,  Mass = 8,   Knock = 300, Aggro = 140, Aoe = 28 },
    };
}

public sealed class Building
{
    public required string Kind;
    public float X, Y, W, H, Hp, MaxHp, Flash, Sq, SqV, Cd;
    public int Team, Tx, Ty, Tw, Th;
    public bool Alive = true;
    public float Cx => X + W / 2;
    public float Cy => Y + H / 2;
}

public enum FxKind : byte { Hit, Heavy, Death, BldHit, BldDead, ArrowStuck, Slam, Bow, Swing, Ring, Placed, Pickup, Shock, Ready, Denied }

/// <summary>Feedback event emitted by the simulation; the client turns these into particles, decals and sound.</summary>
public struct FxEvent
{
    public FxKind Kind;
    public float X, Y, Nx, Ny, A, B;
    public byte Team, Type;
    public int Index;
}

public struct InputState
{
    public float Wx, Wy, Sx, Sy;
    public bool L, R;
    public bool W, A, S, D;
}
