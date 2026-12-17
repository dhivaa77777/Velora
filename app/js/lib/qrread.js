/* Velora - js/lib/qrread.js (6.8.12): reads a QR code out of a picture, with no outside library (the same ISO/IEC 18004 as lib/qr.js, which makes them).
   Why it exists: the phone's "Scan a Velora code" box (core/scanner.js) must work where the browser has no built-in reader. It reads versions 1-10
   (every Velora pairing link fits: up to 213 characters), every error-correction level, any turn, tilt and moderate blur, and repairs damaged modules
   with Reed-Solomon. A bigger code is reported as "big" (it can never be a Velora link). Pure: pictures in, text out; nothing is stored or sent.
   decodeImage({ data: RGBA bytes, width, height }) -> { text, version, level } | { big: true } | null */

// ---------------------------------------------------------------- Reed-Solomon over GF(256), polynomial 0x11D
const EXP = new Uint8Array(512), LOG = new Uint8Array(256);
{ let x = 1; for (let i = 0; i < 255; i++) { EXP[i] = x; LOG[x] = i; x <<= 1; if (x & 256) x ^= 0x11D; } for (let i = 255; i < 512; i++) EXP[i] = EXP[i - 255]; }
const mul = (a, b) => (a && b ? EXP[LOG[a] + LOG[b]] : 0);
const div = (a, b) => (a ? EXP[(LOG[a] + 255 - LOG[b]) % 255] : 0);

/** Repairs a block (data then check bytes, in place). True when it is correct afterwards. Up to ec/2 wrong bytes are repaired. */
export function rsDecode(block, ec) {
  const n = block.length;
  const syn = () => { const S = []; let any = false; for (let j = 0; j < ec; j++) { let s = 0; for (let i = 0; i < n; i++) s = mul(s, EXP[j]) ^ block[i]; S.push(s); if (s) any = true; } return { S, any }; };
  const { S, any } = syn();
  if (!any) return true;
  // Berlekamp-Massey: the error locator L (lowest degree first)
  let L = [1], B = [1], l = 0, m = 1, b = 1;
  for (let i = 0; i < ec; i++) {
    let d = S[i];
    for (let j = 1; j <= l; j++) d ^= mul(L[j] || 0, S[i - j]);
    if (d === 0) { m++; continue; }
    const T = L.slice(), coef = div(d, b);
    while (L.length < B.length + m) L.push(0);
    for (let j = 0; j < B.length; j++) L[j + m] ^= mul(coef, B[j]);
    if (2 * l <= i) { l = i + 1 - l; B = T; b = d; m = 1; } else m++;
  }
  if (l === 0 || l * 2 > ec) return false;
  // Chien search: byte k (from the start) has locator X = a^(n-1-k); it is wrong when L(1/X) = 0
  const places = [];
  for (let k = 0; k < n; k++) {
    const e = (n - 1 - k) % 255, inv = (255 - e) % 255;
    let v = 0;
    for (let j = 0; j <= l; j++) if (L[j]) v ^= mul(L[j], EXP[(inv * j) % 255]);
    if (v === 0) places.push(k);
  }
  if (places.length !== l) return false;
  // Forney: the size of each error. Omega = S(x) * L(x) mod x^ec
  const omega = [];
  for (let i = 0; i < ec; i++) { let v = 0; for (let j = 0; j <= i && j < L.length; j++) v ^= mul(S[i - j], L[j] || 0); omega.push(v); }
  for (const k of places) {
    const e = (n - 1 - k) % 255, inv = (255 - e) % 255;
    let num = 0, den = 0;
    for (let j = 0; j < ec; j++) if (omega[j]) num ^= mul(omega[j], EXP[(inv * j) % 255]);
    for (let j = 1; j <= l; j += 2) if (L[j]) den ^= mul(L[j], EXP[(inv * (j - 1)) % 255]);
    if (den === 0) return false;
    block[k] ^= mul(EXP[e], div(num, den));
  }
  return !syn().any;
}

