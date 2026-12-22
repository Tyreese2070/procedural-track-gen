// Top-down view of a generated circuit: pan, zoom, speed trace, PNG export.
'use strict';
const $ = (id) => document.getElementById(id);
const map = $('map'), trace = $('trace');
// Terrain is scenery only: it never feeds back into the generator.
const TERRAIN = {
  forest: { name: 'Forest', ground: '#4f6b3c', verge: '#6d8c4c', runoff: '#cdb88a', bits: ['#2f4a2b', '#38562f', '#274024'] },
  desert: { name: 'Desert', ground: '#cbb083', verge: '#d6bf95', runoff: '#959492', bits: ['#c0a374', '#d4ba8e', '#bb9d6d'] },
  beach: { name: 'Beach', ground: '#bdb47c', verge: '#9fae6c', runoff: '#e3d3a3', bits: ['#7f8f4f', '#93a05c', '#d9cb98'] },
  city: { name: 'City', ground: '#7c8083', verge: '#7f9a5e', runoff: '#a3a6a8', bits: ['#d8d4ca', '#c2bdb3', '#a9b1b8'] },
};
let track, scene, view = { x: 0, y: 0, z: 1 }, hover = -1;

// ---------- build world-space paths once per track ----------
function buildScene(t, terrain) {
  const { pts } = t, n = pts.length, half = t.width / 2, th = TERRAIN[terrain];
  const at = (i, off) => { const p = pts[((i % n) + n) % n]; return [p.x + p.nx * off, p.y + p.ny * off]; };
  const poly = (list, close = true) => { const p = new Path2D(); list.forEach(([x, y], i) => (i ? p.lineTo(x, y) : p.moveTo(x, y))); if (close) p.closePath(); return p; };
  const band = (i0, i1, f0, f1) => { const a = [], b = []; for (let i = i0; i <= i1; i++) { a.push(at(i, f0(i))); b.push(at(i, f1(i))); } return poly(a.concat(b.reverse())); };
  const idx = (s) => Math.round(s / t.ds), P = (i) => pts[((i % n) + n) % n];
  const edge = (i, sgn) => (sgn > 0 ? P(i).wr : P(i).wl) || half; // surveyed tracks have a varying width
  const s = { th, half, verge: [], runoff: [], kerbs: [], barriers: [], bits: th.bits.map(() => new Path2D()) };

  const road = (o) => band(0, n, (i) => -edge(i, -1) - o, (i) => edge(i, 1) + o);
  s.roadEdge = road(0.4); s.road = road(-0.2);
  s.centre = poly(pts.map((p) => [p.x, p.y]));
  const pitA = t.pit ? idx(t.pit.a) : 0, pitB = t.pit ? idx(t.pit.b) : -1;
  for (const [sgn, m, r] of [[1, 'mR', 'rR'], [-1, 'mL', 'rL']]) {
    const inPit = (i) => { const j = ((i % n) + n) % n; return t.pit && sgn === t.pit.side && j >= pitA && j <= pitB; };
    s.verge.push(band(0, n, () => 0, (i) => sgn * (edge(i, sgn) + P(i)[m])));
    if (t.real) continue; // barriers and runoff are not in the survey
    let start = -1;
    for (let i = 0; i <= n; i++) {
      const on = i < n && P(i)[r] > 1;
      if (on && start < 0) start = i;
      if (!on && start >= 0) { s.runoff.push(band(start, i, () => 0, (j) => sgn * (half + P(j)[r]))); start = -1; }
    }
    let line = [];
    for (let i = 0; i <= n; i++) {
      if (inPit(i)) { if (line.length > 1) s.barriers.push(poly(line, false)); line = []; } else line.push(at(i, sgn * (half + P(i)[m])));
    }
    if (line.length > 1) s.barriers.push(poly(line, false));
  }

  // Kerbs go where the racing line uses the edge of the road around a corner.
  const inCorner = new Uint8Array(n);
  for (const c of t.corners) for (let i = idx(c.s0 - 50); i <= idx(c.s1 + 80); i++) inCorner[((i % n) + n) % n] = 1;
  for (const sd of [1, -1]) {
    let run = [];
    const flush = () => { if (run.length > 3) s.kerbs.push(poly(run, false)); run = []; };
    for (let i = 0; i <= n; i++) {
      if (inCorner[i % n] && sd * P(i).o > edge(i, sd) - 1.9) run.push(at(i, sd * (edge(i, sd) + 0.6))); else flush();
    }
    flush();
  }

  // Pits.
  if (t.pit) {
  const sd = t.pit.side, ease = (x) => { x = Math.max(0, Math.min(1, x)); return x * x * (3 - 2 * x); };
  const lane = [];
  for (let i = pitA; i <= pitB; i++) lane.push(at(i, sd * (half - 3 + (t.pit.lane - half + 3) * ease((i - pitA) / 26) * ease((pitB - i) / 26))));
  s.pitLane = poly(lane, false);
  const flat = (r, pad) => band(pitA + pad, pitB - pad, () => sd * r[0], () => sd * r[1]);
  s.pitApron = flat([half + 8, t.pit.paddock[1]], 24);
  s.garage = flat(t.pit.garage, 32);
  s.garageLines = new Path2D();
  for (let i = pitA + 32; i <= pitB - 32; i += 4) { const [x, y] = at(i, sd * t.pit.garage[0]), [u, v] = at(i, sd * t.pit.garage[1]); s.garageLines.moveTo(x, y); s.garageLines.lineTo(u, v); }
  s.trucks = new Path2D();
  for (let i = pitA + 34; i <= pitB - 36; i += 4) s.trucks.addPath(band(i, i + 2, () => sd * (t.pit.paddock[0] + 8), () => sd * (t.pit.paddock[0] + 24)));
  }

  // Start line and grid slots.
  const g = idx(t.startS), stagger = (k) => (k % 2 ? 1 : -1) * half * 0.45;
  s.startLine = band(g, g + 1, (i) => -edge(i, -1), (i) => edge(i, 1));
  s.grid = new Path2D();
  for (let k = 0; k < 20; k++) {
    const i = g - 2 - k * 2, o = stagger(k), [x, y] = at(i, o - 1.5), [u, v] = at(i, o + 1.5);
    s.grid.moveTo(x, y); s.grid.lineTo(u, v);
  }
  if (t.stands) s.stands = t.stands.map((st) => poly(st.map((q) => q[0]).concat(st.map((q) => q[1]).reverse())));

  // Bounds, spatial hash and scenery.
  let x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
  for (const p of pts) { x0 = Math.min(x0, p.x); x1 = Math.max(x1, p.x); y0 = Math.min(y0, p.y); y1 = Math.max(y1, p.y); }
  s.box = { x0, x1, y0, y1 };
  const blocked = new Set();
  const block = (x, y) => blocked.add(Math.round(x / 12) + ',' + Math.round(y / 12));
  for (let i = 0; i < n; i += 2) for (const [sgn, m] of [[1, 'mR'], [-1, 'mL']]) {
    const pit = t.pit && sgn === t.pit.side && i >= pitA && i <= pitB, reach = t.real ? 20 : pit ? half + 100 : half + P(i)[m] + 34;
    for (let o = 0; o <= reach; o += 8) block(...at(i, sgn * o));
  }
  const free = (x, y) => !blocked.has(Math.round(x / 12) + ',' + Math.round(y / 12));
  const pad = 600, padX = Math.max(pad, (2.2 * (y1 - y0 + 260) - (x1 - x0)) / 2 + 150);
  const area = { x0: x0 - padX, x1: x1 + padX, y0: y0 - pad, y1: y1 + pad };
  Object.assign(s, relief(t, area));

  if (t.real) { realScenery(s, t.real, area, free, poly); return s; }

  const r = TrackGen.makeRng('scene' + terrain + t.seed), ph = [r.range(0, 9), r.range(0, 9), r.range(0, 9)];
  const noise = (x, y) => Math.sin(x / 210 + ph[0]) + Math.sin(y / 170 + ph[1]) + Math.sin((x + y) / 330 + ph[2]) + 0.6 * Math.sin((x - 2 * y) / 120);
  const scatter = (step, fn) => {
    for (let y = area.y0; y < area.y1; y += step) for (let x = area.x0; x < area.x1; x += step) {
      const px = x + r.range(-0.5, 0.5) * step, py = y + r.range(-0.5, 0.5) * step;
      if (free(px, py)) fn(px, py, s.bits[r.int(0, 2)]);
    }
  };
  const blob = (p, x, y, w, h = w, rot = 0) => { p.moveTo(x + w * Math.cos(rot), y + w * Math.sin(rot)); p.ellipse(x, y, w, h, rot, 0, 7); };

  if (terrain === 'forest') scatter(21, (x, y, p) => { if (noise(x, y) > -0.7 + r.range(-0.3, 0.3)) blob(p, x, y, r.range(8, 14)); });
  if (terrain === 'desert') scatter(95, (x, y, p) => { const w = r.range(20, 60); blob(p, x, y, w, w * 0.3, 0.4); });
  if (terrain === 'beach') {
    scatter(30, (x, y, p) => { if (noise(x, y) > 0.2 + r.range(-0.8, 0.8)) blob(p, x, y, r.range(4, 11), r.range(3, 7), r.range(0, 3)); });
    // Sea along one side, always clear of the circuit.
    const side = r.next() < 0.5 ? -1 : 1, edge = side > 0 ? x1 : x0;
    const coast = (off) => {
      const l = [];
      for (let y = y0 - 4000; y <= y1 + 4000; y += 25) l.push([edge + side * (off + 35 * Math.sin(y / 260 + ph[0]) + 14 * Math.sin(y / 90 + ph[1])), y]);
      return poly([...l, [edge + side * 9000, y1 + 4000], [edge + side * 9000, y0 - 4000]]);
    };
    s.sea = [[coast(170), '#ead9a8'], [coast(255), '#d3e6e2'], [coast(268), '#4f9fb0'], [coast(350), '#357f99']];
    if (side > 0) s.box.x1 += 300; else s.box.x0 -= 300;
  }
  if (terrain === 'city') {
    s.blocks = new Path2D(); s.shadows = new Path2D();
    const a = r.range(0, Math.PI / 2), c = Math.cos(a), q = Math.sin(a), mx = (x0 + x1) / 2, my = (y0 + y1) / 2;
    const W = (u, v) => [mx + u * c - v * q, my + u * q + v * c];
    const rect = (p, u, v, w, h, o = 0) => { [[u, v], [u + w, v], [u + w, v + h], [u, v + h]].forEach(([i, j], k) => { const [x, y] = W(i, j); k ? p.lineTo(x + o, y + o) : p.moveTo(x + o, y + o); }); p.closePath(); };
    const clear = (u, v, w, h) => { for (let i = 0; i <= w; i += 10) for (let j = 0; j <= h; j += 10) if (!free(...W(u + i, v + j))) return false; return true; };
    const reach = Math.hypot(area.x1 - area.x0, area.y1 - area.y0) / 2;
    for (let u = -reach; u < reach; u += 116) for (let v = -reach; v < reach; v += 86) {
      const [x, y] = W(u, v);
      if (x < area.x0 || x > area.x1 || y < area.y0 || y > area.y1 || !clear(u, v, 100, 70)) continue;
      rect(s.blocks, u, v, 100, 70);
      const cols = r.int(2, 4), w = 100 / cols;
      for (let i = 0; i < cols; i++) for (let j = 0; j < 2; j++) {
        if (r.next() < 0.12) continue;
        const bw = w - r.range(5, 11), bh = 35 - r.range(5, 13);
        rect(s.shadows, u + i * w + 3, v + j * 35 + 3, bw, bh, r.range(3, 9));
        rect(s.bits[r.int(0, 2)], u + i * w + 3, v + j * 35 + 3, bw, bh);
      }
    }
  }
  return s;
}

