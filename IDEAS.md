# Procedural Track Creator: Ideas

**Goal:** generate tracks that feel like purpose-built circuits (Spa, Silverstone, Hockenheim, Bahrain), not street circuits or random loops in a field, and drive them to test them.

**Core idea:** generate tracks the way a circuit designer works, not from noise. Real circuits are sequences of deliberate corners linked by straights, shaped by overtaking, flow, terrain and safety.

## Contents

1. [Generating the layout](#1-generating-the-layout)
2. [Making it look purpose-built](#2-making-it-look-purpose-built)
3. [Driving](#3-driving)
4. [Editor and extra features](#4-editor-and-extra-features)
5. [Tech options](#5-tech-options)
6. [Build order](#6-build-order)
7. [Open decisions](#7-open-decisions)

---

## 1. Generating the layout

### Corner grammar (recommended core)

Build the lap from a library of corner types with realistic parameters.

| Element | Real reference |
|---|---|
| Long straight into heavy braking | Bahrain T1, Hockenheim hairpin |
| High-speed esses | Silverstone, Maggotts/Becketts |
| Uphill compression and sweep | Spa, Eau Rouge/Raidillon |
| Long double-apex | Spa, Pouhon |
| Slow technical complex | Hockenheim stadium section |
| Final chicane or corner onto the pit straight | Spa, Bus Stop |

Rules control the sequence, for example:

- A long straight ends in a big braking zone
- At most two hairpins per lap

### Closing the loop

A sequence of corners won't naturally end where it started. An optimiser adjusts straight lengths, radii and angles until it does, while penalising:

- Self-intersections
- Sections that run too close together

### Generate many, keep the best

Simulate a lap of each candidate, then score it on:

- Overtaking spots
- Corner speed variety
- Rhythm
- Use of the site

### Track weights

Sliders shape the circuit. There are no named track styles.

| Weight | Effect |
|---|---|
| **Length** | Lap distance, 3.5-7 km |
| **Corners** | Number of corners, 9-20 |
| **Corner speed** | Technical (hairpins, chicanes) to fast (sweeps, esses) |
| **Straights** | Length of the longest straight and number of long ones |
| **Elevation** | Flat to hilly. The basic layout stays, bent to suit the land |

### How the track is refined

- **Natural straights:** gentle flat-out bends, except on the start straight
- **Following the land:** the layout bends to reduce cutting and filling
- **Racing line:** lowest-curvature path within the track edges, used for lap times, scoring and kerbs

Not tuned to any real circuit. The real Spa is a visual reference only.

### Terrain type

Scenery only, never affects the track: **forest**, **desert**, **beach** (Zandvoort) or **city** (Vegas, Baku). Not a core feature for now.

---

## 2. Making it look purpose-built

This matters as much as the layout.

- **Runoff based on speed:** gravel or tarmac, sized and placed where cars would actually leave the track
- **Kerbs:** at entry, apex and exit, placed from the racing line
- **Pit complex:** pit lane, garages, paddock and a wide grid
- **Surroundings:** barriers, catch fencing, grandstands at the best corners, marshal posts, braking boards and service roads
- **Terrain:** the track follows the land, with cut and fill around it, plus camber and crests

### Realistic limits (approximate)

| Property | Target |
|---|---|
| Lap length | 3.5-7 km |
| Track width | 12-15 m |
| Longest straight | Up to about 2 km |

---

## 3. Driving

- **Physics:** semi-arcade, with a tyre grip curve, weight transfer, downforce and surface-dependent grip
- **Timing:** lap times, sectors, track limits and a ghost car
- **AI car:** follows the racing line, reusing the lap simulation
- **Telemetry:** feeds back into the editor, such as "T4 is flat out, so tighten it"

---

## 4. Editor and extra features

- Seeds for sharing tracks
- Drag a corner and have the rest re-solve
- Lock a sector you like and regenerate the others
- Alternate layouts, like GP and National

---

## 5. Tech options

| Option | Good for | Trade-off |
|---|---|---|
| **TypeScript + Three.js** (recommended) | Runs in the browser, quick iteration, one codebase for the 2D editor and 3D driving | Needs custom vehicle physics |
| **Unity or Godot** | High-end visuals, wheel support, a full game | Heavier setup, slower iteration |

---

## 6. Build order

- [ ] **1. 2D generator:** corner grammar, loop closure and scoring
- [ ] **2. First drive:** basic 3D road with a drivable car
- [ ] **3. Shape:** elevation and camber
- [ ] **4. Circuit features:** kerbs, runoff and pits
- [ ] **5. Finish:** scenery and the editor

Driving comes early because a layout can look great on a map and still be dull to drive.

---

## 7. Open decisions

- [ ] Browser (Three.js), Unity or Godot?
