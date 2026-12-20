namespace Arpg.Core;

public enum SkillId : byte { Spark, FrostBomb, Fireball, Comet }
public enum SupportId : byte { MultipleProjectiles, Chain, Fork, RapidCasting, MagnifiedArea, PinpointCritical, Shatterburst, Count }
public enum MetaId : byte { CastOnCritical, CastOnFreeze }

/// <summary>When the mage may use a skill on its own. The player sets this per skill; it is the main way to steer the character.</summary>
public enum Rule : byte { Always, Packs, RaresAndBosses, TriggerOnly }

public sealed class SkillDef
{
    public SkillId Id; public string Name = "", Blurb = ""; public Elem Elem;
    public float DmgMin, DmgMax, Cast, Mana, Cooldown, Crit, Range, Area, Speed, Life; public int Projectiles;
    public bool Projectile, AreaSkill;
}

public sealed class SupportDef
{
    public SupportId Id; public string Name = "", Text = "";
    public bool ProjectileOnly, AreaOnly;
}

public static class Gems
{
    public static readonly SkillDef[] Skills =
    {
        new() { Id = SkillId.Spark, Name = "Spark", Elem = Elem.Lightning, Blurb = "Erratic sparks that bounce off walls. Often shocks.",
                DmgMin = 5, DmgMax = 30, Cast = 0.42f, Mana = 6, Crit = 0.09f, Range = 420, Speed = 560, Life = 1.25f, Projectiles = 5, Projectile = true },
        new() { Id = SkillId.FrostBomb, Name = "Frost Bomb", Elem = Elem.Cold, Blurb = "A crystal that pulses chill, then bursts. Builds freeze fast.",
                DmgMin = 34, DmgMax = 52, Cast = 0.5f, Mana = 12, Cooldown = 3.2f, Crit = 0.07f, Range = 380, Area = 115, Life = 1.1f, AreaSkill = true },
        new() { Id = SkillId.Fireball, Name = "Fireball", Elem = Elem.Fire, Blurb = "A heavy bolt that explodes on impact. Ignites.",
                DmgMin = 26, DmgMax = 40, Cast = 0.6f, Mana = 10, Crit = 0.07f, Range = 460, Area = 72, Speed = 640, Life = 1.1f, Projectiles = 1, Projectile = true, AreaSkill = true },
        new() { Id = SkillId.Comet, Name = "Comet", Elem = Elem.Cold, Blurb = "Calls down a comet after a short delay. Huge cold hit.",
                DmgMin = 110, DmgMax = 165, Cast = 1.0f, Mana = 24, Cooldown = 1.5f, Crit = 0.12f, Range = 440, Area = 130, Life = 0.65f, AreaSkill = true },
    };

    public static readonly SupportDef[] Supports =
    {
        new() { Id = SupportId.MultipleProjectiles, Name = "Multiple Projectiles", Text = "+2 projectiles, 20% less damage.", ProjectileOnly = true },
        new() { Id = SupportId.Chain, Name = "Chain", Text = "Projectiles chain to 2 more enemies.", ProjectileOnly = true },
        new() { Id = SupportId.Fork, Name = "Fork", Text = "Projectiles split in two on their first hit.", ProjectileOnly = true },
        new() { Id = SupportId.RapidCasting, Name = "Rapid Casting", Text = "35% faster casting, 10% more mana cost." },
        new() { Id = SupportId.MagnifiedArea, Name = "Magnified Area", Text = "45% larger area of effect.", AreaOnly = true },
        new() { Id = SupportId.PinpointCritical, Name = "Pinpoint Critical", Text = "Double critical hit chance." },
        new() { Id = SupportId.Shatterburst, Name = "Shatterburst", Text = "Enemies it kills explode for 15% of their life." },
    };

    public static SkillDef Skill(SkillId id) => Skills[(int)id];
    public static SupportDef Support(SupportId id) => Supports[(int)id];

    public static bool Fits(SupportId s, SkillId k)
    {
        var sd = Support(s); var kd = Skill(k);
        if (sd.ProjectileOnly && !kd.Projectile) return false;
        if (sd.AreaOnly && !kd.AreaSkill) return false;
        return true;
    }

    public static string RuleText(Rule r) => r switch
    {
        Rule.Always => "Always",
        Rule.Packs => "3+ enemies near",
        Rule.RaresAndBosses => "Rares & bosses",
        _ => "Trigger only",
    };

    public static string MetaName(MetaId m) => m == MetaId.CastOnCritical ? "Cast on Critical" : "Cast on Freeze";
    public static int MetaSpirit(MetaId m) => m == MetaId.CastOnCritical ? 60 : 40;
    public static string MetaText(MetaId m) => m == MetaId.CastOnCritical
        ? "Your critical hits charge it. Stronger enemies charge more. When full, casts the socketed spell at the enemy you crit."
        : "Freezing an enemy charges it. When full, casts the socketed spell at the frozen enemy.";