// ---------------------------------------------------------------- the tables (versions 1-10; levels L, M, Q, H)
const TOTAL = [26, 44, 70, 100, 134, 172, 196, 242, 292, 346];
const EC = [[[7, 1], [10, 1], [13, 1], [17, 1]], [[10, 1], [16, 1], [22, 1], [28, 1]], [[15, 1], [26, 1], [18, 2], [22, 2]], [[20, 1], [18, 2], [26, 2], [16, 4]], [[26, 1], [24, 2], [18, 4], [22, 4]],
  [[18, 2], [16, 4], [24, 4], [28, 4]], [[20, 2], [18, 4], [18, 6], [26, 5]], [[24, 2], [22, 4], [22, 6], [26, 6]], [[30, 2], [22, 5], [20, 8], [24, 8]], [[18, 4], [26, 5], [24, 8], [28, 8]]];
const ALIGN = [[], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]];
const LEVEL_OF = { 1: 0, 0: 1, 3: 2, 2: 3 };                       // the 2 format bits: L=01, M=00, Q=11, H=10 -> index into EC
const LEVEL_NAME = ['L', 'M', 'Q', 'H'];
const ALNUM = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:';

function formatWord(data) { let rem = data; for (let i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >>> 9) * 0x537); return ((data << 10) | rem) ^ 0x5412; }
const FORMATS = []; for (let d = 0; d < 32; d++) FORMATS.push(formatWord(d));
const ones = x => { let c = 0; while (x) { c += x & 1; x >>>= 1; } return c; };
function bestFormat(bits) {
  let best = -1, dist = 99;
  for (let d = 0; d < 32; d++) { const k = ones(bits ^ FORMATS[d]); if (k < dist) { dist = k; best = d; } }
  return dist <= 3 ? { data: best, dist } : null;
}

// which modules are NOT data (finders, timing, format, alignment, version): the same shape lib/qr.js draws
function functionMap(v) {
  const n = 17 + 4 * v, f = new Uint8Array(n * n);
  const set = (x, y) => { if (x >= 0 && y >= 0 && x < n && y < n) f[y * n + x] = 1; };
  for (let y = 0; y < 9; y++) for (let x = 0; x < 9; x++) set(x, y);                        // top-left finder + separator + format
  for (let y = 0; y < 9; y++) for (let x = n - 8; x < n; x++) set(x, y);                    // top-right
  for (let y = n - 8; y < n; y++) for (let x = 0; x < 9; x++) set(x, y);                    // bottom-left
  for (let i = 0; i < n; i++) { set(6, i); set(i, 6); }                                     // timing
  const c = ALIGN[v - 1];
  for (let a = 0; a < c.length; a++) for (let b = 0; b < c.length; b++) {
    if ((a === 0 && b === 0) || (a === 0 && b === c.length - 1) || (a === c.length - 1 && b === 0)) continue;
    for (let dy = -2; dy <= 2; dy++) for (let dx = -2; dx <= 2; dx++) set(c[a] + dx, c[b] + dy);
  }
  if (v >= 7) for (let i = 0; i < 6; i++) for (let j = 0; j < 3; j++) { set(n - 11 + j, i); set(i, n - 11 + j); }
  return f;
}

const MASKS = [(i, j) => (i + j) % 2 === 0, (i) => i % 2 === 0, (i, j) => j % 3 === 0, (i, j) => (i + j) % 3 === 0, (i, j) => (((i >> 1) + Math.floor(j / 3)) % 2) === 0,
  (i, j) => ((i * j) % 2 + (i * j) % 3) === 0, (i, j) => (((i * j) % 2 + (i * j) % 3) % 2) === 0, (i, j) => ((((i + j) % 2) + (i * j) % 3) % 2) === 0];