// Mapped surroundings for a surveyed circuit.
function realScenery(s, d, a, free, poly) {
  const many = (list) => { const p = new Path2D(); list.forEach((q) => p.addPath(poly(q))); return p; };
  s.gravel = many(d.gravel); s.buildings = many(d.buildings); s.water = many(d.water); s.stands = d.stands.map((q) => poly(q));
  s.pitLanes = d.pits.map((q) => poly(q, false));
  // Rasterise the forest outlines, then plant trees where the mask is set.
  const res = 5, c = document.createElement('canvas'), W = c.width = Math.ceil((a.x1 - a.x0) / res), H = c.height = Math.ceil((a.y1 - a.y0) / res);
  const g = c.getContext('2d', { willReadFrequently: true });
  g.scale(1 / res, 1 / res); g.translate(-a.x0, -a.y0);
  for (const f of d.forest) g.fill(many(f), 'evenodd');
  g.globalCompositeOperation = 'destination-out'; g.lineWidth = 16;
  for (const p of [s.gravel, s.buildings, ...s.stands]) { g.fill(p); g.stroke(p); }
  for (const p of s.pitLanes) g.stroke(p);
  const mask = g.getImageData(0, 0, W, H).data, r = TrackGen.makeRng('spa trees');
  for (let y = a.y0; y < a.y1; y += 20) for (let x = a.x0; x < a.x1; x += 20) {
    const px = x + r.range(-10, 10), py = y + r.range(-10, 10), i = Math.floor((px - a.x0) / res), j = Math.floor((py - a.y0) / res);
    if (i < 0 || j < 0 || i >= W || j >= H || mask[(j * W + i) * 4 + 3] < 128 || !free(px, py)) continue;
    const w = r.range(8, 13), p = s.bits[r.int(0, 2)];
    p.moveTo(px + w, py); p.arc(px, py, w, 0, 7);
  }
}

