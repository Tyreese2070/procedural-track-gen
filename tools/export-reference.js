// Runs the browser concept and saves its results, so tests can check that the C# port matches it.
// Usage: node tools/export-reference.js
'use strict';
const fs = require('fs'), path = require('path'), root = path.join(__dirname, '..');
const source = fs.readFileSync(path.join(root, 'concept/generator.js'), 'utf8')
  .replace('const api = {', 'const api = { compose, closeLoop, sample, clearance, buildLayout, simulate, analyse, score, roadProfile, earthworks,');
const mod = { exports: {} };
new Function('module', source).call({}, mod);
const T = mod.exports;
const W = (length, corners, speed, straights, elevation) => ({ length, corners, speed, straights, elevation });
const every = (list, step) => list.filter((_, i) => i % step === 0);
const el = (e) => [e.type, e.type === 'S' ? e.L : e.type === 'B' ? e.len : e.R, e.a || 0];

// Each step on its own, starting from the same random numbers.
const sets = [W(5.4, 15, 50, 50, 50), W(3.5, 12, 0, 0, 100), W(7, 20, 100, 100, 25), W(6.2, 10, 30, 80, 70)];
const steps = [];
sets.forEach((w, n) => {
  const r = T.makeRng('steps:' + n);
  let taken = 0;
  for (let tries = 1; tries < 4000 && taken < 3; tries++) {
    const els = T.compose(r, w);
    if (!els) continue;
    const composed = els.map(el);
    if (!T.closeLoop(els)) continue;
    const track = T.buildLayout(els);
    if (!track) continue;
    taken++;
    const land = T.makeLandscape(T.makeRng('land:' + n)), ground = (x, y) => 60 * land(x, y), hill = w.elevation / 100;
    const prof = T.roadProfile(track, ground, hill);
    T.simulate(track, 3); T.analyse(track);
    steps.push({
      set: n, tries, weights: w, composed, closed: els.map(el), length: track.length, drift: track.drift,
      points: every(track.pts, 40).map((p) => [p.x, p.y, p.k, p.o, p.lk, p.v]),
      profile: every(prof.z, 40), earthworks: T.earthworks(prof), lapTime: track.lapTime, zones: track.zones, longest: track.longest, score: T.score(track, w),
    });
  }
});
const land = T.makeLandscape(T.makeRng('heights'));
const heights = [[0, 0], [123.4, -987.6], [-15000.5, 8000.25], [19999, 19999], [-0.001, 850]].map(([x, y]) => [x, y, land(x, y)]);

// Whole tracks.
const cases = [];
for (let i = 0; i < 30; i++) cases.push([String(i), sets[0]]);
sets.slice(1).forEach((w) => { for (let i = 0; i < 6; i++) cases.push(['s' + i, w]); });
cases.push(['flat', W(5.4, 15, 50, 50, 0)], ['tight', W(3.5, 20, 100, 100, 50)]);
const tracks = cases.map(([seed, w]) => {
  const t = T.generate(seed, w);
  return { seed, weights: w, relaxed: t.relaxed || null, length: t.length, corners: t.corners.length, lapTime: t.lapTime, climb: t.climb, earthworks: t.earth, dir: t.dir, zones: t.zones, points: every(t.pts, 200).map((p) => [p.x, p.y, p.z]) };
});
global.window = {};
require(path.join(root, 'concept/spa.js'));
const s = T.fromSurvey(window.SPA_DATA);
const spa = { length: s.length, lapTime: s.lapTime, climb: s.climb, steepUp: s.steepUp, corners: s.corners.map((c) => [c.s0, c.s1, c.angle, c.vMin]) };
fs.writeFileSync(path.join(root, 'tests/TrackGen.Core.Tests/Reference/reference.json'), JSON.stringify({ heights, steps, tracks, spa }));

const { name, startIndex, corners, pts, grid } = window.SPA_DATA;
fs.writeFileSync(path.join(root, 'game/data/spa.json'), JSON.stringify({ name, startIndex, corners, pts, grid }));
console.log(`${steps.length} step sets, ${tracks.length} tracks`);
