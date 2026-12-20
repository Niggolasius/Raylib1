using System.Numerics;
using Arpg.Core;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static Arpg.Client.Gfx;

namespace Arpg.Client;

/// <summary>In-run HUD (life, mana, skills, trigger energy, ultimate, feed) and the gem editor.</summary>
sealed class Hud
{
    readonly Ui ui;
    public bool EditorOpen;
    SupportId? selected;
    string note = ""; float noteT;

    readonly Spring[] slotPop = { new(1), new(1), new(1), new(1) };
    readonly Spring[] metaPop = { new(1), new(1) };
    float[] metaFlash = new float[2];
    Spring ultPop = new(1);
    float hpTrail = 1, bannerT = 99; string banner = "", bannerSub = "";
    readonly List<(string text, Color c, float age)> feed = new();

    public Hud(Ui ui) { this.ui = ui; }

    public void Feed(string s, Color c) { feed.Add((s, c, 0)); if (feed.Count > 7) feed.RemoveAt(0); }
    public void Banner(string s, string sub) { banner = s; bannerSub = sub; bannerT = 0; }

    public void Handle(World w, in GameEvent e)
    {
        switch (e.Type)
        {
            case Ev.Cast: if (e.I is >= 0 and < 4) { slotPop[e.I].V = 1.14f; slotPop[e.I].Vel = 0; } break;
            case Ev.Trigger:
            {
                int m = e.B;
                if (m < 2) { metaPop[m].V = 1.12f; metaPop[m].Vel = 0; metaFlash[m] = 1; }
                if (m < 2) Feed($"{Gems.MetaName(w.Build.Metas[m].Id)} \u00bb {Gems.Skill(w.Build.Slots[e.I].Id).Name}", C(0xf2d27aff));
                break;
            }
            case Ev.UltReady: ultPop.V = 1.2f; ultPop.Vel = 0; Feed("Starfall is ready  [Space]", C(0xcfeeffff)); break;
            case Ev.LootPickup:
            {
                byte k = (byte)e.X2;
                if (k == LootKind.Support) Feed($"New support gem: {Gems.Support((SupportId)(int)e.Y2).Name}  (open Gems with Tab)", C(0x5affb4ff));
                else if (k == LootKind.SkillGem) { int s = (int)e.A; var g = w.Build.Slots[s]; Feed($"Uncut gem: {Gems.Skill(g.Id).Name} reached level {g.Level}", C(0x5fe3ffff)); }
                else if (k == LootKind.Jeweller) { int s = (int)e.A; Feed(s >= 0 ? $"Jeweller's Orb: {Gems.Skill(w.Build.Slots[s].Id).Name} gained a socket" : "Jeweller's Orb: all sockets open, sold for 50 gold", C(0xe8ecf4ff)); }
                else if (k == LootKind.Gear && (Rarity)e.B >= Rarity.Rare) Feed((Rarity)e.B == Rarity.Boss ? "Picked up Unique Gear" : "Picked up Rare Gear", (Rarity)e.B == Rarity.Boss ? C(0xff9a3cff) : C(0xffe066ff));
                break;
            }
            case Ev.AreaClear: Banner("Area cleared", "The next area opens shortly"); break;
            case Ev.Death: Banner("The mage has fallen", "Retrying this tier with a new layout"); break;
            case Ev.RoomEnter: break;
        }
    }