// Hill shading and contour lines for the ground around the circuit.
function relief(t, a) {
  if (t.climb < 1) return {};
  const step = 20, w = Math.ceil((a.x1 - a.x0) / step) + 1, h = Math.ceil((a.y1 - a.y0) / step) + 1, z = new Float32Array(w * h);
  for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) z[j * w + i] = t.groundHeight(a.x0 + i * step, a.y0 + j * step);
  const Z = (i, j) => z[Math.max(0, Math.min(h - 1, j)) * w + Math.max(0, Math.min(w - 1, i))];
  const c = document.createElement('canvas'); c.width = w; c.height = h;
  const g = c.getContext('2d'), img = g.createImageData(w, h);
  for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) {
    const light = ((Z(i + 1, j) - Z(i - 1, j)) + (Z(i, j + 1) - Z(i, j - 1))) / (2 * step); // lit from the top left
    const k = (j * w + i) * 4, v = light > 0 ? 255 : 0;
    img.data[k] = img.data[k + 1] = img.data[k + 2] = v;
    img.data[k + 3] = Math.min(80, Math.abs(light) * 400);
  }
  g.putImageData(img, 0, 0);
  const gap = t.climb > 60 ? 10 : 5, contours = new Path2D();
  for (let j = 0; j < h - 1; j++) for (let i = 0; i < w - 1; i++) {
    const q = [Z(i, j), Z(i + 1, j), Z(i + 1, j + 1), Z(i, j + 1)], C = [[i, j], [i + 1, j], [i + 1, j + 1], [i, j + 1]];
    for (let L = Math.ceil(Math.min(...q) / gap) * gap; L < Math.max(...q); L += gap) {
      const hit = [];
      for (let e = 0; e < 4; e++) {
        const f = (e + 1) % 4, A = q[e], B = q[f];
        if ((A < L) !== (B < L)) { const m = (L - A) / (B - A); hit.push([a.x0 + (C[e][0] + (C[f][0] - C[e][0]) * m) * step, a.y0 + (C[e][1] + (C[f][1] - C[e][1]) * m) * step]); }
      }
      for (let e = 0; e + 1 < hit.length; e += 2) { contours.moveTo(...hit[e]); contours.lineTo(...hit[e + 1]); }
    }
  }
  return { shade: { c, x: a.x0 - step / 2, y: a.y0 - step / 2, w: w * step, h: h * step }, contours, gap };
}

