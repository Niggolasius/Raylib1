using System.Numerics;
using Raylib_cs;
using Slices.Core;
using static Raylib_cs.Raylib;
using static Slices.Client.Gfx;

namespace Slices.Client;

/// <summary>
/// 3D view for the Warlord raid slice. The simulation stays on a flat plane (sim x,y = world x,z);
/// this renderer only lifts it into 3D. Units are placeholder primitives drawn with GPU instancing,
/// one draw call per mesh and colour.
/// </summary>
sealed unsafe class Renderer3D
{
    const string Vs = @"#version 330
in vec3 vertexPosition;
in vec3 vertexNormal;
in mat4 instanceTransform;
uniform mat4 mvp;
out vec3 fragNormal;
out float fragHeight;
void main() {
    vec4 wp = instanceTransform * vec4(vertexPosition, 1.0);
    fragNormal = normalize(mat3(instanceTransform) * vertexNormal);
    fragHeight = wp.y;
    gl_Position = mvp * wp;
}";
    const string Fs = @"#version 330
in vec3 fragNormal;
in float fragHeight;
uniform vec4 colDiffuse;
uniform vec3 lightDir;
out vec4 finalColor;
void main() {
    vec3 n = normalize(fragNormal);
    float d = max(dot(n, -lightDir), 0.0);
    float hemi = 0.5 + 0.5 * n.y;
    float ao = clamp(0.55 + fragHeight * 0.05, 0.55, 1.0);
    vec3 c = colDiffuse.rgb * (0.34 + 0.30 * hemi * ao + 0.62 * d);
    c += vec3(1.0, 0.92, 0.8) * pow(max(dot(reflect(lightDir, n), vec3(0.0, 0.8, 0.6)), 0.0), 12.0) * 0.12;
    finalColor = vec4(c, colDiffuse.a);
}";

    enum M { Cyl, Sphere, Cube, Cone, Disc, Torus, Coin, Count }
    readonly Mesh[] meshes = new Mesh[(int)M.Count];
    Material mat;
    Shader shader;
    Model groundModel;
    bool groundLoaded;

    sealed class Batch { public Matrix4x4[] Buf = new Matrix4x4[256]; public int N; }
    readonly Dictionary<(int mesh, uint col), Batch> batches = new();
    readonly List<(int mesh, uint col)> order = new();

    public Camera3D Cam;
    public float Dist = 900, Pitch = 56 * MathF.PI / 180;
    public bool TopDown;
    float tx, ty, tdist = 900;
    readonly Random rng = new();

    // static decoration
    readonly List<(M mesh, Color col, Matrix4x4 m)> props = new();
    readonly List<(float x, float y)> fires = new();

    public void Init()
    {
        shader = LoadShaderFromMemory(Vs, Fs);
        shader.Locs[(int)ShaderLocationIndex.MatrixMvp] = GetShaderLocation(shader, "mvp");
        shader.Locs[(int)ShaderLocationIndex.ColorDiffuse] = GetShaderLocation(shader, "colDiffuse");
        shader.Locs[(int)ShaderLocationIndex.VertexInstanceTransform] = GetShaderLocationAttrib(shader, "instanceTransform");
        var ld = Vector3.Normalize(new Vector3(-0.45f, -1f, -0.35f));
        SetShaderValue(shader, GetShaderLocation(shader, "lightDir"), ld, ShaderUniformDataType.Vec3);
        mat = LoadMaterialDefault(); mat.Shader = shader;
        meshes[(int)M.Cyl] = GenMeshCylinder(1, 1, 12);
        meshes[(int)M.Sphere] = GenMeshSphere(1, 8, 12);
        meshes[(int)M.Cube] = GenMeshCube(1, 1, 1);
        meshes[(int)M.Cone] = GenMeshCone(1, 1, 10);
        meshes[(int)M.Disc] = GenMeshCylinder(1, 0.02f, 18);
        meshes[(int)M.Torus] = GenMeshTorus(0.12f, 2.2f, 24, 6);
        meshes[(int)M.Coin] = GenMeshCylinder(1, 0.28f, 14);
    }