    // ================================================================================
    public void Draw(World w, int sw, int sh, float dt, int tier)
    {
        for (int i = 0; i < 4; i++) slotPop[i].Update(dt);
        for (int i = 0; i < 2; i++) { metaPop[i].Update(dt); metaFlash[i] = MathF.Max(0, metaFlash[i] - dt * 2); }
        ultPop.Update(dt);
        for (int i = 0; i < feed.Count; i++) feed[i] = (feed[i].text, feed[i].c, feed[i].age + dt);
        feed.RemoveAll(f => f.age > 7);
        bannerT += dt; noteT -= dt;

        TopLeft(w, tier);
        TopRight(w, sw);
        Bottom(w, sw, sh);
        Feed(sh);
        if (bannerT < 4.5f)
        {
            float a = M.Clamp01(MathF.Min(bannerT * 4, (4.5f - bannerT) * 2));
            float s = 1 + 0.25f * MathF.Exp(-bannerT * 9);
            float y = sh * 0.26f;
            TextC(Bold, banner, sw / 2f + 2, y + 2, 58 * s, new Color(0, 0, 0, (int)(150 * a)));
            TextC(Bold, banner, sw / 2f, y, 58 * s, A(Ink, a));
            TextC(Cond, bannerSub, sw / 2f, y + 64, 20, A(Dim, a));
        }
        if (EditorOpen) Editor(w, sw, sh);
    }

    void TopLeft(World w, int tier)
    {
        float x = 22, y = 18;
        string biome = w.Map.Biome == Biome.SunlitTemple ? "Sunlit Temple" : "Crystal Hollow";
        string line = $"Tier {tier + 1}  \u00b7  {biome}  \u00b7  Rooms {w.RoomsVisited + 1}/{w.Map.Rooms.Count}  \u00b7  {w.MobsAlive} monsters left";
        float pw = MathF.Max(Measure(Bold, w.Map.Name, 34), Measure(Cond, line, 17)) + 28;
        ui.Panel(x - 12, y - 8, pw, 94, 6);
        Text(Bold, w.Map.Name, x, y, 34, Ink);
        Text(Cond, line, x, y + 38, 17, Dim);
        Text(Cond, "Mage: " + w.Intent, x, y + 60, 17, C(0x9fdcffff));
    }

    void TopRight(World w, int sw)
    {
        float y = 18, x = sw - 22;
        ui.Panel(sw - 22 - 330, 8, 342, 76, 6);
        void Item(string s, Color c) { float tw = Measure(Cond, s, 18); x -= tw; Text(Cond, s, x, y, 18, c); x -= 16; }
        Item($"{w.ItemsByRarity[3]} unique", C(0xff9a3cff));
        Item($"{w.ItemsByRarity[2]} rare", C(0xffe066ff));
        Item($"{w.ItemsByRarity[1]} magic", C(0x7aa8ffff));
        Item($"{w.Gold} gold", C(0xf2c652ff));
        int owned = 0; for (int s = 0; s < (int)SupportId.Count; s++) if (w.Build.Owned[s]) owned++;
        float bx = sw - 22 - ui.ButtonWidth("Gems", "Tab", "");
        if (ui.Button("gems", bx, 46, "Gems", "Tab", active: EditorOpen)) { EditorOpen = !EditorOpen; ui.Feedback("gems", true); }
        Text(Cond, $"{owned}/{(int)SupportId.Count} supports found", bx - Measure(Cond, $"{owned}/{(int)SupportId.Count} supports found", 16) - 12, 59, 16, C(0x5affb4ff));
    }

    void Feed(int sh)
    {
        float y = sh * 0.42f;
        foreach (var f in feed)
        {
            float a = M.Clamp01(MathF.Min(f.age * 6, (7 - f.age) / 1.2f));
            float slide = 18 * MathF.Exp(-f.age * 12);
            float tw = Measure(Cond, f.text, 18) + 18;
            Round(18 - slide, y, tw, 26, 3, new Color(12, 11, 9, (int)(180 * a)));
            Rect(18 - slide, y, 3, 26, A(f.c, a));
            Text(Cond, f.text, 28 - slide, y + 3, 18, A(f.c, a));
            y += 31;
        }
    }

