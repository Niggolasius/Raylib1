using System.Numerics;
using Arpg.Core;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static Arpg.Client.Gfx;

namespace Arpg.Client;

/// <summary>
/// 3D view of an area. The simulation is a flat plane (sim x,y = world x,z). Everything is drawn with GPU instancing
/// (one draw call per mesh and colour) through a lit shader with a sun, a sky term and up to 24 point lights,
/// and glowing things go through an unlit additive pass.
/// </summary>
sealed unsafe class Renderer
{
    const string Vs = @"#version 330
in vec3 vertexPosition;
in vec3 vertexNormal;
in mat4 instanceTransform;
uniform mat4 mvp;
out vec3 fragNormal;
out vec3 fragPos;
void main() {
    vec4 wp = instanceTransform * vec4(vertexPosition, 1.0);
    fragNormal = normalize(mat3(instanceTransform) * vertexNormal);
    fragPos = wp.xyz;
    gl_Position = mvp * wp;
}";
    const string Fs = @"#version 330
in vec3 fragNormal;
in vec3 fragPos;
uniform vec4 colDiffuse;
uniform vec3 sunDir;
uniform vec3 sunCol;
uniform vec3 skyCol;
uniform vec3 groundCol;
uniform vec4 lightPos[24];
uniform vec4 lightCol[24];
uniform int lightCount;
uniform vec3 focus;
uniform float darkness;
out vec4 finalColor;
void main() {
    vec3 n = normalize(fragNormal);
    vec3 alb = colDiffuse.rgb;
    float hemi = 0.5 + 0.5 * n.y;
    vec3 c = alb * mix(groundCol, skyCol, hemi);
    c += alb * sunCol * max(dot(n, -sunDir), 0.0);
    // height shading: lower parts slightly darker reads as contact shadow
    c *= clamp(0.72 + fragPos.y * 0.012, 0.72, 1.06);
    for (int i = 0; i < lightCount; i++) {
        vec3 d = lightPos[i].xyz - fragPos;
        float dist = length(d);
        float r = lightPos[i].w;
        float att = clamp(1.0 - dist / r, 0.0, 1.0);
        att *= att;
        float lam = max(dot(n, d / max(dist, 0.001)), 0.0) * 0.75 + 0.25;
        c += alb * lightCol[i].rgb * lightCol[i].a * att * lam;
    }
    // caves fade to black away from the mage
    float fd = length(fragPos.xz - focus.xz);
    c *= mix(1.0, clamp(1.25 - fd / 900.0, 0.0, 1.0), darkness);
    finalColor = vec4(c, colDiffuse.a);
}";
    const string GlowFs = @"#version 330
in vec3 fragNormal;
in vec3 fragPos;
uniform vec4 colDiffuse;
out vec4 finalColor;
void main() { finalColor = colDiffuse; }";

    public enum Mm { Cyl, Sphere, Cube, Cone, Disc, Torus, Count }
    readonly Mesh[] meshes = new Mesh[(int)Mm.Count];
    Material mat, glowMat;
    Shader shader, glowShader;
    int locLightPos, locLightCol, locLightCount, locFocus, locDark, locSun, locSunCol, locSky, locGround;

    sealed class Batch { public Matrix4x4[] Buf = new Matrix4x4[64]; public int N, Used; }
    int frame;
    readonly Dictionary<(int mesh, uint col), Batch> lit = new(), glow = new(), core = new();
    readonly List<(int mesh, uint col)> litOrder = new(), glowOrder = new(), coreOrder = new();

    public Camera3D Cam;
    public float Dist = 760, Pitch = 55 * MathF.PI / 180;
    float tx, ty, tdist = 760;

    // lights
    readonly Vector4[] lpos = new Vector4[24], lcol = new Vector4[24];
    readonly List<(Vector4 p, Vector4 c, float score)> lightCand = new(128);