    public void Reset(Sim sim, Raid raid, Texture2D groundTex)
    {
        if (groundLoaded) UnloadModel(groundModel);
        groundModel = LoadModelFromMesh(GenMeshPlane(sim.WW, sim.WH, 1, 1));
        SetMaterialTexture(ref groundModel, 0, MaterialMapIndex.Albedo, ref groundTex);
        groundLoaded = true;
        tx = raid.CamX; ty = raid.CamY; tdist = Dist = 900;
        BuildProps(sim, raid);
        UpdateCamera(0, raid.CamX, raid.CamY, 1);
    }

    void BuildProps(Sim sim, Raid raid)
    {
        props.Clear(); fires.Clear();
        var r = new Random(11);
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        var cloth = new[] { C(0x6b5a44ff), C(0x5e4b3aff), C(0x7a6a52ff) };
        foreach (var c in raid.Camps)
        {
            int tents = c.Fortress ? 10 : 3 + (int)(c.R / 40);
            for (int k = 0; k < tents; k++)
            {
                float a = k * MathF.Tau / tents + R(-.2f, .2f), d = c.R * R(.85f, 1.05f), s = R(11, 16);
                float x = c.X + MathF.Cos(a) * d, y = c.Y + MathF.Sin(a) * d;
                props.Add((M.Cone, cloth[k % 3], T(s, s * 1.5f, s, 0, x, 0, y)));
            }
            fires.Add((c.X, c.Y));
            if (c.Fortress)
                for (int k = 0; k < 64; k++)
                {
                    float a = k * MathF.Tau / 64, d = c.R + 60;
                    if (MathF.Abs(Sim.AngLerp(0, a - MathF.PI, 1)) < 0.35f) continue; // gate facing west
                    props.Add((M.Cyl, C(0x5a4632ff), T(4, R(26, 34), 4, 0, c.X + MathF.Cos(a) * d, 0, c.Y + MathF.Sin(a) * d)));
                }
        }
        for (int k = 0; k < 520; k++)
        {
            float x = R(0, sim.WW), y = R(0, sim.WH);
            bool clear = Sim.Dist(x, y, 380, 1200) < 260;
            foreach (var c in raid.Camps) if (Sim.Dist(x, y, c.X, c.Y) < c.R + 90) clear = true;
            if (clear) continue;
            if (k % 3 == 0) { float s = R(6, 16); props.Add((M.Sphere, C(0x6f6a60ff), T(s * 1.3f, s * .6f, s, R(0, 3), x, 0, y))); }
            else { float s = R(9, 15); props.Add((M.Cone, k % 2 == 0 ? C(0x3f4a2cff) : C(0x4a5233ff), T(s, s * R(2.2f, 3.2f), s, 0, x, 0, y))); }
        }
    }

    /// <summary>Scale, yaw (around Y), translate, in Raylib's matrix layout.</summary>
    static Matrix4x4 T(float sx, float sy, float sz, float yaw, float x, float y, float z) =>
        Matrix4x4.Transpose(Matrix4x4.CreateScale(sx, sy, sz) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(x, y, z));

    void Add(M mesh, Color c, in Matrix4x4 raylibMatrix)
    {
        var key = ((int)mesh, (uint)(c.R << 24 | c.G << 16 | c.B << 8 | c.A));
        if (!batches.TryGetValue(key, out var b)) { b = new Batch(); batches[key] = b; order.Add(key); }
        if (b.N == b.Buf.Length) Array.Resize(ref b.Buf, b.N * 2);
        b.Buf[b.N++] = raylibMatrix;
    }

    /// <summary>Part in unit-local space (unit faces +X) composed with the unit's base transform (Numerics layout).</summary>
    void Part(M mesh, Color c, float sx, float sy, float sz, float lx, float ly, float lz, in Matrix4x4 baseM, float localYaw = 0, float roll = 0)
    {
        var local = Matrix4x4.CreateScale(sx, sy, sz);
        if (roll != 0) local *= Matrix4x4.CreateRotationZ(roll);
        local *= Matrix4x4.CreateTranslation(lx, ly, lz);
        if (localYaw != 0) local *= Matrix4x4.CreateRotationY(localYaw);
        Add(mesh, c, Matrix4x4.Transpose(local * baseM));
    }

