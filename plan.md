# Detailed plan: track design tool in Godot and C#

One desktop program: generate a circuit, drive it, edit it.

## Progress
- [x] Stage 1: Setup
- [x] Stage 2: Port the generator
- [x] Stage 3: Plain 3D track (checkpoint)
- [x] Stage 4: First drive
- [x] Stage 5: Controller feedback (checkpoint)
- [x] Stage 7: Track detail (checkpoint)
- [x] Stage 8: Editing (checkpoint)
- [x] Stage 11: Graphics and scenery
- [x] Stage 12: Finishing the program: cockpit stutter, a normal .exe, realistic pit lanes, tracks that cross over themselves and other real track features, better city buildings and trees
- [ ] Stage 6: Judge the layouts (moved after graphics)
- [ ] Stage 9: Assetto Corsa export
- [ ] Stage 10 (optional): Deeper driving feel

## Decisions
- A track design tool, not a game. Desktop program, Godot with C#.
- Realistic physics (adjustable assists are optional, in stage 10), aiming for how F1 25 feels on a controller.
- PS5 DualSense, wired or Bluetooth. Keyboard as backup.
- One F1-style car to start.
- First 3D version is plain: just the track on its land.
- No tuning to match real tracks. Spa is a visual reference only.
- Assetto Corsa export targets the original game and comes last.
- The repo is private.

## 1. Goals
- New track in under 1 second, without freezing the program (the browser version takes 1-2 seconds and freezes).
- **Hardware:** the laptop (RTX 2050, Ryzen 5 5500H) is the minimum, not the target for the final result. The desktop (RTX 5060 Ti 8 GB, Ryzen 7 7800X3D, 16 GB RAM) is the main machine.
  - Laptop: steady 60 fps at 1080p on low or medium settings.
  - Desktop: 120 fps at 1440p on high settings, to be adjusted to suit its monitor.
  - Graphics quality settings are built in from stage 3, so visuals can scale up without changing the track or the driving. Physics runs the same on both.
- From "New track" to driving in one button press.
- Same seed, weights and generator version always give the same track.
- Save files keep the full track, so later generator changes never alter saved work.

**Not included for now:** AI opponents, multiplayer, more cars, wheel support, damage, weather.

## 2. Tools and versions
- **Godot 4.8 .NET** (released 10 December 2026). It is very new, so 4.7.2 is the fallback if we hit engine bugs.
- **.NET SDK 10.0.201**, already installed. Godot 4.8 requires .NET 10. Pinned with `global.json`.
- **C# 14**, nullable checks on, warnings treated as errors in the core library.
- **Tests:** xunit.v3 4.0.4, using the test runner built into .NET 10.
- **Speed measurements:** BenchmarkDotNet 0.15.8.
- **Formatting:** `dotnet format`, built into the SDK.
- **Editor:** VS Code with the C# extension. Visual Studio 2022 does not support .NET 10.
- **Node 24**, already installed. Only used to export reference tracks from the browser version.
- **Stage 9 only:** SharpGLTF 1.0.7, Blender, and Assetto Corsa with ksEditor.
- Versions stay pinned, and are only upgraded between stages.

## 3. Architecture

### Projects
- `src/TrackGen.Core`: plain C#, no Godot. Generator, land, racing line, track surface, car physics, editing, save files.
- `src/TrackGen.Export`: plain C#. Turns a track into files for other programs. Added in stage 9.
- `game/`: the Godot project. Display, cameras, menus, input and sound only.
- `tests/TrackGen.Core.Tests`: automated tests, including reference data.
- `tools/`: reference exporter and speed benchmarks.
- `concept/`: the browser version, kept unchanged.

**Main rule:** `game` may use `Core`, but `Core` never uses Godot. The build enforces this, because Core has no Godot reference. It keeps Assetto Corsa export, or a change of engine, realistic.