    // ---------------- bottom bar ----------------
    void Bottom(World w, int sw, int sh)
    {
        const float slot = 62, gap = 10, barW = 230;
        float skillsW = 4 * slot + 3 * gap;
        float ultW = 150;
        float totalW = barW + 18 + skillsW + 18 + barW + 18 + ultW;
        float x0 = (sw - totalW) / 2, y0 = sh - 24 - slot - 24;
        ui.Panel(x0 - 14, y0 - 66, totalW + 28, slot + 104, 8);

        // life with a delayed trail
        float hp = w.Hp / w.MaxHp;
        hpTrail = hp > hpTrail ? hp : hpTrail + (hp - hpTrail) * MathF.Min(1, GetFrameTime() * 3);
        float by = y0 + 10;
        Text(Cond, "Life", x0, by - 22, 16, Dim);
        TextR($"{(int)w.Hp}/{(int)w.MaxHp}", x0 + barW, by - 22, 16, Ink);
        Round(x0, by, barW, 16, 3, new Color(0, 0, 0, 150));
        Round(x0, by, barW * hpTrail, 16, 3, C(0xffd0a0ff));
        Round(x0, by, barW * hp, 16, 3, hp < 0.35f ? C(0xff5a4aff) : C(0xd8443fff));
        // flask charges
        Text(Cond, "Flask", x0, by + 24, 15, Dim);
        for (int k = 0; k < 3; k++)
        {
            float fill = M.Clamp01(w.FlaskCharges - k);
            Round(x0 + 44 + k * 22, by + 26, 16, 14, 2, new Color(0, 0, 0, 150));
            if (fill > 0) Round(x0 + 44 + k * 22, by + 26 + 14 * (1 - fill), 16, 14 * fill, 2, fill >= 1 ? C(0xff6a6aff) : C(0x8a3a3aff));
        }
        Text(Cond, "auto below 50%", x0 + 116, by + 24, 15, Dim);

        // skills
        float sx = x0 + barW + 18;
        for (int s = 0; s < 4; s++)
        {
            var g = w.Build.Slots[s]; ref var st = ref w.Build.S[s];
            float x = sx + s * (slot + gap), pop = slotPop[s].V;
            float cx = x + slot / 2, cy = y0 + slot / 2, ss = slot * pop;
            bool casting = w.CastT >= 0 && w.CastSlot == s;
            var elem = Fx.ElemCol(st.Elem);
            Round(cx - ss / 2, cy - ss / 2, ss, ss, 6, C(0x1f1d17ff));
            SkillIcon(g.Id, cx, cy, ss * 0.36f, g.Rule == Rule.TriggerOnly ? A(elem, 0.75f) : elem);
            if (g.Cd > 0 && st.Cooldown > 0) { float u = g.Cd / st.Cooldown; Rect(cx - ss / 2, cy - ss / 2 + ss * (1 - u), ss, ss * u, new Color(0, 0, 0, 150)); }
            if (casting) { float u = M.Clamp01(w.CastT / w.CastDur); Rect(cx - ss / 2, cy + ss / 2 - 4, ss * u, 4, elem); }
            RoundLine(cx - ss / 2, cy - ss / 2, ss, ss, 6, casting ? 2 : 1, casting ? elem : new Color(255, 255, 255, 40));
            Text(Cond, g.Level.ToString(), cx - ss / 2 + 5, cy - ss / 2 + 2, 15, Gold);
            string rule = g.Rule switch { Rule.Always => "Always", Rule.Packs => "Packs", Rule.RaresAndBosses => "Rares", _ => "Trigger" };
            TextC(Cond, rule, cx, y0 + slot + 4, 14, g.Rule == Rule.TriggerOnly ? C(0xf2d27aff) : Dim);
        }

        // trigger energy above the skills
        for (int m = 0; m < 2; m++)
        {
            var mg = w.Build.Metas[m];
            float mw = skillsW / 2 - 6, mx = sx + m * (mw + 12), my = y0 - 56;
            float pop = metaPop[m].V;
            string name = Gems.MetaName(mg.Id) + (mg.Spell is { } sp ? " \u00bb " + Gems.Skill(sp).Name : "");
            Text(Cond, name, mx, my, 15 * MathF.Min(1.1f, pop), mg.On ? C(0xf2d27aff) : Dim);
            float u = mg.On ? mg.Energy / mg.Max : 0;
            Round(mx, my + 20, mw, 9, 2, new Color(0, 0, 0, 160));
            if (u > 0) Round(mx, my + 20, mw * u, 9, 2, Lerp(C(0xc89a3aff), C(0xfff0b0ff), metaFlash[m]));
            if (metaFlash[m] > 0) RoundLine(mx - 2, my + 18, mw + 4, 13, 3, 1, A(C(0xfff0b0ff), metaFlash[m]));
            if (!mg.On) TextC(Cond, "off", mx + mw / 2, my + 17, 13, Dim);
        }

        // mana
        float mxp = sx + skillsW + 18;
        float mana = w.Mana / w.MaxMana;
        Text(Cond, "Mana", mxp, by - 22, 16, Dim);
        TextR($"{(int)w.Mana}/{(int)w.MaxMana}", mxp + barW, by - 22, 16, Ink);
        Round(mxp, by, barW, 16, 3, new Color(0, 0, 0, 150));
        Round(mxp, by, barW * mana, 16, 3, C(0x3f7ae0ff));
        Text(Cond, "Spirit", mxp, by + 24, 15, Dim);
        Text(Cond, $"{w.Build.SpiritUsed()}/{w.Build.Spirit} reserved by triggers", mxp + 46, by + 24, 15, Ink);

        // ultimate: the one button the player presses during a run
        float ux = mxp + barW + 18, ready = w.Ult >= 1 ? 1 : 0;
        float pu = ultPop.V;
        var ur = new Rectangle(ux, y0 - 10, ultW, slot + 10);
        bool click = ui.Card("ult", ur, rr =>
        {
            float u = w.Ult;
            Round(rr.X, rr.Y + rr.Height * (1 - u), rr.Width, rr.Height * u, 8, ready > 0 ? C(0x2a4a6aff) : C(0x22303eff));
            TextC(Bold, "Starfall", rr.X + rr.Width / 2, rr.Y + 10, 26 * MathF.Min(1.15f, pu), ready > 0 ? C(0xdaf3ffff) : Dim);
            TextC(Cond, ready > 0 ? "Ready \u00b7 Space" : $"{(int)(u * 100)}% \u00b7 kills charge it", rr.X + rr.Width / 2, rr.Y + 44, 15, ready > 0 ? Ink : Dim);
        });
        if (ready > 0) RoundLine(ux - 2, y0 - 12, ultW + 4, slot + 14, 9, 1.5f, A(C(0xcfeeffff), 0.5f + 0.5f * MathF.Sin((float)GetTime() * 5)));
        if (click) UltRequested = true;
    }
    public bool UltRequested;

