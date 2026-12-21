# Procedural Track Generator

Generates purpose-built style race circuits from a seed and a set of weights, sites them on hilly land, and works out a racing line and lap time.

The main program is being built in Godot and C#. See `plan.md` for progress. The finished 2D browser concept is in `concept/`: open `concept/index.html`, nothing to install.

## Set up a computer

1. Install the [.NET SDK 10](https://dotnet.microsoft.com/download) (10.0.201 or a later 10.0 version).
2. Download [Godot 4.8, .NET version](https://godotengine.org/download). It can live anywhere.
3. Open `game/project.godot` in Godot and press F5.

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
| `tools` | Exports reference data from the browser version |
| `concept` | 2D browser version, kept as the reference |

## Data credits for `concept/spa.js` and `game/data/spa.json`

- Centreline and widths: [TUM racetrack-database](https://github.com/TUMFTM/racetrack-database) (LGPL-3.0)
- Forest, buildings, gravel, grandstands and pit lanes: © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) (ODbL)
- Heights: Service public de Wallonie, Relief de la Wallonie MNT 2021-2022
- Start line position: [f1-circuits](https://github.com/bacinger/f1-circuits) (MIT)
