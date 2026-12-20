using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static Slices.Client.Gfx;

namespace Slices.Client;

/// <summary>
/// Small immediate-mode UI with persistent springs per widget id. Buttons squash on press and
/// spring back with a slight overshoot (no hold buttons, no spinners). A refused action nudges sideways.
/// </summary>
sealed class Ui
{
    sealed class W { public Spring Scale = new(1), Nudge = new(0), Hover = new(0); }
    readonly Dictionary<string, W> widgets = new();
    public Audio Audio = null!;
    public bool MouseOverUi;
    Vector2 mouse; bool pressed, released, down;
    string? armed;

    W Get(string id) { if (!widgets.TryGetValue(id, out var w)) widgets[id] = w = new W(); return w; }

    public void Begin(float dt)
    {
        mouse = GetMousePosition();
        pressed = IsMouseButtonPressed(MouseButton.Left); released = IsMouseButtonReleased(MouseButton.Left); down = IsMouseButtonDown(MouseButton.Left);
        MouseOverUi = false;
        foreach (var w in widgets.Values) { w.Scale.Target = 1; w.Scale.Update(dt); w.Nudge.Target = 0; w.Nudge.Update(dt, 900, 22); w.Hover.Update(dt, 600, 40); }
    }

    public bool Hit(Rectangle r) => CheckCollisionPointRec(mouse, r);
    public void Block(Rectangle r) { if (Hit(r)) MouseOverUi = true; }

    /// <summary>Plays the feedback for a button by id (also used for keyboard shortcuts).</summary>
    public void Feedback(string id, bool ok)
    {
        var w = Get(id);
        if (ok) { w.Scale.V = 0.9f; w.Scale.Vel = 0; } else { w.Nudge.Vel = -520; }
        Audio.Ui(ok);
    }

    public float ButtonWidth(string label, string key, string cost)
    {
        float w = 28 + Measure(Cond, label, 18);
        if (cost.Length > 0) w += 8 + Measure(Body, cost, 14);
        if (key.Length > 0) w += 8 + KeyW(key);
        return w;
    }
    static float KeyW(string key) => Measure(Body, key.ToUpperInvariant(), 11) + 9;

    /// <summary>Draws a button; returns true when clicked (released over it after pressing on it).</summary>
    public bool Button(string id, float x, float y, string label, string key = "", string cost = "", bool active = false, float h = 44)
    {
        var w = Get(id);
        float bw = ButtonWidth(label, key, cost);
        var r = new Rectangle(x, y, bw, h);
        bool over = Hit(r);
        if (over) MouseOverUi = true;
        w.Hover.Target = over ? 1 : 0;
        if (over && pressed) { armed = id; w.Scale.Target = 0.93f; }
        if (armed == id && down && over) w.Scale.V = MathF.Min(w.Scale.V, 0.95f);
        bool click = false;
        if (released && armed == id) { armed = null; if (over) click = true; }

        float s = w.Scale.V, cx = x + bw / 2 + w.Nudge.V * 0.02f, cy = y + h / 2, sw = bw * s, sh = h * s;
        float hx = cx - sw / 2, hy = cy - sh / 2;
        var bg = active ? C(0x203247ff) : Lerp(C(0x2a2820ff), C(0x353227ff), w.Hover.V);
        var edge = active ? Blue : Lerp(new Color(255, 255, 255, 31), new Color(255, 255, 255, 51), w.Hover.V);
        Round(hx, hy, sw, sh, 6 * s, bg);
        RoundLine(hx, hy, sw, sh, 6 * s, 1, edge);
        float tx = hx + 14 * s, ts = 18 * s;
        Text(Cond, label, tx, cy - ts * 0.55f, ts, Ink); tx += Measure(Cond, label, ts) + 8 * s;
        if (cost.Length > 0) { Text(Body, cost, tx, cy - 8 * s, 14 * s, Gold); tx += Measure(Body, cost, 14 * s) + 8 * s; }
        if (key.Length > 0)
        {
            string k = key.ToUpperInvariant(); float kw = KeyW(key) * s;
            RoundLine(tx, cy - 9 * s, kw, 18 * s, 3, 1, new Color(255, 255, 255, 40));
            Text(Body, k, tx + 4.5f * s, cy - 6.5f * s, 11 * s, Dim);
        }
        return click;
    }

    public void Panel(float x, float y, float w, float h, float radius = 6)
    {
        Round(x, y, w, h, radius, Gfx.Panel);
        RoundLine(x, y, w, h, radius, 1, Edge);
        Block(new Rectangle(x, y, w, h));
    }

    /// <summary>A clickable card that springs like a button.</summary>
    public bool Card(string id, Rectangle r, Action<Rectangle> draw)
    {
        var w = Get(id);
        bool over = Hit(r);
        w.Hover.Target = over ? 1 : 0;
        if (over && pressed) armed = id;
        if (armed == id && down && over) w.Scale.V = MathF.Min(w.Scale.V, 0.97f);
        bool click = false;
        if (released && armed == id) { armed = null; if (over) click = true; }
        float s = w.Scale.V;
        var rr = new Rectangle(r.X + r.Width * (1 - s) / 2, r.Y + r.Height * (1 - s) / 2, r.Width * s, r.Height * s);
        Round(rr.X, rr.Y, rr.Width, rr.Height, 8, C(0x1f1d17ff));
        draw(rr);
        RoundLine(rr.X, rr.Y, rr.Width, rr.Height, 8, 1, Lerp(new Color(255, 255, 255, 23), new Color(255, 255, 255, 64), w.Hover.V));
        if (click) { w.Scale.V = 0.95f; Audio.Ui(true); }
        return click;
    }
}
