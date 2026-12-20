using System.Diagnostics;
using System.Numerics;
using Arpg.Client;
using Arpg.Core;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static Arpg.Client.Gfx;

// ---------------------------------------------------------------------------------------------
// Arcane Delve: an auto-playing ARPG prototype. The mage clears areas on its own; the player builds
// gems, supports and triggers, and presses the ultimate. Simulation at a fixed 60 Hz (Arpg.Core, no Raylib),
// rendering uncapped and interpolated.
// Args: --vsync | --auto [--shots <dir>] [--seconds N] [--tier N] [--cave]   (auto mode is for headless checks)
// ---------------------------------------------------------------------------------------------
AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    string text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{e.ExceptionObject}\n";
    try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "crash.log"), text); }
    catch { try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "ArcaneDelve-crash.log"), text); } catch { } }
};

bool auto = false, vsync = false, startCave = false; string? shotDir = null; float autoSeconds = 30; int tier = 0;
for (int a = 0; a < args.Length; a++)
{
    if (args[a] == "--auto") auto = true;
    else if (args[a] == "--shots" && a + 1 < args.Length) shotDir = args[++a];
    else if (args[a] == "--seconds" && a + 1 < args.Length) autoSeconds = float.Parse(args[++a], System.Globalization.CultureInfo.InvariantCulture);
    else if (args[a] == "--tier" && a + 1 < args.Length) tier = int.Parse(args[++a]);
    else if (args[a] == "--cave") startCave = true;
    else if (args[a] == "--vsync") vsync = true;
}

SetConfigFlags(ConfigFlags.Msaa4xHint | ConfigFlags.ResizableWindow | (vsync ? ConfigFlags.VSyncHint : 0));
InitWindow(1600, 900, "Arcane Delve");
SetWindowMinSize(1100, 680);
SetExitKey(KeyboardKey.Null);
SetTargetFPS(0);
LoadFonts();
var audio = new Audio(); audio.Init();
var ui = new Ui { Audio = audio };
var renderer = new Renderer(); renderer.Init();
var fx = new Fx();
var hud = new Hud(ui);
var build = new Build();
var world = new World(build, 7);
int areaSeed = 4242 + Environment.TickCount % 1000;
bool perf = auto;
float acc = 0;
double simMs = 0, frameMs = 0, fpsShown = 0, simAcc = 0, frameAcc = 0, perfT = 0; int perfFrames = 0; long allocFrame = 0, allocAcc = 0;
var swSim = new Stopwatch(); var swFrame = new Stopwatch();
double autoStart = 0; int shotIdx = 0;

Biome BiomeFor(int t) => (t % 2 == 0) != startCave ? Biome.SunlitTemple : Biome.CrystalHollow;

void StartArea()
{
    areaSeed++;
    world.StartArea(areaSeed, BiomeFor(tier), tier);
    renderer.SetBiome(world.Map.Biome);
    renderer.Snap(world.X, world.Y);
    fx.Clear();
    hud.Banner(world.Map.Name, $"Tier {tier + 1}  \u00b7  {(world.Map.Biome == Biome.SunlitTemple ? "Sunlit Temple" : "Crystal Hollow")}");
}
StartArea();
autoStart = GetTime();

