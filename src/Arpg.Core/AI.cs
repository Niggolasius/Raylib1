namespace Arpg.Core;

public sealed partial class World
{
    // ======================================================================================
    // The mage plays itself: explore rooms, pick fights, keep distance, dodge, cast by rules.
    // ======================================================================================
    int target = -1; public float lootChaseT;
    float thinkT, dodgeT; float dodgeX, dodgeY;
    public bool InDanger;

    void UpdateMage()
    {
        // regeneration and flask
        Mana = MathF.Min(MaxMana, Mana + 12 * Dt);
        if (FlaskT > 0) { FlaskT -= Dt; Hp = MathF.Min(MaxHp, Hp + MaxHp * 0.22f * Dt); }
        else Hp = MathF.Min(MaxHp, Hp + 2.5f * Dt);
        if (Hp < MaxHp * 0.5f && FlaskT <= 0 && FlaskCharges >= 1) { FlaskCharges -= 1; FlaskT = 2; Emit(Ev.Flask, X, Y); }
        if (HitFlash > 0) HitFlash -= Dt;
        Sq *= MathF.Exp(-14 * Dt);
        foreach (var g in Build.Slots) if (g.Cd > 0) g.Cd -= Dt;

        foreach (var room in Map.Rooms)
            if (!room.Visited && room.Contains(X, Y)) { room.Visited = true; RoomsVisited++; Emit(Ev.RoomEnter, X, Y, 0, room.Index); }

        // ---- danger: standing in a slam telegraph or an incoming shot ----
        InDanger = false; float awayX = 0, awayY = 0;
        for (int s = 0; s < SlamN; s++)
        {
            ref var o = ref Slams[s];
            float d = M.Dist(o.X, o.Y, X, Y);
            if (d < o.R + MageR + 12) { InDanger = true; float l = MathF.Max(1, d); awayX += (X - o.X) / l; awayY += (Y - o.Y) / l; }
        }
        for (int k = 0; k < SN; k++)
        {
            float rx = X - SX[k], ry = Y - SY[k];
            float sp2 = SVX[k] * SVX[k] + SVY[k] * SVY[k];
            float t = (rx * SVX[k] + ry * SVY[k]) / sp2;
            if (t < 0 || t > 0.45f) continue;
            float cx = SX[k] + SVX[k] * t - X, cy = SY[k] + SVY[k] * t - Y;
            if (cx * cx + cy * cy < 26 * 26)
            {
                InDanger = true;
                // sidestep perpendicular to the shot
                float l = MathF.Sqrt(sp2), px = -SVY[k] / l, py = SVX[k] / l;
                float side = px * -cx + py * -cy >= 0 ? 1 : -1;
                awayX += px * side; awayY += py * side;
            }
        }
        if (InDanger && dodgeT <= 0) { dodgeT = 0.22f; float l = MathF.Sqrt(awayX * awayX + awayY * awayY); if (l > 0) { dodgeX = awayX / l; dodgeY = awayY / l; } Emit(Ev.Dodge, X, Y); }

        // ---- casting in progress ----
        if (CastT >= 0)
        {
            if (InDanger) { CastT = -1; }
            else
            {
                CastT += Dt;
                if (CastMob >= 0 && MAlive[CastMob]) { CastTx = MX[CastMob]; CastTy = MY[CastMob]; }
                Face = MathF.Atan2(CastTy - Y, CastTx - X);
                if (CastT >= CastDur)
                {
                    CastT = -1;
                    var g = Build.Slots[CastSlot];
                    g.Cd = Build.S[CastSlot].Cooldown;
                    Execute(CastSlot, CastTx, CastTy, CastMob, -1);
                }
                MoveX = MoveY = 0;
                return;
            }
        }

        // ---- choose a target ----
        thinkT -= Dt;
        if (thinkT <= 0 || (target >= 0 && !MAlive[target]))
        {
            thinkT = 0.15f;
            target = PickTarget();
        }

        bool lowLife = Build.RetreatLowLife && Hp < MaxHp * 0.35f;
        float mvx = 0, mvy = 0, speed = MageSpeed;

        if (dodgeT > 0)
        {
            dodgeT -= Dt; mvx = dodgeX; mvy = dodgeY; speed = MageSpeed * 1.6f; Intent = "Dodging";
        }
        else if (target >= 0)
        {
            float dt = M.Dist(X, Y, MX[target], MY[target]);
            bool sight = Map.Sight(X, Y, MX[target], MY[target]);
            // try to cast
            if (sight && !lowLife && TryCast(target, dt)) { MoveX = MoveY = 0; return; }
            (mvx, mvy) = Steer(target, dt, sight, lowLife);
            Intent = lowLife ? "Retreating" : "Fighting";
        }
        else
        {
            (mvx, mvy) = Explore();
        }

        if (mvx != 0 || mvy != 0)
        {
            float ox = X, oy = Y;
            Map.Move(ref X, ref Y, mvx * speed * Dt, mvy * speed * Dt, MageR);
            MoveX = (X - ox) / Dt; MoveY = (Y - oy) / Dt;
            if (target < 0 || dodgeT > 0) Face = Lerp(Face, MathF.Atan2(mvy, mvx), 0.25f);
            else Face = Lerp(Face, MathF.Atan2(MY[target] - Y, MX[target] - X), 0.3f);
        }
        else { MoveX = MoveY = 0; }
    }