/** The text of a sampled matrix (get(x, y) -> 0/1) of version v, or null. */
function readMatrix(get, v) {
  const n = 17 + 4 * v;
  // the format (error-correction level + mask), read from both copies
  let a = 0, b = 0;
  for (let i = 0; i <= 5; i++) a |= get(8, i) << i;
  a |= get(8, 7) << 6; a |= get(8, 8) << 7; a |= get(7, 8) << 8;
  for (let i = 9; i < 15; i++) a |= get(14 - i, 8) << i;
  for (let i = 0; i < 8; i++) b |= get(n - 1 - i, 8) << i;
  for (let i = 8; i < 15; i++) b |= get(8, n - 15 + i) << i;
  const fa = bestFormat(a), fb = bestFormat(b);
  const fm = fa && fb ? (fa.dist <= fb.dist ? fa : fb) : (fa || fb);
  if (!fm) return null;
  const level = LEVEL_OF[fm.data >> 3], mask = fm.data & 7;
  const fn = functionMap(v), bits = [];
  for (let x = n - 1; x >= 1; x -= 2) {
    if (x === 6) x = 5;
    const up = ((x + 1) & 2) === 0;                                 // the column pairs run up, then down, then up ...
    for (let k = 0; k < n; k++) {
      const y = up ? n - 1 - k : k;
      for (let dx = 0; dx < 2; dx++) {
        const xx = x - dx;
        if (fn[y * n + xx]) continue;
        bits.push(get(xx, y) ^ (MASKS[mask](y, xx) ? 1 : 0));
      }
    }
  }
  const total = TOTAL[v - 1], bytes = [];
  for (let i = 0; i < total; i++) { let c = 0; for (let k = 0; k < 8; k++) c = (c << 1) | (bits[i * 8 + k] || 0); bytes.push(c); }
  // un-interleave into blocks and repair each
  const [ecb, nb] = EC[v - 1][level], dataTotal = total - ecb * nb, shortLen = Math.floor(dataTotal / nb), longs = dataTotal % nb;
  const lens = []; for (let i = 0; i < nb; i++) lens.push(shortLen + (i >= nb - longs ? 1 : 0));
  const blocks = lens.map(() => []);
  let p = 0;
  for (let i = 0; i <= shortLen; i++) for (let k = 0; k < nb; k++) if (i < lens[k]) blocks[k].push(bytes[p++]);
  for (let i = 0; i < ecb; i++) for (let k = 0; k < nb; k++) blocks[k].push(bytes[p++]);
  const data = [];
  for (let k = 0; k < nb; k++) { if (!rsDecode(blocks[k], ecb)) return null; for (let i = 0; i < lens[k]; i++) data.push(blocks[k][i]); }
  const text = parse(data, v);
  return text === null ? null : { text, version: v, level: LEVEL_NAME[level] };
}

function parse(data, v) {
  let pos = 0;
  const take = n => { let r = 0; for (let i = 0; i < n; i++) { const byte = data[pos >> 3]; if (byte === undefined) return -1; r = (r << 1) | ((byte >> (7 - (pos & 7))) & 1); pos++; } return r; };
  let out = '', raw = [];
  const flush = () => { if (raw.length) { try { out += new TextDecoder('utf-8', { fatal: false }).decode(new Uint8Array(raw)); } catch { out += '?'; } raw = []; } };
  for (let guard = 0; guard < 2000; guard++) {
    const mode = take(4);
    if (mode <= 0) break;                                           // 0 = end (or the data ran out)
    if (mode === 7) { const e = take(8); if (e < 0) return null; if (e & 0x80) take(8); continue; }          // ECI: bytes are read as UTF-8 anyway
    if (mode === 1) {
      let c = take(v <= 9 ? 10 : 12); if (c < 0) return null;
      while (c > 0) { const k = Math.min(3, c), x = take(k === 3 ? 10 : k === 2 ? 7 : 4); if (x < 0) return null; flush(); out += String(x).padStart(k, '0'); c -= k; }
    } else if (mode === 2) {
      let c = take(v <= 9 ? 9 : 11); if (c < 0) return null;
      while (c > 0) { if (c >= 2) { const x = take(11); if (x < 0) return null; flush(); out += ALNUM[Math.floor(x / 45)] + ALNUM[x % 45]; c -= 2; } else { const x = take(6); if (x < 0) return null; flush(); out += ALNUM[x]; c--; } }
    } else if (mode === 4) {
      const c = take(v <= 9 ? 8 : 16); if (c < 0) return null;
      for (let i = 0; i < c; i++) { const x = take(8); if (x < 0) return null; raw.push(x); }
    } else return mode === 8 ? '\u0000kanji' : null;                // Kanji / other modes: not a Velora link
  }
  flush();
  return out;
}

