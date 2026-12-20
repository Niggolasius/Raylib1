using System.Diagnostics;
using System.Numerics;
using Raylib_cs;
using Slices.Client;
using Slices.Core;
using static Raylib_cs.Raylib;
using static Slices.Client.Gfx;

// ---------------------------------------------------------------------------------------------
// Battle direction slices: four tiny top-down prototypes sharing one simulation core.
// Simulation runs at a fixed 60 Hz (Slices.Core, no Raylib); rendering is uncapped and interpolated.
// Args: --vsync | --auto <slice> [--shots <dir>] [--seconds N]   (auto mode is for headless checks)
// ---------------------------------------------------------------------------------------------
string? auto = null, shotDir = null; float autoSeconds = 12; bool vsync = false;
for (int a = 0; a < args.Length; a++)
{
    if (args[a] == "--auto" && a + 1 < args.Length) auto = args[++a];
    else if (args[a] == "--shots" && a + 1 < args.Length) shotDir = args[++a];
    else if (args[a] == "--seconds" && a + 1 < args.Length) autoSeconds = float.Parse(args[++a], System.Globalization.CultureInfo.InvariantCulture);
    else if (args[a] == "--vsync") vsync = true;
}

SetConfigFlags(ConfigFlags.Msaa4xHint | ConfigFlags.ResizableWindow | (vsync ? ConfigFlags.VSyncHint : 0));
InitWindow(1600, 900, "Battle direction slices");
SetWindowMinSize(960, 600);
SetExitKey(KeyboardKey.Null);
SetTargetFPS(0);
LoadFonts(Path.Combine(AppContext.BaseDirectory, "assets", "fonts"));
var audio = new Audio(); audio.Init();
var ui = new Ui { Audio = audio };
var sim = new Sim();
var world = new WorldRenderer();
var menuSlices = Slice.All();
Slice? slice = null;
var cam = new Camera2D(Vector2.Zero, Vector2.Zero, 0, 1);
float camTx = 0, camTy = 0, camTz = 1;
bool midDrag = false; Vector2 midStart = default; float midCx = 0, midCy = 0;
float acc = 0, endTimer = 0, toastAge = 99; int toastSeq = 0; var toastY = new Spring(0);
bool perf = auto != null;
var chips = new List<Chip>(16);
var keyMap = new Dictionary<string, KeyboardKey>
{
    ["1"] = KeyboardKey.One, ["2"] = KeyboardKey.Two, ["3"] = KeyboardKey.Three, ["4"] = KeyboardKey.Four, ["n"] = KeyboardKey.N,
    ["q"] = KeyboardKey.Q, ["e"] = KeyboardKey.E, ["c"] = KeyboardKey.C, ["h"] = KeyboardKey.H, ["z"] = KeyboardKey.Z, ["x"] = KeyboardKey.X,
    ["a"] = KeyboardKey.A, ["space"] = KeyboardKey.Space,
};
// perf numbers
double simMsAcc = 0, frameMsAcc = 0, simMs = 0, frameMs = 0, fpsShown = 0; int perfFrames = 0; double perfT = 0; long allocPerFrame = 0, allocAcc = 0;
var swSim = new Stopwatch(); var swFrame = new Stopwatch();
double autoStart = 0; int shotIdx = 0;

void Start(Slice s)
{
    // fresh instance so a restart is a clean slate
    s = (Slice)Activator.CreateInstance(s.GetType())!;
    slice = s; sim.Reset(s); world.Reset(sim, s.Ground);
    cam.Target = new Vector2(s.CamX, s.CamY); cam.Zoom = s.CamZ; camTx = s.CamX; camTy = s.CamY; camTz = s.CamZ;
    acc = 0; endTimer = 0; toastAge = 99; toastSeq = s.ToastSeq;
    if (s is Colony c) c.Denied += id => ui.Feedback(id, false);
}

void ToMenu() { slice = null; }

if (auto != null) { var s0 = menuSlices.FirstOrDefault(s => s.Id == auto); if (s0 != null) Start(s0); autoStart = GetTime(); }

