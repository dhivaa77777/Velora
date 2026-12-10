// Velora 6.1 - tests/ui/tools.mjs: the pure maths of the photo tools, in plain node (no browser, no photos, made-up numbers only):
//   analyse.js (colour layout, sharpness, exposure, distance), beats.js (tempo + beat grid + cut plan), judge.js (concern), the page modules load.
//   Run:  node --experimental-websocket tests/ui/tools.mjs
const noop = () => { };
globalThis.window = globalThis; globalThis.addEventListener = noop; globalThis.removeEventListener = noop;
const store = {}; globalThis.localStorage = { getItem: k => store[k] ?? null, setItem: (k, v) => { store[k] = String(v); }, removeItem: k => { delete store[k]; } };
globalThis.sessionStorage = globalThis.localStorage;
globalThis.document = { hidden: false, querySelector: () => null, querySelectorAll: () => [], addEventListener: noop, documentElement: { dataset: {}, classList: { add: noop, remove: noop } }, createElement: () => ({}) };
globalThis.location = { protocol: 'http:', hash: '' }; globalThis.matchMedia = () => ({ matches: false, addEventListener: noop });
globalThis.devicePixelRatio = 1;
let pass = 0, fail = 0;
const ok = (c, m) => { if (c) pass++; else { fail++; console.log('FAIL', m); } };
import { pathToFileURL } from 'node:url';
const base = pathToFileURL(process.cwd() + '/app/js/gallery/').href;

const A = await import(base + 'analyse.js');
// a picture 64 x 48: top half blue, bottom half green
const W = 64, H = 48, px = new Uint8ClampedArray(W * H * 4);
for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) { const i = (y * W + x) * 4, top = y < H / 2; px[i] = top ? 40 : 60; px[i + 1] = top ? 120 : 180; px[i + 2] = top ? 230 : 70; px[i + 3] = 255; }
const g = A.gridOf(px, W, H);
ok(g.length === 192, 'grid has 192 numbers');
ok(g[2] > 200 && g[(7 * 8) * 3 + 1] > 150, 'top cell is blue, bottom cell is green');
const want = new Uint8Array(192), mask = new Uint8Array(64); for (let c = 0; c < 8; c++) { mask[c] = 1; want[c * 3] = 40; want[c * 3 + 1] = 120; want[c * 3 + 2] = 230; }
const red = new Uint8Array(192); for (let c = 0; c < 64; c++) { red[c * 3] = 220; red[c * 3 + 1] = 30; red[c * 3 + 2] = 30; }
ok(A.gridDistance(g, want, mask) < 5, 'a blue sky sketch matches the blue-over-green picture');
ok(A.gridDistance(red, want, mask) > 100, 'a red picture does not match a blue sketch');
ok(A.gridDistance(g, want, new Uint8Array(64)) > 1e8, 'no painted cell = nothing to compare');
// sharp vs blurred stripes
const sw = 64, sh = 64, sharp = new Float32Array(sw * sh), soft = new Float32Array(sw * sh);
for (let y = 0; y < sh; y++) for (let x = 0; x < sw; x++) { sharp[y * sw + x] = (x >> 2) % 2 ? 230 : 20; soft[y * sw + x] = 125 + 105 * Math.sin(x / 10); }
ok(A.sharpness(sharp, sw, sh) > 20 * A.sharpness(soft, sw, sh), 'hard edges are far sharper than a smooth ramp');
const dark = new Float32Array(100).fill(5), bright = new Float32Array(100).fill(250);
ok(A.exposure(dark).dark === 1 && A.exposure(bright).bright === 1 && A.exposure(dark).mean === 5, 'exposure of black and white');

const B = await import(base + 'beats.js');
for (const bpm of [90, 120, 150]) {
  const rate = 22050, secs = 24, n = rate * secs, x = new Float32Array(n), per = 60 / bpm;
  for (let t = .3; t < secs; t += per) { const s = Math.floor(t * rate); for (let k = 0; k < 400 && s + k < n; k++) x[s + k] += Math.exp(-k / 60) * Math.sin(k * .5) * .9; }
  const r = B.analyse([x], rate);
  ok(Math.abs(r.bpm - bpm) <= 1, 'tempo ' + bpm + ' found as ' + r.bpm);
  const gap = r.beats[1] - r.beats[0]; ok(Math.abs(gap - per) < .004, 'beat spacing ' + gap.toFixed(3));
  ok(r.cuts(4).length < r.cuts(2).length && r.cuts(2).length <= r.cuts(1).length, 'calmer pace = fewer cuts');
}