### Core modules
- **Generation:** random numbers, corner library, composing, loop closing, checking, scoring.
- **Land:** hills, site choice, road height profile, following the land, cut and fill.
- **Track:** the finished circuit, with position, width, height, banking and surface at any point.
- **Line:** racing line and lap simulation.
- **Vehicle:** tyres, suspension, aero, engine, gearbox, assists.
- **Editing:** edit commands, undo and redo, re-closing the loop.
- **Storage:** save, load and upgrade older files.

### Main data types
- `TrackRecipe`: seed, weights and generator version.
- `TrackLayout`: the ordered list of corners, straights and bends. **This is what editing changes.**
- `Track`: the calculated result, with samples along the lap. Read-only, and rebuilt when the layout changes.
- `TrackSurface`: answers "what is under this wheel?" with height, slope and surface type.
- `CarSetup` and `CarState`: fixed car values, and what the car is doing right now.

### Key technical choices
- **The car drives on the calculated surface, not the 3D triangles.** This avoids bumps at triangle edges, and works in tests without opening Godot.
- **Car physics is my own code in Core**, not Godot's vehicle node, which is too basic for this kind of feel. It runs at a fixed 240 steps per second, and the display smooths between steps.
- **Barriers:** simple wall collisions, also in Core.
- **Accuracy:** double precision in Core, converted to single precision for display.
- **Directions:** Core uses metres with x east, y south and z up, the same as the browser version. Godot's axes (x, z, y) then line up with no mirroring.
- **Background work:** generation runs on a separate thread, can be cancelled, and hands over a finished track.
- **3D pieces:** road, kerbs, grass, runoff and walls are separate and named, which export needs later. The road is split into chunks so an edit only rebuilds what changed.

### Save files
- Readable JSON with a `.track` extension, holding a format version, recipe, layout, edits and land settings.
- Saved to a temporary file first, then swapped in, so a crash cannot ruin a save. Autosave while editing.

## 4. Stages

### Stage 1: Setup
- 1.1 Tidy `plan.md` and push it.
- 1.2 Check Godot runs with .NET 10. Its location is set per computer, so the repo works on both laptop and desktop.
- 1.3 Create the projects, pinned versions, formatting rules and `.gitignore`.
- 1.4 One passing test, a Godot scene that calls Core, and GitHub tests.
- **Done when:** a clean copy of the repo builds, tests pass, and an empty 3D scene opens.

### Stage 2: Port the generator
- 2.1 Export reference data from the browser version: about 50 tracks, plus the result of each step.
- 2.2 Port random numbers, corner library, composing and loop closing.
- 2.3 Port checks, land, road profile, site choice and following the land.
- 2.4 Port racing line, lap simulation, scoring, and the real Spa loader.
- 2.5 Speed it up: test candidates in parallel while keeping results repeatable.
- **Done when:** each step matches the reference data, 1,000 seeds produce valid tracks, and generation takes under 1 second.
- **Honest limit:** C# and the browser can round sines and cosines differently in the last digit, and one tiny difference can make the generator pick another candidate. So I promise matching *steps* and equal *quality*, not an identical track for every seed.

### Stage 3: Plain 3D track (checkpoint)
- 3.1 Smooth the 4 m samples into a continuous curve.
- 3.2 Build the road and land, blended so land never pokes through the road.
- 3.3 Free camera: fly, orbit, and jump to a corner. Mouse, keyboard and controller.
- 3.4 Graphics quality settings: low, medium, high.
- 3.5 Panel with weights, seed, New track, track stats and progress.
- 3.6 Optional overlays: racing line, corner numbers, elevation colours. Small map.
- 3.7 Load real Spa for comparison.
- **Done when:** you can generate and fly around tracks at 60 fps on the laptop with no gaps or freezes.

