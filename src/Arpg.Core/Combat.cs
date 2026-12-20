namespace Arpg.Core;

public sealed partial class World
{
    // ======================================================================================
    // Casting
    // ======================================================================================

    /// <summary>Releases a spell. meta = index of the meta gem that triggered it (-1 = cast by the mage, -2 = ultimate).</summary>
    public void Execute(int slot, float tx, float ty, int mob, sbyte meta)
    {
        ref var s = ref Build.S[slot];
        var gem = Build.Slots[slot];
        float sx = X, sy = Y;
        if (meta >= 0) { sx = tx; sy = ty; }
        float aim = MathF.Atan2(ty - Y, tx - X);
        switch (gem.Id)
        {
            case SkillId.Spark:
            {
                // triggered sparks burst from the target in a ring, cast sparks fan out from the staff
                int n = s.Projectiles;
                for (int k = 0; k < n; k++)
                {
                    float a = meta >= 0 ? k * MathF.Tau / n : aim + (n == 1 ? 0 : (k / (float)(n - 1) - 0.5f) * 1.1f) + Rng.R(-0.08f, 0.08f);
                    SpawnBolt(slot, meta >= 0 ? sx : X + MathF.Cos(aim) * 16, meta >= 0 ? sy : Y + MathF.Sin(aim) * 16, a, s.Speed * Rng.R(0.85f, 1.1f), s.Life, s.Chains, s.Forks, meta, meta >= 0 ? mob : -1);
                }
                break;
            }
            case SkillId.Fireball:
            {
                int n = s.Projectiles;
                for (int k = 0; k < n; k++)
                {
                    float a = meta >= 0 ? k * MathF.Tau / n + aim : aim + (n == 1 ? 0 : (k / (float)(n - 1) - 0.5f) * 0.5f);
                    SpawnBolt(slot, meta >= 0 ? sx : X + MathF.Cos(aim) * 16, meta >= 0 ? sy : Y + MathF.Sin(aim) * 16, a, s.Speed, s.Life, s.Chains, s.Forks, meta, meta >= 0 ? mob : -1);
                }
                break;
            }
            case SkillId.FrostBomb:
                if (BombN < Bombs.Length) Bombs[BombN++] = new Bomb { X = tx, Y = ty, T = 0, Life = s.Life, Radius = s.Area, Slot = slot, Meta = meta };
                break;
            case SkillId.Comet:
                if (CometN < Comets.Length) Comets[CometN++] = new CometStrike { X = tx, Y = ty, T = 0, Delay = s.Life, Radius = s.Area, Slot = slot, Meta = meta, Ult = meta == -2 };
                break;
        }
        Emit(meta >= 0 ? Ev.Trigger : Ev.Cast, meta >= 0 ? tx : X, meta >= 0 ? ty : Y, aim, slot, s.Elem, (byte)(meta >= 0 ? meta : 255), tx, ty);
    }

    void SpawnBolt(int slot, float x, float y, float a, float speed, float life, int chains, int forks, sbyte meta, int skip)
    {
        if (BN >= MaxBolts) return;
        int k = BN++;
        BX[k] = BPX[k] = x; BY[k] = BPY[k] = y; BVX[k] = MathF.Cos(a) * speed; BVY[k] = MathF.Sin(a) * speed;
        BLife[k] = life; BAge[k] = 0; BSlot[k] = slot; BChains[k] = chains; BForks[k] = forks; BMeta[k] = meta; BHitA[k] = skip; BHitB[k] = -1;
    }

    void RemoveBolt(int k)
    {
        int l = --BN;
        if (k == l) return;
        BX[k] = BX[l]; BY[k] = BY[l]; BPX[k] = BPX[l]; BPY[k] = BPY[l]; BVX[k] = BVX[l]; BVY[k] = BVY[l]; BLife[k] = BLife[l]; BAge[k] = BAge[l];
        BSlot[k] = BSlot[l]; BChains[k] = BChains[l]; BForks[k] = BForks[l]; BMeta[k] = BMeta[l]; BHitA[k] = BHitA[l]; BHitB[k] = BHitB[l];
    }