// ---------- drawing ----------
const speedColour = (v) => `hsl(${Math.max(0, Math.min(1, (v * 3.6 - 70) / 250)) * 210}, 85%, 55%)`;

const clamp01 = (v) => Math.max(0, Math.min(1, v));
const heightColour = (z) => { const f = clamp01(z / Math.max(1, track.climb)); return `hsl(${260 - 215 * f}, 80%, ${42 + 22 * f}%)`; };
const gradeColour = (g) => { const f = Math.max(-1, Math.min(1, g / 0.1)); return f > 0 ? `hsl(14, ${90 * f}%, ${72 - 16 * f}%)` : `hsl(208, ${-90 * f}%, ${72 + 14 * f}%)`; };
const COLOUR = { speed: (p) => speedColour(p.v), height: (p) => heightColour(p.z), grade: (p) => gradeColour(p.g) };

function drawMap(ctx, W, H, v, opts = {}) {
  const t = track, s = scene, { th, half } = s, z = v.z;
  const stroke = (p, w, c, dash) => { ctx.lineWidth = w; ctx.strokeStyle = c; ctx.setLineDash(dash || []); ctx.stroke(p); };
  const fill = (p, c) => { ctx.fillStyle = c; ctx.fill(p); };
  ctx.fillStyle = th.ground; ctx.fillRect(0, 0, W, H);
  ctx.save();
  ctx.translate(W / 2, H / 2); ctx.scale(z, z); ctx.translate(-v.x, -v.y);
  ctx.lineJoin = 'round'; ctx.lineCap = 'butt';

  if (s.blocks) { fill(s.blocks, '#a5a49c'); fill(s.shadows, 'rgba(20,24,28,.4)'); }
  s.bits.forEach((p, i) => fill(p, th.bits[i]));
  if (s.blocks) stroke(s.centre, 2 * (half + 38), '#6f8a52');
  if (s.shade) {
    ctx.imageSmoothingEnabled = true; ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(s.shade.c, s.shade.x, s.shade.y, s.shade.w, s.shade.h);
    stroke(s.contours, Math.max(0.8, 0.9 / z), 'rgba(255,255,255,.42)');
  }
  if (s.sea) s.sea.forEach(([p, c]) => fill(p, c));
  s.verge.forEach((p) => fill(p, th.verge));
  s.runoff.forEach((p) => fill(p, th.runoff));
  s.barriers.forEach((p) => stroke(p, Math.max(1.4, 0.8 / z), '#e9ecee'));
  if (t.real) {
    fill(s.water, '#4f8fa8'); fill(s.gravel, th.runoff); fill(s.buildings, '#c9c6be'); stroke(s.buildings, 0.8, '#8d8a83');
    s.pitLanes.forEach((p) => stroke(p, 9, '#53585d'));
  } else {
  fill(s.pitApron, '#8a8e91');
  stroke(s.pitLane, 7, '#53585d');
  fill(s.garage, '#eef0f1'); stroke(s.garageLines, 0.6, '#9ba1a6'); fill(s.trucks, '#c8321f');
  }
  s.stands.forEach((p) => { fill(p, '#3d6ea8'); stroke(p, 1.5, '#dfe6ee'); });

  s.kerbs.forEach((p) => { stroke(p, 2.6, '#f3f3f3'); stroke(p, 2.6, '#cf2e22', [4, 4]); });
  fill(s.roadEdge, '#f3f3f3'); fill(s.road, '#3a3e42');
  if (opts.colour) {
    const p = t.pts, n = p.length;
    ctx.setLineDash([]); ctx.lineWidth = Math.max(6, 3 / z); ctx.lineCap = 'round';
    for (let i = 0; i < n; i += 3) {
      const b = p[(i + 3) % n];
      ctx.strokeStyle = COLOUR[opts.colour](p[i]); ctx.beginPath(); ctx.moveTo(p[i].x, p[i].y); ctx.lineTo(b.x, b.y); ctx.stroke();
    }
    ctx.lineCap = 'butt';
  }
  if (opts.line) {
    // Racing line: red where the car brakes, amber through the corner, green on the throttle.
    const p = t.pts, n = p.length, col = (q) => (opts.colour ? '#fff' : q.acc < -4 ? '#ff4b3a' : q.acc < 1.5 && q.v < 0.93 * t.vMax ? '#ffc14d' : '#49d17d');
    ctx.setLineDash([]); ctx.lineWidth = Math.max(1.3, 1.6 / z); ctx.lineCap = 'round';
    for (let i = 0; i < n;) {
      const c = col(p[i]); let j = i;
      ctx.beginPath(); ctx.moveTo(p[i].lx, p[i].ly);
      do { j++; ctx.lineTo(p[j % n].lx, p[j % n].ly); } while (j < n && col(p[j]) === c);
      ctx.strokeStyle = c; ctx.stroke(); i = j;
    }
    ctx.lineCap = 'butt';
  }
  stroke(s.grid, 0.5, '#fff'); fill(s.startLine, '#fff');
  ctx.restore();

  // Labels stay a constant size on screen.
  const scr = (x, y) => [(x - v.x) * z + W / 2, (y - v.y) * z + H / 2];
  const u = opts.scale || 1;
  ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
  ctx.font = `600 ${12 * u}px "Segoe UI", sans-serif`;
  const taken = [], names = [];
  for (const c of t.corners) {
    const p = t.pts[c.apex], sd = Math.sign(c.angle), o = (half + 7) + 15 * u / z;
    const [x, y] = scr(p.x + p.nx * o * sd, p.y + p.ny * o * sd);
    ctx.fillStyle = c.zone ? '#ffc14d' : '#fff'; ctx.beginPath(); ctx.arc(x, y, 10 * u, 0, 7); ctx.fill();
    ctx.fillStyle = '#16191c'; ctx.fillText(c.n, x, y + 0.5 * u);
    taken.push([x - 11 * u, y - 11 * u, x + 11 * u, y + 11 * u]);
    if (c.name) names.push({ text: c.name, x, y, left: p.nx * sd < 0 });
  }
  // Corner names: try each side of the number and skip any that would overlap (zoom in to see them).
  for (const l of names) {
    const w = ctx.measureText(l.text).width;
    for (const left of [l.left, !l.left]) {
      const x0 = left ? l.x - 14 * u - w : l.x + 14 * u, box = [x0, l.y - 8 * u, x0 + w, l.y + 8 * u];
      if (taken.some((b) => box[0] < b[2] && box[2] > b[0] && box[1] < b[3] && box[3] > b[1])) continue;
      taken.push(box);
      ctx.textAlign = 'left'; ctx.lineWidth = 3.5 * u; ctx.strokeStyle = 'rgba(22,25,28,.85)'; ctx.setLineDash([]); ctx.lineJoin = 'round';
      ctx.strokeText(l.text, x0, l.y); ctx.fillStyle = '#fff'; ctx.fillText(l.text, x0, l.y);
      break;
    }
  }
  // Direction arrow beside the start line.
  const i = Math.round(t.startS / t.ds), p = t.pts[i], q = t.pts[i + 1], a = Math.atan2(q.y - p.y, q.x - p.x);
  const away = t.pit ? t.pit.side : t.dir, [ax, ay] = scr(p.x - p.nx * away * (half + 4), p.y - p.ny * away * (half + 4));
  ctx.save(); ctx.translate(ax, ay); ctx.rotate(a); ctx.translate(0, -away * 9 * u);
  ctx.fillStyle = '#fff'; ctx.strokeStyle = '#16191c'; ctx.lineWidth = u; ctx.setLineDash([]);
  ctx.beginPath(); ctx.moveTo(16 * u, 0); ctx.lineTo(2 * u, -7 * u); ctx.lineTo(2 * u, -2.5 * u); ctx.lineTo(-14 * u, -2.5 * u); ctx.lineTo(-14 * u, 2.5 * u); ctx.lineTo(2 * u, 2.5 * u); ctx.lineTo(2 * u, 7 * u); ctx.closePath(); ctx.fill(); ctx.stroke();
  ctx.restore();

  if (hover >= 0 && !opts.export) {
    const [x, y] = scr(t.pts[hover].lx, t.pts[hover].ly);
    ctx.fillStyle = '#ffc14d'; ctx.strokeStyle = '#16191c'; ctx.lineWidth = 2; ctx.beginPath(); ctx.arc(x, y, 7, 0, 7); ctx.fill(); ctx.stroke();
  }
  if (t.real) {
    const credit = 'Map © OpenStreetMap contributors. Heights: SPW. Track: TUM racetrack database.';
    ctx.font = `${11 * u}px "Segoe UI", sans-serif`; ctx.textAlign = 'right';
    ctx.fillStyle = 'rgba(22,25,28,.8)'; ctx.fillRect(W - ctx.measureText(credit).width - 12 * u, H - 20 * u, W, 20 * u);
    ctx.fillStyle = '#fff'; ctx.fillText(credit, W - 6 * u, H - 10 * u); ctx.font = `600 ${12 * u}px "Segoe UI", sans-serif`;
  }
  // Scale bar and colour key.
  const bar = [50, 100, 200, 500, 1000].find((m) => m * z > 70 * u) || 1000, by = H - 18 * u;
  ctx.textAlign = 'left';
  const contour = s.contours ? '   contours ' + s.gap + ' m' : '', text = bar + ' m' + contour, bw = Math.max(bar * z, ctx.measureText(text).width);
  ctx.fillStyle = 'rgba(22,25,28,.8)'; ctx.fillRect(10 * u, by - 24 * u, bw + 16 * u, 34 * u);
  ctx.fillStyle = '#fff'; ctx.fillRect(18 * u, by, bar * z, 3 * u); ctx.fillText(text, 18 * u, by - 11 * u);
  if (opts.colour) {
    const [lo, hi, fn] = { speed: ['70', '320 km/h', (f) => speedColour((70 + 250 * f) / 3.6)], height: ['0', Math.round(t.climb) + ' m', (f) => heightColour(f * t.climb)], grade: ['-10%', '+10%', (f) => gradeColour(0.2 * f - 0.1)] }[opts.colour];
    const a = ctx.measureText(lo).width, b = ctx.measureText(hi).width, kx = 36 * u + bw, kw = 120 * u;
    ctx.fillStyle = 'rgba(22,25,28,.8)'; ctx.fillRect(kx, by - 24 * u, a + b + kw + 32 * u, 34 * u);
    for (let i = 0; i < 40; i++) { ctx.fillStyle = fn(i / 39); ctx.fillRect(kx + a + 16 * u + (i * kw) / 40, by - 12 * u, kw / 40 + 1, 10 * u); }
    ctx.fillStyle = '#fff'; ctx.fillText(lo, kx + 8 * u, by - 7 * u); ctx.fillText(hi, kx + a + kw + 24 * u, by - 7 * u);
  }
}