    /// <summary>Energy granted per event by enemy power. Shown to the player as plain numbers, not a formula.</summary>
    public static float MetaEnergy(MetaId m, Rarity r) => m == MetaId.CastOnCritical
        ? r switch { Rarity.Normal => 6, Rarity.Magic => 12, Rarity.Rare => 30, _ => 45 }
        : r switch { Rarity.Normal => 30, Rarity.Magic => 45, Rarity.Rare => 100, _ => 100 };

    /// <summary>Maximum energy: 10 per 0.1 s of the socketed spell's base cast time (as in POE2).</summary>
    public static float MetaMax(SkillId s) => Skill(s).Cast * 100;
}

public sealed class SkillGem
{
    public SkillId Id; public int Level = 1; public Rule Rule;
    public readonly SupportId?[] Sockets = new SupportId?[3];
    public int OpenSockets = 2;
    public float Cd;
    public SkillGem(SkillId id, Rule rule = Rule.Always) { Id = id; Rule = rule; }
}

public sealed class MetaGem
{
    public MetaId Id; public SkillId? Spell; public float Energy; public bool On = true;
    public MetaGem(MetaId id, SkillId? spell) { Id = id; Spell = spell; }
    public float Max => Spell is { } s ? Gems.MetaMax(s) : 100;
}

/// <summary>Final numbers of a skill after level and supports. Computed when the build changes, never per hit.</summary>
public struct Stats
{
    public float DmgMin, DmgMax, Cast, Mana, Cooldown, Crit, Area, Speed, Life, More;
    public int Projectiles, Chains, Forks; public bool Shatterburst; public Elem Elem;
}

public sealed class Build
{
    public readonly SkillGem[] Slots =
    {
        new(SkillId.Spark), new(SkillId.FrostBomb, Rule.Packs), new(SkillId.Fireball, Rule.RaresAndBosses), new(SkillId.Comet, Rule.TriggerOnly),
    };
    public readonly MetaGem[] Metas = { new(MetaId.CastOnCritical, SkillId.Comet), new(MetaId.CastOnFreeze, SkillId.Fireball) };
    public readonly bool[] Owned = new bool[(int)SupportId.Count];
    public int Spirit = 100;
    public bool RetreatLowLife = true;
    public readonly Stats[] S = new Stats[4];
    public int Version;

    public Build()
    {
        Owned[(int)SupportId.MultipleProjectiles] = true;
        Owned[(int)SupportId.RapidCasting] = true;
        Slots[0].Sockets[0] = SupportId.MultipleProjectiles;
        Recalc();
    }

    public int SpiritUsed() { int u = 0; foreach (var m in Metas) if (m.On) u += Gems.MetaSpirit(m.Id); return u; }

    /// <summary>Where a support currently sits (one copy per build), or -1.</summary>
    public int SlotOf(SupportId s)
    {
        for (int i = 0; i < Slots.Length; i++) foreach (var x in Slots[i].Sockets) if (x == s) return i;
        return -1;
    }

    public int SlotOfSkill(SkillId id) { for (int i = 0; i < Slots.Length; i++) if (Slots[i].Id == id) return i; return -1; }

    public void Recalc()
    {
        for (int i = 0; i < Slots.Length; i++) S[i] = Compute(Slots[i]);
        Version++;
    }

    public static Stats Compute(SkillGem g)
    {
        var d = Gems.Skill(g.Id);
        float lv = 1 + 0.12f * (g.Level - 1);
        var s = new Stats
        {
            DmgMin = d.DmgMin * lv, DmgMax = d.DmgMax * lv, Cast = d.Cast, Mana = d.Mana * (1 + 0.05f * (g.Level - 1)), Cooldown = d.Cooldown,
            Crit = d.Crit, Area = d.Area, Speed = d.Speed, Life = d.Life, More = 1, Projectiles = d.Projectiles, Elem = d.Elem,
        };
        foreach (var o in g.Sockets)
        {
            if (o is not { } sp || !Gems.Fits(sp, g.Id)) continue;
            switch (sp)
            {
                case SupportId.MultipleProjectiles: s.Projectiles += 2; s.More *= 0.8f; break;
                case SupportId.Chain: s.Chains += 2; break;
                case SupportId.Fork: s.Forks += 1; break;
                case SupportId.RapidCasting: s.Cast /= 1.35f; s.Mana *= 1.1f; break;
                case SupportId.MagnifiedArea: s.Area *= 1.45f; break;
                case SupportId.PinpointCritical: s.Crit *= 2; break;
                case SupportId.Shatterburst: s.Shatterburst = true; break;
            }
        }
        return s;
    }
}
