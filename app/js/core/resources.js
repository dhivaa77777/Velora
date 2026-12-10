/* Velora - js/core/resources.js (5.0 Resource Manager, this page): BUDGETS and an effects LEVEL, not work.
   It never fetches, decodes or draws anything itself; the Image Hub, the Task Manager and the moving pages ASK it how much
   they may do, and it tells them when that changes (onChange).
     budget()   { fetch, decode, shelfMB, next, level, paused, profile, link }
                fetch   downloads at a time      (PC 8, phone 4; a weak device or a slow link: fewer)
                decode  photos turned into pixels at a time (PC 4, phone 2)
                shelfMB memory for photos        (PC 200, phone 60; a weak device: less)
                next    photos fetched ahead     (6; 3 on a slow link or at the calm level)
                level   'full' | 'lite' | 'calm' for optional effects (stars, particles, glow, canvas sharpness)
                paused  true while the page is not on screen: loops, prefetch and warm-up wait
   The level is decided from MEASURED frame times with hysteresis (plan 6.3): it steps down only after ~3 s of slow
   frames and back up only after ~10 s of smooth ones, so it never flickers. Device type alone decides nothing (plan 6.4):
   phone and PC only set the starting budgets. Calm also follows the Motion setting / the system's "reduce motion".
   Phone Assist (phone-assist.js) adds limits of its own through limit(). */
import { on, isHidden } from './lifecycle.js';
import * as Prefs from './prefs.js';
import { count } from './diagnostics.js';

const LEVELS = ['full', 'lite', 'calm'];
const phone = typeof location !== 'undefined' && location.protocol === 'https:';
const nav = typeof navigator !== 'undefined' ? navigator : {};
const weak = (nav.deviceMemory && nav.deviceMemory <= 2) || (nav.hardwareConcurrency && nav.hardwareConcurrency <= 2);

let measured = 0;                 // level from frame times (0 full, 1 lite, 2 calm)
const limits = new Map();         // reason -> highest level allowed ... i.e. the lowest effects level a helper asks for
let linkSlow = false, paused = isHidden();
const fetchMs = [];
const listeners = new Set();
let last = '';

function motionCalm() {
  const m = Prefs.get('motion');
  if (m === 'off') return true;
  if (m === 'on') return false;
  try { return matchMedia('(prefers-reduced-motion: reduce)').matches; } catch { return false; }
}

/** The budgets right now (a fresh object). */
export function budget() {
  let level = measured;
  for (const v of limits.values()) level = Math.max(level, v);
  const device = level;                          // without Motion: what the device / battery / link asks for (the look uses this)
  if (motionCalm()) level = 2;
  const base = phone ? { fetch: 4, decode: 2, shelfMB: 60 } : { fetch: 8, decode: 4, shelfMB: 200 };
  if (weak) { base.fetch = Math.max(2, base.fetch / 2); base.decode = Math.max(1, base.decode / 2); base.shelfMB = Math.round(base.shelfMB * .6); }
  if (linkSlow) base.fetch = Math.max(2, Math.min(base.fetch, phone ? 3 : 6));
  // 6.0 (WP-82): a modest phone keeps fewer photos in memory (switch "lowmem", on by default); the data saver downloads fewer at a time
  if (phone && Prefs.get('feat_lowmem') !== 'off') base.shelfMB = Math.min(base.shelfMB, 36);
  const ds = Prefs.get('datasaver');
  if (ds === 'on' || (ds !== 'off' && nav.connection && nav.connection.saveData)) base.fetch = Math.min(base.fetch, 2);
  return Object.assign(base, { next: linkSlow || level === 2 ? 3 : 6, level: LEVELS[level], deviceLevel: LEVELS[device], paused, profile: phone ? 'phone' : 'pc', weak: !!weak, link: linkSlow ? 'slow' : 'good' });
}