while (!WindowShouldClose())
{
    swFrame.Restart();
    long alloc0 = GC.GetAllocatedBytesForCurrentThread();
    float dt = MathF.Min(0.1f, GetFrameTime());
    int sw = GetScreenWidth(), sh = GetScreenHeight();
    ui.Begin(dt);
    var mouse = GetMousePosition();

    if (IsKeyPressed(KeyboardKey.F3)) perf = !perf;
    if (IsKeyPressed(KeyboardKey.M)) { audio.On = !audio.On; }

    if (slice != null)
    {
        // ---- camera ----
        cam.Offset = new Vector2(sw / 2f, sh / 2f);
        float wheel = GetMouseWheelMove();
        if (wheel != 0 && !ui.MouseOverUi)
        {
            var before = GetScreenToWorld2D(mouse, cam);
            camTz = Math.Clamp(camTz * MathF.Exp(wheel * 0.12f), 0.35f, 2.6f);
            if (!slice.CamFollow(out _, out _)) { camTx = before.X - (mouse.X - sw / 2f) / camTz; camTy = before.Y - (mouse.Y - sh / 2f) / camTz; }
        }
        if (IsMouseButtonPressed(MouseButton.Middle)) { midDrag = true; midStart = mouse; midCx = camTx; midCy = camTy; }
        if (IsMouseButtonReleased(MouseButton.Middle)) midDrag = false;
        if (midDrag) { camTx = midCx - (mouse.X - midStart.X) / cam.Zoom; camTy = midCy - (mouse.Y - midStart.Y) / cam.Zoom; }
        if (slice.CamFollow(out float fx, out float fy)) { camTx = fx; camTy = fy; }
        else
        {
            float pan = 650 / cam.Zoom * dt; bool wasd = !slice.NoWasdPan;
            if (IsKeyDown(KeyboardKey.Left) || (wasd && IsKeyDown(KeyboardKey.A) && !IsKeyDown(KeyboardKey.LeftControl))) camTx -= pan;
            if (IsKeyDown(KeyboardKey.Right) || (wasd && IsKeyDown(KeyboardKey.D))) camTx += pan;
            if (IsKeyDown(KeyboardKey.Up) || (wasd && IsKeyDown(KeyboardKey.W))) camTy -= pan;
            if (IsKeyDown(KeyboardKey.Down) || (wasd && IsKeyDown(KeyboardKey.S))) camTy += pan;
        }
        camTx = Math.Clamp(camTx, 0, sim.WW); camTy = Math.Clamp(camTy, 0, sim.WH);
        float k = 1 - MathF.Exp(-dt * 14);
        cam.Target = new Vector2(cam.Target.X + (camTx - cam.Target.X) * k, cam.Target.Y + (camTy - cam.Target.Y) * k);
        cam.Zoom += (camTz - cam.Zoom) * k;

        // ---- input state for the simulation ----
        var wm = GetScreenToWorld2D(mouse, cam);
        sim.In.Wx = wm.X; sim.In.Wy = wm.Y; sim.In.Sx = mouse.X; sim.In.Sy = mouse.Y;
        sim.In.L = IsMouseButtonDown(MouseButton.Left); sim.In.R = IsMouseButtonDown(MouseButton.Right);
        sim.In.W = IsKeyDown(KeyboardKey.W); sim.In.A = IsKeyDown(KeyboardKey.A); sim.In.S = IsKeyDown(KeyboardKey.S); sim.In.D = IsKeyDown(KeyboardKey.D);
        if (auto != null) AutoInput(slice, sim, GetTime() - autoStart);

        // ---- keys ----
        if (IsKeyPressed(KeyboardKey.Escape)) { ToMenu(); goto drawMenuFrame; }
        bool ctrl = IsKeyDown(KeyboardKey.LeftControl) || IsKeyDown(KeyboardKey.RightControl);
        foreach (var (name, key) in keyMap)
        {
            if (!IsKeyPressed(key)) continue;
            var b = slice.Buttons.FirstOrDefault(b => b.Key == name);
            if (b != null && !ctrl) { bool ok = b.On(); ui.Feedback(b.Id, ok); }
            else slice.Key(name, ctrl);
        }

        // ---- fixed-step simulation ----
        swSim.Restart();
        acc += dt; int steps = 0;
        while (acc >= Sim.Step && steps < 6) { sim.Tick(); acc -= Sim.Step; steps++; }
        if (steps >= 6) acc = 0;
        swSim.Stop(); simMsAcc += swSim.Elapsed.TotalMilliseconds;
        float al = acc / Sim.Step;

        var tl = GetScreenToWorld2D(Vector2.Zero, cam); var br = GetScreenToWorld2D(new Vector2(sw, sh), cam);
        var view = new Rectangle(tl.X, tl.Y, br.X - tl.X, br.Y - tl.Y);
        world.Consume(sim, audio, view);
        world.StepParticles(dt);
        world.FlushStamps();
        audio.Flush();

        // ---- draw ----
        BeginDrawing();
        ClearBackground(C(0x121110ff));
        Rlgl.DisableBackfaceCulling();
        BeginMode2D(cam);
        world.DrawGround(sim);
        Overlays.Under(slice, sim, GetTime());
        world.DrawBuildings(sim);
        world.DrawUnits(sim, al, view);
        world.DrawArrows(sim);
        world.DrawParticles();
        Overlays.Over(slice, sim, cam);
        EndMode2D();
        Overlays.Screen(slice, sim, cam, sw, sh);
        DrawHud(slice, sw, sh, dt);
        if (perf) DrawPerf(sw);
        EndDrawing();

        // ---- pointer events to the slice (after the UI knows what is under the mouse) ----
        if (slice != null && !midDrag)
        {
            bool shift = IsKeyDown(KeyboardKey.LeftShift) || IsKeyDown(KeyboardKey.RightShift);
            if (!ui.MouseOverUi && IsMouseButtonPressed(MouseButton.Left)) slice.PointerDown(0, wm.X, wm.Y, shift);
            if (!ui.MouseOverUi && IsMouseButtonPressed(MouseButton.Right)) slice.PointerDown(1, wm.X, wm.Y, shift);
            if (IsMouseButtonReleased(MouseButton.Left)) slice.PointerUp(0, wm.X, wm.Y);
            if (IsMouseButtonReleased(MouseButton.Right)) slice.PointerUp(1, wm.X, wm.Y);
            slice.PointerMove(wm.X, wm.Y);
        }
        if (slice != null && auto != null) AutoShots(slice);
        goto endFrame;
    }

drawMenuFrame:
    BeginDrawing();
    ClearBackground(C(0x16150fff));
    Rlgl.DisableBackfaceCulling();
    DrawMenu(sw, sh);
    if (perf) DrawPerf(sw);
    EndDrawing();

endFrame:
    swFrame.Stop();
    frameMsAcc += swFrame.Elapsed.TotalMilliseconds; allocAcc += GC.GetAllocatedBytesForCurrentThread() - alloc0; perfFrames++;
    if (GetTime() - perfT > 0.5)
    {
        double span = GetTime() - perfT;
        fpsShown = perfFrames / span; simMs = simMsAcc / perfFrames; frameMs = frameMsAcc / perfFrames; allocPerFrame = allocAcc / perfFrames;
        perfFrames = 0; simMsAcc = frameMsAcc = 0; allocAcc = 0; perfT = GetTime();
    }
}
CloseAudioDevice();
CloseWindow();

