using System.Diagnostics;
using Slices.Core;

// Headless benchmark: runs the simulation without any rendering and reports step times and allocations.
// Usage: dotnet run -c Release --project tests/Slices.Bench [seconds] [stressUnitsPerSide...]
float seconds = args.Length > 0 ? float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture) : 30;
var stress = args.Skip(1).Select(int.Parse).ToArray();
if (stress.Length == 0) stress = new[] { 1000, 2500, 5000 };

Console.WriteLine($"Headless simulation benchmark, {seconds:0} s of game time per run, fixed step 1/60 s");
Console.WriteLine($"{"run",-22}{"units",8}{"avg ms",9}{"p99 ms",9}{"max ms",9}{"alloc/step",12}{"gen0 GCs",10}");

foreach (var slice in Slice.All()) Run(slice.Name, slice, seconds, null);
foreach (int n in stress) Run($"Stress {n}+{n}", new Stress(n), seconds, n);

static void Run(string name, Slice slice, float seconds, int? n)
{
    var sim = new Sim();
    sim.Reset(slice);
    int steps = (int)(seconds / Sim.Step);
    var times = new double[steps];
    // warm-up so JIT does not count
    for (int k = 0; k < 120; k++) { sim.Tick(); sim.Fx.Clear(); }
    int peak = 0;
    long alloc0 = GC.GetAllocatedBytesForCurrentThread();
    int gc0 = GC.CollectionCount(0);
    var sw = new Stopwatch();
    for (int k = 0; k < steps; k++)
    {
        sw.Restart();
        sim.Tick();
        sw.Stop();
        sim.Fx.Clear();
        times[k] = sw.Elapsed.TotalMilliseconds;
        peak = Math.Max(peak, sim.Count[0] + sim.Count[1]);
        if (slice.Ended) { Array.Resize(ref times, k + 1); break; }
    }
    long alloc = GC.GetAllocatedBytesForCurrentThread() - alloc0;
    Array.Sort(times);
    double avg = times.Average(), p99 = times[(int)(times.Length * 0.99)], max = times[^1];
    Console.WriteLine($"{name,-22}{peak,8}{avg,9:0.000}{p99,9:0.000}{max,9:0.000}{alloc / Math.Max(1, times.Length),12}{GC.CollectionCount(0) - gc0,10}");
}

/// <summary>Two hordes walk into each other; used to find the unit ceiling.</summary>
sealed class Stress : Slice
{
    readonly int n;
    public Stress(int n) { this.n = n; }
    public override string Id => "stress";
    public override string Name => "Stress";
    public override string Ref => "";
    public override string Pitch => "";
    public override string Judge => "";
    public override string Help => "";
    public override void Init()
    {
        Sim.WW = 3200; Sim.WH = 2000;
        for (int k = 0; k < n; k++)
        {
            int a = Sim.Spawn(k % 10 == 0 ? UT.Archer : UT.Infantry, 0, Rnd(200, 900), Rnd(100, 1900));
            Sim.GX[a] = 2600; Sim.GY[a] = Sim.Y[a]; Sim.Aggro[a] = Sim.Type[a] == UT.Archer ? 220 : 90;
            int b = Sim.Spawn(k % 10 == 0 ? UT.Archer : UT.Infantry, 1, Rnd(2300, 3000), Rnd(100, 1900));
            Sim.GX[b] = 600; Sim.GY[b] = Sim.Y[b]; Sim.Aggro[b] = Sim.Type[b] == UT.Archer ? 220 : 90;
        }
    }
    public override void Hud(List<Chip> chips) { }
}
