/* Velora - js/gallery/analyse.js (6.1): looks at the small copy of a photo and keeps a few NUMBERS about it - nothing else:
     grid    the average colour of an 8 x 8 grid (192 numbers)      Sketch Search
     sharp   how crisp the edges are (variance of the Laplacian)    Best Shot Judge
     mean    how bright it is (0 - 255), and dark / bright shares   Best Shot Judge
   The numbers live in memory only (a Map) and are forgotten when the folder locks or another one opens; nothing is written, nothing is sent.
   The small copy comes through the Image Hub like every other picture (lane 'later': it never slows the pages you are looking at).
   Contact Sheet photos are never measured. The maths is plain functions (exported, tested in tests/ui/tools.mjs) so a phone page can use it later. */
import { want } from '../core/images.js';
import { on } from '../core/lifecycle.js';
import { isSheet, S } from './lib.js';

const G = 8, W = 64;                                  // the grid is 8 x 8; the photo is looked at 64 pixels wide
const cache = new Map();                              // key -> { grid: Uint8Array(192), sharp, mean, dark, bright }
const wiped = () => cache.clear();
on('locked', wiped); on('reset', wiped); on('session-ended', wiped);

/** 8 x 8 average colours of RGBA pixels (w x h): Uint8Array(192) r,g,b per cell, row by row. */
export function gridOf(px, w, h) {
  const sum = new Float64Array(G * G * 3), n = new Float64Array(G * G);
  for (let y = 0; y < h; y++) {
    const gy = Math.min(G - 1, (y * G / h) | 0);
    for (let x = 0; x < w; x++) {
      const gx = Math.min(G - 1, (x * G / w) | 0), i = (y * w + x) * 4, c = gy * G + gx;
      sum[c * 3] += px[i]; sum[c * 3 + 1] += px[i + 1]; sum[c * 3 + 2] += px[i + 2]; n[c]++;
    }
  }
  const out = new Uint8Array(G * G * 3);
  for (let c = 0; c < G * G; c++) for (let k = 0; k < 3; k++) out[c * 3 + k] = n[c] ? Math.round(sum[c * 3 + k] / n[c]) : 0;
  return out;
}

/** Grey values (0-255) of RGBA pixels. */
export function greyOf(px, w, h) {
  const g = new Float32Array(w * h);
  for (let i = 0, j = 0; j < g.length; i += 4, j++) g[j] = .299 * px[i] + .587 * px[i + 1] + .114 * px[i + 2];
  return g;
}

/** Sharpness: the variance of the Laplacian of the grey picture. A blurred picture has few strong edges, so a small number. */
export function sharpness(grey, w, h) {
  if (w < 3 || h < 3) return 0;
  let s = 0, s2 = 0, n = 0;
  for (let y = 1; y < h - 1; y++) for (let x = 1; x < w - 1; x++) {
    const i = y * w + x, l = 4 * grey[i] - grey[i - 1] - grey[i + 1] - grey[i - w] - grey[i + w];
    s += l; s2 += l * l; n++;
  }
  const m = s / n;
  return s2 / n - m * m;
}

/** Brightness: the mean grey, and the share of very dark (< 30) and very bright (> 240) pixels. */
export function exposure(grey) {
  let s = 0, d = 0, b = 0;
  for (const v of grey) { s += v; if (v < 30) d++; else if (v > 240) b++; }
  const n = grey.length || 1;
  return { mean: s / n, dark: d / n, bright: b / n };
}

/** How different two colour grids are (average colour distance over the cells in `mask`, all cells when no mask). Smaller = more alike. */
export function gridDistance(a, b, mask) {
  let s = 0, n = 0;
  for (let c = 0; c < G * G; c++) {
    if (mask && !mask[c]) continue;
    const dr = a[c * 3] - b[c * 3], dg = a[c * 3 + 1] - b[c * 3 + 1], db = a[c * 3 + 2] - b[c * 3 + 2];
    s += Math.sqrt(.30 * dr * dr + .59 * dg * dg + .11 * db * db); n++;     // the eye is most sensitive to green
  }
  return n ? s / n : 1e9;
}

/** 6.6 (Sketch search): how well a photo fits a sketch, 0 (nothing alike) to 100 (the same colours in every painted place).
    The average miss over the painted cells is not enough - a photo that is perfect in half the cells and far off in the rest would still
    look "half alike". So the worst quarter of the painted cells counts too (35 %). Real matches land at 50-95; a photo that merely
    has some colour in common (a grey one against a blue sketch) sits at 30 or less. Pure; tests/ui/tools.mjs checks it. */
export function sketchFit(a, b, mask) {
  const d = [];
  for (let c = 0; c < G * G; c++) {
    if (mask && !mask[c]) continue;
    const dr = a[c * 3] - b[c * 3], dg = a[c * 3 + 1] - b[c * 3 + 1], db = a[c * 3 + 2] - b[c * 3 + 2];
    d.push(Math.sqrt(.30 * dr * dr + .59 * dg * dg + .11 * db * db));
  }
  if (!d.length) return 0;
  d.sort((x, y) => y - x);
  const mean = d.reduce((s, v) => s + v, 0) / d.length, k = Math.max(1, Math.ceil(d.length / 4)), worst = d.slice(0, k).reduce((s, v) => s + v, 0) / k;
  return Math.max(0, Math.min(100, Math.round(100 - 1.25 * (0.65 * mean + 0.35 * worst))));
}