// =============================================================================================
void DrawHud(Slice s, int sw, int sh, float dt)
{
    // top bar
    float x = 12, y = 10;
    if (ui.Button("menu", x, y, "Slices", "Esc")) { ui.Feedback("menu", true); ToMenu(); }
    x += ui.ButtonWidth("Slices", "Esc", "") + 14;
    Text(Bold, s.Name, x, y + 9, 26, Ink); x += Measure(Bold, s.Name, 26) + 16;
    chips.Clear(); s.Hud(chips);
    foreach (var c in chips)
    {
        string lab = c.Label.Length > 0 ? c.Label + " " : "";
        float w = Measure(Body, lab, 15) + Measure(Cond, c.Value, 18) + 20;
        if (x + w > sw - 140) break;
        Round(x, y + 4, w, 34, 5, Panel); RoundLine(x, y + 4, w, 34, 5, 1, Edge);
        Text(Body, lab, x + 10, y + 12, 15, Dim);
        Text(Cond, c.Value, x + 10 + Measure(Body, lab, 15), y + 10, 18, c.Color == 0 ? Ink : C(c.Color));
        x += w + 6;
    }
    string snd = audio.Ready ? (audio.On ? "Sound on" : "Sound off") : "No audio";
    float sbw = ui.ButtonWidth(snd, "M", "");
    if (ui.Button("sound", sw - 12 - sbw, y, snd, "M")) { audio.On = !audio.On; ui.Feedback("sound", true); }

    // action bar
    if (s.Buttons.Count > 0)
    {
        float total = s.Buttons.Sum(b => ui.ButtonWidth(b.Label, b.Key, b.Cost)) + 6 * (s.Buttons.Count - 1) + 12;
        float bx = (sw - total) / 2, by = sh - 14 - 56;
        ui.Panel(bx, by, total, 56, 8);
        bx += 6;
        foreach (var b in s.Buttons)
        {
            if (ui.Button(b.Id, bx, by + 6, b.Label, b.Key, b.Cost, b.Active?.Invoke() ?? false)) { bool ok = b.On(); ui.Feedback(b.Id, ok); }
            bx += ui.ButtonWidth(b.Label, b.Key, b.Cost) + 6;
        }
    }

    // help
    if (sw > 1100)
    {
        float hw = 300, hh = Wrap(Body, s.Help, 0, 0, hw - 20, 14, 19, Ink, false) + 16;
        Round(12, sh - 14 - hh, hw, hh, 6, new Color(0, 0, 0, 90));
        Wrap(Body, s.Help, 22, sh - 14 - hh + 8, hw - 20, 14, 19, Dim);
    }

    // toast
    if (s.ToastSeq != toastSeq) { toastSeq = s.ToastSeq; toastAge = 0; toastY.V = -14; toastY.Vel = 0; toastY.Target = 0; }
    toastAge += dt; toastY.Update(dt, 300, 16);
    if (toastAge < 3)
    {
        float a = toastAge < 2.6f ? 1 : 1 - (toastAge - 2.6f) / 0.4f;
        float ty = 76 + toastY.V;
        TextC(Bold, s.ToastText, sw / 2f + 1, ty + 2, 34, A(Color.Black, a * .6f));
        TextC(Bold, s.ToastText, sw / 2f, ty, 34, A(Ink, a));
        if (s.ToastSub.Length > 0) TextC(Body, s.ToastSub, sw / 2f, ty + 38, 17, A(Dim, a));
    }

    // end overlay
    if (s.Ended) endTimer += dt;
    if (s.Ended && endTimer > 1.4f)
    {
        float a = MathF.Min(1, (endTimer - 1.4f) / 0.25f);
        Rect(0, 0, sw, sh, A(new Color(14, 13, 10, 255), .86f * a));
        float bw = 440, bh = 210, bx = (sw - bw) / 2, by = (sh - bh) / 2;
        Round(bx, by, bw, bh, 10, C(0x1f1d17ff)); RoundLine(bx, by, bw, bh, 10, 1, Edge);
        TextC(Bold, s.Won ? "Victory" : "Defeat", sw / 2f, by + 22, 52, s.Won ? Good : Bad);
        Wrap(Body, s.EndText, bx + 26, by + 84, bw - 52, 16, 22, Dim);
        ui.Block(new Rectangle(0, 0, sw, sh));
        float w1 = ui.ButtonWidth("Play again", "", ""), w2 = ui.ButtonWidth("Back to slices", "", "");
        float rx = (sw - w1 - w2 - 8) / 2;
        if (ui.Button("again", rx, by + bh - 62, "Play again")) { ui.Feedback("again", true); Start(s); }
        if (ui.Button("back", rx + w1 + 8, by + bh - 62, "Back to slices")) { ui.Feedback("back", true); ToMenu(); }
    }
}