function drawTrace() {
  const { ctx, W, H } = prep(trace), t = track, n = t.pts.length, L = 58, R = 12, T = 22, mid = Math.round(H * 0.56), B = H - 10;
  const top = Math.max(20, t.climb * 1.1);
  const X = (i) => L + (i / n) * (W - L - R), Y = (kmh) => mid - 12 - (kmh / 350) * (mid - 12 - T), E = (z) => B - (z / top) * (B - mid - 16);
  ctx.fillStyle = '#16191c'; ctx.fillRect(0, 0, W, H);
  ctx.font = '11px "Segoe UI", sans-serif'; ctx.textBaseline = 'middle';
  const line = (y, label) => { ctx.fillStyle = '#2b3136'; ctx.fillRect(L, y, W - L - R, 1); ctx.fillStyle = '#9aa2a9'; ctx.textAlign = 'right'; ctx.fillText(label, L - 6, y); };
  line(Y(100), '100'); line(Y(200), '200'); line(Y(300), '300 km/h');
  const gap = [10, 20, 50].find((g) => top / g < 4) || 50;
  for (let z = 0; z <= top; z += gap) line(E(z), z + ' m');
  ctx.textAlign = 'center';
  let last = -99;
  for (const c of t.corners) { const x = X(c.apex); if (x - last > 15) { ctx.fillStyle = c.zone ? '#ffc14d' : '#b4bbc1'; ctx.fillText(c.n, x, 10); last = x; } }
  ctx.lineWidth = 2;
  for (let i = 0; i < n - 2; i += 2) { ctx.strokeStyle = speedColour(t.pts[i].v); ctx.beginPath(); ctx.moveTo(X(i), Y(t.pts[i].v * 3.6)); ctx.lineTo(X(i + 2), Y(t.pts[i + 2].v * 3.6)); ctx.stroke(); }
  // Elevation profile, coloured by gradient.
  for (let i = 0; i < n; i += 2) { const p = t.pts[i], x = X(i); ctx.fillStyle = gradeColour(p.g); ctx.fillRect(x, E(p.z), X(i + 2) - x + 0.5, B - E(p.z)); }
  ctx.fillStyle = 'rgba(22,25,28,.5)'; ctx.fillRect(L, mid + 10, W - L - R, B - mid - 10);
  ctx.strokeStyle = '#e8eaec'; ctx.lineWidth = 1.5; ctx.beginPath();
  t.pts.forEach((p, i) => ctx.lineTo(X(i), E(p.z))); ctx.stroke();
  if (hover >= 0) {
    const p = t.pts[hover], x = X(hover), text = [Math.round(p.v * 3.6) + ' km/h', Math.round(p.z) + ' m', (p.g > 0 ? '+' : '') + (p.g * 100).toFixed(1) + '%'].join('   ');
    ctx.fillStyle = '#ffc14d'; ctx.fillRect(x, T, 1, B - T);
    const w = ctx.measureText(text).width + 12, tx = x + w + 6 > W ? x - w - 5 : x + 5;
    ctx.fillStyle = '#16191c'; ctx.fillRect(tx, mid - 9, w, 18); ctx.fillStyle = '#ffc14d'; ctx.textAlign = 'left'; ctx.fillText(text, tx + 6, mid);
  }
}