    public void Init()
    {
        shader = LoadShaderFromMemory(Vs, Fs);
        Setup(ref shader);
        glowShader = LoadShaderFromMemory(Vs, GlowFs);
        Setup(ref glowShader);
        locLightPos = GetShaderLocation(shader, "lightPos"); locLightCol = GetShaderLocation(shader, "lightCol");
        locLightCount = GetShaderLocation(shader, "lightCount"); locFocus = GetShaderLocation(shader, "focus"); locDark = GetShaderLocation(shader, "darkness");
        locSun = GetShaderLocation(shader, "sunDir"); locSunCol = GetShaderLocation(shader, "sunCol"); locSky = GetShaderLocation(shader, "skyCol"); locGround = GetShaderLocation(shader, "groundCol");
        mat = LoadMaterialDefault(); mat.Shader = shader;
        glowMat = LoadMaterialDefault(); glowMat.Shader = glowShader;
        meshes[(int)Mm.Cyl] = GenMeshCylinder(1, 1, 14);
        meshes[(int)Mm.Sphere] = GenMeshSphere(1, 10, 14);
        meshes[(int)Mm.Cube] = GenMeshCube(1, 1, 1);
        meshes[(int)Mm.Cone] = GenMeshCone(1, 1, 12);
        meshes[(int)Mm.Disc] = GenMeshCylinder(1, 0.02f, 28);
        meshes[(int)Mm.Torus] = GenMeshTorus(0.1f, 2.2f, 32, 6);
    }

    static void Setup(ref Shader s)
    {
        s.Locs[(int)ShaderLocationIndex.MatrixMvp] = GetShaderLocation(s, "mvp");
        s.Locs[(int)ShaderLocationIndex.ColorDiffuse] = GetShaderLocation(s, "colDiffuse");
        s.Locs[(int)ShaderLocationIndex.VertexInstanceTransform] = GetShaderLocationAttrib(s, "instanceTransform");
    }

    float lightScale = 1;
    public void SetBiome(Biome b)
    {
        bool sun = b == Biome.SunlitTemple;
        lightScale = sun ? 0.4f : 1f; // in daylight, spell lights tint rather than blow out
        var sd = Vector3.Normalize(sun ? new Vector3(-0.5f, -1f, -0.45f) : new Vector3(0.3f, -1f, -0.2f));
        SetShaderValue(shader, locSun, sd, ShaderUniformDataType.Vec3);
        SetShaderValue(shader, locSunCol, sun ? new Vector3(0.62f, 0.54f, 0.42f) : new Vector3(0.10f, 0.12f, 0.2f), ShaderUniformDataType.Vec3);
        SetShaderValue(shader, locSky, sun ? new Vector3(0.50f, 0.53f, 0.60f) : new Vector3(0.10f, 0.11f, 0.17f), ShaderUniformDataType.Vec3);
        SetShaderValue(shader, locGround, sun ? new Vector3(0.30f, 0.25f, 0.20f) : new Vector3(0.05f, 0.05f, 0.08f), ShaderUniformDataType.Vec3);
        SetShaderValue(shader, locDark, sun ? 0f : 1f, ShaderUniformDataType.Float);
    }

    // ---------------- batching ----------------
    public static Matrix4x4 T(float sx, float sy, float sz, float yaw, float x, float y, float z) =>
        Matrix4x4.Transpose(Matrix4x4.CreateScale(sx, sy, sz) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(x, y, z));

    public void Add(Mm mesh, Color c, in Matrix4x4 m) => Push(lit, litOrder, mesh, c, m);
    public void Glow(Mm mesh, Color c, in Matrix4x4 m) => Push(glow, glowOrder, mesh, c, m);
    /// <summary>Unlit, opaque: bright spell cores that must read on any floor, light or dark.</summary>
    public void Core(Mm mesh, Color c, in Matrix4x4 m) => Push(core, coreOrder, mesh, c, m);
    public void CoreN(Mm mesh, Color c, in Matrix4x4 numericsMatrix) => Push(core, coreOrder, mesh, c, Matrix4x4.Transpose(numericsMatrix));
    public void AddN(Mm mesh, Color c, in Matrix4x4 numericsMatrix) => Push(lit, litOrder, mesh, c, Matrix4x4.Transpose(numericsMatrix));
    public void GlowN(Mm mesh, Color c, in Matrix4x4 numericsMatrix) => Push(glow, glowOrder, mesh, c, Matrix4x4.Transpose(numericsMatrix));