### Stage 4: First drive
- 4.1 Input: DualSense by USB and Bluetooth, keyboard backup, dead zones, trigger curves, unplugging and reconnecting.
- 4.2 Basic car: engine, brakes, steering, simple tyres, flat placeholder body.
- 4.3 Chase and cockpit cameras.
- 4.4 Lap timer, three sectors, track limits, and reset to track.
- 4.5 On-screen speed, gear, revs, pedals and lap time.
- 4.6 Basic save and open for generated tracks, moved forward from stage 8.
- **Done when:** you can finish timed laps on a generated track and on Spa.

### Stage 5: Controller feedback (checkpoint)
- 5.1 Fine haptics through the DualSense's own motors (USB): grip building up, front sliding, a warning before a spin, braking, grass and bumps. Plain rumble otherwise.
- 5.2 DualSense adaptive triggers: resistance, with pulses for too much brake or throttle.
- 5.3 Switches for both. Kerb rumble follows with the kerbs in stage 7.
- **Done when:** you say the feedback helps and is not tiring.

### Stage 7: Track detail (checkpoint)
- 7.0 Sound: turbo V6 made live from the car, with a whine on the throttle and a crackle under braking.
- 7.1 Surface types: road, kerb, grass, gravel and tarmac runoff, each with its own grip, drag and haptic feel.
- 7.2 Width that varies: wider at the start and in heavy braking zones, narrower in fast sections, about 12-15 m.
- 7.3 Banking that eases in and out of corners, usually 2-5 degrees. Real Spa stays flat across, as there is no data.
- 7.4 Kerbs where the racing line meets the edge: usable on exits, higher at chicanes, where they unsettle the car.
- 7.5 **Checkpoint A:** you drive width, banking and kerbs.
- 7.6 Runoff sized by speed: a mix of gravel at medium-speed corners and tarmac after long straights.
- 7.7 Barriers that the car scrapes along. No damage.
- 7.8 Pit lane that leaves and rejoins on the start straight, simple garages, grid slots, and an 80 km/h limiter.
- **Done when:** all of it can be driven over or hit without glitches.

### Stage 8: Editing (checkpoint, in your order)
- 8.1 Foundation: select, undo and redo, live warnings, and saving edits. Built first because every tool needs it.
- 8.2 Drag corners and straights, with the loop kept closed.
- 8.3 Change one corner: type, radius, angle, width, banking.
- 8.4 Raise and lower the track, then the land.
- 8.5 Lock a section and regenerate the rest.
- 8.6 Draw a track from scratch and clean it into proper corners and straights.
- Built on corner points joined by straights, so the lap closes by itself and edits stay local.
- 8.7 Switch between editing and driving at the same spot with one button.
- **Done when:** you can take a generated track, reshape it, save it, reopen it and drive it.

### Stage 11: Graphics and scenery (before stage 6)
The aim: from the cockpit, a generated track looks like a good Assetto Corsa mod track. Not photo-real.
- 11.0 (done) The F1 model from Blender replaces the box car. Turning wheels and steering wheel. Same physics.
- 11.1 (done) Light and sky: sky photos with a matching sun, better shadows, haze, and a time-of-day choice (midday, evening, overcast).
- 11.2 (done) Surfaces: real textures, a rubbered racing line, skid marks, patches and seams, worn edges.
- **Checkpoint A:** compare with Assetto Corsa from the cockpit.
- 11.3 (done) Grass near the road, then bushes and forests placed by rules.
- 11.4 (done) Trackside: catch fencing, tyre walls, braking boards, marshal posts, light gantry, advert boards with made-up brands, service roads.
- 11.5 (done) Buildings: pit building and paddock, grandstands at the best corners.
- 11.6 (done) Terrain types: forest first, then desert and beach, city last. They never change the track.
- 11.7 (done) Car polish, last: driver, live wheel screen, mirrors.
- **Checkpoint B:** fly and drive several tracks, then fix what looks wrong.
- **Rules:** CC0 files or our own models only, sources listed. Large files use Git LFS (free up to 10 GB). Scenery is placed in the core library as named objects so it can be exported later.
- **Checks:** nothing stands on the road, runoff or pit lane on 100 tracks; same seed, same scenery; laptop at 60 fps or more at 1080p on medium.