    // ======================================================================================
    // Bolts (Spark, Fireball)
    // ======================================================================================
    void UpdateBolts()
    {
        for (int k = 0; k < BN; k++)
        {
            var id = Build.Slots[BSlot[k]].Id;
            BAge[k] += Dt; BLife[k] -= Dt;
            if (BLife[k] <= 0)
            {
                if (id == SkillId.Fireball) Explode(k, BX[k], BY[k]);
                RemoveBolt(k--); continue;
            }
            if (id == SkillId.Spark)
            {
                // erratic wander: small random turns every step
                float turn = Rng.R(-1, 1) * 7.5f * Dt;
                float c = MathF.Cos(turn), s = MathF.Sin(turn), vx = BVX[k];
                BVX[k] = vx * c - BVY[k] * s; BVY[k] = vx * s + BVY[k] * c;
            }
            float nx = BX[k] + BVX[k] * Dt, ny = BY[k] + BVY[k] * Dt;
            if (Map.SolidAt(nx, ny))
            {
                if (id == SkillId.Fireball) { Explode(k, BX[k], BY[k]); RemoveBolt(k--); continue; }
                // bounce: flip the axis that hit the wall
                bool hx = Map.SolidAt(nx, BY[k]), hy = Map.SolidAt(BX[k], ny);
                if (hx || !hy) BVX[k] = -BVX[k];
                if (hy || !hx) BVY[k] = -BVY[k];
                continue;
            }
            BX[k] = nx; BY[k] = ny;

            int n = Query(nx, ny, 48, q1), hit = -1;
            for (int j = 0; j < n; j++)
            {
                int i = q1[j];
                if (i == BHitA[k] || i == BHitB[k]) continue;
                float rr = MR[i] + 6;
                if (M.Dist2(nx, ny, MX[i], MY[i]) < rr * rr) { hit = i; break; }
            }
            if (hit < 0) continue;

            if (id == SkillId.Fireball) Explode(k, nx, ny);
            else HitMob(hit, BSlot[k], BMeta[k], 1, nx - BVX[k] * 0.05f, ny - BVY[k] * 0.05f, 60, false);
            BHitB[k] = BHitA[k]; BHitA[k] = hit;

            if (BChains[k] > 0)
            {
                int next = NearestMob(MX[hit], MY[hit], 280, hit, BHitB[k], true);
                if (next >= 0)
                {
                    BChains[k]--;
                    float sp = MathF.Sqrt(BVX[k] * BVX[k] + BVY[k] * BVY[k]);
                    float a = MathF.Atan2(MY[next] - MY[hit], MX[next] - MX[hit]);
                    BVX[k] = MathF.Cos(a) * sp; BVY[k] = MathF.Sin(a) * sp; BLife[k] = MathF.Max(BLife[k], 0.7f);
                    BX[k] = MX[hit]; BY[k] = MY[hit];
                    Emit(Ev.Chain, MX[hit], MY[hit], 0, BSlot[k], Build.S[BSlot[k]].Elem, 0, MX[next], MY[next]);
                    continue;
                }
            }
            if (BForks[k] > 0)
            {
                float sp = MathF.Sqrt(BVX[k] * BVX[k] + BVY[k] * BVY[k]), a = MathF.Atan2(BVY[k], BVX[k]);
                for (int f = -1; f <= 1; f += 2)
                {
                    SpawnBolt(BSlot[k], MX[hit], MY[hit], a + f * 0.5f, sp, MathF.Max(0.6f, BLife[k]), BChains[k], 0, BMeta[k], hit);
                }
                Emit(Ev.Fork, MX[hit], MY[hit], a, BSlot[k], Build.S[BSlot[k]].Elem);
            }
            RemoveBolt(k--);
        }
    }

    void Explode(int k, float x, float y)
    {
        int slot = BSlot[k];
        ref var s = ref Build.S[slot];
        Emit(Ev.Explosion, x, y, s.Area, slot, s.Elem);
        Area(x, y, s.Area, slot, BMeta[k], 1, 1);
    }

    /// <summary>Damages every monster in a circle. freezeMul scales freeze buildup (Frost Bomb builds faster).</summary>
    void Area(float x, float y, float r, int slot, sbyte meta, float dmgMul, float freezeMul)
    {
        int n = Query(x, y, r + 50, q2);
        // copy: a kill inside HitMob can run another query (Shatterburst)
        Span<int> local = stackalloc int[Math.Min(n, 128)];
        for (int j = 0; j < local.Length; j++) local[j] = q2[j];
        foreach (int i in local)
        {
            float rr = r + MR[i];
            if (M.Dist2(x, y, MX[i], MY[i]) > rr * rr) continue;
            HitMob(i, slot, meta, dmgMul, x, y, 140, false, freezeMul);
        }
    }