function prep(c) {
  const d = devicePixelRatio || 1, W = c.clientWidth, H = c.clientHeight, ctx = c.getContext('2d');
  if (c.width !== Math.round(W * d) || c.height !== Math.round(H * d)) { c.width = Math.round(W * d); c.height = Math.round(H * d); }
  ctx.setTransform(d, 0, 0, d, 0, 0);
  return { ctx, W, H };
}
let queued = false;
function redraw() {
  if (queued || !track) return;
  queued = true;
  requestAnimationFrame(() => { queued = false; const { ctx, W, H } = prep(map); drawMap(ctx, W, H, view, { colour: $('colour').value, line: $('line').checked }); drawTrace(); });
}
function fitView(W, H) {
  const b = scene.box, m = 130;
  return { x: (b.x0 + b.x1) / 2, y: (b.y0 + b.y1) / 2, z: Math.min(W / (b.x1 - b.x0 + 2 * m), H / (b.y1 - b.y0 + 2 * m)) };
}

// ---------- UI ----------
const WEIGHTS = TrackGen.WEIGHTS, KEYS = Object.keys(WEIGHTS), slider = {};
for (const k of KEYS) {
  const d = WEIGHTS[k], el = document.createElement('label');
  el.innerHTML = `<span class="top"><span>${d.label}</span><output></output></span><input type="range" min="${d.min}" max="${d.max}" step="${d.step}">${d.lo ? `<span class="ends"><span>${d.lo}</span><span>${d.hi}</span></span>` : ''}`;
  $('weights').append(el);
  const input = slider[k] = el.querySelector('input'), out = el.querySelector('output');
  input.show = () => { out.textContent = input.value + (d.unit || ''); };
  input.oninput = input.show; input.onchange = run;
}
const setWeights = (vals) => KEYS.forEach((k, i) => { slider[k].value = vals[i] != null && vals[i] !== '' && isFinite(vals[i]) ? vals[i] : WEIGHTS[k].def; slider[k].show(); });