// ---------------------------------------------------------------- the picture: grey, black-and-white
function grey(img) {
  const { data, width: w, height: h } = img;
  let f = Math.max(1, Math.ceil(Math.max(w, h) / 800));              // a big camera frame is shrunk (a box average) so the search stays quick
  const W = Math.floor(w / f), H = Math.floor(h / f), g = new Uint8Array(W * H);
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
    let s = 0;
    for (let dy = 0; dy < f; dy++) for (let dx = 0; dx < f; dx++) { const i = ((y * f + dy) * w + x * f + dx) * 4; s += data[i] * 0.299 + data[i + 1] * 0.587 + data[i + 2] * 0.114; }
    g[y * W + x] = s / (f * f);
  }
  return { g, W, H };
}

function otsu(g) {
  const hist = new Array(256).fill(0); for (let i = 0; i < g.length; i++) hist[g[i] | 0]++;
  let sum = 0; for (let i = 0; i < 256; i++) sum += i * hist[i];
  let wb = 0, sb = 0, best = 0, bt = 128;
  for (let t = 0; t < 256; t++) { wb += hist[t]; if (!wb) continue; const wf = g.length - wb; if (!wf) break; sb += t * hist[t]; const mb = sb / wb, mf = (sum - sb) / wf, v = wb * wf * (mb - mf) * (mb - mf); if (v > best) { best = v; bt = t; } }
  return bt;
}

function binarize(gr, mode) {
  const { g, W, H } = gr, bin = new Uint8Array(W * H);
  if (mode === 0) { const t = otsu(g); for (let i = 0; i < g.length; i++) bin[i] = g[i] <= t ? 1 : 0; return bin; }
  // a local threshold (uneven light): the mean of a window around each pixel (integral image)
  const s = Math.max(15, Math.round(W / mode)), I = new Float64Array((W + 1) * (H + 1));
  for (let y = 0; y < H; y++) { let row = 0; for (let x = 0; x < W; x++) { row += g[y * W + x]; I[(y + 1) * (W + 1) + x + 1] = I[y * (W + 1) + x + 1] + row; } }
  const r = s >> 1;
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
    const x0 = Math.max(0, x - r), x1 = Math.min(W, x + r + 1), y0 = Math.max(0, y - r), y1 = Math.min(H, y + r + 1);
    const sum = I[y1 * (W + 1) + x1] - I[y0 * (W + 1) + x1] - I[y1 * (W + 1) + x0] + I[y0 * (W + 1) + x0];
    bin[y * W + x] = g[y * W + x] < (sum / ((x1 - x0) * (y1 - y0))) * 0.9 ? 1 : 0;
  }
  return bin;
}

// ---------------------------------------------------------------- finding the three corner squares
function runsOk(r, loose) {
  const total = r[0] + r[1] + r[2] + r[3] + r[4], m = total / 7;
  if (m < 1) return 0;
  const t = loose ? 0.7 : 0.6;
  if (Math.abs(r[0] - m) > t * m || Math.abs(r[1] - m) > t * m || Math.abs(r[3] - m) > t * m || Math.abs(r[4] - m) > t * m) return 0;
  if (Math.abs(r[2] - 3 * m) > 1.3 * m) return 0;
  return ((r[0] + r[4] + r[2] / 3) / 3 + (r[1] + r[3]) / 2) / 2;       // black runs grow and white runs shrink at the edges: their averages cancel it
}