    public int NearestMob(float x, float y, float maxD, int skipA = -1, int skipB = -1, bool needSight = false)
    {
        int n = Query(x, y, maxD, q3), best = -1; float bd = maxD * maxD;
        for (int j = 0; j < n; j++)
        {
            int i = q3[j];
            if (i == skipA || i == skipB) continue;
            float d = M.Dist2(x, y, MX[i], MY[i]);
            if (d < bd && (!needSight || Map.Sight(x, y, MX[i], MY[i]))) { bd = d; best = i; }
        }
        return best;
    }

    // ======================================================================================
    // Damage, ailments, death
    // ======================================================================================
    void HitMob(int i, int slot, sbyte meta, float dmgMul, float srcX, float srcY, float knock, bool flat, float freezeMul = 1, float flatDmg = 0, Elem flatElem = Elem.Fire)
    {
        if (!MAlive[i]) return;
        ref var s = ref Build.S[slot];
        Elem e = flat ? flatElem : s.Elem;
        float dmg = flat ? flatDmg : Rng.R(s.DmgMin, s.DmgMax) * s.More * dmgMul;
        if (meta >= 0) dmg *= 0.8f; // triggered spells deal 20% less damage, as in POE2
        if (meta == -2) dmg *= 1.5f; // ultimate comets
        bool crit = !flat && Rng.Chance(s.Crit);
        if (crit) dmg *= 2.2f;
        if (MShock[i] > 0) dmg *= 1.2f;
        if (MAffix[i] == Affix.Armoured) dmg *= 0.75f;

        MHp[i] -= dmg;
        MFlash[i] = crit ? 0.1f : 0.06f;
        float ang = MathF.Atan2(MY[i] - srcY, MX[i] - srcX);
        MSq[i] = crit ? 0.42f : 0.26f; MSqA[i] = ang;
        float kb = knock * (crit ? 1.6f : 1) / (MR[i] / 13f) / (MRar[i] == Rarity.Boss ? 4 : 1);
        if (MFreeze[i] <= 0) { MVX[i] += MathF.Cos(ang) * kb; MVY[i] += MathF.Sin(ang) * kb; }
        if (crit || dmg > MMaxHp[i] * 0.3f) MHitStop[i] = MathF.Max(MHitStop[i], crit ? 0.07f : 0.045f);
        AggroPack(i);
        Emit(crit ? Ev.Crit : Ev.Hit, MX[i], MY[i], dmg, i, e, (byte)MRar[i]);

        // ailments (chance and buildup scale with the hit relative to the monster's life)
        float thr = MMaxHp[i];
        switch (e)
        {
            case Elem.Lightning:
                if (Rng.Chance(M.Clamp01(dmg / (thr * 0.25f))))
                {
                    if (MShock[i] <= 0) Emit(Ev.Shock, MX[i], MY[i], 0, i);
                    MShock[i] = 4;
                }
                break;
            case Elem.Cold:
                MChill[i] = 2;
                if (MFreezeImmune[i] <= 0 && MFreeze[i] <= 0)
                {
                    MFreezeBuild[i] += dmg * freezeMul / (thr * (MRar[i] == Rarity.Boss ? 1.6f : 0.55f));
                    if (MFreezeBuild[i] >= 1)
                    {
                        MFreezeBuild[i] = 0; MFreeze[i] = MRar[i] == Rarity.Boss ? 1.2f : 2.6f; MFreezeImmune[i] = MFreeze[i] + 3;
                        MAtkT[i] = -1; MVX[i] = MVY[i] = 0;
                        Emit(Ev.Freeze, MX[i], MY[i], MR[i], i);
                        ChargeMeta(MetaId.CastOnFreeze, i, meta);
                    }
                }
                break;
            case Elem.Fire:
                if (!flat)
                {
                    float dps = dmg * 0.3f;
                    if (MIgniteT[i] <= 0) Emit(Ev.Ignite, MX[i], MY[i], 0, i);
                    if (dps >= MIgniteDps[i] || MIgniteT[i] <= 0) MIgniteDps[i] = dps;
                    MIgniteT[i] = 4;
                }
                break;
        }
        if (crit) ChargeMeta(MetaId.CastOnCritical, i, meta);

        if (MHp[i] <= 0) Kill(i, s.Shatterburst && !flat, slot);
    }