const J = await import(base + 'judge.js');
ok(J.concern({ dark: .95, mean: 10, bright: 0, sharp: 500 }, 10) === 'dark', 'a nearly black photo is "dark"');
ok(J.concern({ dark: 0, mean: 250, bright: .9, sharp: 500 }, 10) === 'bright', 'a nearly white photo is "bright"');
ok(J.concern({ dark: 0, mean: 120, bright: 0, sharp: 3 }, 10) === 'blurry', 'very low sharpness is "blurry"');
ok(J.concern({ dark: 0, mean: 120, bright: 0, sharp: 300 }, 10) === '', 'a normal photo is not flagged');
ok(J.concern(null, 10) === '', 'no numbers, no verdict');

// look-alike groups: three near-copies of one scene, one different scene
const P = (k, w = 4000, h = 3000) => ({ key: k, w, h, muse: 'Ann' });
const m = J.mergeGroups([[P('a'), P('b')]], [[P('b'), P('c')], [P('x'), P('y')]]);
ok(m.length === 2 && m.some(g => g.length === 3) && m.some(g => g.length === 2), 'groups that share a photo merge into one');
ok(J.mergeGroups([Array.from({ length: 12 }, (_, i) => P('k' + i))]).length === 0, 'a "group" of 12 is a scene, not a retake: dropped');

// look-alikes found from the colour layout alone (a folder with one file date for everything)
{
  const g = (r, gr, b, wob = 0) => { const a = new Uint8Array(192); for (let c = 0; c < 64; c++) { a[c * 3] = r + (c % 3) * wob; a[c * 3 + 1] = gr; a[c * 3 + 2] = b + (c % 2) * wob; } return a; };
  const put = (k, grid, sharp, mean, w = 4000, h = 3000) => { const p = { key: k, w, h, muse: 'Ann' }; A._learn(p, { grid, sharp, mean, dark: 0, bright: 0 }); return p; };
  const a1 = put('s1', g(40, 120, 200), 90, 120), a2 = put('s2', g(42, 121, 199, 1), 300, 121), a3 = put('s3', g(41, 119, 201, 2), 60, 119);
  const other = put('o1', g(220, 40, 40), 100, 90), tall = put('t1', g(40, 120, 200), 100, 120, 3000, 4000), lonely = put('l1', g(10, 200, 10), 100, 130);
  const gs = A.similarGroups([a1, a2, a3, other, tall, lonely], 11);
  ok(gs.length === 1 && gs[0].length === 3 && gs[0].every(p => ['s1', 's2', 's3'].includes(p.key)), 'three near-copies group; a different scene, a portrait of it and a loner stay out (' + gs.length + ' groups)');
  ok(J.bestOf(gs[0]).key === 's2', 'the sharpest of the group is the best');
  ok(J.bestOf([a1, { key: 'zz' }]) === null, 'no best until every photo is measured');
  ok(A.similarGroups([a1, a2], 0.01).length === 0, 'a very strict setting finds nothing for photos that are not identical');
}

const D = await import(base + 'dates.js');
const day = 86400000;
ok(D.offBy(0, 0) === 'the same day' && D.offBy(10 * day, 8 * day) === '2 days earlier' && D.offBy(0, day) === '1 day later', 'offBy: days');
ok(D.offBy(0, 400 * day) === '13 months later' && D.offBy(1000 * day, 0) === '3 years earlier', 'offBy: months and years');
const bm = D.byMonth([{ ms: Date.UTC(2024, 2, 5) }, { ms: Date.UTC(2024, 2, 20) }, { ms: Date.UTC(2023, 11, 1) }]);
ok(bm.length === 2 && bm[0][1] === 1 && bm[1][1] === 2, 'byMonth counts per month, oldest first');

// beat start at the loudest part
{
  const sec = [.3, .3, .3, 1.8, 1.9, 1.8, 1.9, 1.8, 1.9, 1.8, .4, .3], beats = []; for (let t = .5; t < 48; t += .5) beats.push(t);
  const ls = B.loudStart(sec, beats, 4, 28);
  ok(ls >= 8 && ls <= 14 && beats.includes(ls), 'the loud start (' + ls + ') sits in the loud stretch and on a beat');
  ok(B.loudStart([1, 1], [0, .5], 4, 28) === 0, 'a short song starts at 0');
}
for (const f of ['sketch', 'dates', 'boards', 'beatreel', 'tools']) { try { await import(base + f + '.js'); pass++; } catch (e) { fail++; console.log('FAIL load', f, e.message); } }
const T = await import(base + 'tools.js');
ok(T.TOOLS.length === 5 && T.toolPages.get('dates') === 'datedet', 'five tools; the Dates page answers to the datedet switch');
console.log(pass + ' passed, ' + fail + ' failed');
process.exit(fail ? 1 : 0);