function findFinders(bin, W, H) {
  const found = [];
  const add = (cx, cy, m) => {
    for (const f of found) if (Math.abs(f.x - cx) < Math.max(3, f.m * 3) && Math.abs(f.y - cy) < Math.max(3, f.m * 3)) { f.x = (f.x * f.n + cx) / (f.n + 1); f.y = (f.y * f.n + cy) / (f.n + 1); f.m = (f.m * f.n + m) / (f.n + 1); f.n++; return; }
    found.push({ x: cx, y: cy, m, n: 1 });
  };
  const at = (x, y) => bin[y * W + x];
  for (let y = 0; y < H; y++) {
    let x = 0;
    const runs = [], starts = [];
    let cur = at(0, y), len = 0, st = 0;
    for (x = 0; x < W; x++) { const c = at(x, y); if (c === cur) len++; else { runs.push(len); starts.push(st); cur = c; len = 1; st = x; } }
    runs.push(len); starts.push(st);
    const firstBlack = at(0, y) === 1 ? 0 : 1;
    for (let i = firstBlack; i + 4 < runs.length; i += 2) {
      const r = runs.slice(i, i + 5), m = runsOk(r, false);
      if (!m) continue;
      const cx = starts[i + 2] + (r[2] - 1) / 2;
      // look straight down and up through that middle: the same 1:1:3:1:1
      const xi = Math.round(cx);
      if (xi < 0 || xi >= W) continue;
      const v = [0, 0, 0, 0, 0]; let yy = y;
      let up = 0; while (yy >= 0 && at(xi, yy) === 1) { up++; yy--; }
      let w1 = 0; while (yy >= 0 && at(xi, yy) === 0) { w1++; yy--; }
      let b1 = 0; while (yy >= 0 && at(xi, yy) === 1) { b1++; yy--; }
      yy = y + 1; let dn = 0; while (yy < H && at(xi, yy) === 1) { dn++; yy++; }
      let w2 = 0; while (yy < H && at(xi, yy) === 0) { w2++; yy++; }
      let b2 = 0; while (yy < H && at(xi, yy) === 1) { b2++; yy++; }
      v[0] = b1; v[1] = w1; v[2] = up + dn; v[3] = w2; v[4] = b2;
      const mv = runsOk(v, true);
      if (!mv) continue;
      const cy = (y - up + 1) + (up + dn - 1) / 2;
      add(cx, cy, (m + mv) / 2);
    }
  }
  const most = found.reduce((m, f) => Math.max(m, f.n), 0);
  return found.filter(f => f.n >= Math.max(2, 0.35 * most)).sort((a, b) => b.n - a.n).slice(0, 10);          // a real corner square is seen on many rows; chance look-alikes in the data are not
}

function pickThree(fs) {
  let best = null, bestScore = 1e9;
  for (let i = 0; i < fs.length; i++) for (let j = i + 1; j < fs.length; j++) for (let k = j + 1; k < fs.length; k++) {
    const t = [fs[i], fs[j], fs[k]];
    const ms = t.map(f => f.m), mr = Math.max(...ms) / Math.min(...ms);
    if (mr > 1.7) continue;
    const d = (p, q) => Math.hypot(p.x - q.x, p.y - q.y);
    const dd = [d(t[1], t[2]), d(t[0], t[2]), d(t[0], t[1])];        // dd[x] = the side opposite finder x
    let c = 0; for (let x = 1; x < 3; x++) if (dd[x] > dd[c]) c = x;   // the longest side is opposite the corner finder... (top-left is opposite the hypotenuse)
    const tl = t[c], o = t.filter((_, x) => x !== c);
    const a = d(tl, o[0]), b = d(tl, o[1]), hyp = dd[c];
    if (a < 8 * Math.min(...ms) || b < 8 * Math.min(...ms)) continue;
    const score = Math.abs(a - b) / Math.max(a, b) + Math.abs(hyp - Math.hypot(a, b)) / hyp + Math.abs(((o[0].x - tl.x) * (o[1].x - tl.x) + (o[0].y - tl.y) * (o[1].y - tl.y)) / (a * b));
    if (score < bestScore) { bestScore = score; best = { tl, o }; }
  }
  if (!best || bestScore > 0.9) return null;
  let { tl, o } = best;
  const cross = (o[0].x - tl.x) * (o[1].y - tl.y) - (o[0].y - tl.y) * (o[1].x - tl.x);
  return cross > 0 ? { tl, tr: o[0], bl: o[1] } : { tl, tr: o[1], bl: o[0] };
}