    void ChargeMeta(MetaId id, int mob, sbyte sourceMeta)
    {
        if (sourceMeta == -2) return; // the ultimate never feeds triggers
        for (int m = 0; m < Build.Metas.Length; m++)
        {
            var g = Build.Metas[m];
            if (g.Id != id || !g.On || g.Spell is not { } spell) continue;
            if (sourceMeta == m) continue; // a trigger can't feed itself (no infinite loops)
            g.Energy += Gems.MetaEnergy(id, MRar[mob]);
            if (g.Energy >= g.Max)
            {
                g.Energy = 0;
                int slot = Build.SlotOfSkill(spell);
                if (slot >= 0) Execute(slot, MX[mob], MY[mob], mob, (sbyte)m);
            }
        }
    }

    void AggroPack(int i)
    {
        if (MAggro[i]) return;
        int p = MPack[i];
        for (int k = 0; k < MobHi; k++) if (MAlive[k] && MPack[k] == p) MAggro[k] = true;
    }

    void Kill(int i, bool burst, int slot)
    {
        if (!MAlive[i]) return;
        MAlive[i] = false; MobsAlive--; Kills++;
        bool frozen = MFreeze[i] > 0;
        Emit(frozen ? Ev.Shatter : Ev.Kill, MX[i], MY[i], MSqA[i], i, Elem.Physical, MKind[i], MR[i], (float)MRar[i]);
        float charge = MRar[i] switch { Rarity.Normal => 0.025f, Rarity.Magic => 0.06f, Rarity.Rare => 0.25f, _ => 0.5f };
        bool wasReady = Ult >= 1;
        Ult = MathF.Min(1, Ult + charge);
        if (!wasReady && Ult >= 1) Emit(Ev.UltReady, X, Y);
        FlaskCharges = MathF.Min(3, FlaskCharges + (MRar[i] >= Rarity.Rare ? 1 : 0.12f));
        DropLoot(i);
        if (burst || frozen)
        {
            // Shatterburst, and shattering frozen enemies, both blast nearby monsters
            float bd = MMaxHp[i] * (burst ? 0.15f : 0.08f);
            float br = 70 + MR[i] * 1.5f;
            Emit(Ev.Explosion, MX[i], MY[i], br, slot, frozen ? Elem.Cold : Elem.Fire, 1);
            int n = Query(MX[i], MY[i], br + 40, q2);
            // copy, because HitMob may recurse into Kill -> Query
            Span<int> local = stackalloc int[Math.Min(n, 64)];
            for (int j = 0; j < local.Length; j++) local[j] = q2[j];
            foreach (int k in local)
            {
                if (k == i || !MAlive[k]) continue;
                float rr = br + MR[k];
                if (M.Dist2(MX[i], MY[i], MX[k], MY[k]) > rr * rr) continue;
                HitMob(k, slot, -3, 1, MX[i], MY[i], 120, true, 1, bd, frozen ? Elem.Cold : Elem.Fire);
            }
        }
    }

    void DropLoot(int i)
    {
        var r = MRar[i];
        int rolls = r switch { Rarity.Normal => 1, Rarity.Magic => 1, Rarity.Rare => 3, _ => 7 };
        float itemChance = r switch { Rarity.Normal => 0.07f, Rarity.Magic => 0.18f, Rarity.Rare => 0.7f, _ => 1f };
        for (int k = 0; k < rolls; k++)
        {
            if (Rng.Chance(0.35f + (r >= Rarity.Rare ? 0.5f : 0))) AddLoot(MX[i], MY[i], LootKind.Gold, Rarity.Normal, 0, (int)(Rng.R(3, 9) * (1 + Map.Tier * 0.4f) * (r >= Rarity.Rare ? 4 : 1)));
            if (Rng.Chance(itemChance))
            {
                float u = Rng.F();
                Rarity ir = u < (r == Rarity.Boss ? 0.25f : 0.03f) ? Rarity.Boss : u < 0.18f ? Rarity.Rare : u < 0.55f ? Rarity.Magic : Rarity.Normal;
                AddLoot(MX[i], MY[i], LootKind.Gear, ir, 0, 1);
            }
        }
        // gems are the progression in this prototype: new supports, skill levels, extra sockets
        float gemChance = r switch { Rarity.Normal => 0.012f, Rarity.Magic => 0.04f, Rarity.Rare => 0.35f, _ => 1f };
        if (Rng.Chance(gemChance))
        {
            int unowned = 0;
            for (int s = 0; s < (int)SupportId.Count; s++) if (!Build.Owned[s]) unowned++;
            if (unowned > 0 && Rng.Chance(0.6f))
            {
                int pick = Rng.I(0, unowned);
                for (int s = 0; s < (int)SupportId.Count; s++) if (!Build.Owned[s] && pick-- == 0) { AddLoot(MX[i], MY[i], LootKind.Support, Rarity.Rare, (SupportId)s, 1); break; }
            }
            else AddLoot(MX[i], MY[i], Rng.Chance(0.75f) ? LootKind.SkillGem : LootKind.Jeweller, Rarity.Magic, 0, 1);
        }
        if (r == Rarity.Boss) AddLoot(MX[i], MY[i], LootKind.SkillGem, Rarity.Magic, 0, 1);
    }