    void Push(Dictionary<(int, uint), Batch> d, List<(int, uint)> order, Mm mesh, Color c, in Matrix4x4 m)
    {
        // colours are quantised so tints and fades share batches (bounded draw calls)
        uint q = (uint)((c.R & 0xF8) << 24 | (c.G & 0xF8) << 16 | (c.B & 0xF8) << 8 | (c.A & 0xF0 | (c.A >> 4)));
        var key = ((int)mesh, q);
        if (!d.TryGetValue(key, out var b)) { b = new Batch(); d[key] = b; order.Add(key); }
        if (b.N == b.Buf.Length) Array.Resize(ref b.Buf, b.N * 2);
        b.Buf[b.N++] = m;
        b.Used = frame;
    }

    void Prune(Dictionary<(int, uint), Batch> d, List<(int, uint)> order)
    {
        for (int i = order.Count - 1; i >= 0; i--)
            if (frame - d[order[i]].Used > 240) { d.Remove(order[i]); order.RemoveAt(i); }
    }

    void Flush(Dictionary<(int, uint), Batch> d, List<(int, uint)> order, Material m)
    {
        foreach (var key in order)
        {
            var b = d[key];
            if (b.N == 0) continue;
            uint c = key.Item2;
            m.Maps[0].Color = new Color((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
            DrawMeshInstanced(meshes[key.Item1], m, b.Buf, b.N);
            b.N = 0;
        }
    }

    public void Light(float x, float y, float z, float radius, Color c, float intensity, float priority = 0)
    {
        var p = new Vector4(x, y, z, radius);
        float d = M.Dist(x, z, tx, ty);
        lightCand.Add((p, new Vector4(c.R / 255f, c.G / 255f, c.B / 255f, intensity * lightScale), priority * 1000 - d + radius * 0.3f));
    }

    // ---------------- camera ----------------
    public void Zoom(float wheel) => tdist = Math.Clamp(tdist * MathF.Exp(-wheel * 0.12f), 420, 1500);

    public void UpdateCamera(float followX, float followY, float k)
    {
        tx += (followX - tx) * k; ty += (followY - ty) * k; Dist += (tdist - Dist) * k;
        var target = new Vector3(tx, 0, ty);
        Cam = new Camera3D(target + new Vector3(0, MathF.Sin(Pitch) * Dist, MathF.Cos(Pitch) * Dist), target, Vector3.UnitY, 38, CameraProjection.Perspective);
    }
    public void Snap(float x, float y) { tx = x; ty = y; Dist = tdist; UpdateCamera(x, y, 1); }

    public Vector2 Pick(Vector2 screen)
    {
        var ray = GetScreenToWorldRay(screen, Cam);
        if (MathF.Abs(ray.Direction.Y) < 1e-4f) return new Vector2(tx, ty);
        float t = -ray.Position.Y / ray.Direction.Y;
        var p = ray.Position + ray.Direction * t;
        return new Vector2(p.X, p.Z);
    }

    public Rectangle GroundView(int sw, int sh)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        Span<Vector2> cs = stackalloc Vector2[] { new(0, 0), new(sw, 0), new(0, sh), new(sw, sh) };
        foreach (var s in cs)
        {
            var p = Pick(s); x0 = MathF.Min(x0, p.X); y0 = MathF.Min(y0, p.Y); x1 = MathF.Max(x1, p.X); y1 = MathF.Max(y1, p.Y);
        }
        return new Rectangle(x0 - 80, y0 - 120, x1 - x0 + 160, y1 - y0 + 200);
    }

    // ---------------- frame ----------------
    public struct Ring { public float X, Y, R0, R1, A0, A1; public Color C; public int Seg; public bool Add; }
    public readonly List<Ring> Rings = new(256);
    public void RingAt(float x, float y, float r0, float r1, Color c, bool additive = false, float a0 = 0, float a1 = MathF.Tau, int seg = 40) =>
        Rings.Add(new Ring { X = x, Y = y, R0 = MathF.Max(0, r0), R1 = r1, A0 = a0, A1 = a1, C = c, Seg = seg, Add = additive });

    public void Begin()
    {
        frame++;
        if (frame % 120 == 0) { Prune(lit, litOrder); Prune(glow, glowOrder); Prune(core, coreOrder); }
        lightCand.Clear();
        Rings.Clear();
    }

    public void Render(World w, Fx fx, float al, in Rectangle view, float time)
    {
        var map = w.Map;
        float mx = w.PX + (w.X - w.PX) * al, my = w.PY + (w.Y - w.PY) * al;

        DrawMap(map, view, mx, my, time);
        DrawProps(map, view, time);
        Characters.DrawMage(this, w, al, time);
        Characters.DrawMobs(this, w, al, view, time);
        Spells.Draw(this, w, fx, al, view, time);
        fx.Draw(this, view);

        // lights: pick the 24 most important
        lightCand.Sort((a, b) => b.score.CompareTo(a.score));
        int n = Math.Min(24, lightCand.Count);
        for (int i = 0; i < n; i++) { lpos[i] = lightCand[i].p; lcol[i] = lightCand[i].c; }
        fixed (Vector4* pp = lpos) SetShaderValueV(shader, locLightPos, pp, ShaderUniformDataType.Vec4, 24);
        fixed (Vector4* pc = lcol) SetShaderValueV(shader, locLightCol, pc, ShaderUniformDataType.Vec4, 24);
        SetShaderValue(shader, locLightCount, n, ShaderUniformDataType.Int);
        SetShaderValue(shader, locFocus, new Vector3(mx, 0, my), ShaderUniformDataType.Vec3);

        Rlgl.SetClipPlanes(8, Dist * 3 + 3000);
        BeginMode3D(Cam);
        Rlgl.DisableBackfaceCulling();
        Flush(lit, litOrder, mat);
        Flush(core, coreOrder, glowMat);
        // ground rings and telegraphs: alpha blended, then additive ones
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        foreach (var r in Rings) if (!r.Add) GroundRing(r.X, r.Y, r.R0, r.R1, r.A0, r.A1, r.C, r.Seg);
        Rlgl.DrawRenderBatchActive();
        BeginBlendMode(BlendMode.Additive);
        foreach (var r in Rings) if (r.Add) GroundRing(r.X, r.Y, r.R0, r.R1, r.A0, r.A1, r.C, r.Seg, 1.2f);
        Rlgl.DrawRenderBatchActive();
        EndBlendMode();
        Rlgl.EnableDepthMask();
        // glow pass: additive, no depth write, still depth-tested so walls hide it
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        BeginBlendMode(BlendMode.Additive);
        Flush(glow, glowOrder, glowMat);
        Rlgl.DrawRenderBatchActive();
        EndBlendMode();
        Rlgl.EnableDepthMask();
        EndMode3D();
    }

    // ---------------- map ----------------
    static uint Hash(int x, int y) { uint h = (uint)(x * 73856093 ^ y * 19349663); h ^= h >> 13; h *= 0x5bd1e995; return h ^ (h >> 15); }

    void DrawMap(Map map, in Rectangle view, float mx, float my, float time)
    {
        bool sun = map.Biome == Biome.SunlitTemple;
        int x0 = Math.Max(0, (int)(view.X / Map.Tile)), x1 = Math.Min(Map.W - 1, (int)((view.X + view.Width) / Map.Tile));
        int y0 = Math.Max(0, (int)(view.Y / Map.Tile)), y1 = Math.Min(Map.H - 1, (int)((view.Y + view.Height) / Map.Tile));
        var floorA = sun ? C(0xd8c49cff) : C(0x3c4460ff);
        var floorB = sun ? C(0xcdb68bff) : C(0x353c56ff);
        var floorC = sun ? C(0xe2d0aaff) : C(0x434a68ff);
        var grass = sun ? C(0x8fae5aff) : C(0x2a3a4aff);
        var wall = sun ? C(0xc8aa7cff) : C(0x3b3a4cff);
        var wallDark = sun ? C(0xb3946aff) : C(0x323142ff);
        var cap = sun ? C(0xd9c69cff) : C(0x5a5478ff);
        var canopy = C(0x4f7a34ff); var canopy2 = C(0x5f8a3cff); var canopy3 = C(0x46702eff);
        const float t = Map.Tile;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float cx = (x + 0.5f) * t, cy = (y + 0.5f) * t;
                uint h = Hash(x, y);
                if (!map.Solid(x, y))
                {
                    bool edge = map.Solid(x + 1, y) || map.Solid(x - 1, y) || map.Solid(x, y + 1) || map.Solid(x, y - 1);
                    var c = (h & 7) switch { 0 => floorC, 1 or 2 or 3 => floorB, _ => floorA };
                    if (sun && edge && (h >> 8) % 3 == 0) c = grass;
                    // temple floor is laid in slabs with thin gaps; cave floor is uneven
                    float gap = sun ? 0.9f : 0.4f, hgt = sun ? 6 : 6 + ((h >> 4) & 3);
                    Add(Mm.Cube, c, T(t - gap, hgt, t - gap, 0, cx, -hgt / 2, cy));
                    continue;
                }
                bool near = !map.Solid(x + 1, y) || !map.Solid(x - 1, y) || !map.Solid(x, y + 1) || !map.Solid(x, y - 1) ||
                            !map.Solid(x + 1, y + 1) || !map.Solid(x - 1, y - 1) || !map.Solid(x - 1, y + 1) || !map.Solid(x + 1, y - 1);
                float H = sun ? 58 : 62 + (h % 22);
                // cutaway: walls between camera and mage drop low so the mage stays visible
                float dz = cy - my, dx = MathF.Abs(cx - mx);
                if (dz > 0 && dz < 260 && dx < 220) H = MathF.Min(H, 10 + dz * 0.05f);
                if (!near)
                {
                    if (sun)
                    {
                        // the temple sits in a jungle: the solid rock is covered by canopy
                        var g = (h & 3) switch { 0 => canopy2, 1 => canopy3, _ => canopy };
                        Add(Mm.Cube, g, T(t, H, t, 0, cx, H / 2, cy));
                        if ((h >> 5) % 5 == 0) { float ts = 18 + (h >> 9) % 14; Add(Mm.Sphere, (h >> 3 & 1) == 0 ? canopy2 : C(0x6a9640ff), T(ts, ts * 0.8f, ts, 0, cx + ((h >> 11) % 9) - 4, H + ts * 0.4f, cy)); }
                    }
                    else Add(Mm.Cube, wallDark, T(t, H, t, 0, cx, H / 2, cy));
                    continue;
                }
                Add(Mm.Cube, (h & 1) == 0 ? wall : wallDark, T(t, H, t, 0, cx, H / 2, cy));
                Add(Mm.Cube, cap, T(t + (sun ? 2 : 0.5f), sun ? 4 : 3, t + (sun ? 2 : 0.5f), 0, cx, H + (sun ? 2 : 1.5f), cy));
            }
    }