// ---------------------------------------------------------------- the map from the code's squares to the picture
function solve(A, bvec) {                                           // 8x8 Gaussian elimination
  const n = bvec.length;
  for (let i = 0; i < n; i++) A[i].push(bvec[i]);
  for (let c = 0; c < n; c++) {
    let p = c; for (let r = c + 1; r < n; r++) if (Math.abs(A[r][c]) > Math.abs(A[p][c])) p = r;
    if (Math.abs(A[p][c]) < 1e-12) return null;
    [A[c], A[p]] = [A[p], A[c]];
    for (let r = 0; r < n; r++) if (r !== c) { const f = A[r][c] / A[c][c]; for (let k = c; k <= n; k++) A[r][k] -= f * A[c][k]; }
  }
  return A.map((row, i) => row[n] / row[i]);
}
function homography(src, dst) {
  const A = [], b = [];
  for (let i = 0; i < 4; i++) {
    const [u, v] = src[i], [x, y] = dst[i];
    A.push([u, v, 1, 0, 0, 0, -u * x, -v * x]); b.push(x);
    A.push([0, 0, 0, u, v, 1, -u * y, -v * y]); b.push(y);
  }
  const h = solve(A, b);
  if (!h) return null;
  return (u, v) => { const w = h[6] * u + h[7] * v + 1; return [(h[0] * u + h[1] * v + h[2]) / w, (h[3] * u + h[4] * v + h[5]) / w]; };
}

/** The alignment square (5 x 5: black, white, black ring) near its expected place, judged on the code's own grid so a turned or tilted code works too. Image point or null. */
function findAlignment(bin, W, H, aff, n) {
  const px = p => { const x = Math.round(p[0]), y = Math.round(p[1]); return x < 0 || y < 0 || x >= W || y >= H ? -1 : bin[y * W + x]; };
  let best = null, bs = -1;
  for (let du = -5; du <= 5; du += 0.5) for (let dv = -5; dv <= 5; dv += 0.5) {
    let sc = 0;
    for (let a = -2; a <= 2; a++) for (let b = -2; b <= 2; b++) if (px(aff(n - 6.5 + du + a, n - 6.5 + dv + b)) === (Math.max(Math.abs(a), Math.abs(b)) % 2 === 0 ? 1 : 0)) sc++;
    if (sc > bs || (sc === bs && Math.hypot(du, dv) < Math.hypot(best[0], best[1]))) { bs = sc; best = [du, dv]; }
  }
  return bs >= 21 ? aff(n - 6.5 + best[0], n - 6.5 + best[1]) : null;
}

/** Do the two timing lines between the corner squares really alternate black / white, one square at a time? (Only a real code does; used to say "too big".) */
function timingOk(bin, W, H, tri, mod) {
  const px = (x, y) => { const xi = Math.round(x), yi = Math.round(y); return xi < 0 || yi < 0 || xi >= W || yi >= H ? 0 : bin[yi * W + xi]; };
  const unit = (a, b) => { const l = Math.hypot(b.x - a.x, b.y - a.y); return [(b.x - a.x) / l, (b.y - a.y) / l]; };
  const d = unit(tri.tl, tri.tr), e = unit(tri.tl, tri.bl);
  const line = (x0, y0, x1, y1) => {
    const len = Math.hypot(x1 - x0, y1 - y0), step = mod * 0.25, k = Math.floor(len / step);
    if (k < 24) return false;
    const runs = []; let cur = -1, cnt = 0;
    for (let i = 0; i <= k; i++) { const v = px(x0 + (x1 - x0) * i / k, y0 + (y1 - y0) * i / k); if (v === cur) cnt++; else { if (cur >= 0) runs.push(cnt * len / k); cur = v; cnt = 1; } }
    const mid = runs.slice(1, -1), good = mid.filter(r => r > 0.6 * mod && r < 1.5 * mod).length;
    return mid.length >= 8 && good >= 0.75 * mid.length;
  };
  const a1 = [tri.tl.x + d[0] * 4.5 * mod + e[0] * 2.5 * mod, tri.tl.y + d[1] * 4.5 * mod + e[1] * 2.5 * mod], a2 = [tri.tr.x - d[0] * 4.5 * mod + e[0] * 2.5 * mod, tri.tr.y - d[1] * 4.5 * mod + e[1] * 2.5 * mod];
  const b1 = [tri.tl.x + e[0] * 4.5 * mod + d[0] * 2.5 * mod, tri.tl.y + e[1] * 4.5 * mod + d[1] * 2.5 * mod], b2 = [tri.bl.x - e[0] * 4.5 * mod + d[0] * 2.5 * mod, tri.bl.y - e[1] * 4.5 * mod + d[1] * 2.5 * mod];
  return line(a1[0], a1[1], a2[0], a2[1]) && line(b1[0], b1[1], b2[0], b2[1]);
}