void DrawPerf(int sw)
{
    int units = sim.Count[0] + sim.Count[1];
    string t = $"{fpsShown:0} fps   frame {frameMs:0.00} ms\nsim {simMs:0.00} ms/frame\nunits {units}   arrows {sim.PN}\nparticles {world.Particles}\ngen0 GCs {GC.CollectionCount(0)}   alloc {allocPerFrame} B/frame";
    float w = 270, h = 96;
    Round(sw - w - 12, 62, w, h, 5, new Color(0, 0, 0, 150));
    Text(Body, t, sw - w - 2, 70, 14, C(0xcfe8b8ff));
}

void DrawMenu(int sw, int sh)
{
    float maxW = MathF.Min(1180, sw - 40), x0 = (sw - maxW) / 2, y = MathF.Max(30, sh * 0.08f);
    Text(Bold, "Pick a direction", x0, y, 54, Ink); y += 62;
    y += Wrap(Body, "Four tiny slices of the same battle game, each built around a different core. Same camera, same units, same hit feedback. Play each for two or three minutes and notice which one you want to keep playing.", x0, y, MathF.Min(760, maxW), 18, 26, Dim) + 20;
    int cols = maxW > 1000 ? 4 : 2; float gap = 12, cw = (maxW - gap * (cols - 1)) / cols, ch = 360;
    for (int i = 0; i < menuSlices.Length; i++)
    {
        var s = menuSlices[i];
        var r = new Rectangle(x0 + (i % cols) * (cw + gap), y + (i / cols) * (ch + gap), cw, ch);
        if (ui.Card("card" + s.Id, r, rr => DrawCard(s, rr))) Start(s);
    }
    y += ((menuSlices.Length + cols - 1) / cols) * (ch + gap) + 6;
    Wrap(Body, "The direction prototypes share one simulation core (Slices.Core, no Raylib) and this Raylib client. Esc returns here, F3 toggles the performance overlay, M toggles sound.", x0, y, maxW, 14, 20, Dim);
}