/** The numbers of one photo (null when it cannot be read). Cached in memory. */
export async function measure(p, signal) {
  if (!p || isSheet(p)) return null;
  const hit = cache.get(p.key);
  if (hit) return hit;
  let url;
  try { url = await want('t', p, { lane: 'later', signal }); } catch { return null; }
  if (!url || (signal && signal.aborted)) return null;
  const img = new Image();
  img.decoding = 'async';
  const ok = await new Promise(res => { img.onload = () => res(true); img.onerror = () => res(false); img.src = url; });
  if (!ok || (signal && signal.aborted) || !img.naturalWidth) return null;
  const w = W, h = Math.max(8, Math.round(W * img.naturalHeight / img.naturalWidth));
  const cv = document.createElement('canvas'); cv.width = w; cv.height = h;
  const c = cv.getContext('2d', { willReadFrequently: true });
  c.drawImage(img, 0, 0, w, h);
  const px = c.getImageData(0, 0, w, h).data, grey = greyOf(px, w, h), e = exposure(grey);
  const out = { grid: gridOf(px, w, h), sharp: sharpness(grey, w, h), mean: e.mean, dark: e.dark, bright: e.bright };
  cache.set(p.key, out);
  return out;
}
export const known = p => cache.get(p.key) || null;
export const _learn = (p, m) => { cache.set(p.key, m); };               // for the tests only: put numbers in without a picture
export const knownCount = () => cache.size;

/** Measures a list a few at a time. onStep(done, total) after each; stops when `signal` aborts. Returns how many were measured. */
export async function scan(list, onStep, signal, lanes = onPhone() ? 2 : 3) {
  const todo = list.filter(p => !isSheet(p) && !cache.has(p.key));
  let i = 0, done = list.length - todo.length;
  const total = list.length;
  const worker = async () => {
    while (i < todo.length && !(signal && signal.aborted)) {
      const p = todo[i++];
      await measure(p, signal);
      done++;
      if (onStep && (done % 8 === 0 || done === total)) onStep(done, total);
      if (done % 24 === 0) await new Promise(r => setTimeout(r, 0));          // give the page a breath
    }
  };
  await Promise.all(Array.from({ length: lanes }, worker));
  if (onStep) onStep(done, total);
  return done;
}

/** Every photo the tools may look at (no Contact Sheet photos). */
export const pool = () => S.muses.filter(m => !isSheet(m)).flatMap(m => m.photos);

/* 6.1 (phone): over the hotspot every small copy is a download, so a phone learns the first PHONE_MAX photos only (the laptop learns all of them) */
export const PHONE_MAX = 800;
const onPhone = () => typeof location !== 'undefined' && location.protocol === 'https:';
/** The photos to learn: all of them on the laptop; on a phone the first PHONE_MAX. */
export const work = () => { const a = pool(); return onPhone() && a.length > PHONE_MAX ? a.slice(0, PHONE_MAX) : a; };
/** True when a phone is leaving some photos out (the page says so). */
export const capped = () => onPhone() && pool().length > PHONE_MAX;
/** 'phone' or 'PC' - for the words on the page. */
export const device = () => onPhone() ? 'phone' : 'PC';

/** Groups of photos that look like the SAME shot (a burst, retakes, copies), found from their colour layout alone - no dates needed (a folder
    copied in one go has one date for everything). tol: how different two layouts may be (strict 7, normal 11, loose 15). Needs the photos measured.
    Photos of nearly the same brightness are compared with their neighbours only (a window of 70), the shape must match, and a "chain" that
    grows past 10 photos is dropped (it is a look-alike scene, not a retake). Returns arrays of 2-10 photos, the most alike groups first. */
export function similarGroups(list, tol = 11) {
  const items = list.map(p => [p, cache.get(p.key)]).filter(x => x[1] && !isSheet(x[0])).sort((a, b) => a[1].mean - b[1].mean);
  const parent = new Map(items.map(x => [x[0].key, x[0].key])), best = new Map();
  const find = k => { while (parent.get(k) !== k) { parent.set(k, parent.get(parent.get(k))); k = parent.get(k); } return k; };
  for (let i = 0; i < items.length; i++) {
    const [p, a] = items[i], ar = p.w / p.h;
    for (let j = i + 1; j < Math.min(items.length, i + 70); j++) {
      const [q, b] = items[j];
      if (b.mean - a.mean > 14) break;
      if (Math.abs(ar - q.w / q.h) > .06) continue;
      const d = gridDistance(a.grid, b.grid);
      if (d < tol) { const x = find(p.key), y = find(q.key); if (x !== y) parent.set(y, x); best.set(p.key, Math.min(best.get(p.key) ?? 1e9, d)); }
    }
  }
  const by = new Map();
  for (const [p] of items) { const r = find(p.key); (by.get(r) || by.set(r, []).get(r)).push(p); }
  const score = g => Math.min(...g.map(p => best.get(p.key) ?? 1e9));
  return [...by.values()].filter(g => g.length >= 2 && g.length <= 10).sort((a, b) => score(a) - score(b));
}