    static float Lerp(float a, float b, float t) => a + M.AngDiff(a, b) * t;

    int PickTarget()
    {
        // nearest visible monster within reach; rares and bosses are preferred if close enough
        int n = Query(X, Y, 560, q3), best = -1; float bs = float.MaxValue;
        for (int j = 0; j < n; j++)
        {
            int i = q3[j];
            float d = M.Dist(X, Y, MX[i], MY[i]);
            if (d > 560) continue;
            if (!MAggro[i] && d > 470) continue;
            if (!Map.Sight(X, Y, MX[i], MY[i])) continue;
            float score = d - (MRar[i] >= Rarity.Rare ? 120 : 0) - (MAggro[i] ? 40 : 0);
            if (score < bs) { bs = score; best = i; }
        }
        return best;
    }

    bool TryCast(int t, float dist)
    {
        // situational skills (cooldowns or conditions) first, then the "Always" skills
        for (int pass = 0; pass < 2; pass++)
            for (int s = 0; s < Build.Slots.Length; s++)
            {
                var g = Build.Slots[s];
                bool situational = g.Rule != Rule.Always || Build.S[s].Cooldown > 0;
                if (situational != (pass == 0)) continue;
                if (g.Rule == Rule.TriggerOnly || g.Cd > 0) continue;
                ref var st = ref Build.S[s];
                if (Mana < st.Mana) continue;
                int tgt = t;
                if (g.Rule == Rule.Packs && CountNear(MX[t], MY[t], 200) < 3) continue;
                if (g.Rule == Rule.RaresAndBosses)
                {
                    tgt = MRar[t] >= Rarity.Rare ? t : BigNear();
                    if (tgt < 0) continue;
                }
                float d = M.Dist(X, Y, MX[tgt], MY[tgt]);
                if (d > Gems.Skill(g.Id).Range) continue;
                if (tgt != t && !Map.Sight(X, Y, MX[tgt], MY[tgt])) continue;
                Mana -= st.Mana;
                CastSlot = s; CastMob = tgt; CastT = 0; CastDur = st.Cast; CastTx = MX[tgt]; CastTy = MY[tgt];
                if (g.Id == SkillId.FrostBomb || g.Id == SkillId.Comet) { (CastTx, CastTy) = PackCentre(tgt); CastMob = -1; }
                Face = MathF.Atan2(CastTy - Y, CastTx - X);
                return true;
            }
        return false;
    }

    int CountNear(float x, float y, float r)
    {
        int n = Query(x, y, r, q3), c = 0;
        for (int j = 0; j < n; j++) if (M.Dist2(x, y, MX[q3[j]], MY[q3[j]]) < r * r) c++;
        return c;
    }

    int BigNear()
    {
        int n = Query(X, Y, 480, q3);
        for (int j = 0; j < n; j++) { int i = q3[j]; if (MRar[i] >= Rarity.Rare && M.Dist(X, Y, MX[i], MY[i]) < 480) return i; }
        return -1;
    }