void DrawCard(Slice s, Rectangle r)
{
    var rng = new Random(s.Id.GetHashCode() & 0xffff);
    float Rr(float a, float b) => a + (float)rng.NextDouble() * (b - a);
    float px = r.X + 1, py = r.Y + 1, pw = r.Width - 2, ph = 130;
    BeginScissorMode((int)px, (int)py, (int)pw, (int)ph);
    Rect(px, py, pw, ph, C(s.Ground));
    void Dot(float x, float y, float rad, Color c, Color d) { Ellipse(x, y, rad + 1, rad + 1, 0, d, 10); Ellipse(x, y, rad, rad, 0, c, 10); }
    float cx = px + pw / 2, cy = py + ph / 2;
    switch (s.Id)
    {
        case "colony":
            for (float a = 0; a < 6.28f; a += .09f) Rect(cx + MathF.Cos(a) * 52 - 4, cy + MathF.Sin(a) * 40 - 4, 8, 8, C(0x7a705fff));
            Rect(cx - 12, cy - 12, 24, 24, C(0x6d6250ff)); Rect(cx - 4, cy - 4, 8, 8, Blue);
            for (int k = 0; k < 260; k++) { float a = Rr(0, 6.28f), d = Rr(64, pw); float x = cx + MathF.Cos(a) * d, y = cy + MathF.Sin(a) * d * .7f; Dot(x, y, 2.6f, C(0x8ea36aff), C(0x3d4a26ff)); }
            break;
        case "command":
            for (int rr = 0; rr < 4; rr++) for (int k = 0; k < 22; k++) { Dot(px + pw * .3f - rr * 7, py + 20 + k * 4.3f, 2.2f, Blue, C(0x1d3f66ff)); Dot(px + pw * .7f + rr * 7, py + 22 + k * 4.3f, 2.2f, Red, C(0x5c1716ff)); }
            for (int k = 0; k < 10; k++) Dot(px + pw * .45f + k * 5, py + ph - 18 + (k % 2) * 4, 3, C(0x3e8ee6ff), C(0x15324fff));
            break;
        case "front":
            Rect(px + 8, cy - 18, 14, 36, C(0x4d6f99ff)); Rect(px + pw - 22, cy - 18, 14, 36, C(0x9a4d4bff));
            for (int k = 0; k < 160; k++) { Dot(Rr(px + 40, px + pw * .52f), Rr(py + 12, py + ph - 12), 2.3f, Blue, C(0x1d3f66ff)); Dot(Rr(px + pw * .48f, px + pw - 40), Rr(py + 12, py + ph - 12), 2.3f, Red, C(0x5c1716ff)); }
            break;
        default:
            for (int k = 0; k < 120; k++) Dot(Rr(px + 10, px + pw * .4f), cy + Rr(-40, 40), 2.2f, Blue, C(0x1d3f66ff));
            for (int k = 0; k < 220; k++) Dot(Rr(px + pw * .5f, px + pw - 10), Rr(py + 10, py + ph - 10), 2.2f, Red, C(0x5c1716ff));
            Dot(px + pw * .46f, cy, 6, C(0x7cc0ffff), C(0x183a60ff));
            DrawRing(new Vector2(px + pw * .46f, cy), 7.5f, 9, 0, 360, 24, C(0xf0d27aff));
            DrawRing(new Vector2(px + pw * .46f, cy), 18, 26, -57, 57, 16, new Color(255, 248, 225, 128));
            break;
    }
    EndScissorMode();
    float tx = r.X + 14, ty = r.Y + ph + 12, tw = r.Width - 28;
    Text(Bold, s.Name, tx, ty, 30, Ink); ty += 34;
    Text(Body, s.Ref, tx, ty, 14, Dim); ty += 24;
    ty += Wrap(Body, s.Pitch, tx, ty, tw, 15, 20, Ink) + 8;
    Rect(tx, ty, tw, 1, Edge); ty += 8;
    Wrap(Body, s.Judge, tx, ty, tw, 14, 19, C(0xcfc7b0ff));
}

