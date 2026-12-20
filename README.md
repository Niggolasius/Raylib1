# Battle direction slices

Four tiny, playable top-down battle prototypes that share one simulation core. They exist to pick a game direction, not to ship.

| Slice | Core idea |
|---|---|
| **Hold the Line** | Build walls and towers around a colony core, survive six zombie waves (They Are Billions style). |
| **Field Command** | Select regiments, draw battle lines, flank with cavalry, break the enemy (Total War, top-down). |
| **Push the Front** | Mine gold, buy squads, switch the whole army between defend, hold and attack (Stick War, top-down). |
| **Warlord** | You fight inside the mass battle as a hero; your army follows or charges where you point. |

## Run

Requires the .NET 8 SDK.

```
dotnet run -c Release --project src/Slices.Client
```

Esc returns to the slice menu, F3 toggles the performance overlay, M toggles sound. `--vsync` caps the frame rate to the monitor; without it the client runs uncapped.

## Benchmark (headless, no window)

```
dotnet run -c Release --project tests/Slices.Bench -- 20 1000 2500 5000
```

Runs every slice and a stress battle (N against N units) for 20 s of game time and prints average, p99 and max step time plus allocations per step.

## Layout

```
src/Slices.Core/     Simulation: units (struct of arrays), spatial grid, combat, flow field, slice rules. No Raylib.
src/Slices.Client/   Raylib-cs 8.1 client: interpolated rendering, particles, ground decals, synthesized sound, spring UI.
tests/Slices.Bench/  Headless benchmark.
```

## How it works

- The simulation runs at a fixed 60 steps per second; rendering runs at full frame rate and interpolates between the last two steps.
- Neighbour queries use a counting-sort grid rebuilt every step. No physics engine. Combat steps allocate nothing.
- Hit feedback without screen shake: white hit flash, local hit-stop (only attacker and victim freeze for 30–60 ms), knockback, squash and stretch, anticipation and lunge on attacks, bodies and debris stamped into a ground texture, and layered sound where simultaneous hits are bundled into one heavier sound.
- Colony zombies follow a Dijkstra flow field toward the core; walls are passable at high cost, so the horde breaks through when going around is too long.

## Known limits

- Units are drawn as individual rlgl triangle fans. That is fine for a few thousand units but not the final approach; the real game needs GPU instancing.
- The simulation is single-threaded. Arch ECS and multithreaded systems come with the chosen direction.
- Fonts: Barlow and Barlow Condensed, SIL Open Font License (see `src/Slices.Client/assets/fonts/OFL.txt`).
