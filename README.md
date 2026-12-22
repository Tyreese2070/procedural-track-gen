# Procedural Track Generator

A Windows program that generates race circuits in the style of purpose-built tracks, and lets you drive and edit them.

- **Generate:** a seed and a few sliders give a full circuit on hilly land, with kerbs, runoff, barriers, a pit lane and scenery. The same seed and sliders always give the same track.
- **Drive:** an F1-style car with lap timing, engine sound and PS5 controller feedback.
- **Edit:** drag corners, reshape them, lock the ones you like and regenerate the rest, or draw a lap by hand.
- **Save:** keep tracks as files that later versions can still open.

Built with Godot and C#. `plan.md` has the design and what may come next. The original 2D browser concept is in `concept/`: open `concept/index.html`, nothing to install.

## Set up a computer

1. Install the [.NET SDK 10](https://dotnet.microsoft.com/download) (10.0.201 or a later 10.0 version).
2. Download [Godot 4.8, .NET version](https://godotengine.org/download). It can live anywhere.
3. Open `game/project.godot` in Godot and press F5.

## Making a normal program

`tools/build_exe.sh /path/to/Godot_console.exe` (in Git Bash) makes `build/TrackGenerator/TrackGenerator.exe`, which runs without Godot or .NET installed. Copy the whole folder, not just the `.exe`. It needs one file from Godot's export templates; the script says which.

## Commands

    dotnet build
    dotnet test
    dotnet format

## Folders

| Folder | Purpose |
|---|---|
| `src/TrackGen.Core` | Generator, land, racing line and car physics. Plain C#, never uses Godot |
| `game` | Godot project: display, menus and input |
| `tests` | Automated tests |
| `tools` | Builds the program, and prepares models, pictures and test data |
| `concept` | 2D browser version, kept as the reference |

## Controls

| Action | Mouse and keyboard | Controller |
|---|---|---|
| Look | Hold right mouse | Right stick |
| Fly | WASD, Q/E for down/up | Left stick, L2/R2 for down/up |
| Faster | Shift | Hold L3 |
| Fly speed | Wheel | |
| Orbit | Hold middle mouse, wheel to zoom | |
| Previous/next corner | , and . | D-pad left/right |
| Overview | F | D-pad up |
| Ride a lap | R | Square |
| Start driving | Enter | Cross |
| Start editing | Tab | D-pad down |
| New track | N | Triangle |
| Hide panels | H | |
| Full screen | F11 | |

### Driving

| Action | Keyboard | Controller |
|---|---|---|
| Throttle | W or Up | R2 |
| Brake, then reverse | S or Down | L2 |
| Steer | A/D or Left/Right | Left stick |
| Change camera | C | Square |
| Back onto the track | Backspace | Triangle |
| Sound on or off | M | |
| Change engine sound | V | |
| Restart from the grid | R | Create |
| Stop driving | Esc | Options |
| Edit where the car is | Tab | D-pad down |

### Editing

The lap always stays closed, and changing a corner only affects the road near it.

| Action | How |
|---|---|
| Move a corner or straight | Drag its circle or diamond |
| Change a corner | Click it, then use the sliders: radius, angle, width, banking, height |
| Remove a corner | Delete |
| Raise or lower the road | Page Up, Page Down |
| Lock or unlock | L, or Shift+click |
| Replace everything that is not locked | Regenerate unlocked corners. The start straight always stays |
| Add a corner, chicane or hill | Pick the tool, then click |
| Draw a lap by hand | Draw a new track |
| Undo, redo | Ctrl+Z, Ctrl+Y |
| Save | Ctrl+S |
| Drive from the selected corner | Tab, or Cross |
| Pan, zoom | Drag the ground, wheel |
| Finish | Esc |

Every edit is also kept automatically: **Last edit** in the side panel brings it back. Real Spa cannot be edited.

Saved tracks are `.track` files. The program suggests a `Track Generator` folder in your Documents.

## Beside the track

| Surface | What it does |
|---|---|
| Exit and apex kerbs | Low and nearly as grippy as the road |
| Chicane kerbs | Higher, less grip, and they unsettle the car |
| Tarmac runoff | A little less grip, hardly slows you |
| Gravel | Little grip and slows you a lot |
| Grass | Little grip |
| Barriers | You scrape along them and lose speed, with no damage |
| Pit lane | Leaves before the last corner and rejoins after turn 1 where there is room, otherwise on the start straight. An 80 km/h limiter works by itself |

Generated tracks also vary in width and have banked corners. Real Spa keeps its surveyed widths, and has no banking or pit lane.

## Graphics

- **Special feature** in the side panel builds something into the track: a bridge where the lap crosses itself, a steeply banked corner, a corkscrew, one very long corner or a last corner that opens up. "Surprise" lets the seed pick.
- **Track test** in the side panel lines up 12 fixed tracks to drive and rate. Every lap is recorded: times, track limits, barrier hits, spins, and speed, pedals and position every 10 metres. While driving, D-pad right (G) marks a good corner and D-pad left (B) a bad one. Results go in `Documents/Track Generator/Track test 1`.
- **Terrain** in the side panel: forest, desert, beach or city. It only changes the surroundings, never the track, and is saved with it.
- **Time of day** in the side panel: midday, evening or overcast. It only changes the look.
- **Graphics** sets shadows, smoothing and detail. It never changes the track or the driving.
- Textures, skies and the car model are in `game/Assets`, stored with Git LFS. Credits are in `game/Assets/SOURCES.md`.
- On a new computer, run `git lfs install` once before cloning. If the car or textures are missing, run `git lfs pull`.
- The scripts in `tools/blender` rebuild the car, plants and skies from their source files.

## The real Spa (optional)

The real Spa data (`concept/spa.js` and `game/data/spa.json`) is not in this repo. Without it, the **Show real Spa** button stays hidden and its tests are skipped. It was made from:

- Centreline and widths: [TUM racetrack-database](https://github.com/TUMFTM/racetrack-database) (LGPL-3.0)
- Forest, buildings, gravel, grandstands and pit lanes: © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) (ODbL)
- Heights: Service public de Wallonie, Relief de la Wallonie MNT 2021-2022
- Start line position: [f1-circuits](https://github.com/bacinger/f1-circuits) (MIT)

## Controller feedback

| You feel | It means |
|---|---|
| A hum that grows, more in one hand | Grip in use. The stronger side is the outside of the corner |
| The hum breaks up into a rough scrub | The front is sliding wide |
| Heavy, slow beats in both hands | The back is about to step out |
| A low push while braking | How hard you are slowing |
| Brake trigger judders | Locking up: ease off a little |
| Throttle trigger buzzes | Wheelspin |
| Rough rumble | Grass or gravel |
| Ridges in one hand | That side is on a kerb |
| Harsh grinding | Scraping a barrier |
| Short knock | Gear change up, or a bump |

Vibration and trigger effects can be switched off in the side panel. The full effects need a DualSense on Windows with a USB cable. Without the cable, or with another controller, you get simpler rumble.

## Car data

The car's grip was fitted to public telemetry of the fastest lap of 2025 Formula 1 qualifying at Spa, provided by [OpenF1](https://openf1.org). Only a few corner speeds are kept, in the tests. This project is not connected with Formula 1.

## Licence

The code and the car model are under the [MIT licence](LICENSE). Textures, skies and plants are public domain (CC0) from Poly Haven: see `game/Assets/SOURCES.md`.