    void AddLoot(float x, float y, byte kind, Rarity rar, SupportId sup, int amount)
    {
        int k = -1;
        for (int j = 0; j < Loots.Length; j++) if (!Loots[j].Alive) { k = j; break; }
        if (k < 0) return;
        float a = Rng.R(0, MathF.Tau), d = Rng.R(10, 46);
        float lx = x + MathF.Cos(a) * d, ly = y + MathF.Sin(a) * d;
        if (!Map.Free(lx, ly, 15)) { lx = x; ly = y; }
        Loots[k] = new Loot { X = lx, Y = ly, Z = 0, VZ = Rng.R(150, 230), Kind = kind, Rar = rar, Sup = sup, Amount = amount, Alive = true };
        if (k >= LootHi) LootHi = k + 1;
        Emit(Ev.LootDrop, lx, ly, 0, k, Elem.Physical, (byte)rar, kind);
    }

    // ======================================================================================
    // Ground spells
    // ======================================================================================
    void UpdateBombs()
    {
        for (int b = 0; b < BombN; b++)
        {
            ref var o = ref Bombs[b];
            o.T += Dt;
            // pulses chill while it charges
            if ((int)(o.T / 0.25f) != (int)((o.T - Dt) / 0.25f))
            {
                int n = Query(o.X, o.Y, o.Radius + 40, q2);
                for (int j = 0; j < n; j++) { int i = q2[j]; if (M.Dist(o.X, o.Y, MX[i], MY[i]) < o.Radius + MR[i]) { MChill[i] = MathF.Max(MChill[i], 0.6f); AggroPack(i); } }
            }
            if (o.T >= o.Life)
            {
                Emit(Ev.FrostBombBlast, o.X, o.Y, o.Radius, o.Slot, Elem.Cold);
                Area(o.X, o.Y, o.Radius, o.Slot, o.Meta, 1, 2.2f);
                Bombs[b--] = Bombs[--BombN];
            }
        }
    }

    void UpdateComets()
    {
        for (int c = 0; c < CometN; c++)
        {
            ref var o = ref Comets[c];
            o.T += Dt;
            if (o.T >= o.Delay)
            {
                Emit(Ev.CometImpact, o.X, o.Y, o.Radius, o.Slot, Elem.Cold, (byte)(o.Ult ? 1 : 0));
                Area(o.X, o.Y, o.Radius, o.Slot, o.Meta, 1, 1);
                Comets[c--] = Comets[--CometN];
            }
        }
    }

    public bool UseUltimate()
    {
        if (Ult < 1 || Dead || Cleared) return false;
        int slot = Build.SlotOfSkill(SkillId.Comet);
        if (slot < 0) return false;
        Ult = 0;
        Emit(Ev.Ultimate, X, Y);
        // a rain of comets on the nearest enemies, staggered so every impact reads on its own
        int n = Query(X, Y, 520, q3);
        for (int k = 0; k < 8; k++)
        {
            float tx, ty;
            if (n > 0) { int i = q3[Rng.I(0, n)]; tx = MX[i] + Rng.R(-30, 30); ty = MY[i] + Rng.R(-30, 30); }
            else { float a = Rng.R(0, MathF.Tau), d = Rng.R(80, 260); tx = X + MathF.Cos(a) * d; ty = Y + MathF.Sin(a) * d; }
            if (CometN < Comets.Length)
                Comets[CometN++] = new CometStrike { X = tx, Y = ty, T = -k * 0.16f, Delay = 0.55f, Radius = Build.S[slot].Area * 0.9f, Slot = slot, Meta = -2, Ult = true };
        }
        return true;
    }