    (float, float) PackCentre(int t)
    {
        int n = Query(MX[t], MY[t], 120, q3); float sx = 0, sy = 0; int c = 0;
        for (int j = 0; j < n; j++) { int i = q3[j]; if (M.Dist2(MX[t], MY[t], MX[i], MY[i]) < 120 * 120) { sx += MX[i]; sy += MY[i]; c++; } }
        if (c == 0) return (MX[t], MY[t]);
        float x = sx / c, y = sy / c;
        return Map.Sight(X, Y, x, y) ? (x, y) : (MX[t], MY[t]);
    }

    /// <summary>
    /// Local steering in combat: score 16 directions by threat distance, staying in casting range, walls and the exploration goal.
    /// </summary>
    (float, float) Steer(int t, float dist, bool sight, bool lowLife)
    {
        if (!sight || dist > 400)
        {
            // walk toward the target along the field toward the mage, inverted: use direct path field to target
            UpdateGoal(1, MX[t], MY[t]);
            return Map.Descend(ToGoal, X, Y);
        }
        int n = Query(X, Y, 360, q3);
        float bestS = float.MinValue, bx = 0, by = 0;
        float desired = lowLife ? 340 : 190;
        for (int d = -1; d < 16; d++)
        {
            float dx = d < 0 ? 0 : MathF.Cos(d * MathF.Tau / 16), dy = d < 0 ? 0 : MathF.Sin(d * MathF.Tau / 16);
            float px = X + dx * 40, py = Y + dy * 40;
            if (d >= 0 && (!Map.Free(px, py, MageR) || !Map.Free(X + dx * 20, Y + dy * 20, MageR))) continue;
            float score = d < 0 ? 6 : 0;
            for (int j = 0; j < n; j++)
            {
                int i = q3[j];
                if (MFreeze[i] > 0) continue;
                float md = M.Dist(px, py, MX[i], MY[i]);
                float want = MKind[i] == MobKind.Caster ? desired * 0.6f : desired;
                if (md < want) score -= (want - md) * (MRar[i] >= Rarity.Rare ? 1.8f : 1f);
            }
            float td = M.Dist(px, py, MX[t], MY[t]);
            if (!lowLife && td > 360) score -= (td - 360) * 2;
            // open space is safer than corners: probe a little further out
            if (d >= 0 && !Map.Free(X + dx * 90, Y + dy * 90, MageR)) score -= 25;
            if (score > bestS) { bestS = score; bx = dx; by = dy; }
        }
        return (bx, by);
    }