    void DrawProps(Map map, in Rectangle view, float time)
    {
        bool sun = map.Biome == Biome.SunlitTemple;
        foreach (var p in map.Props)
        {
            if (p.X < view.X || p.X > view.X + view.Width || p.Y < view.Y || p.Y > view.Y + view.Height) continue;
            float s = p.S;
            if (sun)
            {
                switch (p.Kind)
                {
                    case 0: // broken column
                        Add(Mm.Cyl, C(0xe8dcc0ff), T(6 * s, 26 * s, 6 * s, 0, p.X, 0, p.Y));
                        Add(Mm.Cube, C(0xdccfb0ff), T(15 * s, 4, 15 * s, p.Rot, p.X, 0, p.Y));
                        break;
                    case 1: // urn
                        Add(Mm.Sphere, C(0xb8683eff), T(6 * s, 7 * s, 6 * s, 0, p.X, 6 * s, p.Y));
                        Add(Mm.Cyl, C(0xa45a34ff), T(3 * s, 4 * s, 3 * s, 0, p.X, 11 * s, p.Y));
                        break;
                    case 2: // bush
                        Add(Mm.Sphere, C(0x6f9a46ff), T(11 * s, 8 * s, 11 * s, p.Rot, p.X, 5 * s, p.Y));
                        Add(Mm.Sphere, C(0x7fae52ff), T(7 * s, 6 * s, 7 * s, p.Rot, p.X + 5 * s, 8 * s, p.Y - 3 * s));
                        break;
                    case 3: // grass tuft
                        Add(Mm.Cone, C(0x8db85aff), T(3 * s, 7 * s, 3 * s, 0, p.X, 0, p.Y));
                        Add(Mm.Cone, C(0x7aa64cff), T(2.5f * s, 6 * s, 2.5f * s, 0, p.X + 3, 0, p.Y + 2));
                        break;
                    default: // flowers
                        var fc = ((int)(p.Rot * 10) % 3) switch { 0 => C(0xf2e37aff), 1 => C(0xf29ab8ff), _ => C(0xffffffff) };
                        Add(Mm.Sphere, fc, T(1.8f, 1.8f, 1.8f, 0, p.X, 3, p.Y));
                        Add(Mm.Sphere, fc, T(1.6f, 1.6f, 1.6f, 0, p.X + 4, 2.5f, p.Y + 3));
                        Add(Mm.Sphere, fc, T(1.6f, 1.6f, 1.6f, 0, p.X - 3, 2.5f, p.Y + 4));
                        break;
                }
            }
            else
            {
                switch (p.Kind)
                {
                    case 0:
                    case 1:
                    case 2:
                    {
                        // crystal cluster: glows, and every few cast real light
                        var cc = p.Kind == 0 ? C(0x5fe3ffff) : p.Kind == 1 ? C(0xc77dffff) : C(0x7affc9ff);
                        float pulse = 0.8f + 0.2f * MathF.Sin(time * 1.7f + p.Rot * 5);
                        for (int k = 0; k < 3; k++)
                        {
                            float a = p.Rot + k * 2.1f;
                            var m = Matrix4x4.CreateScale(3.5f * s, (16 - k * 4) * s, 3.5f * s) * Matrix4x4.CreateRotationZ(0.35f * (k - 1)) * Matrix4x4.CreateRotationY(a)
                                    * Matrix4x4.CreateTranslation(p.X + MathF.Cos(a) * 3, 0, p.Y + MathF.Sin(a) * 3);
                            AddN(Mm.Cone, Lerp(cc, Color.White, 0.25f), m);
                            GlowN(Mm.Cone, A(cc, 0.35f * pulse), Matrix4x4.CreateScale(1.25f, 1.08f, 1.25f) * m);
                        }
                        if (((int)(p.Rot * 100)) % 3 == 0) Light(p.X, 14, p.Y, 150 * s, cc, 0.9f * pulse);
                        break;
                    }
                    case 3:
                        Add(Mm.Sphere, C(0x4a4a5cff), T(5 * s, 3 * s, 4 * s, p.Rot, p.X, 1, p.Y));
                        break;
                    default:
                        Add(Mm.Cyl, C(0x8a86a0ff), T(1, 5 * s, 1, 0, p.X, 0, p.Y));
                        Glow(Mm.Sphere, A(C(0x9affd8ff), 0.8f), T(3 * s, 1.8f * s, 3 * s, 0, p.X, 5 * s, p.Y));
                        break;
                }
            }
        }
    }

    public static void GroundRing(float x, float y, float r0, float r1, float a0, float a1, Color c, int seg, float h = 0.8f)
    {
        Rlgl.CheckRenderBatchLimit(seg * 6);
        Rlgl.Begin(DrawMode.Triangles);
        Rlgl.Color4ub(c.R, c.G, c.B, c.A);
        for (int k = 0; k < seg; k++)
        {
            float t0 = a0 + (a1 - a0) * k / seg, t1 = a0 + (a1 - a0) * (k + 1) / seg;
            float c0 = MathF.Cos(t0), s0 = MathF.Sin(t0), c1 = MathF.Cos(t1), s1 = MathF.Sin(t1);
            Rlgl.Vertex3f(x + c0 * r0, h, y + s0 * r0); Rlgl.Vertex3f(x + c0 * r1, h, y + s0 * r1); Rlgl.Vertex3f(x + c1 * r1, h, y + s1 * r1);
            Rlgl.Vertex3f(x + c0 * r0, h, y + s0 * r0); Rlgl.Vertex3f(x + c1 * r1, h, y + s1 * r1); Rlgl.Vertex3f(x + c1 * r0, h, y + s1 * r0);
        }
        Rlgl.End();
    }
}