    void FlushBatches(bool depthWrite = true)
    {
        if (!depthWrite) { Rlgl.DrawRenderBatchActive(); Rlgl.DisableDepthMask(); }
        foreach (var key in order)
        {
            var b = batches[key];
            if (b.N == 0) continue;
            uint c = key.col;
            mat.Maps[0].Color = new Color((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
            DrawMeshInstanced(meshes[key.mesh], mat, b.Buf, b.N);
            b.N = 0;
        }
        if (!depthWrite) { Rlgl.DrawRenderBatchActive(); Rlgl.EnableDepthMask(); }
    }

    // ---------------- camera ----------------
    public void Zoom(float wheel) => tdist = Math.Clamp(tdist * MathF.Exp(-wheel * 0.12f), 330, 2600);

    public void UpdateCamera(float dt, float followX, float followY, float k)
    {
        tx += (followX - tx) * k; ty += (followY - ty) * k; Dist += (tdist - Dist) * k;
        float targetPitch = (TopDown ? 88 : 56) * MathF.PI / 180;
        Pitch += (targetPitch - Pitch) * k;
        var target = new Vector3(tx, 0, ty);
        Cam = new Camera3D(target + new Vector3(0, MathF.Sin(Pitch) * Dist, MathF.Cos(Pitch) * Dist), target, Vector3.UnitY, 35, CameraProjection.Perspective);
    }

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
        foreach (var s in new[] { new Vector2(0, 0), new Vector2(sw, 0), new Vector2(0, sh), new Vector2(sw, sh) })
        {
            var p = Pick(s); x0 = MathF.Min(x0, p.X); y0 = MathF.Min(y0, p.Y); x1 = MathF.Max(x1, p.X); y1 = MathF.Max(y1, p.Y);
        }
        return new Rectangle(x0 - 40, y0 - 40, x1 - x0 + 80, y1 - y0 + 80);
    }

    // ---------------- drawing ----------------
    public void Draw(Sim s, Raid raid, WorldRenderer w, float al, in Rectangle view, double time)
    {
        // raylib's default far plane is 1000 units, too short for the zoomed-out view; near scales with distance for depth precision
        Rlgl.SetClipPlanes(Math.Max(4.0, Dist * 0.08), Dist * 3 + 4000);
        BeginMode3D(Cam);
        Rlgl.DisableBackfaceCulling();
        // wide apron beyond the map edge, so a camera near the border never looks into the void
        DrawPlane(new Vector3(s.WW / 2, -0.6f, s.WH / 2), new Vector2(s.WW + 8000, s.WH + 8000), C(0x2c281fff));
        DrawModel(groundModel, new Vector3(s.WW / 2, 0, s.WH / 2), 1, Color.White);

        // shadows and ground glows (no depth write)
        for (int i = 0; i < s.Hi; i++)
        {
            if (!s.Alive[i]) continue;
            float x = s.PX[i] + (s.X[i] - s.PX[i]) * al, y = s.PY[i] + (s.Y[i] - s.PY[i]) * al;
            if (!In(view, x, y)) continue;
            float r = s.R[i] * (s.Type[i] == UT.Cavalry ? 1.5f : 1.15f);
            Add(M.Disc, new Color(0, 0, 0, 80), T(r, 1, r, 0, x + 2, 0.4f, y + 2));
        }
        for (int n = 0; n < raid.LN; n++)
        {
            if (!In(view, raid.LX[n], raid.LY[n])) continue;
            float pulse = 5 + MathF.Sin((float)time * 4 + n) * 1.2f;
            Add(M.Disc, raid.LKind[n] == 1 ? new Color(255, 205, 90, 60) : new Color(220, 230, 245, 45), T(pulse, 1, pulse, 0, raid.LX[n], 0.5f, raid.LY[n]));
        }
        FlushBatches(false);

        DrawGroundEffects(s, raid, w, time);

        // props and camp fires
        foreach (var p in props) Add(p.mesh, p.col, p.m);
        foreach (var f in fires)
        {
            if (!In(view, f.x, f.y)) continue;
            float fl = 1 + MathF.Sin((float)time * 13 + f.x) * 0.12f;
            Add(M.Cone, C(0xff9a3cff), T(5 * fl, 9 * fl, 5 * fl, 0, f.x, 0, f.y));
            Add(M.Cone, C(0xffd27aff), T(3, 6 * fl, 3, 0.5f, f.x, 0, f.y));
        }
        foreach (var c in raid.Camps)
        {
            // banner pole: red while the camp stands, grey once raided
            float bx = c.X + 6, by = c.Y - 6;
            Add(M.Cyl, C(0x4a3a2aff), T(1.2f, 46, 1.2f, 0, bx, 0, by));
            float wave = MathF.Sin((float)time * 3 + c.X) * 0.25f;
            Add(M.Cube, c.Cleared ? C(0x7c776cff) : C(0xb8322dff), T(16, 10, 0.8f, wave, bx + 8, 38, by));
        }

        DrawUnits(s, al, view, raid);
        DrawLoot(raid, view, time);
        DrawArrows(s);
        DrawParticles(w);
        FlushBatches();
        EndMode3D();
    }

    static bool In(in Rectangle v, float x, float y) => x > v.X && x < v.X + v.Width && y > v.Y && y < v.Y + v.Height;

    void DrawUnits(Sim s, float al, in Rectangle view, Raid raid)
    {
        var steel = Weapon; var wood = C(0x8a7458ff);
        for (int i = 0; i < s.Hi; i++)
        {
            if (!s.Alive[i]) continue;
            float x = s.PX[i] + (s.X[i] - s.PX[i]) * al, y = s.PY[i] + (s.Y[i] - s.PY[i]) * al;
            if (!In(view, x, y)) continue;
            byte ty = s.Type[i], tm = s.Team[i];
            float r = s.R[i], f = s.Face[i];
            // anticipation and lunge along the facing
            float off = 0, wa = 0, a = s.Atk[i];
            bool hero = i == raid.Hero;
            if (a >= 0)
            {
                float wind = hero ? Raid.SwingWind : Sim.Wind, end = hero ? Raid.SwingEnd : Sim.AtkEnd;
                if (a < wind) { off = -a / wind * 2.2f; wa = -1.3f * a / wind; }
                else { float u = (a - wind) / (end - wind); off = 3.6f * (1 - u) * (1 - u); wa = -1.3f + 2.8f * MathF.Min(1, (a - wind) / .05f) - .5f * u; }
            }
            if (hero && raid.WhirlT > 0) { f = raid.Spin; wa = 0; }
            float sq = s.Sq[i];
            var sc = Matrix4x4.CreateScale(1 - sq * 0.6f, 1 + sq, 1 - sq * 0.6f);
            var tilt = Matrix4x4.Identity;
            if (MathF.Abs(sq) > 0.02f)
            {
                var axis = new Vector3(MathF.Sin(s.SqA[i]), 0, -MathF.Cos(s.SqA[i]));
                tilt = Matrix4x4.CreateFromAxisAngle(axis, -sq * 0.55f);
            }
            var baseM = sc * tilt * Matrix4x4.CreateRotationY(-f) * Matrix4x4.CreateTranslation(x + MathF.Cos(f) * off, 0, y + MathF.Sin(f) * off);
            var col = Cols[tm, ty];
            bool flash = s.Flash[i] > 0;
            Color body = flash ? Color.White : col.Body, dark = flash ? Color.White : col.Dark;
            Color helm = flash ? Color.White : Lerp(col.Dark, C(0x9a9a98ff), 0.45f);

            switch (ty)
            {
                case UT.Warlord:
                    Part(M.Cyl, body, r * .85f, r * 1.9f, r * .85f, 0, 0, 0, baseM);
                    Part(M.Sphere, flash ? Color.White : C(0xe0c27aff), r * .45f, r * .4f, r * .45f, 0, r * 1.75f, -r * .75f, baseM);
                    Part(M.Sphere, flash ? Color.White : C(0xe0c27aff), r * .45f, r * .4f, r * .45f, 0, r * 1.75f, r * .75f, baseM);
                    Part(M.Sphere, helm, r * .55f, r * .55f, r * .55f, 0, r * 2.35f, 0, baseM);
                    Part(M.Cube, flash ? Color.White : C(0x2b2f3aff), r * .25f, r * 1.5f, r * 1.2f, -r * .75f, r * 1.05f, 0, baseM); // cape
                    Part(M.Cube, flash ? Color.White : C(0xefe6cfff), r * 3.2f, r * .18f, r * .32f, r * 2.0f, r * 1.2f, r * .55f, baseM, -wa); // sword
                    Add(M.Torus, C(0xf0d27aff), T(r * .55f, 1, r * .55f, 0, x, 0.6f, y));
                    break;
                case UT.Captain:
                case UT.Giant:
                case UT.Warchief:
                {
                    float hb = ty == UT.Giant ? 1.5f : 1.7f;
                    Part(M.Cyl, body, r * .95f, r * hb, r * .95f, 0, 0, 0, baseM);
                    Part(M.Sphere, helm, r * .5f, r * .5f, r * .5f, 0, r * hb + r * .35f, 0, baseM);
                    Part(M.Cube, ty == UT.Giant ? wood : steel, r * 1.6f, r * .32f, r * .32f, r * 1.2f, r * 1.1f, r * .75f, baseM, -wa);
                    if (ty != UT.Giant) Part(M.Sphere, flash ? Color.White : C(0x3a2a22ff), r * .35f, r * .3f, r * .35f, 0, r * hb * .95f, r * .9f, baseM);
                    if (ty == UT.Warchief) Add(M.Torus, C(0xff9a6bff), T(r * .55f, 1, r * .55f, 0, x, 0.6f, y));
                    break;
                }
                case UT.Cavalry:
                    Part(M.Cube, dark, r * 2.4f, r * 1.0f, r * .8f, 0, r * .9f, 0, baseM);
                    Part(M.Cyl, body, r * .5f, r * 1.1f, r * .5f, 0, r * 1.4f, 0, baseM);
                    Part(M.Sphere, helm, r * .38f, r * .38f, r * .38f, 0, r * 2.8f, 0, baseM);
                    Part(M.Cube, steel, r * 2.6f, r * .14f, r * .14f, r * 1.2f, r * 2.0f, r * .55f, baseM, -wa);
                    break;
                default:
                {
                    Part(M.Cyl, body, r * .8f, r * 1.65f, r * .8f, 0, 0, 0, baseM);
                    Part(M.Sphere, ty <= UT.Brute ? dark : helm, r * .52f, r * .52f, r * .52f, 0, r * 1.65f + r * .42f, 0, baseM);
                    if (ty == UT.Archer) Part(M.Cube, wood, r * .2f, r * 1.7f, r * .2f, r * .85f, r * 1.1f, r * .2f, baseM, -wa * .3f);
                    else if (ty == UT.Infantry)
                    {
                        Part(M.Cube, steel, r * 1.7f, r * .16f, r * .16f, r * 1.05f, r * 1.05f, r * .7f, baseM, -wa);
                        Part(M.Cube, dark, r * .2f, r * 1.1f, r * 1.0f, r * .8f, r * .95f, -r * .45f, baseM); // shield
                    }
                    else if (ty == UT.Spearman) Part(M.Cube, wood, r * 3.2f, r * .14f, r * .14f, r * 1.4f, r * 1.25f, r * .6f, baseM, -wa * .4f);
                    break;
                }
            }
        }
    }

    void DrawLoot(Raid raid, in Rectangle view, double time)
    {
        var gold = C(0xf2c652ff); var silver = C(0xdfe5ecff);
        for (int n = 0; n < raid.LN; n++)
        {
            if (!In(view, raid.LX[n], raid.LY[n])) continue;
            float bob = raid.LZ[n] <= 0.01f ? 2 + MathF.Sin((float)time * 3 + n) * 1.2f : 0;
            float spin = (float)time * 4 + n;
            var m = Matrix4x4.CreateScale(3.2f, 3.2f, 3.2f) * Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateRotationY(spin)
                    * Matrix4x4.CreateTranslation(raid.LX[n], raid.LZ[n] + 4 + bob, raid.LY[n]);
            Add(M.Coin, raid.LKind[n] == 1 ? gold : silver, Matrix4x4.Transpose(m));
        }
    }

    void DrawArrows(Sim s)
    {
        var ar = C(0xd8ccb0ff);
        for (int k = 0; k < s.PN; k++)
        {
            float u = MathF.Min(1, s.PT[k] / s.PD[k]);
            float x = s.PSx[k] + (s.PTx[k] - s.PSx[k]) * u, y = s.PSy[k] + (s.PTy[k] - s.PSy[k]) * u;
            float h = 4 * s.PH[k] * u * (1 - u) + (s.PSh[k] + 8) * (1 - u) + 2;
            float dx = s.PTx[k] - s.PSx[k], dy = s.PTy[k] - s.PSy[k], dd = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
            float slope = 4 * s.PH[k] * (1 - 2 * u) / dd;
            var m = Matrix4x4.CreateScale(8, 0.5f, 0.5f) * Matrix4x4.CreateRotationZ(MathF.Atan(slope)) * Matrix4x4.CreateRotationY(-MathF.Atan2(dy, dx)) * Matrix4x4.CreateTranslation(x, h, y);
            Add(M.Cube, ar, Matrix4x4.Transpose(m));
        }
    }

    void DrawParticles(WorldRenderer w)
    {
        for (int n = 0; n < w.QN; n++)
        {
            byte k = w.QK[n]; float x = w.QX[n], y = w.QY[n], s = w.QS[n];
            if (k == 0) Add(M.Cube, w.QC[n], T(s, s, s, w.QA[n] + n, x, w.QZ[n] + s / 2, y));
            else if (k == 1) { float u = 1 - w.QL[n] / .18f; Add(M.Cube, new Color((byte)255, (byte)247, (byte)224, (byte)255), T(s * u * 1.4f, s * u * 1.4f, s * u * 1.4f, 0, x, 7, y)); }
            else if (k == 2)
            {
                // the body topples in the direction it was hit, then becomes a ground decal
                float u = MathF.Min(1, w.QL[n] / .3f), fall = u * u * MathF.PI / 2, a = w.QA[n];
                var m = Matrix4x4.CreateScale(s * .8f, s * 1.65f, s * .8f) * Matrix4x4.CreateRotationZ(-fall) * Matrix4x4.CreateRotationY(-a) * Matrix4x4.CreateTranslation(x, s * .8f * (u), y);
                Add(M.Cyl, w.QC[n], Matrix4x4.Transpose(m));
            }
        }
    }

    void DrawGroundEffects(Sim s, Raid raid, WorldRenderer w, double time)
    {
        Rlgl.DisableDepthMask();
        for (int n = 0; n < w.QN; n++)
        {
            if (w.QK[n] != 3) continue;
            float u = w.QL[n] / .35f, rr = w.QS[n] * (.4f + u * .9f), th = 3 * (1 - u) + .8f;
            var c = w.QC[n];
            GroundRing(w.QX[n], w.QY[n], MathF.Max(0, rr - th), rr, 0, MathF.Tau, A(c, (1 - u) * c.A / 255f), 40);
        }
        int h = raid.Hero;
        if (s.Alive[h])
        {
            float x = s.X[h], y = s.Y[h], fa = s.Face[h];
            foreach (var sw in raid.Sweeps)
            {
                float u = sw.t / .16f;
                GroundRing(x, y, Raid.SweepR - 18 * (1 - u) - 4, Raid.SweepR, sw.a - Raid.SweepHalf + u * .3f, sw.a + Raid.SweepHalf * (.4f + u * .6f), new Color(255, 248, 225, (int)(150 * (1 - u))), 24);
            }
            GroundRing(x, y, Raid.SweepR - 1.5f, Raid.SweepR, fa - Raid.SweepHalf, fa + Raid.SweepHalf, new Color(255, 248, 225, 40), 24);
            if (raid.WhirlT > 0) GroundRing(x, y, 40, 56, raid.Spin, raid.Spin + 4.5f, new Color(255, 248, 225, 90), 40);
            if (raid.StompT > 0) { float rad = 115 * (1 + 0.2f * raid.Stomp.Level), u = 1 - raid.StompT / 0.2f; GroundRing(x, y, rad * u - 3, rad * u, 0, MathF.Tau, new Color(255, 230, 190, 70), 48); }
            if (raid.ArmyMode == 1) GroundRing(raid.ChargeX, raid.ChargeY, 36, 39, (float)time, (float)time + 5.5f, new Color(140, 200, 255, 130), 32);
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableDepthMask();
    }

    static void GroundRing(float x, float y, float r0, float r1, float a0, float a1, Color c, int seg)
    {
        Rlgl.CheckRenderBatchLimit(seg * 6);
        Rlgl.Begin(DrawMode.Triangles);
        Rlgl.Color4ub(c.R, c.G, c.B, c.A);
        for (int k = 0; k < seg; k++)
        {
            float t0 = a0 + (a1 - a0) * k / seg, t1 = a0 + (a1 - a0) * (k + 1) / seg;
            float c0 = MathF.Cos(t0), s0 = MathF.Sin(t0), c1 = MathF.Cos(t1), s1 = MathF.Sin(t1);
            Rlgl.Vertex3f(x + c0 * r0, 0.8f, y + s0 * r0); Rlgl.Vertex3f(x + c0 * r1, 0.8f, y + s0 * r1); Rlgl.Vertex3f(x + c1 * r1, 0.8f, y + s1 * r1);
            Rlgl.Vertex3f(x + c0 * r0, 0.8f, y + s0 * r0); Rlgl.Vertex3f(x + c1 * r1, 0.8f, y + s1 * r1); Rlgl.Vertex3f(x + c1 * r0, 0.8f, y + s1 * r0);
        }
        Rlgl.End();
    }

    /// <summary>Screen-space extras: health bars over big enemies, camp names, pointer to the nearest camp.</summary>
    public void DrawScreen(Sim s, Raid raid, int sw, int sh)
    {
        for (int i = 0; i < s.Hi; i++)
        {
            if (!s.Alive[i]) continue;
            byte ty = s.Type[i];
            if (ty != UT.Captain && ty != UT.Giant && ty != UT.Warchief) continue;
            if (s.Hp[i] >= s.MaxHp[i]) continue;
            var p = GetWorldToScreen(new Vector3(s.X[i], s.R[i] * 2.9f, s.Y[i]), Cam);
            if (p.X < -40 || p.X > sw + 40 || p.Y < -40 || p.Y > sh + 40) continue;
            float w = ty == UT.Warchief ? 80 : 46;
            Rect(p.X - w / 2, p.Y - 10, w, 5, new Color(0, 0, 0, 160));
            Rect(p.X - w / 2, p.Y - 10, w * MathF.Max(0, s.Hp[i] / s.MaxHp[i]), 5, Bad);
        }
        Camp? nearest = null; float nd = float.MaxValue;
        foreach (var c in raid.Camps)
        {
            if (c.Cleared) continue;
            var p = GetWorldToScreen(new Vector3(c.X, 60, c.Y), Cam);
            bool on = p.X > 0 && p.X < sw && p.Y > 60 && p.Y < sh - 120;
            if (on)
            {
                string label = c.Awake ? $"{c.Name} · {c.Alive}" : c.Name;
                float tw = Measure(Cond, label, 16) + 14;
                Round(p.X - tw / 2, p.Y - 12, tw, 22, 3, c.Awake ? new Color(110, 30, 28, 220) : new Color(20, 19, 15, 200));
                TextC(Cond, label, p.X, p.Y - 9, 16, Ink);
            }
            if (s.Alive[raid.Hero])
            {
                float d = Sim.Dist(c.X, c.Y, s.X[raid.Hero], s.Y[raid.Hero]);
                if (!on && d < nd) { nd = d; nearest = c; }
            }
        }
        if (nearest != null && s.Alive[raid.Hero])
        {
            // edge pointer toward the next camp to raid
            float ang = MathF.Atan2(nearest.Y - s.Y[raid.Hero], nearest.X - s.X[raid.Hero]);
            var hp = GetWorldToScreen(new Vector3(s.X[raid.Hero], 0, s.Y[raid.Hero]), Cam);
            var tp = GetWorldToScreen(new Vector3(s.X[raid.Hero] + MathF.Cos(ang) * 100, 0, s.Y[raid.Hero] + MathF.Sin(ang) * 100), Cam);
            var dir = Vector2.Normalize(tp - hp);
            float m = 70, ex = Math.Clamp(sw / 2f + dir.X * 2000, m, sw - m), ey = Math.Clamp(sh / 2f + dir.Y * 2000, m + 40, sh - m - 90);
            var tip = new Vector2(ex, ey); var bse = tip - dir * 16; var side = new Vector2(-dir.Y, dir.X) * 9;
            DrawTriangle(tip, bse + side, bse - side, A(C(0xf0d27aff), .9f));
            DrawTriangle(tip, bse - side, bse + side, A(C(0xf0d27aff), .9f));
            string t = $"{nearest.Name} {nd / 100:0}0 m";
            float tw = Measure(Cond, t, 15), off = 28 + MathF.Abs(dir.X) * tw / 2 + MathF.Abs(dir.Y) * 10;
            TextC(Cond, t, ex - dir.X * off, ey - dir.Y * off - 8, 15, Ink);
        }
        // vignette for depth
        DrawRectangleGradientV(0, 0, sw, 140, new Color(10, 9, 7, 120), new Color(10, 9, 7, 0));
        DrawRectangleGradientV(0, sh - 160, sw, 160, new Color(10, 9, 7, 0), new Color(10, 9, 7, 140));
    }
}