    (float, float) Explore()
    {
        // 1) loot nearby, 2) nearest unvisited room, 3) the boss
        int lootK = -1; float ld = 330;
        for (int k = 0; k < LootHi; k++)
        {
            if (!Loots[k].Alive || Loots[k].Skip || Loots[k].Age < 0.4f) continue;
            float d = M.Dist(X, Y, Loots[k].X, Loots[k].Y);
            if (d < ld && Map.Sight(X, Y, Loots[k].X, Loots[k].Y)) { ld = d; lootK = k; }
        }
        if (lootK >= 0)
        {
            // walk there along the tile field; give up on loot that stays out of reach
            lootChaseT += Dt;
            if (lootChaseT > 4) { Loots[lootK].Skip = true; lootChaseT = 0; }
            Intent = "Picking up loot";
            UpdateGoal(5000 + lootK, Loots[lootK].X, Loots[lootK].Y);
            var (gx, gy) = Map.Descend(ToGoal, X, Y);
            if (gx == 0 && gy == 0) { float dx = Loots[lootK].X - X, dy = Loots[lootK].Y - Y, l = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy)); return (dx / l, dy / l); }
            return (gx, gy);
        }
        Room? best = null; int bd = int.MaxValue;
        foreach (var r in Map.Rooms)
        {
            if (r.Visited) continue;
            int d = Map.DistAt(ToMage, r.Cx, r.Cy);
            if (r.Boss && d != int.MaxValue) d += 40; // clear side rooms before the boss when it costs little
            if (d < bd) { bd = d; best = r; }
        }
        if (best != null)
        {
            Intent = best.Boss ? "Heading to the boss" : "Exploring";
            UpdateGoal(2 + best.Index, best.Cx, best.Cy);
            return Map.Descend(ToGoal, X, Y);
        }
        if (BossIndex >= 0 && MAlive[BossIndex])
        {
            Intent = "Hunting the boss";
            UpdateGoal(1000, MX[BossIndex], MY[BossIndex]);
            return Map.Descend(ToGoal, X, Y);
        }
        // leftovers: walk to any remaining monster
        for (int i = 0; i < MobHi; i++)
            if (MAlive[i]) { Intent = "Clearing"; UpdateGoal(2000 + i, MX[i], MY[i]); return Map.Descend(ToGoal, X, Y); }
        Intent = Cleared ? "Area cleared" : "Idle";
        return (0, 0);
    }

    void UpdateGoal(int kind, float gx, float gy)
    {
        goalT -= Dt;
        if (kind == goalKind && goalT > 0 && M.Dist(gx, gy, goalX, goalY) < 64) return;
        goalKind = kind; goalX = gx; goalY = gy; goalT = 0.5f;
        Map.Field(ToGoal, gx, gy);
    }

    // ======================================================================================
    // Monsters
    // ======================================================================================
    void UpdateMobs()
    {
        for (int i = 0; i < MobHi; i++)
        {
            if (!MAlive[i]) continue;
            if (MFlash[i] > 0) MFlash[i] -= Dt;
            MSq[i] *= MathF.Exp(-12 * Dt);
            if (MHitStop[i] > 0) { MHitStop[i] -= Dt; continue; } // local hit-stop: only this monster pauses
            if (MShock[i] > 0) MShock[i] -= Dt;
            if (MChill[i] > 0) MChill[i] -= Dt;
            if (MFreezeImmune[i] > 0) MFreezeImmune[i] -= Dt;
            if (MFreezeBuild[i] > 0 && MFreeze[i] <= 0) MFreezeBuild[i] = MathF.Max(0, MFreezeBuild[i] - 0.12f * Dt);
            if (MIgniteT[i] > 0)
            {
                MIgniteT[i] -= Dt; MHp[i] -= MIgniteDps[i] * Dt;
                if (MHp[i] <= 0) { Kill(i, false, Build.SlotOfSkill(SkillId.Fireball) is var fs && fs >= 0 ? fs : 0); continue; }
                if (MIgniteT[i] <= 0) MIgniteDps[i] = 0;
            }

            // knockback
            if (MVX[i] != 0 || MVY[i] != 0)
            {
                Map.Move(ref MX[i], ref MY[i], MVX[i] * Dt, MVY[i] * Dt, MR[i] * 0.8f);
                float damp = MathF.Exp(-9 * Dt); MVX[i] *= damp; MVY[i] *= damp;
                if (MathF.Abs(MVX[i]) + MathF.Abs(MVY[i]) < 4) MVX[i] = MVY[i] = 0;
            }
            if (MFreeze[i] > 0) { MFreeze[i] -= Dt; continue; }

            float dx = X - MX[i], dy = Y - MY[i], dist = MathF.Sqrt(dx * dx + dy * dy);
            MThink[i] -= Dt;
            if (!MAggro[i])
            {
                if (MThink[i] <= 0)
                {
                    MThink[i] = 0.25f;
                    if (!Dead && dist < 430 && Map.Sight(MX[i], MY[i], X, Y)) AggroPack(i);
                }
                continue;
            }
            if (Dead) continue;

            float slow = (MChill[i] > 0 ? 0.65f : 1f);
            float sp = MSpeed[i] * slow;
            if (MAtkCd[i] > 0) MAtkCd[i] -= Dt * slow;

            // attack windup in progress
            if (MAtkT[i] >= 0)
            {
                MAtkT[i] += Dt * slow;
                MFace[i] = Lerp(MFace[i], MathF.Atan2(dy, dx), 0.08f);
                float wind = MKind[i] == MobKind.Husk ? 0.42f : MKind[i] == MobKind.Caster ? 0.5f : MAtkMode[i] == 1 ? 0.6f : 0.95f;
                if (MAtkT[i] >= wind)
                {
                    MAtkT[i] = -1;
                    switch (MKind[i])
                    {
                        case MobKind.Husk:
                            if (dist < MR[i] + MageR + 22) HurtMage(MDmg[i], MX[i], MY[i]);
                            MAtkCd[i] = 1.1f; MSq[i] = -0.3f; MSqA[i] = MFace[i];
                            break;
                        case MobKind.Caster:
                            Shoot(MX[i] + MathF.Cos(MFace[i]) * 14, MY[i] + MathF.Sin(MFace[i]) * 14, MathF.Atan2(dy, dx), MDmg[i]);
                            Emit(Ev.EnemyCast, MX[i], MY[i], MFace[i], i);
                            MAtkCd[i] = 2.3f;
                            break;
                        default:
                            if (MAtkMode[i] == 1)
                            {
                                // boss volley: a ring of shots with a gap toward the mage's side
                                for (int k = 0; k < 12; k++) Shoot(MX[i], MY[i], k * MathF.Tau / 12 + Time, MDmg[i] * 0.3f, 240);
                                Emit(Ev.EnemyCast, MX[i], MY[i], MFace[i], i);
                                MAtkCd[i] = 2.2f;
                            }
                            else MAtkCd[i] = MKind[i] == MobKind.Boss ? 2.4f : 2.8f;
                            break;
                    }
                }
                continue;
            }

            // movement goal per kind
            float want = MKind[i] switch { MobKind.Caster => 280, MobKind.Brute => MR[i] + 50, MobKind.Boss => MR[i] + 60, _ => MR[i] + MageR + 10 };
            bool sight = dist < 600 && Map.Sight(MX[i], MY[i], X, Y);
            float mx = 0, my = 0;
            if (dist > want || !sight)
            {
                if (sight && dist < 260) { mx = dx / dist; my = dy / dist; }
                else (mx, my) = Map.Descend(ToMage, MX[i], MY[i]);
            }
            else if (MKind[i] == MobKind.Caster && dist < 170) { mx = -dx / dist; my = -dy / dist; }

            // start attacks
            if (MAtkCd[i] <= 0 && sight)
            {
                if (MKind[i] == MobKind.Husk && dist < MR[i] + MageR + 16) MAtkT[i] = 0;
                else if (MKind[i] == MobKind.Caster && dist < 420) MAtkT[i] = 0;
                else if ((MKind[i] == MobKind.Brute || MKind[i] == MobKind.Boss) && dist < MR[i] + 95)
                {
                    MAtkT[i] = 0; MAtkMode[i] = 0;
                    float r = MKind[i] == MobKind.Boss ? 125 : 80 + MR[i];
                    float sx = MX[i] + dx / dist * MathF.Min(dist, MR[i] + 20), sy = MY[i] + dy / dist * MathF.Min(dist, MR[i] + 20);
                    if (SlamN < Slams.Length) Slams[SlamN++] = new Slam { X = sx, Y = sy, R = r, T = 0, Dur = 0.95f / slow, Dmg = MDmg[i], Mob = i };
                }
                else if (MKind[i] == MobKind.Boss && dist < 520) { MAtkT[i] = 0; MAtkMode[i] = 1; }
            }

            // separation from neighbours
            int n = Query(MX[i], MY[i], MR[i] + 30, q1);
            for (int j = 0; j < n; j++)
            {
                int o = q1[j]; if (o == i) continue;
                float ox = MX[i] - MX[o], oy = MY[i] - MY[o], rr = MR[i] + MR[o];
                float d2 = ox * ox + oy * oy;
                if (d2 < rr * rr && d2 > 0.01f) { float d = MathF.Sqrt(d2), push = (rr - d) / rr; mx += ox / d * push * 1.4f; my += oy / d * push * 1.4f; }
            }
            if (mx != 0 || my != 0)
            {
                float l = MathF.Sqrt(mx * mx + my * my); if (l > 1) { mx /= l; my /= l; }
                Map.Move(ref MX[i], ref MY[i], mx * sp * Dt, my * sp * Dt, MR[i] * 0.8f);
                MFace[i] = Lerp(MFace[i], MathF.Atan2(my, mx), 0.15f);
            }
            if (dist < 300) MFace[i] = Lerp(MFace[i], MathF.Atan2(dy, dx), 0.1f);
        }
    }
}