    static void TextR(string s, float right, float y, float size, Color c) => Text(Cond, s, right - Measure(Cond, s, size), y, size, c);

    public static void SkillIcon(SkillId id, float cx, float cy, float r, Color c)
    {
        switch (id)
        {
            case SkillId.Spark:
            {
                Vector2 a = new(cx - r * 0.7f, cy - r * 0.8f), b = new(cx + r * 0.1f, cy - r * 0.1f), d = new(cx - r * 0.2f, cy + r * 0.1f), e = new(cx + r * 0.7f, cy + r * 0.85f);
                DrawLineEx(a, b, 4, c); DrawLineEx(b, d, 4, c); DrawLineEx(d, e, 4, c);
                DrawCircleV(e, 4, Color.White);
                break;
            }
            case SkillId.FrostBomb:
                for (int k = 0; k < 3; k++) { float a = k * MathF.PI / 3; DrawLineEx(new(cx - MathF.Cos(a) * r, cy - MathF.Sin(a) * r), new(cx + MathF.Cos(a) * r, cy + MathF.Sin(a) * r), 3.5f, c); }
                DrawPoly(new Vector2(cx, cy), 4, r * 0.38f, 45, Color.White);
                break;
            case SkillId.Fireball:
                DrawCircleV(new(cx - r * 0.35f, cy + r * 0.3f), r * 0.32f, A(c, 0.5f));
                DrawCircleV(new(cx + r * 0.15f, cy - r * 0.15f), r * 0.6f, c);
                DrawCircleV(new(cx + r * 0.2f, cy - r * 0.2f), r * 0.3f, C(0xffe0a0ff));
                break;
            default:
                DrawLineEx(new(cx - r, cy - r), new(cx + r * 0.2f, cy + r * 0.2f), 7, A(c, 0.4f));
                DrawCircleV(new(cx + r * 0.3f, cy + r * 0.3f), r * 0.5f, c);
                DrawCircleV(new(cx + r * 0.38f, cy + r * 0.22f), r * 0.22f, Color.White);
                break;
        }
    }

