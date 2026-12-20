# Battle direction slices

Tiny, playable battle prototypes that share one simulation core. They exist to pick a game direction, not to ship.

| Slice | Core idea |
|---|---|
| **Warlord: Raids** (3D) | The chosen direction. Raid enemy camps as a warlord with four abilities, collect silver and gold, spend it in the war camp on troops and upgrades, then storm the Warchief's Hold. |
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

### Warlord: Raids controls

| Input | Action |
|---|---|
| WASD | Move the warlord |
| Mouse | Aim |
| Left mouse | Cleave (wide sweep) |
| Right mouse or Space | Dash |
| Q | War Stomp (stuns and throws back everything around you) |
| E | Whirlwind (spin attack while moving) |
| 1 / 2 | Army follows you / army charges to the cursor |
| Tab | War camp (only when no enemy is close) |
| Wheel | Zoom from close-up to the whole battle |
| V | Switch between angled 3D view and top-down view |

`--auto raid --shots <dir> --seconds 16` plays the slice by itself and saves three screenshots, which is how it is checked headless.

## Windows .exe

```
dotnet publish src/Slices.Client -c Release -r win-x64 -o publish/win
```

Produces `publish/win/BattleSlices.exe`: one self-contained file (about 36 MB) with the .NET runtime, raylib and the fonts inside. It runs on a Windows PC without .NET installed. Without a console window, a crash is written to `crash.log` next to the .exe.

## Benchmark (headless, no window)

```
dotnet run -c Release --project tests/Slices.Bench -- 20 1000 2500 5000
```

Runs every slice and a stress battle (N against N units) for 20 s of game time and prints average, p99 and max step time plus allocations per step.

## Layout

```
src/Slices.Core/     Simulation: units (struct of arrays), spatial grid, combat, flow field, slice rules. No Raylib.
src/Slices.Client/   Raylib-cs 8.1 client: interpolated rendering, particles, ground decals, synthesized sound, spring UI.
                     Renderer3D.cs draws the Raids slice in 3D with GPU instancing.
tests/Slices.Bench/  Headless benchmark.
```

## How it works

- The simulation runs at a fixed 60 steps per second; rendering runs at full frame rate and interpolates between the last two steps.
- Neighbour queries use a counting-sort grid rebuilt every step. No physics engine. Combat steps allocate nothing.
- Hit feedback without screen shake: white hit flash, local hit-stop (only attacker and victim freeze for 30–60 ms), knockback, squash and stretch, anticipation and lunge on attacks, bodies and debris stamped into a ground texture, and layered sound where simultaneous hits are bundled into one heavier sound.
- Colony zombies follow a Dijkstra flow field toward the core; walls are passable at high cost, so the horde breaks through when going around is too long.

## Known limits

- The 2D slices draw units as individual rlgl triangle fans. The 3D Raids slice already uses GPU instancing (one `DrawMeshInstanced` call per mesh and colour), but its units are placeholder primitives, not real models.
- The 3D view reuses the 2D simulation (x/y on the ground plane); height only exists in rendering (loot, particles, falling bodies).
- The client still allocates a few KB per frame for HUD strings. The simulation allocates nothing.
- The simulation is single-threaded. Arch ECS and multithreaded systems come with the chosen direction.
- Fonts: Barlow and Barlow Condensed, SIL Open Font License (see `src/Slices.Client/assets/fonts/OFL.txt`).
