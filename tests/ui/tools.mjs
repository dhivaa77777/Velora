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
// 6.6 Sketch search: a weak colour overlap is NOT a match (owner: photos at 35-40 % were still listed)
{
  const sky = new Uint8Array(192), msk = new Uint8Array(64); for (let c = 0; c < 24; c++) { msk[c] = 1; sky[c * 3] = 40; sky[c * 3 + 1] = 120; sky[c * 3 + 2] = 230; }
  const same = new Uint8Array(192).fill(0); for (let c = 0; c < 64; c++) { same[c * 3] = 42; same[c * 3 + 1] = 122; same[c * 3 + 2] = 226; }
  const half = new Uint8Array(192); for (let c = 0; c < 64; c++) { const good = c < 12; half[c * 3] = good ? 40 : 230; half[c * 3 + 1] = good ? 120 : 60; half[c * 3 + 2] = good ? 230 : 40; }
  const grey = new Uint8Array(192).fill(128);
  const redd = new Uint8Array(192); for (let c = 0; c < 64; c++) { redd[c * 3] = 220; redd[c * 3 + 1] = 30; redd[c * 3 + 2] = 30; }
  ok(A.sketchFit(same, sky, msk) >= 90, 'a photo with the painted colours scores 90+ (' + A.sketchFit(same, sky, msk) + ')');
  ok(A.sketchFit(half, sky, msk) < 50, 'right in half the painted places and far off in the rest is below the 50% default (' + A.sketchFit(half, sky, msk) + ')');
  ok(A.sketchFit(grey, sky, msk) < 40 && A.sketchFit(redd, sky, msk) < 40, 'a grey or a red photo does not reach 40% for a blue sketch (' + A.sketchFit(grey, sky, msk) + ', ' + A.sketchFit(redd, sky, msk) + ')');
  ok(A.sketchFit(same, sky, new Uint8Array(64)) === 0, 'nothing painted = 0');
}
// 6.6 Beat reel: the pace and the looks follow the song
{
  const R = await import(base + 'beatreel.js');
  const at = (bpm, feel, duration = 200) => R.paceFor({ bpm, feel, duration });
  ok(at(120, 'driving') === 1 && at(170, 'driving') === 2, 'a driving song: every beat at 120, every 2 beats at 170 (' + at(120, 'driving') + ', ' + at(170, 'driving') + ')');
  ok(at(80, 'tender') === 4 && at(120, 'steady') === 2, 'a slow tender song is calm (4), a steady one medium (2)');
  ok(at(120, 'steady', 600) >= at(120, 'steady', 200), 'a very long song is never faster than a short one');
  ok(at(95, 'steady') <= 2 && at(95, 'steady') >= 1, 'a rap-tempo song (95 bpm) keeps medium or strong pace');
  ok(R.poolFor({ bpm: 80, feel: 'tender' }, .4).includes('fade') && R.poolFor({ bpm: 170, feel: 'driving' }, 1.6).includes('flash') && R.poolFor({ bpm: 100, feel: 'steady' }, 1.6).includes('shake'), 'quiet = soft looks, loud fast = flash, loud steady = shake');
  ok(!R.poolFor({ bpm: 80, feel: 'tender' }, .4).includes('flash') && !R.poolFor({ bpm: 170, feel: 'driving' }, 1.6).includes('fade'), 'a quiet part never flashes, a loud fast part never fades');
}
// 6.6 Compare: the partner photo is the one of the closest shape
{
  const C = await import(base + 'compare.js');
  const ph = (k, w, h) => ({ key: k, w, h });
  const muse = { name: 'x', photos: [ph('p1', 3000, 4000), ph('l1', 4000, 3000), ph('p2', 3000, 4100), ph('l2', 4000, 2250)] };
  let allClose = true; for (let i = 0; i < 40; i++) { const [a, b] = C.pickPair([muse], Math.random); const r = p => Math.abs(Math.log((p.w / p.h))); const sameOri = (a.w > a.h) === (b.w > b.h); if (!sameOri) allClose = false; }
  ok(allClose, 'a portrait is paired with a portrait and a landscape with a landscape when the muse has both');
}
// 6.7 ONE phone engine, one adapter per kind of phone (core/platform.js): detection, the contract, and "nothing else sniffs the browser"
{
  const core = pathToFileURL(process.cwd() + '/app/js/core/').href;
  const P = await import(core + 'platform.js');
  const I = await import(core + 'platforms/ios.js');
  const UA = {
    iphone: 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_4 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.4 Mobile/15E148 Safari/604.1',
    ipad: 'Mozilla/5.0 (iPad; CPU OS 16_6 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/16.6 Mobile/15E148 Safari/604.1',
    ipadDesktop: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.4 Safari/605.1.15',
    android: 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36',
    samsung: 'Mozilla/5.0 (Linux; Android 14; SM-S918B) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/25.0 Chrome/121.0.0.0 Mobile Safari/537.36',
    firefoxAndroid: 'Mozilla/5.0 (Android 14; Mobile; rv:128.0) Gecko/128.0 Firefox/128.0',
    windows: 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36',
    linux: 'Mozilla/5.0 (X11; Linux x86_64; rv:128.0) Gecko/20100101 Firefox/128.0'
  };
  // detection: exactly one adapter, the right one
  ok(P.detect(UA.iphone, 5) === 'ios' && P.detect(UA.ipad, 5) === 'ios' && P.detect(UA.ipadDesktop, 5) === 'ios', 'an iPhone, an iPad and an iPad in desktop mode are iOS');
  ok(P.detect(UA.ipadDesktop, 0) === 'other', 'a real Mac (no touch screen) is not iOS');
  ok(P.detect(UA.android, 5) === 'android' && P.detect(UA.samsung, 5) === 'android' && P.detect(UA.firefoxAndroid, 5) === 'android', 'Android in Chrome, Samsung Internet and Firefox is Android');
  ok(P.detect(UA.windows, 0) === 'other' && P.detect(UA.windows, 10) === 'other' && P.detect(UA.linux, 0) === 'other' && P.detect('', 0) === 'other', 'Windows, Linux and an empty name are "other" (never iOS or Android, even with a touch screen)');
  ok(I.iosVersion(UA.iphone) === 17.04 && I.iosVersion(UA.ipad) === 16.06 && I.iosVersion(UA.android) === 0, 'the iOS version is read from the name (17.4, 16.6; none on Android)');
  // the contract: every adapter has the same shape; ids are unique; the last one matches everything
  const ids = P.PLATFORMS.map(p => p.id);
  ok(new Set(ids).size === ids.length && ids.join() === 'ios,android,other', 'three adapters, ids unique, "other" last (' + ids + ')');
  ok(P.PLATFORMS.every(p => P.CONTRACT.every(k => k in p)), 'every adapter has the whole contract: ' + P.CONTRACT);
  ok(P.PLATFORMS.every(p => typeof p.id === 'string' && typeof p.label === 'string' && Array.isArray(p.classes) && typeof p.matches === 'function' && typeof p.deviceName === 'function' && typeof p.card === 'function' && (p.iconNote === null || typeof p.iconNote === 'string')), 'the contract members have the right kinds');
  ok(P.PLATFORMS.at(-1).matches('anything at all', 0) === true, 'the last adapter matches everything, so there is always an answer');
  ok(P.PLATFORMS.every(p => p.classes.every(c => /^(ios|plat-[a-z]+)$/.test(c))), 'an adapter may only put "ios" or "plat-..." classes on the page');
  ok(!P.PLATFORMS.find(p => p.id === 'other').classes.length && !P.PLATFORMS.find(p => p.id === 'android').classes.includes('ios'), 'only iOS puts the "ios" class on the page; a PC window gets none');
  // names a phone gets when it pairs
  const nm = id => P.PLATFORMS.find(p => p.id === id).deviceName;
  ok(nm('android')(UA.android) === 'Pixel 8' && nm('android')(UA.samsung) === 'SM-S918B' && nm('android')(UA.windows) === null, 'Android names: the model, or nothing (then "Phone")');
  ok(nm('ios')(UA.iphone) === 'iPhone' && nm('ios')(UA.ipad) === 'iPad' && nm('other')(UA.linux) === null, 'iPhone / iPad names');
  ok(P.PLATFORMS.find(p => p.id === 'ios').iconNote && P.PLATFORMS.find(p => p.id === 'android').iconNote === null, 'only an iPhone has the "Home Screen icon is apart from Safari" note');
  // the engine stays platform-free: nothing outside platform.js / platforms/ reads the browser's name or says iOS / Android in CODE
  const { readdirSync, readFileSync, statSync } = await import('node:fs');
  const { join } = await import('node:path');
  const walk = d => readdirSync(d).flatMap(n => { const p = join(d, n); return statSync(p).isDirectory() ? walk(p) : p.endsWith('.js') ? [p] : []; });
  const strip = t => t.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:'"`])\/\/.*$/gm, '$1');
  const leaks = [];
  for (const file of walk(process.cwd() + '/app/js')) {
    const rel = file.replace(/\\/g, '/').split('/app/js/')[1];
    if (rel === 'core/platform.js' || rel.startsWith('core/platforms/')) continue;
    const code = strip(readFileSync(file, 'utf8'));
    for (const re of [/navigator\.userAgent\b/, /navigator\.platform\b/, /\bisIOS\w*\b/, /\/(iPhone|iPad|Android)\b/, /['"]iPhone['"]/])
      if (re.test(code)) leaks.push(rel + ' ' + re);
  }
  ok(leaks.length === 0, 'nothing outside platform.js and platforms/ reads the browser name: ' + leaks.join('; '));
}
for (const f of ['sketch', 'dates', 'boards', 'beatreel', 'tools']) { try { await import(base + f + '.js'); pass++; } catch (e) { fail++; console.log('FAIL load', f, e.message); } }
const T = await import(base + 'tools.js');
ok(T.TOOLS.length === 6 && T.toolPages.get('dates') === 'datedet', 'six tools; the Dates page answers to the datedet switch');
// ================= 6.8.12: the QR reader (lib/qrread.js), the link rules (lib/veloralink.js), the scanner's verdicts, the phone's places =================
{
  const href = p => pathToFileURL(process.cwd() + '/app/js/' + p).href;
  const QR = await import(href('lib/qr.js')), R = await import(href('lib/qrread.js')), L = await import(href('lib/veloralink.js'));
  let seed = 12345; const rnd = () => (seed = (seed * 1103515245 + 12345) & 0x7fffffff) / 0x7fffffff;
  // a picture of a code: the matrix (optionally damaged) drawn through any 4-corner placement, with light, noise and blur
  const solve8 = (A, b) => { const n = 8; for (let i = 0; i < n; i++) A[i].push(b[i]); for (let c = 0; c < n; c++) { let p = c; for (let r = c + 1; r < n; r++) if (Math.abs(A[r][c]) > Math.abs(A[p][c])) p = r; [A[c], A[p]] = [A[p], A[c]]; for (let r = 0; r < n; r++) if (r !== c) { const f = A[r][c] / A[c][c]; for (let k = c; k <= n; k++) A[r][k] -= f * A[c][k]; } } return A.map((r, i) => r[n] / r[i]); };
  const hom = (src, dst) => { const A = [], b = []; for (let i = 0; i < 4; i++) { const [u, v] = src[i], [x, y] = dst[i]; A.push([u, v, 1, 0, 0, 0, -u * x, -v * x]); b.push(x); A.push([0, 0, 0, u, v, 1, -u * y, -v * y]); b.push(y); } const h = solve8(A, b); return (x, y) => { const w = h[6] * x + h[7] * y + 1; return [(h[0] * x + h[1] * y + h[2]) / w, (h[3] * x + h[4] * y + h[5]) / w]; }; };
  function picture(text, o = {}) {
    const q = QR.qr(text), n = q.size, quiet = 4, T = n + 2 * quiet;
    const flips = new Set(); for (let i = 0; i < (o.flips || 0); i++) flips.add(Math.floor(rnd() * n) + ',' + Math.floor(rnd() * n));
    const bit = (c, r) => { let v = q.get(c, r) ? 1 : 0; if (flips.has(c + ',' + r) && !(c < 9 && r < 9) && !(c > n - 9 && r < 9) && !(c < 9 && r > n - 9)) v ^= 1; if (o.wreck && rnd() < o.wreck) v ^= 1; return v; };
    const W = o.w || Math.ceil(T * (o.scale || 5)), H = o.h || W;
    const corners = o.corners || [[0, 0], [W, 0], [W, H], [0, H]];                                        // where the code's outer corners land: TL, TR, BR, BL
    const back = hom(corners, [[0, 0], [T, 0], [T, T], [0, T]]);                                          // picture pixel -> module space
    const data = new Uint8ClampedArray(W * H * 4), lo = o.lo ?? 20, hi = o.hi ?? 235;
    const grid = new Uint8Array(T * T); for (let r = 0; r < n; r++) for (let c = 0; c < n; c++) grid[(r + quiet) * T + c + quiet] = bit(c, r);
    for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
      let s = 0;
      for (const [dx, dy] of [[.25, .25], [.75, .25], [.25, .75], [.75, .75]]) { const [u, v] = back(x + dx, y + dy); const c = Math.floor(u), r = Math.floor(v); s += (c >= 0 && r >= 0 && c < T && r < T && grid[r * T + c]) ? lo : hi; }
      let val = s / 4;
      if (o.light) val *= o.light + (1 - o.light) * (x / W);
      if (o.noise) val += (rnd() - .5) * 2 * o.noise;
      const i = (y * W + x) * 4; data[i] = data[i + 1] = data[i + 2] = Math.max(0, Math.min(255, val)); data[i + 3] = 255;
    }
    return { data, width: W, height: H };
  }
  const blur = img => { const { data: d, width: w, height: h } = img, out = new Uint8ClampedArray(d.length); for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { let s = 0, k = 0; for (let dy = -1; dy <= 1; dy++) for (let dx = -1; dx <= 1; dx++) { const xx = x + dx, yy = y + dy; if (xx >= 0 && yy >= 0 && xx < w && yy < h) { s += d[(yy * w + xx) * 4]; k++; } } const i = (y * w + x) * 4; out[i] = out[i + 1] = out[i + 2] = s / k; out[i + 3] = 255; } return { data: out, width: w, height: h }; };
  const CODE = '0123456789abcdef0123456789abcdef';
  const LINK = 'https://192.168.1.8:8767/pair?c=' + CODE;
  const rot = (deg, side, W, H) => { const a = deg * Math.PI / 180, cx = W / 2, cy = H / 2, h = side / 2; return [[-h, -h], [h, -h], [h, h], [-h, h]].map(([x, y]) => [cx + x * Math.cos(a) - y * Math.sin(a), cy + x * Math.sin(a) + y * Math.cos(a)]); };
  const got = (img) => { const r = R.decodeImage(img); return r && r.text; };

  // Reed-Solomon repairs what it should and refuses what it cannot
  { const data = Array.from({ length: 20 }, (_, i) => (i * 37 + 11) & 255);
    // make a block with its check bytes by decoding a block that has zero checks is not possible, so take one from a real code instead (below); here: the maths on an all-zero block
    const zero = new Array(30).fill(0); ok(R.rsDecode(zero.slice(), 10) === true, 'an all-zero block has no errors');
    const bad = new Array(30).fill(0); bad[3] = 77; ok(R.rsDecode(bad, 10) === true && bad.every(x => x === 0), 'one wrong byte in a block is repaired');
    const bad2 = new Array(30).fill(0); [1, 9, 17, 22, 28].forEach((k, i) => { bad2[k] = 30 + i; }); ok(R.rsDecode(bad2, 10) === true && bad2.every(x => x === 0), 'five wrong bytes (the most 10 check bytes can repair) are repaired');
    const bad3 = new Array(30).fill(0); [1, 4, 9, 13, 17, 22, 28].forEach((k, i) => { bad3[k] = 30 + i; }); ok(R.rsDecode(bad3, 10) === false, 'seven wrong bytes are refused (never repaired into something else)'); void data; }

  // every version 1-10, small and large modules, every Velora-shaped length
  const lens = [4, 25, 40, 60, 78, 100, 122, 148, 180, 210];
  const seen = new Set();
  for (const len of lens) for (const sc of [3, 7]) {
    const t = ('Velora ' + len + ' ').padEnd(len, 'x').slice(0, len), r = R.decodeImage(picture(t, { scale: sc }));
    ok(r && r.text === t, 'a code of ' + len + ' characters at ' + sc + ' px a square is read back exactly' + (r ? '' : ' (nothing found)'));
    if (r) seen.add(r.version);
  }
  ok(seen.size >= 8 && Math.min(...seen) === 1 && Math.max(...seen) === 10, 'the codes covered versions 1 to 10: ' + [...seen].sort((a, b) => a - b).join(','));
  ok(got(picture(LINK, { scale: 4 })) === LINK, 'a real pairing link (home address, home port) is read back exactly');

  // turned, tilted, dim, uneven, noisy, blurred
  for (const deg of [90, 180, 270, 17, 45, 133, -30]) {
    const W = 330, H = 330;
    ok(got(picture(LINK, { w: W, h: H, corners: rot(deg, 230, W, H) })) === LINK, 'turned by ' + deg + ' degrees');
  }
  ok(got(picture(LINK, { w: 360, h: 320, corners: [[40, 30], [310, 60], [300, 280], [30, 300]] })) === LINK, 'seen at an angle (corners pulled out of square)');
  ok(got(picture(LINK, { w: 360, h: 320, corners: [[30, 20], [330, 70], [320, 250], [50, 300]] })) === LINK, 'seen at a stronger angle');
  ok(got(picture(LINK, { scale: 5, lo: 80, hi: 170 })) === LINK, 'a dull, low-contrast picture');
  ok(got(picture(LINK, { scale: 5, light: 0.45 })) === LINK, 'light that fades across the picture (one side in shade)');
  ok(got(picture(LINK, { scale: 5, noise: 35 })) === LINK, 'grainy picture');
  ok(got(blur(picture(LINK, { scale: 5, noise: 15 }))) === LINK, 'a little out of focus and grainy');
  { // a camera frame: a big picture with the code only in the middle of it
    const W = 1280, H = 720, img = picture(LINK, { w: W, h: H, corners: rot(8, 300, W, H) });
    ok(got(img) === LINK, 'a 1280 x 720 camera frame with the code in the middle');
  }
  { // 40 made-up pairing links, every turn, size, tilt and graininess a phone might meet (the same numbers every run)
    let misses = [];
    for (let i = 0; i < 40; i++) {
      const code = Array.from({ length: 32 }, () => '0123456789abcdef'[Math.floor(rnd() * 16)]).join(''), host = '192.168.' + Math.floor(rnd() * 255) + '.' + (1 + Math.floor(rnd() * 253));
      const t = 'https://' + host + ':' + (8000 + Math.floor(rnd() * 800)) + '/pair?c=' + code + (rnd() < 0.5 ? '&n=Pixel%20' + Math.floor(rnd() * 90) : '');
      const side = 160 + Math.floor(rnd() * 180), W = Math.ceil(side * 1.75), H = W, deg = Math.floor(rnd() * 360), tilt = 1 + rnd() * 0.18;
      const base = rot(deg, side, W, H), cx = W / 2, cy = H / 2;
      const corners = base.map(([x, y], k) => [cx + (x - cx) * (k % 3 === 0 ? 1 : tilt), cy + (y - cy) * (k % 3 === 0 ? 1 : tilt)]);       // one side a little nearer: a slight angle
      const r = got(picture(t, { w: W, h: H, corners, noise: 10 + rnd() * 25, light: 0.6 + rnd() * 0.4 }));
      if (r !== t) misses.push(i + ':' + deg + 'deg/' + side + 'px');
    }
    ok(misses.length === 0, 'forty random pictures are all read exactly (missed: ' + misses.join(', ') + ')');
  }
  // damaged codes: a few wrong squares are repaired, a ruined code is refused
  ok(got(picture(LINK, { scale: 5, flips: 6 })) === LINK, 'six wrong squares are repaired');
  ok(got(picture(LINK, { scale: 5, wreck: 0.45 })) === null, 'a code with nearly half of its squares wrong is NOT read (never read wrongly)');
  ok(R.decodeImage({ data: new Uint8ClampedArray(200 * 200 * 4).fill(255), width: 200, height: 200 }) === null, 'a white picture has no code');
  { const w = 220, h = 220, d = new Uint8ClampedArray(w * h * 4); for (let i = 0; i < w * h; i++) { const v = rnd() * 255; d[i * 4] = d[i * 4 + 1] = d[i * 4 + 2] = v; d[i * 4 + 3] = 255; } ok(R.decodeImage({ data: d, width: w, height: h }) === null, 'noise has no code'); }
  { const img = picture(LINK, { scale: 5 }), n = 5 * 4 + 0; const { data, width } = img; for (let y = 0; y < 62; y++) for (let x = 0; x < 62; x++) { const i = (y * width + x) * 4; data[i] = data[i + 1] = data[i + 2] = 235; } void n; ok(R.decodeImage(img) === null, 'a code with one of its three corner squares covered is not read'); }
  ok(R.decodeImage({ data: new Uint8ClampedArray(16), width: 2, height: 2 }) === null, 'a tiny picture is no problem');

  // what the scanner makes of any text it reads
  const good = [LINK, 'https://10.0.0.5:8766/pair?c=' + CODE, 'https://172.16.4.2:49152/pair?c=' + CODE, 'https://172.31.255.254:8767/pair?c=' + CODE + '&n=Pixel%208a', LINK + '&n='];
  for (const t of good) { const p = L.parseVeloraLink(t); ok(p.ok && p.url.startsWith('https://') && p.code === CODE, 'accepted: ' + t.slice(0, 60)); }
  ok(L.parseVeloraLink('https://192.168.1.8:8767/pair?c=' + CODE + '&n=Pixel%208a').name === 'Pixel 8a', 'the phone name in the link is read (decoded)');
  ok(L.parseVeloraLink(LINK).url === LINK, 'the address that is opened is built again from the checked parts (and equals the code)');
  const bad = ['', 'hello', 'https://example.com/pair?c=' + CODE, 'http://192.168.1.8:8767/pair?c=' + CODE, 'https://8.8.8.8:8767/pair?c=' + CODE, 'https://172.15.0.1:8767/pair?c=' + CODE, 'https://172.32.0.1:8767/pair?c=' + CODE,
    'https://192.169.1.8:8767/pair?c=' + CODE, 'https://127.0.0.1:8767/pair?c=' + CODE, 'https://169.254.1.1:8767/pair?c=' + CODE, 'https://0.0.0.0:8767/pair?c=' + CODE, 'https://192.168.001.008:8767/pair?c=' + CODE,
    'https://192.168.1.256:8767/pair?c=' + CODE, 'https://192.168.1.8:80/pair?c=' + CODE, 'https://192.168.1.8:99999/pair?c=' + CODE, 'https://192.168.1.8/pair?c=' + CODE, 'https://192.168.1.8:8767/pair?c=' + CODE.toUpperCase(),
    'https://192.168.1.8:8767/pair?c=' + CODE.slice(1), 'https://192.168.1.8:8767/pair?c=' + CODE + '0', 'https://192.168.1.8:8767/pair/x?c=' + CODE, 'https://192.168.1.8:8767/pairx?c=' + CODE, 'https://192.168.1.8:8767/ca.crt',
    'https://192.168.1.8:8767/pair?c=' + CODE + '&x=1', 'https://192.168.1.8:8767/pair?x=1&c=' + CODE, 'https://192.168.1.8:8767/pair?c=' + CODE + '#x', 'https://user@192.168.1.8:8767/pair?c=' + CODE, 'https://192.168.1.8:8767@evil.example/pair?c=' + CODE,
    ' https://192.168.1.8:8767/pair?c=' + CODE, 'https://192.168.1.8:8767/pair?c=' + CODE + '\n', 'https://192.168.1.8:8767/pair?c=' + CODE + '&n=%00', 'https://192.168.1.8:8767/pair?c=' + CODE + '&n=' + 'a'.repeat(61), 'https://192.168.1.8:8767/pair?c=' + CODE + '&n=%E0%A4%A',
    'javascript:alert(1)', 'WIFI:T:WPA;S:Home;P:secret;;', 'upi://pay?pa=a@b&am=100', 'tel:+911234567890', 'https://[::1]:8767/pair?c=' + CODE, 'https://192.168.1.8.evil.example:8767/pair?c=' + CODE, 'a'.repeat(500)];
  for (const t of bad) ok(!L.parseVeloraLink(t).ok, 'refused: ' + JSON.stringify(t.slice(0, 70)));
  ok(!L.parseVeloraLink(null).ok && !L.parseVeloraLink(undefined).ok && !L.parseVeloraLink(5).ok, 'not text: refused');
  // the whole path: a camera frame -> text -> verdict
  const S = await import(href('core/scanner.js'));
  ok(S.verdictFor(got(picture(LINK, { scale: 5 }))).velora === true && S.verdictFor(got(picture(LINK, { scale: 5 }))).link.host === '192.168.1.8', 'a picture of the laptop\'s code is a Velora code, for 192.168.1.8');
  const web = S.verdictFor(got(picture('https://example.com/pair?c=' + CODE, { scale: 5 })));
  ok(web.velora === false && web.say === 'This is not a Velora code.', 'a picture of a website code: "This is not a Velora code."');
  ok(S.verdictFor(got(picture('WIFI:T:WPA;S:Cafe;P:pass;;', { scale: 5 }))).velora === false && S.verdictFor(got(picture('pay me', { scale: 5 }))).velora === false, 'a Wi-Fi code and a text code: not Velora codes either');
  ok(S.LIFE_MS === 60000, 'the camera is never on longer than 60 seconds');
  // the phone's places and the polite tries
  const P = await import(href('core/places.js')), C = await import(href('views/connect.js'));
  ok(P.validPlace({ door: 'home', url: 'https://192.168.1.8:8767/' }) && P.validPlace({ door: 'hotspot', url: 'https://10.1.2.3:8766/' }), 'a place is a private address and a port');
  for (const p of [{ door: 'home', url: 'https://8.8.8.8:8767/' }, { door: 'home', url: 'http://192.168.1.8:8767/' }, { door: 'home', url: 'https://192.168.1.8:8767/x' }, { door: 'home', url: 'javascript:alert(1)' }, { door: 'cable', url: 'https://192.168.1.8:8767/' }, { door: 'home', url: 'https://192.168.1.8:80/' }, null, {}])
    ok(!P.validPlace(p), 'not a place: ' + JSON.stringify(p));
  store['velora.places'] = JSON.stringify([{ door: 'home', url: 'https://192.168.1.8:8767/' }, { door: 'home', url: 'javascript:alert(1)' }, { door: 'hotspot', url: 'https://10.9.8.7:8766/' }]);
  ok(P.saved().length === 2 && P.saved()[0].label === 'Home Wi-Fi' && P.saved()[1].label === 'Phone hotspot', 'the saved list keeps only valid places, with plain labels');
  store['velora.places'] = '{broken'; ok(P.saved().length === 0, 'a damaged list is an empty list');
  ok(C.nextDelay(0) === 5 && C.nextDelay(1) === 15 && C.nextDelay(2) === 60 && C.nextDelay(40) === 60 && C.nextDelay(-3) === 5, 'the phone tries again after 5 s, then 15 s, then every 60 s');
}

// ================= 7.0.0: Terra, the photo globe (lib/terramath.js) =================
{
  const href = p => pathToFileURL(process.cwd() + '/app/js/' + p).href;
  const T = await import(href('lib/terramath.js'));
  const sum = a => a.reduce((x, y) => x + y, 0);
  ok(T.SIZES.compact.max === 200 && T.SIZES.grand.max === 120 && T.SIZE_IDS[0] === 'grand', 'two globes: Compact holds up to 200, Grand up to 120 (Grand is the default)');
  ok(JSON.stringify(T.share([5, 3, 9], 200)) === '[5,3,9]', 'fewer photos than the limit: every photo is taken (the globe adapts)');
  for (const cap of [200, 120]) for (const counts of [[1000], [500, 500], [300, 40, 8, 1000], Array(30).fill(6), Array(300).fill(2), [0, 5, 0, 900]]) {
    const t = T.share(counts, cap), total = sum(counts);
    ok(sum(t) === Math.min(cap, total), 'the shares add up to ' + Math.min(cap, total) + ' (cap ' + cap + ')');
    ok(t.every((x, i) => x <= counts[i] && x >= 0), 'nobody gives more photos than she has');
  }
  { const t = T.share([300, 40, 8, 1000], 120); const rest = [t[0], t[1], t[3]]; ok(t[2] === 8 && sum(t) === 120 && Math.max(...rest) - Math.min(...rest) <= 1, 'a person with few photos keeps all of them and the rest is shared out evenly: ' + t); }
  { const pts = T.fibonacci(200); ok(pts.length === 200 && pts.every(p => Math.abs(Math.hypot(p.x, p.y, p.z) - 1) < 1e-9), 'the points lie on the ball'); }
  { const c = { x: 0.3, y: 0.5, z: Math.sqrt(1 - .09 - .25) }, a = T.axes(c);
    ok(Math.abs(T.vdot(a.e, a.n)) < 1e-9 && Math.abs(T.vdot(a.e, c)) < 1e-9 && Math.abs(T.vdot(a.n, c)) < 1e-9 && Math.abs(Math.hypot(a.e.x, a.e.y, a.e.z) - 1) < 1e-9, 'a tile\'s right and up are at right angles to each other and to its centre');
    for (const q of [{ x: 0, y: 1, z: 0 }, { x: 0, y: -1, z: 0 }]) { const b = T.axes(q); ok(isFinite(b.e.x) && isFinite(b.n.z), 'a tile at a pole has axes too'); } }
  // photos keep their own shape; a very long photo is made smaller as a whole, never squeezed
  for (const n of [24, 120, 200]) for (const a of [.4, .75, 1, 1.5, 3, 8]) { const s = T.tileSize(n, a); ok(Math.abs(s.w / s.h - a) < 1e-9 || Math.max(s.w, s.h) <= Math.sqrt(4 * Math.PI / Math.max(T.MIN_FULL, n)) * 1.5 + 1e-9, 'tile shape ' + a + ' with ' + n + ' photos'); ok(Math.abs(s.w / s.h - a) < 1e-9, 'the tile keeps the photo\'s own shape (' + a + ')'); }
  // patches: each person owns exactly her number of points, nobody shares a point
  { const pts = T.fibonacci(120), g = T.assign(pts, T.fibonacci(4), [50, 40, 20, 10]), all = g.flat();
    ok(g.map(x => x.length).join() === '50,40,20,10' && new Set(all).size === 120, 'every person gets her own patch, no photo spot is used twice'); }
  // the turning: a direction brought to the front really lands at the front, and turning back undoes it
  for (const c of [{ x: 1, y: 0, z: 0 }, { x: 0, y: 1, z: 0 }, { x: -.6, y: -.3, z: -Math.sqrt(1 - .36 - .09) }, { x: .2, y: .1, z: -Math.sqrt(1 - .04 - .01) }]) {
    const r = T.rotateTo(c), R = T.rotation(r.rx, r.ry), f = T.turn(R, c), back = T.turnBack(R, f);
    ok(Math.abs(f.x) < 1e-9 && Math.abs(f.y) < 1e-9 && Math.abs(f.z - 1) < 1e-9, 'rotateTo brings the direction to the front');
    ok(Math.abs(back.x - c.x) < 1e-9 && Math.abs(back.y - c.y) < 1e-9 && Math.abs(back.z - c.z) < 1e-9, 'turning back undoes the turn');
  }
  ok(Math.abs(T.near(.1, Math.PI * 2 - .1) - (-.1)) < 1e-9, 'a turn takes the short way round');
  // a whole globe: people with many and few photos; each tile is found again from its own centre; the middle of the picture hits the ball
  { const mk = (n, a) => Array.from({ length: n }, (_, i) => ({ key: 'k' + i + '_' + a, w: 400 + i, h: 300 }));
    const people = [{ name: 'A', photos: mk(500, 'A') }, { name: 'B', photos: mk(30, 'B') }, { name: 'C', photos: mk(7, 'C') }, { name: 'D', photos: [] }];
    for (const cap of [200, 120]) {
      const g = T.build(people, cap);
      ok(g.tiles.length === cap, 'the globe carries ' + cap + ' photos');
      ok(g.patches.length === 3 && g.patches.every(p => p.n > 0), 'a person with no photos has no patch');
      ok(g.tiles.filter(t => t.who === 2).length === 7 && g.tiles.filter(t => t.who === 1).length === 30, 'the small people keep all their photos');
      ok(new Set(g.tiles.map(t => t.photo.key)).size === g.tiles.length, 'no photo appears twice');
      let found = 0; g.tiles.forEach((t, i) => { if (T.hitTile(g.tiles, t.c) === i) found++; });
      ok(found === g.tiles.length, 'pointing at the middle of any tile finds that tile (' + found + ' of ' + g.tiles.length + ')');
    }
    const lone = T.build([{ name: 'Only', photos: mk(1000, 'Z') }], 200);
    ok(lone.tiles.length === 200 && lone.patches.length === 1, 'one person with 1,000 photos: 200 random ones on the globe');
    ok(T.build([], 200).tiles.length === 0 && T.build([{ name: 'x', photos: [] }], 200).tiles.length === 0, 'no photos: an empty globe, no crash');
    const one = T.build([{ name: 'x', photos: mk(1, 'q') }], 200);
    ok(one.tiles.length === 1 && isFinite(one.tiles[0].w), 'a single photo still makes a globe');
  }
  // the globe's looks: theme colour (default), ocean, earth, night, sunset - plain colours, land only on Earth
  ok(T.LOOK_IDS.join() === 'theme,ocean,earth,night,sunset' && T.LOOK_IDS.every(id => T.LOOKS[id] && T.LOOKS[id].id === id && T.LOOKS[id].label), 'five looks, Theme colour first (the default)');
  ok(T.LOOK_IDS.every(id => ['w1', 'w2', 'rim', 'line'].every(k => T.LOOKS[id][k].length === 3 && T.LOOKS[id][k].every(v => v >= 0 && v <= 1)) && T.LOOKS[id].lineAmt >= 0 && T.LOOKS[id].lineAmt <= .3), 'every look has valid colours');
  ok(T.LOOK_IDS.filter(id => T.LOOKS[id].land).join() === 'earth' && T.LOOKS.earth.l1.length === 3 && T.LOOKS.theme.acc === true && !T.LOOKS.ocean.acc, 'only Earth draws land; only Theme colour follows the accent');
  { const P = await import(href('core/prefs.js')); ok(P.check('terra_look', 'ocean') === 'ocean' && P.check('terra_look', 'lava') !== 'lava' && P.check('terra_size', 'huge') !== 'huge', 'a wrong look or size is not accepted'); }
  { const hit = T.rayHit(400, 300, 800, 600, 3.2 * 250); ok(hit && Math.abs(hit.z - 1) < 1e-9 && Math.abs(hit.x) < 1e-9, 'the middle of the picture meets the front of the ball'); ok(T.rayHit(5, 5, 800, 600, 3.2 * 250) === null, 'a corner of the picture misses the ball'); }
}

// ================= 7.0.0: People info - pasting from Excel, dates, types, guessing (lib/peoplemath.js) =================
{
  const href = p => pathToFileURL(process.cwd() + '/app/js/' + p).href;
  const M = await import(href('lib/peoplemath.js'));
  ok(M.TYPES.map(t => t[0]).join() === 'text,longtext,date,number,choice,tags,yesno,rating,link,colour', 'ten types');
  // what Excel puts on the clipboard
  { const g = M.parseTSV('Name\tBirthday\r\nAnn\t2001-02-03\r\n"Bo ""B"" Lee"\t"line1\nline2"\r\n\r\n');
    ok(g.length === 3 && g[2][0] === 'Bo "B" Lee' && g[2][1] === 'line1\nline2' && g[0].join('|') === 'Name|Birthday', 'a pasted block: quotes, doubled quotes and new lines inside a cell');
    ok(M.parseTSV('').length === 0 && M.parseTSV('\n\n').length === 0 && M.parseTSV('a\tb').length === 1, 'an empty paste is nothing'); }
  // dates in many writings
  for (const [raw, df, iso] of [['2001-02-03', true, '2001-02-03'], ['2001/2/3', true, '2001-02-03'], ['3/2/2001', true, '2001-02-03'], ['3/2/2001', false, '2001-03-02'], ['25/12/1999', false, '1999-12-25'], ['12/25/1999', true, '1999-12-25'],
    ['3 Feb 2001', true, '2001-02-03'], ['Feb 3, 2001', true, '2001-02-03'], ['February 2001', true, '2001-02'], ['2001', true, '2001'], ['2001-02', true, '2001-02'], ['3rd March 2020', true, '2020-03-03'], ['25 Dec', true, '12-25'], ['12/25', true, '12-25'], ['29 Feb', true, '02-29'], ['29.2.2000', true, '2000-02-29']])
    ok((M.parseDate(raw, df) || {}).iso === iso, 'date "' + raw + '" -> ' + iso + ' (got ' + JSON.stringify(M.parseDate(raw, df)) + ')');
  for (const bad of ['', 'soon', '31/2/2001', '2001-13-01', '99', '32 Jan 2001', '1/1/10000', 'Foo 3, 2001']) ok(M.parseDate(bad) === null, 'not a date: "' + bad + '"');
  ok(M.parseDate('3/4/2001').ambiguous === true && M.parseDate('25/4/2001').ambiguous === false && M.parseDate('3/3/2001').ambiguous === false, 'a date that could be read two ways is flagged');
  // every type
  const N = M.normalise;
  ok(N('number', '1,234.5') === '1234.5' && N('number', '1.234,5') === '1234.5' && N('number', '₹ 1,20,000') === '120000' && N('number', '12%') === '12' && N('number', '170,5') === '170.5' && N('number', 'tall') === null && N('number', '') === '', 'numbers: thousands, decimal commas, currency');
  ok(N('yesno', 'Yes') === '1' && N('yesno', 'no') === '0' && N('yesno', '✓') === '1' && N('yesno', 'maybe') === null, 'yes / no words');
  ok(N('rating', '4') === '4' && N('rating', '★★★') === '3' && N('rating', '5/5') === '5' && N('rating', '6') === null && N('rating', '0') === null, 'ratings');
  ok(N('colour', 'ff0000') === '#ff0000' && N('colour', '#0f0') === '#00ff00' && N('colour', 'Blue') === '#1e88e5' && N('colour', 'nope') === null, 'colours');
  ok(N('link', 'www.example.org/a') === 'https://www.example.org/a' && N('link', 'javascript:alert(1)') === null && N('link', 'a b') === null, 'links');
  ok(N('tags', 'Singer, dancer; Leader / singer') === 'Singer|dancer|Leader' && N('tags', 'a') === 'a', 'tags: split, no repeats');
  ok(N('text', 'a\tb\nc') === 'a b c' && N('text', 'x'.repeat(201)) === null && N('longtext', 'a\r\nb') === 'a\nb' && N('longtext', 'x'.repeat(2001)) === null, 'text and long text');
  ok(N('choice', '  IVE ') === 'IVE' && N('choice', 'x'.repeat(61)) === null && N('date', '3 Feb 2001') === '2001-02-03', 'choice and date');
  // guessing the type of a pasted column
  const G = (h, v) => M.guessType(h, v).type;
  ok(G('Birthday', ['2001-02-03', '1999-12-25', '2003-07-01']) === 'date', 'guess: dates');
  ok(G('Debut', ['2021', '2022', '2023']) === 'date' && G('Count', ['2021', '2022', '2023']) === 'number', 'guess: years are dates only when the heading says so');
  ok(G('', ['170', '165.5', '172']) === 'number' && G('Active', ['Yes', 'No', 'Yes']) === 'yesno', 'guess: numbers, yes / no');
  ok(G('Group', ['IVE', 'aespa', 'IVE', 'aespa', 'NewJeans', 'IVE']) === 'choice' && M.guessType('Group', ['IVE', 'aespa', 'IVE', 'aespa', 'NewJeans', 'IVE']).options.length === 3, 'guess: a few repeated words are a choice, with its options');
  ok(G('Roles', ['Singer, Dancer', 'Dancer', 'Singer, Leader', 'Leader, Dancer']) === 'tags', 'guess: words joined by commas that repeat are tags');
  ok(G('Page', ['https://a.example/x', 'https://b.example/y']) === 'link' && G('Colour', ['#ff0000', '#00ff00']) === 'colour' && G('x', ['★★★', '★★★★★']) === 'rating', 'guess: links, colours, stars');
  ok(G('Notes', ['a long note '.repeat(12), 'short']) === 'longtext' && G('Born place', ['Seoul', 'Busan', 'Daegu', 'Tokyo']) === 'text' && G('Whatever', []) === 'text', 'guess: long notes, unique words stay text, an empty column is text');
  ok(M.guessType('DOB', ['3/25/2001', '4/2/1999']).dayFirst === false && M.guessType('DOB', ['3/4/2001', '4/5/1999']).ambiguous === true, 'guess: a date that is only possible month-first sets the order; otherwise it says it was a guess');
  // a whole sheet from Excel
  { const table = { columns: [{ id: 'birthday', name: 'Birthday', type: 'date' }, { id: 'c1', name: 'Born place', type: 'text' }], rows: {} };
    const people = ['Ann Lee', 'Bo Kim', 'Cé Park', 'Unsorted'];
    const grid = M.parseTSV('Name\tBirthday\tGroup\tActive\tBorn place\nann lee\t3/2/2001\tIVE\tYes\tSeoul\nBO KIM\t14/7/1999\taespa\tNo\tBusan\nCe Park\t2000-01-30\tIVE\tYes\t\nZed Nobody\t1/1/2000\tX\tYes\tY\nDan\t\t\t\t');
    const pl = M.planSheet(grid, table, people);
    ok(pl.header === true && pl.nameCol === 0 && pl.matched === 3 && pl.unmatched.join() === 'Zed Nobody,Dan', 'sheet: header found, names matched whatever the case or accents; the others listed: ' + pl.unmatched);
    ok(pl.columns.length === 4 && pl.columns[0].existing === 'birthday' && pl.columns[1].existing === null && pl.columns[1].type === 'text' && pl.columns[2].type === 'yesno' && pl.columns[3].existing === 'c1', 'sheet: known headings join the existing columns, new ones get a guessed type: ' + pl.columns.map(c => c.header + ':' + c.type + ':' + c.existing));
    const dates = pl.cells.filter(c => c.col === 'birthday').map(c => c.who + '=' + c.value).join();
    ok(dates === 'Ann Lee=2001-02-03,Bo Kim=1999-07-14,Cé Park=2000-01-30', 'sheet: dates are read day first, 14/7 settles it: ' + dates);
    ok(pl.cells.filter(c => c.col === 'new:2').map(c => c.value).join() === '1,0,1' && pl.rejected === 0, 'sheet: yes / no cells');
    const noHead = M.planSheet(M.parseTSV('Ann Lee\tSeoul\nBo Kim\tBusan'), table, people);
    ok(noHead.header === false && noHead.matched === 2 && noHead.columns.length === 1, 'sheet: no heading row is fine too');
    ok(M.planSheet(M.parseTSV('x\ty\nq\tw'), table, people).error, 'sheet: nothing matches -> a plain message, nothing is planned');
    ok(M.planSheet([], table, people).error, 'sheet: an empty paste is a message too');
    // a block pasted into the grid
    const blk = M.planBlock(M.parseTSV('Seoul\tabc\nBusan\t170'), ['Ann Lee', 'Bo Kim'], [{ id: 'c1', type: 'text' }, { id: 'n', type: 'number' }]);
    ok(blk.cells.length === 3 && blk.rejected === 1 && blk.ignored === 0, 'block: what fits is set, what does not is counted: ' + JSON.stringify([blk.cells.length, blk.rejected]));
    const over = M.planBlock(M.parseTSV('a\tb\tc\n1\t2\t3\n4\t5\t6'), ['Ann Lee'], [{ id: 'c1', type: 'text' }]);
    ok(over.cells.length === 1 && over.ignored === 8, 'block: cells beyond the table are ignored, not guessed');
    ok(M.showDash('2001-02-03') === '03-02-2001' && M.showDash('2001-02') === '02-2001' && M.showDash('02-03') === '03-02' && M.showDash('2001') === '2001' && M.showDash('') === '' && M.showDash(null) === '', 'dates are shown dd-mm-yyyy (a month: mm-yyyy; a birthday without a year: dd-mm)');
    ok(M.normalise('date', '04-05-2001', { dayFirst: true }) === '2001-05-04' && M.normalise('date', M.showDash('1999-07-14'), { dayFirst: true }) === '1999-07-14', 'dd-mm-yyyy is read day first, and what is shown reads back as what was stored');
    ok(M.toTSV({ columns: [{ id: 'd', name: 'Birthday', type: 'date' }], rows: { 'Ann Lee': { d: '2001-02-03' } } }, ['Ann Lee']) === 'Name\tBirthday\nAnn Lee\t03-02-2001', 'Copy as text writes dates dd-mm-yyyy');
    ok(M.toTSV({ columns: [{ id: 'a', name: 'G', type: 'tags' }, { id: 'b', name: 'On', type: 'yesno' }], rows: { 'Ann Lee': { a: 'x|y', b: '1' } } }, ['Ann Lee', 'Bo Kim']) === 'Name\tG\tOn\nAnn Lee\tx, y\tYes\nBo Kim\t\t', 'copy as text: tags and yes / no read naturally'); }
  // Excel would run a cell that starts with = + @ as a formula: Copy as text keeps such a cell plain text, and pasting it back removes the guard
  { const tb = { columns: [{ id: 'a', name: 'Note', type: 'text' }], rows: { 'Ann Lee': { a: '=1+1' }, 'Bo Kim': { a: '-cmd' }, 'Cé Park': { a: '-5' } } };
    const out = M.toTSV(tb, ['Ann Lee', 'Bo Kim', 'Cé Park']).split('\n');
    ok(out[1] === "Ann Lee\t'=1+1" && out[2] === "Bo Kim\t'-cmd" && out[3] === 'Cé Park\t-5', 'copy as text: a formula-looking cell gets a leading quote, a plain number does not: ' + out.slice(1).join(' | '));
    ok(M.normalise('text', "'=1+1") === '=1+1' && M.normalise('text', "'hello") === "'hello", 'pasting it back removes only that guard quote'); }
  // an older Velora's saved choices (no Terra, no People info keys) are accepted, and what it does not know is kept
  { const P = await import(href('core/prefs.js')); const old = P.validate({ theme: 'dark', accent: 'jade', orbit: 'on', view_wall: 'off', future_key: 'x', canvas_layout: 'time' });
    ok(old.theme === 'dark' && old.accent === 'jade' && old.orbit === 'on' && old.view_wall === 'off' && old.future_key === 'x' && old.canvas_layout === 'time' && old.terra_size === undefined, 'saved choices from 6.8.5 load as they were; the new Terra choices simply are not there yet'); }
  ok(M.nameKey('  Cé  Park!') === 'ce park' && M.nameKey('아이브 IVE') === M.nameKey('  아이브   ive ') && M.nameKey('아이브') !== M.nameKey('IVE'), 'names compare without case, accents or marks (Hangul stays)');
}

// ================= 7.6.3: Atelier <-> source photo (atelier/queue.js's savedFrom) =================
{
  const href = p => pathToFileURL(process.cwd() + '/app/js/' + p).href;
  const Q = await import(href('atelier/queue.js'));
  ok(Q.savedFrom('abc123') === null, 'nothing painted yet: no link');
  Q.ready.push({ who: 'Ann', key: 'abc123', style: 'oil', blob: null, still: '', saved: '', sent: '', pick: false, from: '' });
  ok(Q.savedFrom('abc123') === null, 'made but not yet saved: still no link (nothing to open)');
  Q.ready[0].saved = 'Ann - oil.mp4';
  ok(Q.savedFrom('abc123') === Q.ready[0], 'saved: the photo now finds its painting');
  ok(Q.savedFrom('other-key') === null, 'a different photo finds nothing');
}

// ================= 7.6.3: the light-angle choice (atelier/choices.js) =================
{
  const href = p => pathToFileURL(process.cwd() + '/app/js/' + p).href;
  const C = await import(href('atelier/choices.js'));
  ok(C.lightAngle() === C.DEFAULT_LIGHT, 'nothing chosen yet: the default angle (315, matching how it always looked before this was a choice)');
  C.setLightAngle(90);
  ok(C.lightAngle() === 90, 'a chosen angle is remembered');
  C.setLightAngle(400);
  ok(C.lightAngle() === 40, 'an angle wraps around the full circle (400 -> 40), never saved out of range');
  C.setLightAngle(-10);
  ok(C.lightAngle() === 350, 'a negative angle wraps the other way (-10 -> 350)');
  // 7.6.3: Save a picture's own shape and quality
  ok(C.picAspect() === 'normal' && C.picQuality() === 'normal', 'nothing chosen yet: a normal picture, the photo\'s own shape');
  C.setPicAspect('vertical'); C.setPicQuality('4k');
  ok(C.picAspect() === 'vertical' && C.picQuality() === '4k', 'a chosen shape and quality are both remembered');
  C.setPicAspect('made-up'); C.setPicQuality('made-up');
  ok(C.picAspect() === 'normal' && C.picQuality() === 'normal', 'an unrecognised stored value falls back to normal, never a crash');
  // 7.6.3: Paper stock
  ok(C.paper() === 'natural' && C.paperOf('natural') === null, 'nothing chosen yet: Natural, which means "let the style decide" (null)');
  ok(Array.isArray(C.paperOf('toned')) && C.paperOf('toned').length === 3, 'a real paper choice is an RGB tone');
  C.setPaper('toned');
  ok(C.paper() === 'toned', 'a chosen paper is remembered');
  C.setPaper('made-up');
  ok(C.paper() === 'natural', 'an unrecognised stored value falls back to Natural, never a crash');
  ok(C.paperOf('made-up') === null, 'an unknown paper id is treated the same as Natural, not a crash');
}

// ================= 7.6.3: the phone's prepare() listing (core/beam.js) - thumbnail step skipped for non-image files =================
{
  const href = p => pathToFileURL(process.cwd() + '/app/js/' + p).href;
  const B = await import(href('core/beam.js'));
  const note = { size: 40, lastModified: 0, name: 'Quick note.txt', veloraNote: true, type: 'text/plain' };
  const pdf = { size: 500, lastModified: 123000, name: 'a b.pdf', type: 'application/pdf' };
  const untyped = { size: 9, lastModified: 0, name: 'x' };                        // no .type at all: must not throw
  const out = await B.listing([note, pdf, untyped]);
  const lines = out.split('\n').filter(Boolean);
  ok(lines.length === 3, 'one line per file, blank trailing line dropped');
  ok(lines[0] === '40\t0\tQuick%20note.txt\tnote', 'a note keeps its own exact format (no thumbnail step runs for it)');
  ok(lines[1] === '500\t123000\ta%20b.pdf', 'a non-image file has no extra fields - the listing is unchanged for it');
  ok(lines[2] === '9\t0\tx', 'a file with no .type at all is treated as "not a photo", not a crash');
  ok(B.pickIdOf('no-such-batch') === 0, 'an unknown batch has no picker id (0), never a crash');
}

// ================= 7.6.3: Contact sheet layout (gallery/contactsheet.js) =================
{
  const href = p => pathToFileURL(process.cwd() + '/app/js/' + p).href;
  const CS = await import(href('gallery/contactsheet.js'));
  const a = CS.layout(12, 6);
  ok(a.rows === 2, '12 photos at 6 per row: 2 rows');
  const b = CS.layout(13, 6);
  ok(b.rows === 3, '13 photos at 6 per row: a part row still counts as a row (3)');
  const c6 = CS.layout(24, 6), c8 = CS.layout(24, 8);
  ok(c8.w > c6.w, 'more columns: a wider sheet for the same photo count');
  ok(c8.rows < c6.rows, 'more columns: fewer rows for the same photo count');
  ok(CS.layout(0, 6).rows === 0, 'nothing to lay out: no rows');
}

// ================= 7.6.3: Charcoal & white chalk (atelier/colour.js, styles.js, draw.js) =================
{
  const href = p => pathToFileURL(process.cwd() + '/app/js/' + p).href;
  const Col = await import(href('atelier/colour.js'));
  const agent = Col.colourAgent('charcoal', null);
  const dark = agent.paint([.1, .15, .6]), light = agent.paint([.9, .25, .2]);
  const grey = c => Math.abs(c[0] - c[1]) < .01 && Math.abs(c[1] - c[2]) < .01;
  ok(grey(dark) && grey(light), 'charcoal drops every trace of hue - r, g and b always come out equal');
  ok(dark[0] < light[0], 'a dark part of the photo still comes out darker than a light part (the form still reads)');
  ok(dark[0] < .35, 'a dark part is pushed well toward black, not just dimmed');
  const St = await import(href('atelier/styles.js'));
  const charcoal = St.styleOf('charcoal');
  ok(charcoal.id === 'charcoal' && Array.isArray(charcoal.wash), 'a real paint style (pencil-only styles have no wash/detail/finish)');
  ok(Array.isArray(charcoal.look.paper) && charcoal.look.paper.length === 3, 'its own toned paper, not the usual cream');
  for (const s of St.STYLES) if (s.id !== 'charcoal') ok(!s.look || !s.look.paper, 'every other style is left on the one cream paper it always had: ' + s.id);
  const Draw = await import(href('atelier/draw.js'));
  ok(typeof Draw.studio === 'function', 'draw.js still loads with the new u_paper uniform wired in');
}

// ================= 7.6.3: Sumi-e ink wash (atelier/colour.js, styles.js) =================
{
  const href = p => pathToFileURL(process.cwd() + '/app/js/' + p).href;
  const Col = await import(href('atelier/colour.js'));
  const agent = Col.colourAgent('sumi', null);
  const dark = agent.paint([.1, .15, .6]), light = agent.paint([.9, .25, .2]);
  const grey = c => Math.abs(c[0] - c[1]) < .01 && Math.abs(c[1] - c[2]) < .01;
  ok(grey(dark) && grey(light), 'sumi-e ink has no hue either - r, g and b always come out equal');
  ok(light[0] < .75, 'ink never paints as light as the bare paper itself - even the lightest wash still darkens it');
  ok(dark[0] < light[0], 'a dark part of the photo is still a deeper wash than a light part');
  const St = await import(href('atelier/styles.js'));
  const sumi = St.styleOf('sumi');
  ok(sumi.id === 'sumi' && Array.isArray(sumi.wash) && sumi.wash.length === 1, 'far fewer brush passes than the other styles - that sparseness is the point');
  ok(!sumi.look.paper, 'no toned paper of its own - ink only darkens the ordinary paper, charcoal is the one that needed a new tone');
}

// ================= 7.6.3: Linocut/Woodblock (atelier/colour.js, styles.js, draw.js) =================
{
  const href = p => pathToFileURL(process.cwd() + '/app/js/' + p).href;
  const Col = await import(href('atelier/colour.js'));
  const agent = Col.colourAgent('lino', null);
  const dark = agent.paint([.1, .15, .3]), light = agent.paint([.9, .9, .85]);
  const [Ld] = Col.toLab(dark), [Ll] = Col.toLab(light);
  ok(Ld < .15, 'a dark part of the photo becomes near-black ink: ' + Ld.toFixed(2));
  ok(Ll > .8, 'a light part becomes near the paper\u2019s own tone, almost disappearing there: ' + Ll.toFixed(2));
  ok(Ll - Ld > .6, 'nothing in between - a wide jump, never a gradient: ' + (Ll - Ld).toFixed(2));
  const grey = c => Math.abs(c[0] - c[1]) < .01 && Math.abs(c[1] - c[2]) < .01;
  ok(grey(agent.paint([.2, .6, .3])), 'no hue either - flat black ink or bare paper, never a tint');
  const St = await import(href('atelier/styles.js'));
  const lino = St.styleOf('lino');
  ok(lino.id === 'lino' && lino.look.flat === true, 'look.flat tells draw.js to use the flat-ink shader, not the usual brush');
  for (const s of St.STYLES) if (s.id !== 'lino') ok(!s.look || !s.look.flat, 'no other style is drawn with flat ink: ' + s.id);
  const Draw = await import(href('atelier/draw.js'));
  ok(typeof Draw.studio === 'function', 'draw.js still loads with the new flat-ink shader and program wired in');
}

// ================= 7.6.3: Style Comparison Preview Strip - quickPaint (atelier/plan.js) =================
{
  const PL = await import(pathToFileURL(process.cwd() + '/app/js/atelier/plan.js').href);
  ok(PL.STRIDE === 12, 'one stroke segment is 12 numbers (the format quickPaint reads)');
  // a fake mock 2D context: records what was asked of it, draws nothing for real
  function mockCtx() {
    const calls = [];
    return {
      calls, save() { }, restore() { }, beginPath() { }, moveTo(x, y) { calls.push(['to', x, y]); }, lineTo(x, y) { calls.push(['to', x, y]); },
      stroke() { calls.push(['stroke', this.strokeStyle, this.lineWidth]); }
    };
  }
  const paintStage = { kind: 'paint', data: Float32Array.from([0, 0, 10, 0, 2, 2, 1, 3, 0.8, 0.2, 0.1, 0.9]) };     // one real-colour stroke
  const pencilStage = { kind: 'pencil', data: Float32Array.from([0, 0, 5, 5, 1, 1, 1, 3, 1, 0, 0, 0.5]) };          // r=1 here is a SOFTNESS flag, not colour
  const nothingStage = { kind: 'paint', data: Float32Array.from([0, 0, 1, 1, 1, 1, 1, 3, 1, 1, 1, 0]) };            // alpha 0: never drawn
  const cx = mockCtx();
  PL.quickPaint(cx, { stages: [paintStage] });
  const strokes1 = cx.calls.filter(c => c[0] === 'stroke');
  ok(strokes1.length === 1 && strokes1[0][1] === 'rgba(204,51,26,0.9)', 'a paint-kind stroke uses its own r/g/b - never forced to grey');
  const cy = mockCtx();
  PL.quickPaint(cy, { stages: [pencilStage] });
  const strokes2 = cy.calls.filter(c => c[0] === 'stroke');
  ok(strokes2.length === 1 && strokes2[0][1] === 'rgba(35,32,30,0.5)', 'a pencil-kind stroke is always plain graphite grey - its red channel is a softness flag, not a colour (see pad().stroke callers in plan.js)');
  const cz = mockCtx();
  PL.quickPaint(cz, { stages: [nothingStage] });
  ok(cz.calls.filter(c => c[0] === 'stroke').length === 0, 'a stroke with no real opacity is skipped, never drawn');
  const cs = mockCtx();
  PL.quickPaint(cs, { stages: [paintStage] }, 2);
  ok(cs.calls.some(c => c[0] === 'to' && c[1] === 20), 'the scale argument scales every coordinate (for a shrunk preview canvas)');
}

// the owner's own add-ons have their own tests (tests/local, never published): run when they are here
{ const extra = await import('../local/map-tools.mjs').catch(e => { if (e.code !== 'ERR_MODULE_NOT_FOUND') throw e; return null; }); if (extra) await extra.mapToolTests(ok); }

console.log(pass + ' passed, ' + fail + ' failed');
process.exit(fail ? 1 : 0);
