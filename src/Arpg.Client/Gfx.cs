using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace Arpg.Client;

/// <summary>Colours, fonts and batched primitive helpers.</summary>
static class Gfx
{
    public static Font Cond, Bold, Body;

    public static Color C(uint rgba) => new((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);
    public static Color A(Color c, float a) => new(c.R, c.G, c.B, (byte)Math.Clamp(a * 255, 0, 255));
    public static Color Lerp(Color a, Color b, float t) => new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)(a.A + (b.A - a.A) * t));

    public static readonly Color Ink = C(0xece6d6ff), Dim = C(0xa49d8aff), Panel = C(0x14130fe6), Edge = C(0xffffff17),
        Blue = C(0x5aa9ffff), Red = C(0xe0524fff), Good = C(0x8fd16aff), Gold = C(0xe8c872ff), Weapon = C(0xd9d3c3ff), Bad = C(0xff7a66ff);

    static Font LoadEmbeddedFont(string file, int size, int[] cp)
    {
        using var st = typeof(Gfx).Assembly.GetManifestResourceStream("fonts/" + file) ?? throw new FileNotFoundException("Embedded font missing", file);
        var bytes = new byte[st.Length];
        st.ReadExactly(bytes);
        return LoadFontFromMemory(".ttf", bytes, size, cp, cp.Length);
    }

    public static void LoadFonts()
    {
        // ASCII plus the few typographic glyphs the UI uses (middle dot, times, dashes, arrow, bullet).
        var cps = new List<int>();
        for (int c = 32; c < 127; c++) cps.Add(c);
        cps.AddRange(new[] { 0xB7, 0xBB, 0xD7, 0x2013, 0x2014, 0x2192, 0x2022 });
        int[] cp = cps.ToArray();
        Cond = LoadEmbeddedFont("BarlowCondensed-SemiBold.ttf", 64, cp);
        Bold = LoadEmbeddedFont("BarlowCondensed-Bold.ttf", 96, cp);
        Body = LoadEmbeddedFont("Barlow-Medium.ttf", 48, cp);
        foreach (var f in new[] { Cond, Bold, Body }) SetTextureFilter(f.Texture, TextureFilter.Bilinear);
    }

    public static void Text(Font f, string s, float x, float y, float size, Color c) => DrawTextEx(f, s, new Vector2(MathF.Round(x), MathF.Round(y)), size, 0, c);
    public static float Measure(Font f, string s, float size) => MeasureTextEx(f, s, size, 0).X;
    public static void TextC(Font f, string s, float cx, float y, float size, Color c) => Text(f, s, cx - Measure(f, s, size) / 2, y, size, c);

    /// <summary>Greedy word wrap; returns the height used.</summary>
    public static float Wrap(Font f, string s, float x, float y, float w, float size, float lh, Color c, bool draw = true)
    {
        var words = s.Split(' ');
        string line = ""; float yy = y;
        foreach (var word in words)
        {
            string t = line.Length == 0 ? word : line + " " + word;
            if (Measure(f, t, size) > w && line.Length > 0) { if (draw) Text(f, line, x, yy, size, c); yy += lh; line = word; }
            else line = t;
        }
        if (line.Length > 0) { if (draw) Text(f, line, x, yy, size, c); yy += lh; }
        return yy - y;
    }

    // ---- batched ellipse (rotated) through rlgl ----
    public static void Ellipse(float x, float y, float rx, float ry, float rot, Color c, int seg = 12)
    {
        Rlgl.CheckRenderBatchLimit(seg * 3);
        Rlgl.Begin(DrawMode.Triangles);
        Rlgl.Color4ub(c.R, c.G, c.B, c.A);
        float cr = MathF.Cos(rot), sr = MathF.Sin(rot);
        float px = x + cr * rx, py = y + sr * rx;
        for (int k = 1; k <= seg; k++)
        {
            float a = k * MathF.Tau / seg, ex = MathF.Cos(a) * rx, ey = MathF.Sin(a) * ry;
            float nx = x + cr * ex - sr * ey, ny = y + sr * ex + cr * ey;
            Rlgl.Vertex2f(x, y); Rlgl.Vertex2f(nx, ny); Rlgl.Vertex2f(px, py);
            px = nx; py = ny;
        }
        Rlgl.End();
    }

    public static void Rect(float x, float y, float w, float h, Color c) => DrawRectangleRec(new Rectangle(x, y, w, h), c);
    public static void Round(float x, float y, float w, float h, float radius, Color c) =>
        DrawRectangleRounded(new Rectangle(x, y, w, h), Math.Clamp(radius * 2 / MathF.Min(w, h), 0, 1), 6, c);
    public static void RoundLine(float x, float y, float w, float h, float radius, float thick, Color c) =>
        DrawRectangleRoundedLinesEx(new Rectangle(x, y, w, h), Math.Clamp(radius * 2 / MathF.Min(w, h), 0, 1), 6, thick, c);
    public static void Line(float x0, float y0, float x1, float y1, float w, Color c) => DrawLineEx(new Vector2(x0, y0), new Vector2(x1, y1), w, c);
}

/// <summary>Damped spring used for UI motion: overshoots a little, settles fast.</summary>
struct Spring
{
    public float V, Vel, Target;
    public Spring(float v) { V = v; Target = v; Vel = 0; }
    public void Update(float dt, float k = 420, float c = 17)
    {
        int n = Math.Max(1, (int)MathF.Ceiling(dt / 0.008f)); float h = dt / n;
        for (int i = 0; i < n; i++) { Vel += (-k * (V - Target) - c * Vel) * h; V += Vel * h; }
    }
}