/** fn(budget) whenever the budgets change. Returns a function that stops listening. */
export function onChange(fn) { listeners.add(fn); return () => listeners.delete(fn); }
function changed() {
  const b = budget(), sig = JSON.stringify(b);
  if (sig === last) return;
  last = sig;
  count('resources', 'change');
  for (const fn of [...listeners]) { try { fn(b); } catch (e) { console.error(e); } }
}

/** A helper asks for at most this effects level ('lite' / 'calm') for a reason; limit(reason, null) lifts it. */
export function limit(reason, level) {
  if (level == null) limits.delete(reason); else limits.set(reason, Math.max(0, LEVELS.indexOf(level)));
  changed();
}

/* ---------- frame governor ---------- */
// Pages with moving effects call watchFrames() while they run; the returned function stops it (also on lock / hidden).
const SLOW = 24, GOOD = 18;       // ms per frame (about 42 fps / 55 fps)
let watchers = 0, raf = 0, frames = [], slowRun = 0, goodRun = 0, windowStart = 0;
function tick(t) {
  if (!watchers || paused) { raf = 0; return; }
  frames.push(t);
  if (!windowStart) windowStart = t;
  if (t - windowStart >= 1000) {                   // one 1-second window
    const d = []; for (let i = 1; i < frames.length; i++) d.push(frames[i] - frames[i - 1]);
    d.sort((a, b) => a - b);
    const mid = d.length ? d[Math.floor(d.length / 2)] : 0;
    frames = [t]; windowStart = t;
    judge(mid);
  }
  raf = requestAnimationFrame(tick);
}
/** One second's middle frame time (ms) -> maybe a new level. Exported for tests. */
export function judge(mid) {
  if (mid > SLOW) { slowRun++; goodRun = 0; } else if (mid && mid < GOOD) { goodRun++; slowRun = 0; } else { slowRun = 0; goodRun = 0; }
  if (slowRun >= 3 && measured < 2) { measured++; slowRun = 0; count('resources', 'step-down'); changed(); }
  else if (goodRun >= 10 && measured > 0) { measured--; goodRun = 0; count('resources', 'step-up'); changed(); }
}
export function watchFrames() {
  watchers++;
  if (!raf && !paused) { frames = []; windowStart = 0; raf = requestAnimationFrame(tick); }
  let done = false;
  return () => { if (done) return; done = true; watchers = Math.max(0, watchers - 1); };
}

/* ---------- link speed (from the Image Hub's measured downloads) ---------- */
/** The Image Hub reports each photo download: ms and bytes. A slow link -> fewer at a time and fewer ahead. */
export function reportFetch(ms, bytes) {
  if (!Number.isFinite(ms) || ms < 0) return;
  fetchMs.push(bytes > 0 ? ms / Math.max(1, bytes / 65536) : ms);       // time per 64 KB
  if (fetchMs.length > 20) fetchMs.shift();
  if (fetchMs.length < 5) return;
  const s = fetchMs.slice().sort((a, b) => a - b), mid = s[Math.floor(s.length / 2)];
  // hysteresis: slow above 120 ms per 64 KB (~4 Mbit/s), good again only below 60 ms
  const now = linkSlow ? mid > 60 : mid > 120;
  if (now !== linkSlow) { linkSlow = now; count('resources', now ? 'link-slow' : 'link-good'); changed(); }
}

/** Back to the starting state (tests). */
export function resetForTests() { measured = 0; limits.clear(); linkSlow = false; fetchMs.length = 0; slowRun = goodRun = 0; changed(); }

on('hidden', () => { paused = true; changed(); });
on('visible', () => { paused = false; changed(); if (watchers && !raf) { frames = []; windowStart = 0; raf = requestAnimationFrame(tick); } });
on('locked', () => { watchers = 0; });
Prefs.onChange((p, keys) => { if (keys.includes('motion')) changed(); });
try { matchMedia('(prefers-reduced-motion: reduce)').addEventListener('change', changed); } catch { }
last = JSON.stringify(budget());