function tryVersion(bin, W, H, tri, v, mod) {
  const n = 17 + 4 * v, tl = tri.tl, tr = tri.tr, bl = tri.bl;
  // the corner squares are drawn smaller on the far side when the code is seen at an angle: their sizes give a first guess of that (perspective); a small difference is only noise
  let wTR = tl.m / tr.m, wBL = tl.m / bl.m;
  if (Math.abs(wTR - 1) < 0.08) wTR = 1; if (Math.abs(wBL - 1) < 0.08) wBL = 1;
  if (wTR < 0.5 || wTR > 2 || wBL < 0.5 || wBL > 2) { wTR = 1; wBL = 1; }
  const aff = (u, w) => {
    const p = (u - 3.5) / (n - 7), q = (w - 3.5) / (n - 7), z = 1 + p * (wTR - 1) + q * (wBL - 1);
    return [(tl.x + p * (tr.x * wTR - tl.x) + q * (bl.x * wBL - tl.x)) / z, (tl.y + p * (tr.y * wTR - tl.y) + q * (bl.y * wBL - tl.y)) / z];
  };
  let map = null;
  if (v >= 2) {
    const al = findAlignment(bin, W, H, aff, n);
    if (al) map = homography([[3.5, 3.5], [n - 3.5, 3.5], [3.5, n - 3.5], [n - 6.5, n - 6.5]], [[tl.x, tl.y], [tr.x, tr.y], [bl.x, bl.y], al]);
  }
  if (!map) map = (u, w) => aff(u, w);
  const bits = new Uint8Array(n * n);
  const px = (x, y) => { const xi = Math.round(x), yi = Math.round(y); return xi < 0 || yi < 0 || xi >= W || yi >= H ? 0 : bin[yi * W + xi]; };
  for (let r = 0; r < n; r++) for (let c = 0; c < n; c++) {
    let s = 0;
    for (const [du, dv] of [[0, 0], [0.22, 0], [-0.22, 0], [0, 0.22], [0, -0.22]]) { const p = map(c + 0.5 + du, r + 0.5 + dv); s += px(p[0], p[1]); }
    bits[r * n + c] = s >= 3 ? 1 : 0;
  }
  return readMatrix((x, y) => bits[y * n + x], v);
}

/** Reads one picture. { data, width, height } (RGBA, as a canvas gives it). */
export function decodeImage(img) {
  const gr = grey(img);
  if (gr.W < 21 || gr.H < 21) return null;
  let big = false;
  for (const mode of [0, 6, 12, 3]) {
    const bin = binarize(gr, mode);
    const fs = findFinders(bin, gr.W, gr.H);
    if (fs.length < 3) continue;
    const tri = pickThree(fs);
    if (!tri) continue;
    // the squares' size was measured along the picture's rows and columns: a code turned by 45 degrees shows them 1.4 times longer, so it is brought back to the code's own axis
    let phi = Math.atan2(tri.tr.y - tri.tl.y, tri.tr.x - tri.tl.x) % (Math.PI / 2);
    if (phi > Math.PI / 4) phi -= Math.PI / 2; else if (phi < -Math.PI / 4) phi += Math.PI / 2;
    const mod = ((tri.tl.m + tri.tr.m + tri.bl.m) / 3) * Math.cos(phi);
    const side = (Math.hypot(tri.tr.x - tri.tl.x, tri.tr.y - tri.tl.y) + Math.hypot(tri.bl.x - tri.tl.x, tri.bl.y - tri.tl.y)) / 2;
    const est = ((side / mod + 7) - 17) / 4;
    if (est > 10.6) { if (timingOk(bin, gr.W, gr.H, tri, mod)) big = true; continue; }            // far bigger than any Velora link
    const order = []; for (let v = 1; v <= 10; v++) order.push(v);
    order.sort((a, b) => Math.abs(a - est) - Math.abs(b - est));
    for (const v of order.slice(0, 5)) {
      const r = tryVersion(bin, gr.W, gr.H, tri, v, mod);
      if (r) return r;
    }
  }
  return big ? { big: true } : null;
}