### Stage 6 (moved after graphics): Judge the layouts
- 6.1 You drive a fixed set of 12 tracks and rate them inside the program (**Track test**). Every lap is recorded. Built, waiting for results.
- 6.2 I look for common causes of bad ratings: blind crests, awkward rhythm, corners too close together.
- 6.3 Fix the generator and re-check. This changes tracks for old seeds, so the generator version goes up.
- **Done when:** most new tracks are ones you would drive again.

### Stage 9: Assetto Corsa export
- 9.1 **Small trial first:** get a plain test road into the game by hand. This proves the route before building any more.
- 9.2 Export named road, kerb, grass and wall pieces, plus grid, pit and timing markers.
- 9.3 Convert to FBX (likely glTF through Blender), then KN5 in ksEditor by hand.
- 9.4 Generate the track's folder, info and map files.
- 9.5 Write a short step-by-step guide.
- **Done when:** an exported track loads in the original game in practice and hotlap modes.
- **Could start earlier:** 9.1 can move to after stage 7 if you want early certainty.

### Stage 10 (optional): Deeper driving feel
Moved out of stage 5, because the car already feels good. Pick any of these, in any order.
- 10.1 Tyres with wheels that really lock and spin (simplified Pacejka model).
- 10.2 Springs, dampers, anti-roll bars and ride height.
- 10.3 A DRS-style option.
- 10.4 Manual gears, differential and engine braking.
- 10.5 Assists with off, medium and high: steering help, traction control, ABS, stability.
- 10.6 Live tuning panel and telemetry graphs.

## 5. Testing

### Automatic, on every push
- **Generator:** reference data per step, plus rules checked over hundreds of seeds: loop closes, no overlaps, slopes within limits, flat start straight, racing line inside the edges, no invalid numbers.
- **Repeatable:** same recipe twice gives exactly the same track, including with parallel work.
- **Surface:** height and slope have no jumps, including across the start line.
- **Car:** stands still on a slope, brakes in a straight line, never gains energy from nowhere, same inputs give the same lap.
- **Robot driver:** a simple driver follows the racing line to complete laps on many tracks. This catches broken tracks and broken physics together.
- **Editing:** thousands of random edits with undo must return to the exact starting track.
- **Files:** save and load give the same track, and old versions still open.

### Before each stage is finished
- Godot launched automatically to load tracks and check for errors.
- Screenshots of fixed tracks, which I look at myself.
- Speed checks against the targets in section 1.
- A short list for you of anything only a person can judge, mainly feel and controller behaviour.

## 6. How we work
- One branch per stage, with small commits, merged to `main` when its "done when" is met. You approve the merge at checkpoints.
- Each finished stage gets a version tag, such as `v0.3`, so you can always go back.
- `plan.md` tracks progress and any changes to decisions.
- I ask before installing anything or adding a dependency.

## 7. Risks
- **Driving feel (highest).** Mostly judgement, so it comes early, with live tuning and repeated feedback.
- **Godot 4.8 is days old.** Fall back to 4.7.2. Core is unaffected either way.
- **DualSense extras.** Godot cannot drive the adaptive triggers, so the program sends them to the controller itself, on Windows only. USB is tested; Bluetooth is not yet.
- **Editing while keeping the loop closed.** Dragging one corner must move others. Locked sections, limits and clear warnings keep this predictable.
- **Assetto Corsa route.** The FBX steps are unproven, which is why 9.1 is a trial.
- **Growing scope.** New ideas go to `IDEAS.md` and are considered between stages.

## 8. Data and licences
- Spa stays in its own file, and the program must work without it.
- Before any public release: delete Spa, remove it from git history, and check the licences of everything included.