    // ======================================================================================
    // Enemy attacks
    // ======================================================================================
    void UpdateShots()
    {
        for (int k = 0; k < SN; k++)
        {
            SLife[k] -= Dt;
            float nx = SX[k] + SVX[k] * Dt, ny = SY[k] + SVY[k] * Dt;
            bool dead = SLife[k] <= 0 || Map.SolidAt(nx, ny);
            if (!dead && !Dead && M.Dist2(nx, ny, X, Y) < (MageR + 7) * (MageR + 7)) { HurtMage(SDmg[k], nx, ny); dead = true; }
            if (dead)
            {
                int l = --SN;
                SX[k] = SX[l]; SY[k] = SY[l]; SPX[k] = SPX[l]; SPY[k] = SPY[l]; SVX[k] = SVX[l]; SVY[k] = SVY[l]; SLife[k] = SLife[l]; SDmg[k] = SDmg[l];
                k--; continue;
            }
            SX[k] = nx; SY[k] = ny;
        }
    }

    void Shoot(float x, float y, float a, float dmg, float speed = 300)
    {
        if (SN >= MaxShots) return;
        int k = SN++;
        SX[k] = SPX[k] = x; SY[k] = SPY[k] = y; SVX[k] = MathF.Cos(a) * speed; SVY[k] = MathF.Sin(a) * speed; SLife[k] = 2.6f; SDmg[k] = dmg;
    }

    void UpdateSlams()
    {
        for (int s = 0; s < SlamN; s++)
        {
            ref var o = ref Slams[s];
            int m = o.Mob;
            if (m >= 0 && (!MAlive[m] || MFreeze[m] > 0)) { Slams[s--] = Slams[--SlamN]; continue; } // interrupted
            o.T += Dt;
            if (o.T >= o.Dur)
            {
                Emit(Ev.Slam, o.X, o.Y, o.R);
                if (!Dead && M.Dist(o.X, o.Y, X, Y) < o.R + MageR) HurtMage(o.Dmg, o.X, o.Y);
                Slams[s--] = Slams[--SlamN];
            }
        }
    }

    void HurtMage(float dmg, float sx, float sy)
    {
        if (Dead) return;
        Hp -= dmg; HitFlash = 0.12f;
        Sq = 0.3f; SqA = MathF.Atan2(Y - sy, X - sx);
        Emit(Ev.PlayerHit, X, Y, dmg);
        if (Hp <= 0) { Hp = 0; Dead = true; CastT = -1; Emit(Ev.Death, X, Y); }
    }

    // ======================================================================================
    // Loot
    // ======================================================================================
    void UpdateLoot()
    {
        for (int k = 0; k < LootHi; k++)
        {
            ref var l = ref Loots[k];
            if (!l.Alive) continue;
            l.Age += Dt;
            if (l.Z > 0 || l.VZ > 0) { l.VZ -= 900 * Dt; l.Z = MathF.Max(0, l.Z + l.VZ * Dt); if (l.Z <= 0 && l.VZ < 0) l.VZ = l.VZ < -120 ? -l.VZ * 0.3f : 0; }
            if (Dead || l.Age < 0.5f) continue;
            float d = M.Dist(l.X, l.Y, X, Y);
            float reach = l.Kind == LootKind.Gold ? 90 : 56;
            if (d < reach && d > 1) { l.X += (X - l.X) / d * 420 * Dt; l.Y += (Y - l.Y) / d * 420 * Dt; }
            if (d < 22) Pickup(k);
        }
    }

    void Pickup(int k)
    {
        ref var l = ref Loots[k];
        l.Alive = false; lootChaseT = 0;
        switch (l.Kind)
        {
            case LootKind.Gold: Gold += l.Amount; break;
            case LootKind.Gear: ItemsFound++; ItemsByRarity[(int)l.Rar]++; break;
            case LootKind.Support: Build.Owned[(int)l.Sup] = true; break;
            case LootKind.SkillGem:
            {
                int s = Rng.I(0, Build.Slots.Length);
                Build.Slots[s].Level = Math.Min(20, Build.Slots[s].Level + 1); l.Amount = s; Build.Recalc();
                break;
            }
            case LootKind.Jeweller:
            {
                int s = -1;
                for (int t = 0; t < Build.Slots.Length; t++) if (Build.Slots[t].OpenSockets < 3) { s = t; break; }
                if (s >= 0) { Build.Slots[s].OpenSockets++; l.Amount = s; } else { Gold += 50; l.Amount = -1; }
                break;
            }
        }
        Emit(Ev.LootPickup, l.X, l.Y, l.Amount, k, Elem.Physical, (byte)l.Rar, l.Kind, (float)l.Sup);
    }
}
