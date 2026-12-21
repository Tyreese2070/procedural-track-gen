# Procedural Track Generator

Generates purpose-built style race circuits from a seed and a set of weights, sites them on hilly land, and works out a racing line and lap time.

**Run it:** open `concept/index.html` in a browser. There is nothing to install.

| File | Purpose |
|---|---|
| `concept/generator.js` | Layout, land, racing line and lap simulation |
| `concept/render.js` | Top-down map, graphs and controls |
| `concept/spa.js` | Real Spa-Francorchamps, for visual reference |
| `IDEAS.md` | Design ideas |
| `plan.md` | What happens next |

## Data credits for `concept/spa.js`

- Centreline and widths: [TUM racetrack-database](https://github.com/TUMFTM/racetrack-database) (LGPL-3.0)
- Forest, buildings, gravel, grandstands and pit lanes: © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) (ODbL)
- Heights: Service public de Wallonie, Relief de la Wallonie MNT 2021-2022
- Start line position: [f1-circuits](https://github.com/bacinger/f1-circuits) (MIT)