// ---- auto mode: scripted input + screenshots, used for headless checks ----
void AutoInput(Slice s, Sim sm, double t)
{
    if (s is WarlordSlice) { sm.In.D = t < 4; sm.In.L = t < 6; sm.In.Wx = sm.X[((WarlordSlice)s).Hero] + 60; sm.In.Wy = sm.Y[((WarlordSlice)s).Hero]; }
}

void AutoShots(Slice s)
{
    double t = GetTime() - autoStart;
    if (shotIdx == 0 && t > 0.6)
    {
        shotIdx++;
        foreach (var id in s.Id switch { "colony" => new[] { "now" }, "command" => new[] { "all", "charge" }, "front" => new[] { "sw", "sw", "gi", "s2" }, _ => Array.Empty<string>() })
            s.Buttons.First(b => b.Id == id).On();
    }
    double[] at = { 3, autoSeconds * 0.6, autoSeconds };
    if (shotIdx >= 1 && shotIdx - 1 < at.Length && t > at[shotIdx - 1])
    {
        if (shotDir != null) { Directory.CreateDirectory(shotDir); var img = LoadImageFromScreen(); ExportImage(img, Path.Combine(Path.GetFullPath(shotDir), $"{s.Id}-{shotIdx}.png")); UnloadImage(img); }
        Console.WriteLine($"[auto] {s.Id} t={t:0.0}s fps={fpsShown:0} frame={frameMs:0.00}ms sim={simMs:0.00}ms units={sim.Count[0] + sim.Count[1]} particles={world.Particles} alloc/frame={allocPerFrame}B gen0={GC.CollectionCount(0)}");
        shotIdx++;
    }
    if (t > autoSeconds + 0.5) CloseWindowRequest();
}

void CloseWindowRequest() => Environment.Exit(0);