while (!WindowShouldClose())
{
    swFrame.Restart();
    long alloc0 = GC.GetAllocatedBytesForCurrentThread();
    float dt = MathF.Min(0.1f, GetFrameTime());
    int sw = GetScreenWidth(), sh = GetScreenHeight();
    ui.Begin(dt);

    // ---- input ----
    if (IsKeyPressed(KeyboardKey.F3)) perf = !perf;
    if (IsKeyPressed(KeyboardKey.M)) audio.On = !audio.On;
    if (IsKeyPressed(KeyboardKey.Tab)) { hud.EditorOpen = !hud.EditorOpen; ui.Feedback("gems", true); }
    if (IsKeyPressed(KeyboardKey.Escape) && hud.EditorOpen) hud.EditorOpen = false;
    float wheel = GetMouseWheelMove();
    if (wheel != 0 && !hud.EditorOpen) renderer.Zoom(wheel);
    if ((IsKeyPressed(KeyboardKey.Space) || hud.UltRequested) && !hud.EditorOpen)
    {
        if (world.UseUltimate()) ui.Feedback("ult", true); else ui.Feedback("ult", false);
    }
    hud.UltRequested = false;
    if (auto) AutoDrive(GetTime() - autoStart);

    // ---- simulation (paused while the gem editor is open) ----
    swSim.Restart();
    if (!hud.EditorOpen)
    {
        acc += dt;
        int steps = 0;
        while (acc >= World.Dt && steps < 6) { world.Step(); acc -= World.Dt; steps++; }
        if (steps == 6) acc = 0;
    }
    simMs = swSim.Elapsed.TotalMilliseconds;
    float al = hud.EditorOpen ? 1 : acc / World.Dt;

    foreach (var e in world.Events) { fx.Handle(world, e, audio); hud.Handle(world, e); }
    world.Events.Clear();
    audio.Flush();

    if (world.Cleared && world.ClearT > 6) { tier++; StartArea(); }
    if (world.Dead && world.DeadT > 3.5f) StartArea();

    // ---- camera and effects ----
    float mx = world.PX + (world.X - world.PX) * al, my = world.PY + (world.Y - world.PY) * al;
    renderer.UpdateCamera(mx, my, 1 - MathF.Exp(-dt * 6));
    var view = renderer.GroundView(sw, sh);
    if (!hud.EditorOpen) { fx.Update(dt); Spells.Trails(world, fx, dt, view, (float)GetTime()); }

    // ---- draw ----
    BeginDrawing();
    ClearBackground(world.Map.Biome == Biome.SunlitTemple ? C(0x3a3024ff) : C(0x07070cff));
    renderer.Begin();
    renderer.Render(world, fx, al, view, (float)GetTime());
    // soft vignette for depth
    DrawRectangleGradientV(0, 0, sw, 150, new Color(8, 7, 6, 130), new Color(8, 7, 6, 0));
    DrawRectangleGradientV(0, sh - 190, sw, 190, new Color(8, 7, 6, 0), new Color(8, 7, 6, 160));
    if (world.HitFlash > 0) { float u = world.HitFlash / 0.12f; DrawRectangleGradientH(0, 0, 120, sh, new Color(200, 30, 20, (int)(90 * u)), new Color(200, 30, 20, 0)); DrawRectangleGradientH(sw - 120, 0, 120, sh, new Color(200, 30, 20, 0), new Color(200, 30, 20, (int)(90 * u))); }
    Spells.DrawLabels(world, renderer.Cam, sw, sh);
    BossBar(sw);
    fx.DrawNumbers(renderer.Cam, sw, sh);
    hud.Draw(world, sw, sh, dt, tier);
    if (perf) PerfOverlay(sw);
    EndDrawing();

    if (auto) AutoShots();

    // ---- perf numbers ----
    allocFrame = GC.GetAllocatedBytesForCurrentThread() - alloc0;
    frameAcc += swFrame.Elapsed.TotalMilliseconds; simAcc += simMs; allocAcc += allocFrame; perfFrames++;
    perfT += dt;
    if (perfT > 0.5)
    {
        fpsShown = perfFrames / perfT; frameMs = frameAcc / perfFrames; simMs = simAcc / perfFrames; allocFrame = allocAcc / perfFrames;
        perfFrames = 0; perfT = 0; frameAcc = 0; simAcc = 0; allocAcc = 0;
    }
}
CloseAudioDevice();
CloseWindow();

void BossBar(int sw)
{
    int b = world.BossIndex;
    if (b < 0 || !world.MAlive[b] || !world.MAggro[b]) return;
    float w = MathF.Min(640, sw - 300), x = (sw - w) / 2, y = 92;
    TextC(Bold, Characters.MobName(world.Map.Biome, MobKind.Boss), sw / 2f, y - 30, 26, C(0xffb070ff));
    Round(x, y, w, 12, 3, new Color(0, 0, 0, 170));
    Round(x, y, w * MathF.Max(0, world.MHp[b] / world.MMaxHp[b]), 12, 3, C(0xd8443fff));
    if (world.MFreezeBuild[b] > 0) Round(x, y + 15, w * world.MFreezeBuild[b], 4, 2, C(0x8fd0ffff));
    if (world.MShock[b] > 0) Text(Cond, "Shocked", x + w + 10, y - 3, 16, C(0xfff7a0ff));
    if (world.MFreeze[b] > 0) Text(Cond, "Frozen", x + w + 10, y + 13, 16, C(0xbfe6ffff));
}

void PerfOverlay(int sw)
{
    string s = $"{fpsShown:0} fps  \u00b7  frame {frameMs:0.00} ms  \u00b7  sim {simMs:0.00} ms  \u00b7  monsters {world.MobsAlive}  \u00b7  particles {fx.Particles}  \u00b7  alloc/frame {allocFrame} B";
    float w = Measure(Body, s, 15) + 20;
    Round(sw / 2f - w / 2, 8, w, 24, 4, new Color(0, 0, 0, 170));
    TextC(Body, s, sw / 2f, 12, 15, Ink);
}

// ---- auto mode: scripted checks with screenshots ----
void AutoDrive(double t)
{
    if (world.Ult >= 1 && t > 6) world.UseUltimate();
    hud.EditorOpen = t > 2.0 && t < 3.2; // the second screenshot shows the gem editor
}

void AutoShots()
{
    double t = GetTime() - autoStart;
    double[] at = { 1.5, 2.8, autoSeconds * 0.35, autoSeconds * 0.6, autoSeconds * 0.85, autoSeconds };
    if (shotIdx < at.Length && t > at[shotIdx])
    {
        if (shotDir != null) { Directory.CreateDirectory(shotDir); var img = LoadImageFromScreen(); ExportImage(img, Path.Combine(Path.GetFullPath(shotDir), $"shot-{shotIdx}.png")); UnloadImage(img); }
        Console.WriteLine($"[auto] t={t:0.0}s fps={fpsShown:0} frame={frameMs:0.00}ms sim={simMs:0.00}ms mobs={world.MobsAlive} particles={fx.Particles} alloc/frame={allocFrame}B intent='{world.Intent}' rooms={world.RoomsVisited} kills={world.Kills}");
        shotIdx++;
    }
    if (t > autoSeconds + 0.3) Environment.Exit(0);
}
