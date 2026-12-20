using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace Slices.Client;

/// <summary>Colours, fonts and batched primitive helpers.</summary>
static class Gfx
{
    public static Font Cond, Bold, Body;

    public static Color C(uint rgba) => new((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);
    public static Color A(Color c, float a) => new(c.R, c.G, c.B, (byte)Math.Clamp(a * 255, 0, 255));
    public static Color Lerp(Color a, Color b, float t) => new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)(a.A + (b.A - a.A) * t));

    public static readonly Color Ink = C(0xece6d6ff), Dim = C(0xa49d8aff), Panel = C(0x14130fe6), Edge = C(0xffffff17),
        Blue = C(0x5aa9ffff), Red = C(0xe0524fff), Good = C(0x8fd16aff), Gold = C(0xe8c872ff), Weapon = C(0xd9d3c3ff), Bad = C(0xff7a66ff);

    public readonly struct UnitCol { public readonly Color Body, Dark, Blood; public UnitCol(uint b, uint d, uint bl) { Body = C(b); Dark = C(d); Blood = C(bl); } }
    public static readonly UnitCol[,] Cols = new UnitCol[2, 11];

    static Gfx()
    {
        for (int t = 0; t < 11; t++)
        {
            Cols[0, t] = new(0x5aa9ffff, 0x1d3f66ff, 0x7a1a17ff);
            Cols[1, t] = new(0xe0524fff, 0x5c1716ff, 0x7a1a17ff);
        }
        Cols[0, 7] = new(0x7cc0ffff, 0x183a60ff, 0x7a1a17ff);
        Cols[1, 8] = new(0xff6a4dff, 0x4e130cff, 0x7a1a17ff); Cols[1, 10] = new(0xc2382fff, 0x3e0f0cff, 0x7a1a17ff);
        Cols[1, 6] = new(0xd8443fff, 0x4e1514ff, 0x7a1a17ff); Cols[0, 6] = new(0x4b98f0ff, 0x18355aff, 0x7a1a17ff);
        Cols[0, 4] = new(0x7fbdffff, 0x26476dff, 0x7a1a17ff); Cols[1, 4] = new(0xf07b6bff, 0x5e1d17ff, 0x7a1a17ff);
        Cols[0, 5] = new(0x3e8ee6ff, 0x15324fff, 0x7a1a17ff); Cols[1, 5] = new(0xc93c39ff, 0x4a1210ff, 0x7a1a17ff);
        for (int tm = 0; tm < 2; tm++)
        {
            Cols[tm, 0] = new(0x8ea36aff, 0x3d4a26ff, 0x3e4a1eff);
            Cols[tm, 1] = new(0xa9ba78ff, 0x46532aff, 0x3e4a1eff);
            Cols[tm, 2] = new(0x6f8a4fff, 0x2c3a1cff, 0x3e4a1eff);
        }
    }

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
        cps.AddRange(new[] { 0xB7, 0xD7, 0x2013, 0x2014, 0x2192, 0x2022 });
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