function saveHash() {
  history.replaceState(null, '', '#' + [encodeURIComponent($('seed').value.trim() || '1'), $('terrain').value, KEYS.map((k) => slider[k].value).join(',')].join('/'));
}
function run() {
  const seed = $('seed').value.trim() || '1', w = Object.fromEntries(KEYS.map((k) => [k, +slider[k].value]));
  const t = TrackGen.generate(seed, w);
  if (!t) { $('note').textContent = 'No layout fits these weights. The previous track is still shown. Try a different length or number of corners.'; return; }
  show(t);
  $('note').textContent = t.relaxed ? `${w.corners} corners would not fit these weights, so this track aims for ${t.relaxed}.` : '';
  saveHash();
}

// Display any track, generated or real.
function show(t) {
  track = t; scene = buildScene(t, t.real ? 'forest' : $('terrain').value); hover = -1;
  for (const el of [$('terrain'), $('reset'), ...KEYS.map((k) => slider[k])]) el.disabled = !!t.real;
  $('spa').textContent = t.real ? 'Back to generated track' : 'Show real Spa';
  $('title').textContent = t.real ? t.real.name : 'This track';
  const m = Math.floor(t.lapTime / 60), sec = (t.lapTime % 60).toFixed(1).padStart(4, '0');
  $('stats').innerHTML = [['Length', (t.length / 1000).toFixed(2) + ' km'], ['Corners', t.corners.length], ['Direction', t.dir > 0 ? 'Clockwise' : 'Anticlockwise'], ['Est. lap', m + ':' + sec], ['Average speed', Math.round(t.avg * 3.6) + ' km/h'], ['Longest straight', Math.round(t.longest) + ' m'], ['Overtaking spots', t.zones], ['Height change', Math.round(t.climb) + ' m'], ['Steepest climb', (t.steepUp * 100).toFixed(1) + '%'], ['Steepest drop', (-t.steepDown * 100).toFixed(1) + '%']]
    .map(([k, v]) => '<dt>' + k + '</dt><dd>' + v + '</dd>').join('');
  view = fitView(map.clientWidth, map.clientHeight);
  redraw();
}
let realSpa = null;
function showSpa() {
  realSpa = realSpa || TrackGen.fromSurvey(SPA_DATA);
  $('note').textContent = '';
  history.replaceState(null, '', '#real-spa');
  show(realSpa);
}
$('spa').onclick = () => (track && track.real ? run() : showSpa());
for (const [k, p] of Object.entries(TERRAIN)) $('terrain').add(new Option(p.name, k));
$('new').onclick = () => { $('seed').value = Math.floor(Math.random() * 1e6); run(); };
$('reset').onclick = () => { setWeights([]); run(); };
$('seed').onchange = run; $('colour').onchange = redraw; $('line').onchange = redraw;
$('terrain').onchange = () => { if (track) { scene = buildScene(track, $('terrain').value); saveHash(); redraw(); } };
$('fit').onclick = () => { if (track) { view = fitView(map.clientWidth, map.clientHeight); redraw(); } };
$('png').onclick = () => {
  if (!track) return;
  const c = document.createElement('canvas'); c.width = 2400; c.height = 1600;
  drawMap(c.getContext('2d'), 2400, 1600, fitView(2400, 1600), { colour: $('colour').value, line: $('line').checked, export: true, scale: 2 });
  const a = document.createElement('a'); a.download = 'track-' + String(track.seed).replace(/[^\w-]/g, '_') + '-' + (track.real ? 'real' : $('terrain').value) + '.png'; a.href = c.toDataURL('image/png'); a.click();
};
let drag = null;
map.onpointerdown = (e) => { drag = [e.clientX, e.clientY]; map.setPointerCapture(e.pointerId); };
map.onpointermove = (e) => { if (!drag) return; view.x -= (e.clientX - drag[0]) / view.z; view.y -= (e.clientY - drag[1]) / view.z; drag = [e.clientX, e.clientY]; redraw(); };
map.onpointerup = map.onpointercancel = () => { drag = null; };
map.addEventListener('wheel', (e) => {
  e.preventDefault();
  const b = map.getBoundingClientRect(), dx = e.clientX - b.left - b.width / 2, dy = e.clientY - b.top - b.height / 2;
  const z = Math.max(0.08, Math.min(12, view.z * Math.exp(-e.deltaY * 0.0015)));
  view.x += dx / view.z - dx / z; view.y += dy / view.z - dy / z; view.z = z; redraw();
}, { passive: false });
trace.onpointermove = (e) => { if (!track) return; const f = (e.offsetX - 58) / (trace.clientWidth - 70); hover = f >= 0 && f < 1 ? Math.floor(f * track.pts.length) : -1; redraw(); };
trace.onpointerleave = () => { hover = -1; redraw(); };
addEventListener('resize', redraw);

const hasSpa = typeof SPA_DATA !== 'undefined'; // the survey data is optional
$('spa').hidden = !hasSpa;
const wantSpa = hasSpa && location.hash === '#real-spa';
const [hSeed, hTerrain, hWeights] = wantSpa ? [] : location.hash.slice(1).split('/');
$('seed').value = hSeed ? decodeURIComponent(hSeed) : '1';
if (TERRAIN[hTerrain]) $('terrain').value = hTerrain;
setWeights((hWeights || '').split(','));
if (wantSpa) showSpa(); else run();