    // ================================================================================
    // Gem editor
    // ================================================================================
    void Editor(World w, int sw, int sh)
    {
        var b = w.Build;
        DrawRectangle(0, 0, sw, sh, new Color(8, 7, 6, 170));
        float pw = MathF.Min(1180, sw - 40), ph = MathF.Min(720, sh - 40), px = (sw - pw) / 2, py = (sh - ph) / 2;
        ui.Panel(px, py, pw, ph, 8);
        Text(Bold, "Gems", px + 24, py + 16, 40, Ink);
        Text(Cond, "The mage plays by itself. You decide what it casts, how each spell behaves, and what triggers what. Game is paused.", px + 120, py + 30, 17, Dim);
        if (ui.Button("close", px + pw - 24 - ui.ButtonWidth("Done", "Tab", ""), py + 18, "Done", "Tab")) EditorOpen = false;

        // ---- skill rows ----
        float lx = px + 24, ly = py + 82, rowH = 112, leftW = pw * 0.62f;
        Text(Cond, "SKILL GEMS  \u00b7  situational skills are used first, then the \"Always\" skills", lx, ly - 4, 15, Dim);
        ly += 18;
        bool changed = false;
        for (int s = 0; s < 4; s++)
        {
            var g = b.Slots[s]; ref var st = ref b.S[s]; var def = Gems.Skill(g.Id);
            float y = ly + s * rowH;
            Round(lx, y, leftW - 12, rowH - 10, 6, C(0x1c1a15ff));
            var ec = Fx.ElemCol(st.Elem);
            Round(lx + 10, y + 10, 64, 64, 6, C(0x12110dff));
            SkillIcon(g.Id, lx + 42, y + 42, 22, ec);
            Text(Bold, def.Name, lx + 86, y + 6, 28, Ink);
            Text(Cond, $"Level {g.Level}", lx + 92 + Measure(Bold, def.Name, 28), y + 15, 16, Gold);
            Text(Cond, def.Blurb, lx + 86, y + 38, 15, Dim);
            string stats = $"{(int)(st.DmgMin * st.More)}\u2013{(int)(st.DmgMax * st.More)} {st.Elem.ToString().ToLowerInvariant()}  \u00b7  {st.Cast:0.00} s cast  \u00b7  {(int)(st.Crit * 100)}% crit";
            if (st.Projectiles > 0) stats += $"  \u00b7  {st.Projectiles} proj.";
            if (st.Chains > 0) stats += $"  \u00b7  chains {st.Chains}";
            if (st.Forks > 0) stats += "  \u00b7  forks";
            if (st.Area > 0) stats += $"  \u00b7  {(int)st.Area} area";
            if (st.Cooldown > 0) stats += $"  \u00b7  {st.Cooldown:0.0} s cooldown";
            Text(Cond, stats, lx + 86, y + 58, 15, Ink);
            // rule chip
            string rl = "Use: " + Gems.RuleText(g.Rule);
            if (ui.Button("rule" + s, lx + 86, y + 76, rl, "", "", g.Rule == Rule.TriggerOnly, 26))
            {
                g.Rule = (Rule)(((int)g.Rule + 1) % 4); changed = true; ui.Feedback("rule" + s, true);
            }
            // sockets
            float sox = lx + leftW - 12 - 3 * 58 - 10;
            for (int k = 0; k < 3; k++)
            {
                var rr = new Rectangle(sox + k * 58, y + 22, 50, 50);
                string id = $"sock{s}{k}";
                bool open = k < g.OpenSockets;
                var cur = g.Sockets[k];
                bool click = ui.Card(id, rr, r2 =>
                {
                    if (!open) { TextC(Cond, "locked", r2.X + r2.Width / 2, r2.Y + 16, 14, new Color(255, 255, 255, 60)); return; }
                    if (cur is { } sp)
                    {
                        bool fits = Gems.Fits(sp, g.Id);
                        DrawPoly(new Vector2(r2.X + r2.Width / 2, r2.Y + r2.Height / 2 - 4), 6, 14, 0, fits ? C(0x5affb4ff) : C(0x7a6a5aff));
                        TextC(Cond, Short(sp), r2.X + r2.Width / 2, r2.Y + r2.Height - 16, 12, fits ? Ink : Dim);
                    }
                    else TextC(Cond, selected != null ? "place" : "empty", r2.X + r2.Width / 2, r2.Y + 16, 14, selected != null ? C(0x5affb4ff) : Dim);
                });
                if (click)
                {
                    if (!open) { ui.Feedback(id, false); Note("Locked. A Jeweller's Orb opens another socket."); }
                    else if (selected is { } sel)
                    {
                        if (!Gems.Fits(sel, g.Id)) { ui.Feedback(id, false); Note($"{Gems.Support(sel).Name} doesn't work with {def.Name}."); }
                        else
                        {
                            int from = b.SlotOf(sel);
                            if (from >= 0) for (int q = 0; q < 3; q++) if (b.Slots[from].Sockets[q] == sel) b.Slots[from].Sockets[q] = null;
                            g.Sockets[k] = sel; changed = true;
                            Note(from >= 0 && from != s ? $"One copy per build: moved {Gems.Support(sel).Name} from {Gems.Skill(b.Slots[from].Id).Name} to {def.Name}." : $"{Gems.Support(sel).Name} socketed into {def.Name}.");
                            selected = null;
                        }
                    }
                    else if (cur != null) { g.Sockets[k] = null; changed = true; Note("Support removed."); }
                }
            }
        }

        // ---- supports ----
        float rx = px + leftW + 24, ry = py + 82, rw = pw - leftW - 48;
        Text(Cond, "SUPPORT GEMS  \u00b7  pick one, then click a socket  \u00b7  one copy per build", rx, ry - 4, 15, Dim);
        ry += 18;
        for (int k = 0; k < (int)SupportId.Count; k++)
        {
            var sd = Gems.Supports[k]; bool owned = b.Owned[k];
            var rr = new Rectangle(rx, ry + k * 54, rw, 48);
            bool sel = selected == sd.Id;
            int at = b.SlotOf(sd.Id);
            bool click = ui.Card("sup" + k, rr, r2 =>
            {
                if (sel) Round(r2.X, r2.Y, r2.Width, r2.Height, 8, C(0x1f3a30ff));
                DrawPoly(new Vector2(r2.X + 22, r2.Y + r2.Height / 2), 6, 11, 0, owned ? C(0x5affb4ff) : new Color(255, 255, 255, 30));
                Text(Cond, owned ? sd.Name : "Not found yet", r2.X + 42, r2.Y + 4, 18, owned ? Ink : Dim);
                if (owned) Text(Cond, sd.Text + (sd.ProjectileOnly ? "  (projectiles)" : sd.AreaOnly ? "  (area)" : ""), r2.X + 42, r2.Y + 25, 14, Dim);
                if (at >= 0) { string t = "in " + Gems.Skill(b.Slots[at].Id).Name; Text(Cond, t, r2.X + r2.Width - Measure(Cond, t, 14) - 10, r2.Y + 6, 14, C(0x5affb4ff)); }
            });
            if (click)
            {
                if (!owned) { ui.Feedback("sup" + k, false); Note("Support gems drop from monsters. Rares and bosses drop them more often."); }
                else selected = sel ? null : sd.Id;
            }
        }

        // ---- triggers (meta gems) ----
        float my = py + 82 + 18 + 4 * rowH + 8;
        Text(Cond, $"TRIGGERS (META GEMS)  \u00b7  Spirit {b.SpiritUsed()}/{b.Spirit}", lx, my - 4, 15, Dim);
        my += 18;
        float mw = (leftW - 24) / 2;
        for (int m = 0; m < 2; m++)
        {
            var mg = b.Metas[m];
            float x = lx + m * (mw + 12);
            Round(x, my, mw, 132, 6, C(0x1c1a15ff));
            Text(Bold, Gems.MetaName(mg.Id), x + 12, my + 6, 24, mg.On ? C(0xf2d27aff) : Dim);
            Text(Cond, $"{Gems.MetaSpirit(mg.Id)} Spirit", x + 18 + Measure(Bold, Gems.MetaName(mg.Id), 24), my + 13, 15, Dim);
            Wrap(Cond, Gems.MetaText(mg.Id), x + 12, my + 36, mw - 24, 14, 17, Dim);
            string per = mg.Id == MetaId.CastOnCritical ? "Energy per crit: Normal 6 · Magic 12 · Rare 30 · Boss 45" : "Energy per freeze: Normal 30 · Magic 45 · Rare/Boss 100";
            Text(Cond, per + $"  ·  needs {(int)mg.Max}", x + 12, my + 74, 14, Ink);
            if (ui.Button("mt" + m, x + 12, my + 96, mg.On ? "On" : "Off", "", "", mg.On, 28))
            {
                if (!mg.On && b.SpiritUsed() + Gems.MetaSpirit(mg.Id) > b.Spirit) { ui.Feedback("mt" + m, false); Note("Not enough Spirit."); }
                else { mg.On = !mg.On; mg.Energy = 0; changed = true; }
            }
            string cast = "Casts: " + (mg.Spell is { } sp ? Gems.Skill(sp).Name : "nothing");
            if (ui.Button("ms" + m, x + 70, my + 96, cast, "", "", false, 28))
            {
                int cur = mg.Spell is { } s0 ? (int)s0 : -1;
                mg.Spell = (SkillId)((cur + 1) % 4); mg.Energy = 0; changed = true;
            }
        }
        // behaviour
        float bx = rx, byy = my;
        Text(Cond, "BEHAVIOUR", bx, byy - 22, 15, Dim);
        if (ui.Button("retreat", bx, byy, b.RetreatLowLife ? "Retreat below 35% life: on" : "Retreat below 35% life: off", "", "", b.RetreatLowLife, 32))
        { b.RetreatLowLife = !b.RetreatLowLife; changed = true; }
        Wrap(Cond, "Tip: set Comet to \"Trigger only\" and socket it in Cast on Critical. Pinpoint Critical on Spark makes the comets fall far more often.", bx, byy + 44, rw, 15, 19, Dim);

        if (noteT > 0) TextC(Cond, note, px + pw / 2, py + ph - 30, 17, C(0xf2d27aff));
        if (changed) b.Recalc();
    }

    void Note(string s) { note = s; noteT = 4; }

    static string Short(SupportId s) => s switch
    {
        SupportId.MultipleProjectiles => "Multi Proj", SupportId.Chain => "Chain", SupportId.Fork => "Fork", SupportId.RapidCasting => "Rapid Cast",
        SupportId.MagnifiedArea => "Magn. Area", SupportId.PinpointCritical => "Pinpoint", _ => "Shatterb.",
    };
}
