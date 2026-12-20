using System.Diagnostics;
using Arpg.Core;

// Headless run of the auto-playing mage: plays several areas without a window and reports
// whether the AI clears them, how often it dies, how the triggers fire, and the step cost.
int areas = args.Length > 0 ? int.Parse(args[0]) : 6;
float maxSeconds = args.Length > 1 ? float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 240;

var build = new Build();
var w = new World(build, 1);
var sw = new Stopwatch();
for (int a = 0; a < areas; a++)
{
    var biome = a % 2 == 0 ? Biome.SunlitTemple : Biome.CrystalHollow;
    w.StartArea(1000 + a * 17, biome, a);
    int steps = 0, triggers = 0, crits = 0, freezes = 0, shatters = 0, casts = 0, hits = 0, deaths = 0;
    double maxMs = 0, totMs = 0; long alloc0 = GC.GetAllocatedBytesForCurrentThread();
    int mobs0 = w.MobsAlive;
    while (w.Time < maxSeconds && !(w.Cleared && w.ClearT > 3))
    {
        if (w.Ult >= 1) w.UseUltimate();
        sw.Restart();
        w.Step();
        double ms = sw.Elapsed.TotalMilliseconds; totMs += ms; if (ms > maxMs) maxMs = ms;
        steps++;
        foreach (var e in w.Events)
            switch (e.Type)
            {
                case Ev.Trigger: triggers++; break;
                case Ev.Crit: crits++; hits++; break;
                case Ev.Hit: hits++; break;
                case Ev.Freeze: freezes++; break;
                case Ev.Shatter: shatters++; break;
                case Ev.Cast: casts++; break;
                case Ev.Death: deaths++; break;
            }
        w.Events.Clear();
        if (w.Dead && w.DeadT > 2) { w.Hp = w.MaxHp; w.Dead = false; w.DeadT = 0; } // keep going to measure the whole area
    }
    long alloc = GC.GetAllocatedBytesForCurrentThread() - alloc0;
    Console.WriteLine($"area {a} {biome,-13} tier {a}  rooms {w.Map.Rooms.Count} visited {w.RoomsVisited + 1}  mobs {mobs0} left {w.MobsAlive}  cleared={w.Cleared} t={w.Time:0}s  deaths={deaths}" +
                      $"  casts={casts} hits={hits} crits={crits} freezes={freezes} shatters={shatters} triggers={triggers}  gold={w.Gold} items={w.ItemsFound}" +
                      $"  step avg {totMs / steps:0.000} ms max {maxMs:0.00} ms  alloc {alloc / 1024} KB  intent='{w.Intent}'");
}
Console.WriteLine("levels: " + string.Join(", ", build.Slots.Select(s => $"{s.Id} {s.Level} ({s.OpenSockets} sockets)")) + "  owned supports: " + string.Join(", ", Enumerable.Range(0, (int)SupportId.Count).Where(i => build.Owned[i]).Select(i => (SupportId)i)));
