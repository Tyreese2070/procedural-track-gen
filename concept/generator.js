// Procedural circuit generator (no rendering, no dependencies).
// Pipeline: weights -> corner grammar -> close the loop -> reject bad layouts -> simulate -> keep best -> site it on a landscape
//           -> bend it to follow the land -> racing line and lap simulation.
// Units: metres, radians, m/s. Y points down, so a positive angle is a right-hander.
(function (root) {
  'use strict';

  const DS = 4;          // sample spacing along the lap
  const G = 9.81;
  const DEG = Math.PI / 180;

  // ---------- random ----------
  function makeRng(text) {
    let h = 1779033703;
    for (const ch of String(text)) h = Math.imul(h ^ ch.codePointAt(0), 3432918353), h = (h << 13) | (h >>> 19);
    const next = () => {
      h = (h + 0x6d2b79f5) | 0;
      let t = Math.imul(h ^ (h >>> 15), 1 | h);
      t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
    return {
      next,
      range: (a, b) => a + (b - a) * next(),
      int: (a, b) => a + Math.floor(next() * (b - a + 1)),
      pick: (arr) => arr[Math.floor(next() * arr.length)],
      shuffle(arr) {
        for (let i = arr.length - 1; i > 0; i--) {
          const j = Math.floor(next() * (i + 1));
          [arr[i], arr[j]] = [arr[j], arr[i]];
        }
        return arr;
      },
    };
  }

  // ---------- corner grammar ----------
  const corner = (deg, R) => ({ type: 'C', a: deg * DEG, R });
  const straight = (L, min, max) => ({ type: 'S', L, min, max });
  const bend = (deg, len) => ({ type: 'B', a: deg * DEG, len }); // gentle flat-out curve, not counted as a corner
  const elLength = (e) => (e.type === 'S' ? e.L : e.type === 'B' ? e.len : Math.abs(e.a) * e.R);
  const gap = (r, a, b) => straight(r.range(a, b), a * 0.6, b * 1.8);

  // Each module returns elements for a right-handed version; the composer may flip it.
  const MODULES = {
    hairpin: (r) => [corner(r.range(140, 175), r.range(18, 30))],
    heavy: (r) => [corner(r.range(80, 120), r.range(26, 48))],
    medium: (r) => [corner(r.range(50, 100), r.range(60, 115))],
    sweep: (r) => [corner(r.range(30, 65), r.range(190, 340))],
    doubleApex: (r) => [corner(r.range(50, 75), r.range(105, 150)), gap(r, 40, 80), corner(r.range(45, 70), r.range(100, 145))],
    chicane: (r) => [corner(r.range(55, 85), r.range(22, 34)), gap(r, 14, 30), corner(-r.range(55, 85), r.range(22, 34))],
    esses: (r) => {
      const out = [], n = r.int(3, 5);
      let R = r.range(190, 230);
      for (let i = 0; i < n; i++) {
        if (i) out.push(gap(r, 15, 45));
        out.push(corner((i % 2 ? -1 : 1) * r.range(38, 66), R));
        R *= r.range(0.72, 0.9); // tightens as it goes, like Becketts
      }
      return out;
    },
    compression: (r) => [ // Eau Rouge / Raidillon
      corner(-r.range(28, 42), r.range(120, 160)), gap(r, 12, 25),
      corner(r.range(50, 68), r.range(125, 170)), gap(r, 20, 40),
      corner(-r.range(22, 34), r.range(190, 260)),
    ],
    combo: (r) => [ // braking zone into a right-left-right, like Les Combes or Bahrain T1-3
      corner(r.range(70, 100), r.range(34, 55)), gap(r, 25, 60),
      corner(-r.range(50, 85), r.range(45, 80)), gap(r, 40, 110),
      corner(r.range(45, 80), r.range(60, 110)),
    ],
    stadium: (r) => [ // slow technical complex
      corner(r.range(60, 90), r.range(55, 85)), gap(r, 60, 130),
      corner(-r.range(130, 165), r.range(28, 42)), gap(r, 70, 150),
      corner(r.range(35, 60), r.range(70, 110)), gap(r, 40, 90),
      corner(r.range(75, 110), r.range(35, 55)),
    ],
  };
  const BRAKING = new Set(['hairpin', 'heavy', 'chicane', 'combo']);

  // The weights are the only thing (besides the seed) that shapes the circuit.
  const WEIGHTS = {
    length: { label: 'Length', min: 3.5, max: 7, step: 0.1, def: 5.4, unit: ' km' },
    corners: { label: 'Corners', min: 9, max: 20, step: 1, def: 15, unit: '' },
    speed: { label: 'Corner speed', min: 0, max: 100, step: 5, def: 50, lo: 'Technical', hi: 'Fast' },
    straights: { label: 'Straights', min: 0, max: 100, step: 5, def: 50, lo: 'Short', hi: 'Long' },
    elevation: { label: 'Elevation', min: 0, max: 100, step: 5, def: 50, lo: 'Flat', hi: 'Hilly' },
  };
  const WIDTH = 14;
  const LIMIT = { hairpin: 2, chicane: 2, stadium: 1, compression: 1, esses: 2, doubleApex: 2, combo: 2 };
  const mix = (a, b, f) => a + (b - a) * f;

  // How likely each corner type is, from technical (f = 0) to fast (f = 1).
  const middleOdds = (f) => ({
    hairpin: mix(1.2, 0.3, f), heavy: mix(1.5, 0.5, f), medium: 1.1, sweep: mix(0.3, 1.7, f), doubleApex: 0.7,
    chicane: mix(0.8, 0.3, f), esses: mix(0.3, 1.2, f), compression: mix(0.2, 0.6, f), combo: mix(0.9, 0.5, f), stadium: mix(0.9, 0.1, f),
  });
  const firstOdds = (f) => ({ hairpin: 1, heavy: 1.2, combo: 1, medium: mix(0.5, 1, f), sweep: mix(0.1, 0.8, f) });
  const lastOdds = (f) => ({ chicane: 0.8, heavy: 1.1, hairpin: mix(0.6, 0.2, f), medium: mix(0.5, 1.2, f) });

  // Longest straight to aim for, in metres: about 11% of the lap up to 24%.
  const longestTarget = (w) => Math.max(560, Math.min(1700, w.length * 1000 * mix(0.11, 0.24, w.straights / 100)));

  function compose(r, w) {
    const f = w.speed / 100, ps = w.straights / 100;
    const used = {}, names = [], mods = [];
    let count = 0;
    const draw = (odds) => {
      const prev = names[names.length - 1];
      const list = Object.entries(odds).filter(([k]) => (used[k] || 0) < (LIMIT[k] || 9) && !(k === prev && LIMIT[k]));
      let x = r.next() * list.reduce((s, [, v]) => s + v, 0);
      for (const [k, v] of list) if ((x -= v) <= 0) return k;
      return list[0][0];
    };
    const add = (name) => {
      const tight = name === 'hairpin' || name === 'chicane';
      const m = MODULES[name](r).map((e) => (e.type === 'C' && !tight ? { ...e, R: e.R * mix(0.85, 1.15, f) } : e));
      names.push(name); mods.push(m); used[name] = (used[name] || 0) + 1;
      count += m.filter((e) => e.type === 'C').length;
    };
    add(draw(firstOdds(f)));
    while (count < w.corners - 1) add(draw(middleOdds(f)));
    add(draw(lastOdds(f)));
    if (Math.abs(count - w.corners) > 1) return null;

    // Choose left/right per module so the lap turns through about one full circle.
    const net = mods.map((m) => m.reduce((s, e) => s + (e.a || 0), 0));
    let signs = null;
    for (let i = 0; i < 30 && !signs; i++) {
      const s = names.map((_, j) => (j === 0 ? 1 : r.next() < 0.66 ? 1 : -1));
      if (Math.abs(s.reduce((acc, v, j) => acc + v * net[j], 0) - 2 * Math.PI) < 45 * DEG) signs = s;
    }
    if (!signs) return null;

    // Long straights go in front of braking corners, so they create overtaking spots.
    const slots = r.shuffle(names.map((_, i) => i).filter((i) => i > 0 && (BRAKING.has(names[i]) || names[i - 1] === 'compression')));
    const longs = slots.slice(0, Math.round(mix(0.4, 2.6, ps)));

    // Share out the straight metres left once the corners are paid for.
    const fixed = mods.flat().reduce((s, e) => s + (e.type === 'S' ? e.L : Math.abs(e.a) * e.R), 0);
    const main = longestTarget(w) * r.range(0.9, 1.1); // the signature straight; any others are shorter
    let start = Math.max(580, main * r.range(0.6, 0.95));
    const longLen = new Map(longs.map((slot, i) => [slot, i ? main * r.range(0.6, 0.8) : main]));
    const left = () => {
      const used = [...longLen.values()].reduce((a, b) => a + b, 0);
      return (w.length * 1000 - fixed - start - used) / Math.max(1, names.length - 1 - longLen.size);
    };
    while (left() < 90 && longLen.size > 1) longLen.delete([...longLen.keys()].pop());
    if (left() < 90) start = 580;
    const link = left();
    if (link < 45 || link > 520) return null;

    // Real straights are rarely ruler-straight: work gentle bends into the longer ones.
    const natural = (L, lo, hi) => {
      const n = L < 170 ? 0 : L < 380 ? (r.next() < 0.75 ? 1 : 0) : L < 800 ? r.int(1, 2) : r.int(2, 3);
      if (!n) return [straight(L, lo, hi)];
      const out = [], cuts = Array.from({ length: n + 1 }, () => r.range(0.4, 1)), sum = cuts.reduce((a, b) => a + b, 0);
      const bendLen = Array.from({ length: n }, () => Math.min(r.range(90, 240), (0.6 * L) / n));
      const rest = L - bendLen.reduce((a, b) => a + b, 0);
      let side = r.next() < 0.5 ? -1 : 1;
      cuts.forEach((c, i) => {
        const l = (rest * c) / sum;
        out.push(straight(l, Math.max(8, (l * lo) / L), (l * hi) / L));
        if (i < n) { out.push(bend(side * Math.min(r.range(3, 12), bendLen[i] / 9), bendLen[i])); if (r.next() < 0.7) side = -side; }
      });
      return out;
    };

    const els = [straight(start, 560, start * 1.15)];
    mods.forEach((m, i) => {
      if (i) {
        const long = longLen.get(i), L = long || link * r.range(0.5, 1.5);
        els.push(...(long ? natural(L, L * 0.8, L * 1.2) : natural(L, Math.min(L, 45), L * 1.6 + 40)));
      }
      for (const e of m) els.push(e.type === 'C' ? { ...e, a: e.a * signs[i], module: names[i] } : e);
    });
    for (const e of els) if (e.type === 'C') e.a0 = e.a;
    return els;
  }

  // ---------- loop closure ----------
  // Damped least-change solve: nudge straight lengths and corner angles until the lap ends where it began.
  function closeLoop(els) {
    for (let iter = 0; iter < 30; iter++) {
      let x = 0, y = 0, h = 0;
      const ends = els.map((e) => {
        if (e.type === 'S' || Math.abs(e.a) < 1e-5) { const L = elLength(e); x += L * Math.cos(h); y += L * Math.sin(h); } else {
          const R = e.type === 'B' ? e.len / e.a : e.R * Math.sign(e.a), h2 = h + e.a;
          x += R * (Math.sin(h2) - Math.sin(h)); y += R * (Math.cos(h) - Math.cos(h2)); h = h2;
        }
        return [x, y, h];
      });
      const err = [x, y, h - 2 * Math.PI];
      if (Math.hypot(x, y) < 0.5 && Math.abs(err[2]) < 1e-4) return true;

      const A = [[1e-6, 0, 0], [0, 1e-6, 0], [0, 0, 1e-9]];
      const cols = els.map((e, i) => {
        const [ex, ey, eh] = ends[i];
        const c = Math.cos(eh), s = Math.sin(eh);
        let j, w;
        if (e.type === 'S') { j = [c, s, 0]; w = (0.3 * e.L) ** 2; } else if (e.type === 'B') {
          j = [-(y - ey) - s * e.len / 2, (x - ex) + c * e.len / 2, 1]; w = (3 * DEG) ** 2;
        } else {
          const R = e.R * Math.sign(e.a);
          j = [R * c - (y - ey), R * s + (x - ex), 1]; w = (0.2 * Math.abs(e.a0)) ** 2;
        }
        for (let a = 0; a < 3; a++) for (let b = 0; b < 3; b++) A[a][b] += w * j[a] * j[b];
        return { j, w };
      });
      const lam = solve3(A, err);
      if (!lam) return false;
      els.forEach((e, i) => {
        const { j, w } = cols[i];
        const d = -w * (j[0] * lam[0] + j[1] * lam[1] + j[2] * lam[2]);
        if (e.type === 'S') e.L = Math.min(e.max, Math.max(e.min, e.L + d));
        else if (e.type === 'B') { const m = Math.min(13 * DEG, e.len / 480); e.a = Math.min(m, Math.max(-m, e.a + d)); } else {
          const s = Math.sign(e.a0), m = Math.abs(e.a0);
          e.a = s * Math.min(m * 1.35, 178 * DEG, Math.max(m * 0.65, s * (e.a + d)));
        }
      });
    }
    return false;
  }

  function solve3(A, b) {
    const det = (m) => m[0][0] * (m[1][1] * m[2][2] - m[1][2] * m[2][1]) - m[0][1] * (m[1][0] * m[2][2] - m[1][2] * m[2][0]) + m[0][2] * (m[1][0] * m[2][1] - m[1][1] * m[2][0]);
    const D = det(A);
    if (!isFinite(D) || Math.abs(D) < 1e-12) return null;
    return [0, 1, 2].map((c) => det(A.map((row, i) => row.map((v, j) => (j === c ? b[i] : v)))) / D);
  }

  // ---------- sampling ----------
  function sample(els) {
    let s = 0, h = 0;
    const knots = [[0, 0]], corners = [];
    for (const e of els) {
      const len = elLength(e);
      if (e.type === 'C') { corners.push({ s0: s, s1: s + len, angle: e.a, R: e.R, module: e.module }); }
      if (e.type !== 'S') h += e.a;
      s += len;
      knots.push([s, h]);
    }
    const length = s, n = Math.round(length / DS), ds = length / n;
    const head = new Float64Array(n + 1);
    for (let i = 0, k = 0; i <= n; i++) {
      const t = Math.min(i * ds, length);
      while (k < knots.length - 2 && knots[k + 1][0] < t) k++;
      const [a, ha] = knots[k], [b, hb] = knots[k + 1];
      head[i] = ha + (hb - ha) * (b > a ? (t - a) / (b - a) : 0);
    }
    let k = Array.from({ length: n }, (_, i) => (head[i + 1] - head[i]) / ds);
    // Smoothing the curvature gives eased corner entries and exits (approximate clothoids).
    for (let pass = 0; pass < 2; pass++) {
      k = k.map((_, i) => { let t = 0; for (let d = -2; d <= 2; d++) t += k[(i + d + n) % n]; return t / 5; });
    }
    const pts = [];
    let x = 0, y = 0; h = 0;
    for (let i = 0; i < n; i++) {
      pts.push({ x, y, k: k[i] });
      const mid = h + (k[i] * ds) / 2;
      x += Math.cos(mid) * ds; y += Math.sin(mid) * ds; h += k[i] * ds;
    }
    // Spread the few metres of drift caused by smoothing over the whole lap.
    pts.forEach((p, i) => { p.x -= (x * i) / n; p.y -= (y * i) / n; });
    return { pts, ds, length, corners, drift: Math.hypot(x, y), startLen: els[0].L };
  }

  function addNormals(pts) {
    const n = pts.length;
    pts.forEach((p, i) => {
      const a = pts[(i - 1 + n) % n], b = pts[(i + 1) % n], d = Math.hypot(b.x - a.x, b.y - a.y) || 1;
      p.nx = -(b.y - a.y) / d; p.ny = (b.x - a.x) / d; // points to the driver's right
    });
  }

  // Distance from each sample to parts of the lap that are not its immediate neighbours.
  function clearance(pts, ds, step) {
    const n = pts.length, skip = 240 / ds;
    let min = Infinity;
    for (let i = 0; i < n; i += step) {
      let best = Infinity;
      for (let j = 0; j < n; j += step) {
        const d = Math.abs(i - j);
        if (Math.min(d, n - d) < skip) continue;
        const q = (pts[i].x - pts[j].x) ** 2 + (pts[i].y - pts[j].y) ** 2;
        if (q < best) best = q;
      }
      best = Math.sqrt(best);
      for (let t = i; t < Math.min(n, i + step); t++) pts[t].clear = best;
      if (best < min) min = best;
      if (min < 75) return min;
    }
    return min;
  }

  // ---------- racing line ----------
  // Minimum-curvature path between the track edges.
  function racingLine(track, passes) {
    const { pts } = track, n = pts.length, half = WIDTH / 2, car = 1.1;
    const hi = pts.map((p) => (p.wr || half) - car), lo = pts.map((p) => -((p.wl || half) - car));
    const o = new Float64Array(n);
    refineLine(pts, o, lo, hi, passes);
    pts.forEach((p, i) => { p.o = o[i]; p.lx = p.x + p.nx * o[i]; p.ly = p.y + p.ny * o[i]; });
    let k = pts.map((p, i) => {
      const a = pts[(i - 1 + n) % n], b = pts[(i + 1) % n];
      const ux = p.lx - a.lx, uy = p.ly - a.ly, vx = b.lx - p.lx, vy = b.ly - p.ly, lu = Math.hypot(ux, uy), lv = Math.hypot(vx, vy);
      p.step = lv;
      return (2 * (ux * vy - uy * vx)) / (lu * lv * Math.hypot(ux + vx, uy + vy));
    });
    k = wrapBlur(wrapBlur(k, 1), 1);
    pts.forEach((p, i) => { p.lk = k[i]; });
  }

  // Start on the centreline, push in smooth bumps of many widths, and keep those that lower
  // the line's curvature (sum of k^2 over distance).
  function refineLine(pts, o, lo, hi, passes) {
    const n = pts.length, X = new Float64Array(n), Y = new Float64Array(n), save = new Float64Array(256);
    for (let i = 0; i < n; i++) { X[i] = pts[i].x + pts[i].nx * o[i]; Y[i] = pts[i].y + pts[i].ny * o[i]; }
    const energy = (from, to) => {
      let e = 0;
      for (let j = from; j <= to; j++) {
        const i = (j + n) % n, a = i ? i - 1 : n - 1, b = i + 1 < n ? i + 1 : 0;
        const ux = X[i] - X[a], uy = Y[i] - Y[a], vx = X[b] - X[i], vy = Y[b] - Y[i], cr = ux * vy - uy * vx;
        const lu = ux * ux + uy * uy, lv = vx * vx + vy * vy, q = (ux + vx) ** 2 + (uy + vy) ** 2;
        e += ((4 * cr * cr) / (lu * lv * q)) * Math.sqrt(q);
      }
      return e;
    };
    const put = (i, v) => { o[i] = v; X[i] = pts[i].x + pts[i].nx * v; Y[i] = pts[i].y + pts[i].ny * v; };
    for (let pass = 0; pass < passes; pass++) for (const w of [60, 36, 20, 12, 7, 4]) {
      const amp = 2.5 * 0.72 ** pass * Math.min(1, w / 20), shape = Array.from({ length: 2 * w + 1 }, (_, d) => 0.5 + 0.5 * Math.cos((Math.PI * (d - w)) / (w + 1)));
      for (let c = 0; c < n; c += Math.max(1, w >> 1)) {
        const a = c - w - 1, b = c + w + 1;
        let e0 = energy(a, b);
        for (const s of [amp, -amp]) {
          for (let d = 0; d <= 2 * w; d++) { const i = (c - w + d + n) % n; save[d] = o[i]; put(i, Math.max(lo[i], Math.min(hi[i], o[i] + s * shape[d]))); }
          const e1 = energy(a, b);
          if (e1 < e0) { e0 = e1; break; }
          for (let d = 0; d <= 2 * w; d++) put((c - w + d + n) % n, save[d]);
        }
      }
    }
  }

  // ---------- lap simulation (point mass, F1-like, follows the racing line) ----------
  function simulate(track, passes = 12) {
    racingLine(track, passes);
    const { pts, ds } = track, n = pts.length;
    const MU = 1.8, AERO = 0.0034, DRAG = 0.0012, POWER = 940, VMAX = 92;
    // g = gradient, kv = vertical curvature: compressions add grip, crests take it away.
    const grade = (i) => pts[i].g || 0, vert = (i) => pts[i].kv || 0;
    const grip = (v, i) => MU * Math.max(0.35 * G, G + (AERO + vert(i)) * v * v);
    const lim = pts.map((p, i) => {
      const k = Math.abs(p.lk);
      const d = k - MU * (AERO + vert(i));
      return d <= 0 ? VMAX : Math.min(VMAX, Math.sqrt((MU * G) / d));
    });
    const spare = (v, i) => Math.sqrt(Math.max(0, 1 - ((v * v * Math.abs(pts[i].lk)) / grip(v, i)) ** 2));
    const v = lim.slice();
    for (let i = 0; i < 2 * n; i++) {
      const a = i % n, b = (i + 1) % n;
      const acc = Math.min(12, POWER / Math.max(v[a], 10)) * spare(v[a], a) - DRAG * v[a] ** 2 - G * grade(a);
      v[b] = Math.min(v[b], Math.sqrt(Math.max(25, v[a] ** 2 + 2 * acc * pts[a].step)));
    }
    for (let i = 2 * n; i > 0; i--) {
      const a = i % n, b = (i - 1 + n) % n;
      const dec = grip(v[a], a) * 0.85 * spare(v[a], a) + DRAG * v[a] ** 2 + G * grade(b);
      v[b] = Math.min(v[b], Math.sqrt(v[a] ** 2 + 2 * Math.max(1, dec) * pts[b].step));
    }
    let time = 0;
    pts.forEach((p, i) => { p.v = v[i]; time += (2 * p.step) / (v[i] + v[(i + 1) % n]); p.acc = (v[(i + 1) % n] ** 2 - v[i] ** 2) / (2 * p.step); });

    let prevApex = -Infinity;
    for (const c of track.corners) {
      const i0 = Math.floor(c.s0 / ds), i1 = Math.ceil(c.s1 / ds);
      c.vMin = Infinity; c.vIn = 0;
      for (let i = i0; i <= i1; i++) if (v[i % n] < c.vMin) { c.vMin = v[i % n]; c.apex = i % n; }
      // Look back for the approach speed, but not past the previous corner.
      for (let i = Math.max(prevApex, i0 - Math.round(180 / ds)); i <= i0; i++) c.vIn = Math.max(c.vIn, v[(i + n) % n]);
      c.brake = c.vIn - c.vMin;
      prevApex = c.apex;
    }
    track.lapTime = time;
    track.vMax = Math.max(...v);
    track.avg = track.length / time;
  }

  function analyse(track) {
    const { pts, ds, corners } = track, n = pts.length;
    // Longest straight (gentle flat-out bends included) and overtaking zones (long flat-out run into heavy braking).
    let run = 0; track.longest = 0;
    for (let i = 0; i < 2 * n; i++) {
      run = Math.abs(pts[i % n].k) < 1 / 400 ? run + ds : 0;
      track.longest = Math.max(track.longest, Math.min(run, track.length));
    }
    for (const c of corners) c.zone = c.brake * 3.6 > 110 && c.vIn * 3.6 > 260;
    track.zones = corners.filter((c) => c.zone).length;
  }

  function score(track, w) {
    const speeds = track.corners.map((c) => c.vMin * 3.6);
    const bands = [0, 0, 0];
    speeds.forEach((s) => bands[s < 125 ? 0 : s < 210 ? 1 : 2]++);
    const variety = bands.reduce((t, b) => t - (b ? (b / speeds.length) * Math.log(b / speeds.length) : 0), 0) / Math.log(3);
    let area = 0, x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
    track.pts.forEach((a, i) => {
      const b = track.pts[(i + 1) % track.pts.length];
      area += (a.x * b.y - b.x * a.y) / 2;
      x0 = Math.min(x0, a.x); x1 = Math.max(x1, a.x); y0 = Math.min(y0, a.y); y1 = Math.max(y1, a.y);
    });
    const round = (4 * Math.PI * Math.abs(area)) / track.length ** 2; // 1 = plain circle
    const aspect = Math.max(x1 - x0, y1 - y0) / Math.min(x1 - x0, y1 - y0);
    const zones = mix(2, 5, w.straights / 100), kmh = mix(190, 250, w.speed / 100);
    return 2.5 * Math.min(track.zones, zones) / zones
      + 1.5 * variety
      - 4 * Math.max(0, Math.abs(round - 0.36) - 0.1)
      - 0.8 * Math.max(0, aspect - 2.1)
      - Math.abs(track.avg * 3.6 - kmh) / 20
      - Math.abs(track.longest - longestTarget(w)) / 180
      - Math.abs(track.length / 1000 - w.length) * 3
      - Math.abs(track.corners.length - w.corners) * 0.3;
  }

  // ---------- circuit furniture ----------
  function furnish(track) {
    const { pts, ds, corners } = track, n = pts.length, half = WIDTH / 2;
    const smooth = (t) => { t = Math.max(0, Math.min(1, t)); return t * t * (3 - 2 * t); };
    for (const q of pts) { q.mR = 9; q.mL = 9; q.rR = 0; q.rL = 0; }

    // Runoff on the outside of corners, sized by how fast cars arrive and how hard they brake.
    for (const c of corners) {
      const size = Math.min(62, Math.max(0, c.vIn * 0.22 + c.brake * 0.75 - 4));
      const side = c.angle > 0 ? 'L' : 'R', sgn = c.angle > 0 ? -1 : 1;
      const a = c.s0 - 40, b = c.s1 + 70;
      for (let s = a; s <= b; s += ds) {
        const q = pts[((Math.round(s / ds) % n) + n) % n];
        let w = size * smooth((s - a) / 60) * smooth((b - s) / 90);
        w = Math.min(w, q.clear * 0.5 - half - 4);
        if (q.k * sgn > 0) w = Math.min(w, 0.6 / Math.abs(q.k) - half); // never fold over the inside
        q['r' + side] = Math.max(q['r' + side], w);
      }
    }
    for (const q of pts) { q.mR = Math.max(9, q.rR + 3); q.mL = Math.max(9, q.rL + 3); }

    // Pits on the inside of the start straight.
    const side = track.dir, len = track.startLen;
    track.pit = { side, a: 40, b: len - 60, lane: half + 16, garage: [half + 24, half + 42], paddock: [half + 46, half + 84] };
    track.startS = len * 0.55;

    // Grandstands: main straight, then the biggest braking zones.
    const nearest = (x, y) => { let m = Infinity; for (let i = 0; i < n; i += 3) m = Math.min(m, (pts[i].x - x) ** 2 + (pts[i].y - y) ** 2); return Math.sqrt(m); };
    track.stands = [];
    const addStand = (s0, s1, sd) => {
      const strip = [];
      for (let s = s0; s <= s1; s += ds * 2) {
        const q = pts[((Math.round(s / ds) % n) + n) % n];
        const off = half + (sd > 0 ? q.mR : q.mL) + 8;
        const out = [off, off + 20].map((o) => [q.x + q.nx * o * sd, q.y + q.ny * o * sd]);
        if (nearest(...out[1]) < half + 26) { if (strip.length > 8) break; strip.length = 0; continue; }
        strip.push(out);
      }
      if (strip.length > 6) track.stands.push(strip);
    };
    addStand(len * 0.3, len * 0.85, -side);
    [...corners].sort((a, b) => b.brake - a.brake).slice(0, 5)
      .forEach((c) => addStand(c.s0 - 60, c.s1 + 40, c.angle > 0 ? -1 : 1));
  }

  // ---------- landscape and elevation ----------
  function makeLandscape(r) {
    const salt = Math.floor(r.next() * 1e9);
    const lattice = (i, j) => {
      let h = Math.imul(i, 374761393) ^ Math.imul(j, 668265263) ^ salt;
      h = Math.imul(h ^ (h >>> 13), 1274126177); h ^= h >>> 16;
      return ((h >>> 0) / 4294967296) * 2 - 1;
    };
    const layer = (x, y) => {
      const i = Math.floor(x), j = Math.floor(y), u = x - i, v = y - j;
      const f = (t) => t * t * t * (t * (t * 6 - 15) + 10), a = f(u), b = f(v);
      return mix(mix(lattice(i, j), lattice(i + 1, j), a), mix(lattice(i, j + 1), lattice(i + 1, j + 1), a), b);
    };
    return (x, y) => layer(x / 850, y / 850) + 0.4 * layer(x / 390 + 40, y / 390) + 0.1 * layer(x / 170, y / 170 + 90);
  }

  const wrapBlur = (a, half) => { // cyclic moving average, preserves the mean
    const n = a.length, out = new Array(n);
    let sum = 0;
    for (let d = -half; d <= half; d++) sum += a[(d + n) % n];
    for (let i = 0; i < n; i++) { out[i] = sum / (2 * half + 1); sum += a[(i + half + 1) % n] - a[(i - half + n) % n]; }
    return out;
  };

  // Road profile: follow the land, but respect gradient limits and ease every crest and dip.
  function roadProfile(track, land, hill) {
    const { pts, ds, startLen } = track, n = pts.length;
    const ground = pts.map((p) => land(p.x, p.y));
    const base = wrapBlur(wrapBlur(ground, 12), 12);
    const steep = mix(0.012, 0.15, hill);
    const lim = pts.map((_, i) => (i * ds < startLen + 60 || i * ds > track.length - 60 ? Math.min(steep, 0.016) : steep));
    const limAvg = lim.reduce((a, b) => a + b, 0) / n;
    let g = base.map((z, i) => (base[(i + 1) % n] - z) / ds);
    for (let it = 0; it < 40; it++) {
      g = g.map((v, i) => Math.max(-lim[i], Math.min(lim[i], v)));
      const mean = g.reduce((a, b) => a + b, 0) / n; // the lap must end at the height it started
      if (Math.abs(mean) < 1e-7) break;
      g = g.map((v, i) => v - (mean * lim[i]) / limAvg);
    }
    g = wrapBlur(wrapBlur(g, 9), 9);
    const z = [0];
    for (let i = 0; i < n - 1; i++) z.push(z[i] + g[i] * ds);
    const shift = ground.reduce((s, v, i) => s + v - z[i], 0) / n;
    return { z: z.map((v) => v + shift), g, ground };
  }

  // Everything a layout must satisfy before it counts as buildable.
  function buildLayout(els) {
    const track = sample(els), { pts, ds } = track;
    if (track.drift > 60 || clearance(pts, ds, 5) < 75) return null;
    addNormals(pts);
    // Leave room for the pits and paddock inside the start straight.
    for (let s = 40; s < track.startLen - 60; s += 40) {
      const q = pts[Math.round(s / ds)], px = q.x + q.nx * 90, py = q.y + q.ny * 90;
      for (let i = 0; i < pts.length; i += 5) if ((pts[i].x - px) ** 2 + (pts[i].y - py) ** 2 < 45 ** 2) return null;
    }
    track.els = els;
    return track;
  }

  const earthworks = (prof) => prof.z.reduce((s, v, i) => s + Math.abs(v - prof.ground[i]), 0) / prof.z.length;

  // Bend the layout to suit the ground: nudge bends, straights and corner angles, re-close the loop,
  // and keep changes that need less cutting and filling.
  function followLand(track, land, hill, r) {
    if (hill <= 0) return track;
    const target = track.length;
    let cur = track, cost = earthworks(roadProfile(track, land, hill));
    track.earthBefore = cost;
    const before = cost;
    for (let i = 0; i < 260; i++) {
      const els = cur.els.map((e) => ({ ...e })), size = i < 130 ? 1 : 0.45;
      for (let c = r.int(1, 4); c > 0; c--) {
        const e = els[r.int(1, els.length - 1)];
        if (e.type === 'B') e.a += r.range(-7, 7) * DEG * size;
        else if (e.type === 'S') e.L = Math.max(e.min, Math.min(e.max, e.L * (1 + r.range(-0.3, 0.3) * size)));
        else e.a *= 1 + r.range(-0.14, 0.14) * size;
      }
      if (!closeLoop(els)) continue;
      const len = els.reduce((s, e) => s + elLength(e), 0);
      if (Math.abs(len / target - 1) > 0.04) continue;
      const next = buildLayout(els);
      if (!next) continue;
      const c = earthworks(roadProfile(next, land, hill));
      if (c < cost) { cost = c; cur = next; }
    }
    cur.earthBefore = before;
    return cur;
  }

  // Try several places on the landscape and keep the one that suits this layout best.
  function chooseSite(track, w, r) {
    const hill = w.elevation / 100, amp = 85 * hill, { pts, ds, corners } = track, n = pts.length;
    const raw = makeLandscape(r);
    let best = null;
    for (let t = 0; t < 40; t++) {
      const ox = r.range(-20000, 20000), oy = r.range(-20000, 20000);
      const land = (x, y) => amp * raw(x + ox, y + oy);
      const prof = roadProfile(track, land, hill), at = (s) => prof.z[((Math.round(s / ds) % n) + n) % n];
      const earth = earthworks(prof);
      const range = Math.max(...prof.z) - Math.min(...prof.z);
      let sc = 0;
      if (amp > 0) {
        sc = Math.min(1.3, range / (1.15 * amp)) * 2 - (earth / amp) * 5;
        for (const c of corners) if (c.zone) sc += Math.max(-0.3, Math.min(0.3, (at(c.s0) - at(c.s0 - 150)) / 15)); // uphill braking
        const dip = corners.filter((c) => c.module === 'compression');
        if (dip.length) sc += 2.5 * Math.min(1, (at(dip[2].s1 + 80) - at(dip[0].s0)) / (0.3 * amp)) + Math.min(1, (at(dip[0].s0 - 150) - at(dip[0].s0)) / (0.1 * amp)); // dive in, climb out
      }
      if (!best || sc > best.sc) best = { sc, land };
    }
    return best.land;
  }

  function applyLand(track, land, hill) {
    const { pts, ds } = track, n = pts.length, prof = roadProfile(track, land, hill);
    const best = { prof, land };
    track.earth = earthworks(prof);
    const low = Math.min(...best.prof.z);
    pts.forEach((p, i) => {
      p.z = best.prof.z[i] - low; p.g = best.prof.g[i];
      p.kv = (best.prof.g[i] - best.prof.g[(i - 1 + n) % n]) / ds;
    });
    track.climb = Math.max(...pts.map((p) => p.z));
    track.steepUp = Math.max(...pts.map((p) => p.g)); track.steepDown = Math.min(...pts.map((p) => p.g));

    // Ground height anywhere: natural land, reshaped by cut and fill close to the circuit.
    const near = pts.filter((_, i) => i % 5 === 0);
    track.groundHeight = (x, y) => {
      let sw = 0, sz = 0, d2 = Infinity;
      for (const p of near) { const q = (p.x - x) ** 2 + (p.y - y) ** 2 + 1, k = 1 / (q * q); sw += k; sz += k * p.z; if (q < d2) d2 = q; }
      let f = Math.max(0, Math.min(1, (Math.sqrt(d2) - 50) / 230)); f = f * f * (3 - 2 * f);
      return mix(sz / sw, best.land(x, y) - low, f);
    };
  }

  // ---------- main entry ----------
  // Some weights contradict each other (20 corners in 3.5 km with long straights).
  // If nothing fits, move the corner count towards what the length can hold.
  function generate(seed, weights = {}, opts = {}) {
    const d = WEIGHTS.corners, len = Number(weights.length) || WEIGHTS.length.def;
    const asked = weights.corners != null ? Number(weights.corners) : d.def, comfy = Math.round(len * 2.8);
    for (let c = asked, i = 0; i < 12; i++) {
      const t = generateOnce(seed, { ...weights, corners: c }, opts);
      if (t) { if (c !== asked) t.relaxed = c; return t; }
      if (c === comfy) return null;
      c += Math.sign(comfy - c);
    }
    return null;
  }

  function generateOnce(seed, weights, opts) {
    const w = {};
    for (const [k, d] of Object.entries(WEIGHTS)) { const v = Number(weights[k]); w[k] = weights[k] != null && isFinite(v) ? Math.max(d.min, Math.min(d.max, v)) : d.def; }
    // Elevation is left out of the layout's seed: moving that slider keeps the same basic layout, bent to suit the land.
    const r = makeRng(['layout', seed, w.length, w.corners, w.speed, w.straights].join(':'));
    const want = opts.candidates || 40, maxTries = opts.maxTries || 8000;
    const stats = { tries: 0, closed: 0, valid: 0 };
    let best = null, bestScore = -Infinity;
    while (stats.tries < maxTries && stats.valid < want) {
      stats.tries++;
      const els = compose(r, w);
      if (!els || !closeLoop(els)) continue;
      stats.closed++;
      const len = els.reduce((t, e) => t + elLength(e), 0);
      if (Math.abs(len / 1000 / w.length - 1) > 0.06 + stats.tries / 200000) continue;
      const track = buildLayout(els);
      if (!track) continue;
      stats.valid++;
      simulate(track, 3); analyse(track); // rough racing line is enough to compare candidates
      const sc = score(track, w);
      if (sc > bestScore) { bestScore = sc; best = track; }
    }
    if (!best) return null;

    // Site it, then let the layout adapt to the ground it sits on.
    const hill = w.elevation / 100, siteRng = makeRng('site:' + seed);
    const local = chooseSite(best, w, siteRng);
    best = followLand(best, local, hill, siteRng);

    // Random orientation; about one in four circuits runs anticlockwise. The land turns with the track.
    const rot = r.range(0, Math.PI * 2), flip = r.next() < 0.25 ? -1 : 1, c = Math.cos(rot), s = Math.sin(rot);
    let cx = 0, cy = 0;
    best.pts.forEach((q) => { cx += q.x / best.pts.length; cy += q.y / best.pts.length; });
    best.pts.forEach((q) => {
      const x = q.x - cx, y = (q.y - cy) * flip;
      q.x = x * c - y * s; q.y = x * s + y * c; q.k *= flip;
    });
    const land = (x, y) => local(x * c + y * s + cx, (y * c - x * s) * flip + cy);
    best.corners.forEach((q, i) => { q.angle *= flip; q.n = i + 1; });
    best.dir = flip;
    addNormals(best.pts);
    applyLand(best, land, hill);
    simulate(best); analyse(best);
    furnish(best);
    return Object.assign(best, { seed, weights: w, width: WIDTH, score: bestScore, stats });
  }

  // ---------- real circuits ----------
  // Turns surveyed data into the same track structure the generator produces.
  function fromSurvey(data) {
    const src = data.pts, m = src.length, cum = [0];
    for (let i = 0; i < m; i++) { const a = src[i], b = src[(i + 1) % m]; cum.push(cum[i] + Math.hypot(b[0] - a[0], b[1] - a[1])); }
    const length = cum[m], n = Math.round(length / DS), ds = length / n;
    const pts = [];
    for (let i = 0, j = 0; i < n; i++) {
      while (cum[j + 1] < i * ds) j++;
      const u = (i * ds - cum[j]) / (cum[j + 1] - cum[j]), [a, b, c, d] = [-1, 0, 1, 2].map((o) => src[(j + o + m) % m]);
      const cr = (k) => 0.5 * (2 * b[k] + (c[k] - a[k]) * u + (2 * a[k] - 5 * b[k] + 4 * c[k] - d[k]) * u * u + (3 * b[k] - a[k] - 3 * c[k] + d[k]) * u ** 3);
      pts.push({ x: cr(0), y: cr(1), wr: mix(b[2], c[2], u), wl: mix(b[3], c[3], u), h: mix(b[4], c[4], u) });
    }
    const wrapPi = (a) => Math.atan2(Math.sin(a), Math.cos(a));
    const head = pts.map((p, i) => { const q = pts[(i + 1) % n]; return Math.atan2(q.y - p.y, q.x - p.x); });
    const k = wrapBlur(wrapBlur(head.map((h, i) => wrapPi(h - head[(i - 1 + n) % n]) / ds), 2), 2);
    const z = wrapBlur(wrapBlur(pts.map((p) => p.h), 5), 5), low = Math.min(...z);
    pts.forEach((p, i) => { p.k = k[i]; p.z = z[i] - low; p.g = (z[(i + 1) % n] - z[i]) / ds; });
    pts.forEach((p, i) => { p.kv = (p.g - pts[(i - 1 + n) % n].g) / ds; p.mR = p.mL = 9; p.rR = p.rL = 0; });
    addNormals(pts);

    const corners = data.corners.map(([from, to, name], i) => {
      let a = Math.round(from / 5 * (cum[m] / m) / ds), b = Math.round(to / 5 * (cum[m] / m) / ds);
      const sg = Math.sign(k[a]), peak = Math.max(Math.abs(k[a]), Math.abs(k[b]));
      while (k[(a - 1 + n) % n] * sg > 0.35 * peak) a--;
      while (k[(b + 1) % n] * sg > 0.35 * peak) b++;
      let angle = 0;
      for (let q = a; q <= b; q++) angle += k[q % n] * ds;
      return { s0: a * ds, s1: b * ds, angle, R: 1 / peak, name, n: i + 1 };
    });
    const track = { pts, ds, length, corners, width: 2 * 6.5, dir: 1, startS: data.startIndex * (length / m), real: data, seed: 'spa' };
    simulate(track); analyse(track);
    track.climb = Math.max(...pts.map((p) => p.z));
    track.steepUp = Math.max(...pts.map((p) => p.g)); track.steepDown = Math.min(...pts.map((p) => p.g));

    const G0 = data.grid, near = pts.filter((_, i) => i % 5 === 0);
    track.groundHeight = (x, y) => {
      const u = Math.max(0, Math.min(G0.nx - 1.001, (x - G0.x0) / G0.step)), v = Math.max(0, Math.min(G0.ny - 1.001, (y - G0.y0) / G0.step));
      const i = Math.floor(u), j = Math.floor(v), at = (a, b) => G0.z[b * G0.nx + a];
      const land = mix(mix(at(i, j), at(i + 1, j), u - i), mix(at(i, j + 1), at(i + 1, j + 1), u - i), v - j) - low;
      let sw = 0, sz = 0, d2 = Infinity;
      for (const p of near) { const q = (p.x - x) ** 2 + (p.y - y) ** 2 + 1, w = 1 / (q * q); sw += w; sz += w * p.z; if (q < d2) d2 = q; }
      const f = Math.max(0, Math.min(1, (Math.sqrt(d2) - 10) / 70));
      return mix(sz / sw, land, f * f * (3 - 2 * f));
    };
    return track;
  }

  const api = { generate, fromSurvey, WEIGHTS, makeRng, makeLandscape };
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.TrackGen = api;
})(this);
