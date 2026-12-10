/* Velora - js/core/images.js (5.0 Image Hub): ONE place that fetches the open folder's photo copies (t 480 / g 1000 /
   m 1800) for every page, so a photo is downloaded once, the photos on screen come first, and nothing keeps loading for a
   page you have left.
     attach(el, tier, p, opts)  an <img> that gets its photo when it comes near the screen (opts.lazy false: at once)
     want(tier, p, opts)        a promise of the photo's address (pages that draw on a canvas or preload)
     ready(tier, p)             the address at once if the photo is already in memory (this size or sharper), else null
     prefetch(list, tier, opts) fetch the next few ahead, at low priority (never Contact Sheet photos unless opts.sheet)
     stats()                    numbers only, for diagnostics and tests (never a key or an address)
   How it works:
     lanes       'now' (on screen) before 'next' (the next few) before 'later'; 'next'/'later' wait while the page is hidden
     pool        at most budget().fetch downloads at a time (Resource Manager: PC 8, phone 4, fewer on a slow link)
     dedupe      one download per photo and size, however many pages or tiles ask for it
     cancel      tiles scrolled away before their turn are dropped; leaving a page aborts the downloads nobody needs
     shelf       downloaded copies stay IN MEMORY ONLY (blob: addresses) - least recently used go first when the shelf
                 passes budget().shelfMB (PC 200 MB, phone 60 MB); a photo still on screen is never taken away
     upgrade     a sharper copy already in memory is used for a smaller tile at once (never the other way round)
   SECURITY (5.0 rules, tests in tests/ui/images.mjs):
     - same site only: the address is always "/<tier>/<12 hex>", built here; fetch() never leaves this server
     - memory only: no IndexedDB, no Cache Storage, no service worker copy, the server's no-store stays; a blob: address
       lives only as long as this page
     - lock wipes everything: on "locked", "session-ended" and "shutdown" every download is aborted, every blob: address is
       revoked, the shelf is emptied, every <img> loses its photo and its data-src, and NEW work is refused until the
       folder is opened again ("opened"); a download that finishes after a lock is thrown away (generation number)
     - Contact Sheet rule: prefetch() skips Contact Sheet photos unless the Muses section asks (opts.sheet)
     - originals ('o') never go through the Hub: the viewer loads the original file itself, byte for byte */
import { on, generation } from './lifecycle.js';
import { budget, onChange, reportFetch } from './resources.js';
import { count } from './diagnostics.js';

const TIERS = ['t', 'g', 'm'];
const LANES = ['now', 'next', 'later'];
const KEY = /^[0-9a-f]{12}$/;
const SHEET = /^contact[ _-]*sheets?$/i;     // the same rule as gallery/lib.js isSheet (here so core never imports a page module)
const MARGIN = '900px 400px';                // how near the screen a tile starts loading (about one screen ahead)

const shelf = new Map();                     // id ("t:KEY") -> entry; Map order = least recently used first
const queues = { now: [], next: [], later: [] };
let running = 0, bytes = 0, gen = generation(), stopped = false, navAt = 0, io = null;
const st = { asked: 0, hits: 0, fetched: 0, aborted: 0, dropped: 0, evicted: 0, failed: 0, refused: 0, wiped: 0, fallback: 0, peak: 0 };

export const path = (tier, key) => '/' + tier + '/' + key;
const abortErr = why => Object.assign(new Error(why || 'aborted'), { name: 'AbortError' });
const valid = (tier, p) => !!p && typeof p.key === 'string' && KEY.test(p.key) && TIERS.includes(tier);

// usedAt: an address handed out in the last few seconds is never revoked (a page may be just about to show it)
function touch(e) { shelf.delete(e.id); shelf.set(e.id, e); e.usedAt = performance.now(); }
const FRESH = 10000;

/** The photo's address at once when it is already in memory (this size or a sharper one), else null. */
export function ready(tier, p) { const e = readyEntry(tier, p); return e ? e.url : null; }
function readyEntry(tier, p) {
  if (stopped || !valid(tier, p)) return null;
  for (let i = TIERS.indexOf(tier); i < TIERS.length; i++) {
    const e = shelf.get(TIERS[i] + ':' + p.key);
    if (e && e.state === 'ready') { touch(e); return e; }
  }
  return null;
}

function unqueue(e) { const q = queues[e.lane], i = q.indexOf(e); if (i >= 0) q.splice(i, 1); }

function entryFor(tier, key, lane) {
  const id = tier + ':' + key;
  let e = shelf.get(id);
  if (e && e.state === 'failed') { shelf.delete(id); e = null; }
  if (!e) {
    e = { id, tier, key, lane, state: 'queued', url: null, size: 0, ctrl: null, els: new Set(), shown: new Set(), waiters: new Set(), wantedAt: performance.now(), gen };
    shelf.set(id, e); queues[lane].push(e);
  } else {
    e.wantedAt = performance.now();
    if (e.state === 'queued' && LANES.indexOf(lane) < LANES.indexOf(e.lane)) { unqueue(e); e.lane = lane; queues[lane].push(e); }
  }
  return e;
}

/** A promise of the photo's address (blob:, in memory). opts.lane 'now' | 'next' | 'later'; opts.signal cancels it. */
export function want(tier, p, { lane = 'now', signal } = {}) {
  st.asked++;
  if (stopped) { st.refused++; return Promise.reject(abortErr('locked')); }
  if (!valid(tier, p)) return Promise.reject(new Error('not a photo copy'));
  const have = ready(tier, p);
  if (have) { st.hits++; return Promise.resolve(have); }
  const e = entryFor(tier, p.key, LANES.includes(lane) ? lane : 'now');
  return new Promise((res, rej) => {
    const w = { res, rej };
    e.waiters.add(w);
    if (signal) {
      if (signal.aborted) { e.waiters.delete(w); rej(abortErr()); release(e); return; }
      signal.addEventListener('abort', () => { if (e.waiters.delete(w)) { rej(abortErr()); release(e); } }, { once: true });
    }
    pump();
  });
}

/** Fetch these photos ahead, at low priority (lane 'next' by default). Contact Sheet photos only when opts.sheet. */
export function prefetch(list, tier, { lane = 'next', sheet = false, max } = {}) {
  if (stopped || !list) return;
  const n = max != null ? max : budget().next;
  let added = 0;
  for (const p of list) {
    if (added >= n) break;
    if (!valid(tier, p) || (!sheet && SHEET.test(p.muse || ''))) continue;
    if (ready(tier, p)) continue;
    const e = entryFor(tier, p.key, lane);
    if (e.state === 'queued') added++;
  }
  pump();
}

/* ---------- <img> elements ---------- */
function observer() {
  if (io || typeof IntersectionObserver === 'undefined') return io;
  io = new IntersectionObserver(list => {
    for (const x of list) {
      const el = x.target, a = el.__hub;
      if (!a) { io.unobserve(el); continue; }
      if (x.isIntersecting) load(el, a.tier, a.p, a.lane);
      else drop(el);                                        // scrolled away before its turn: not needed any more
    }
  }, { rootMargin: MARGIN });
  return io;
}

/** An <img> that shows photo p at this size: from memory at once, else when it comes near the screen (opts.lazy false:
 *  at once). It keeps data-src="/<tier>/<key>" (what tests and tools look for) and data-photo (a lock wipes it). */
export function attach(el, tier, p, { lane = 'now', lazy = true } = {}) {
  el.setAttribute('data-photo', '');
  if (tier === 'o' || !valid(tier, p)) { if (p && p.key) { el.dataset.src = path(tier, p.key); if (!stopped) el.src = path(tier, p.key); } return el; }
  el.dataset.src = path(tier, p.key);
  el.__want = null;
  const have = readyEntry(tier, p);
  if (have) { st.hits++; show(el, have.url, have); return el; }
  if (stopped) return el;
  if (!lazy || !observer()) { load(el, tier, p, lane); return el; }
  el.__hub = { tier, p, lane };
  io.observe(el);
  return el;
}

function show(el, url, e) {
  try { el.decoding = 'async'; } catch { }            // 6.0 (WP-65): the picture is decoded off the page's main thread
  el.src = url;
  if (e) e.shown.add(el);
  if (el.__hub && io) io.unobserve(el);
  el.__hub = null; el.__want = null;
}

function load(el, tier, p, lane) {
  if (stopped) return;
  const have = readyEntry(tier, p);
  if (have) { st.hits++; show(el, have.url, have); return; }
  const e = entryFor(tier, p.key, lane);
  e.els.add(el); el.__want = e.id;
  pump();
}

function drop(el) {
  const id = el.__want; if (!id) return;
  const e = shelf.get(id);
  if (!e || e.state !== 'queued') return;                   // already downloading: let it finish (it lands on the shelf)
  e.els.delete(el); el.__want = null;
  release(e);
}

/** Nobody needs this queued / running download any more: drop it or abort it. */
function release(e) {
  if (e.state !== 'queued' && e.state !== 'loading') return;
  if (e.els.size || e.waiters.size) return;
  cancel(e);
}

function cancel(e, why) {
  if (e.state === 'queued') { unqueue(e); if (shelf.get(e.id) === e) shelf.delete(e.id); e.state = 'failed'; st.dropped++; count('images', 'drop'); }
  else if (e.state === 'loading' && e.ctrl) { e.ctrl.abort(); }
  for (const w of e.waiters) w.rej(abortErr(why)); e.waiters.clear();
}

/* ---------- the pool ---------- */
/* 6.0 (WP-13): while a finger or wheel is moving the page, only the photos ON screen load; the next ones wait a moment.
   speed.js calls hold() on touch/scroll; the queue restarts by itself when the hold ends. */
let holdUntil = 0, holdTimer = 0;
export function hold(ms = 220) {
  holdUntil = performance.now() + ms;
  if (!holdTimer) holdTimer = setTimeout(function again() { holdTimer = 0; if (performance.now() < holdUntil) holdTimer = setTimeout(again, 60); else pump(); }, ms + 20);
}

function pump() {
  const b = budget();
  const paused = b.paused || performance.now() < holdUntil;
  while (!stopped && running < b.fetch) {
    const e = take(paused);
    if (!e) break;
    start(e);
  }
}

function take(paused) {
  for (const lane of LANES) {
    if (paused && lane !== 'now') break;
    const q = queues[lane];
    while (q.length) {
      const e = q.shift();
      if (e.state !== 'queued') continue;
      // a tile of a page that was LEFT (not one still being built: pages make their tiles before they put them on screen)
      if (lane === 'now' && e.wantedAt < navAt && !e.waiters.size && e.els.size && ![...e.els].some(el => el.isConnected)) {
        e.els.clear(); if (shelf.get(e.id) === e) shelf.delete(e.id); e.state = 'failed'; st.dropped++; continue;
      }
      return e;
    }
  }
  return null;
}

async function start(e) {
  e.state = 'loading'; running++;
  e.ctrl = new AbortController();
  const g = gen, t0 = performance.now();
  try {
    const r = await fetch(path(e.tier, e.key), { cache: 'no-store', credentials: 'same-origin', signal: e.ctrl.signal, priority: e.lane === 'now' ? 'high' : 'low' });
    if (!r.ok) throw Object.assign(new Error('HTTP ' + r.status), { status: r.status });
    const blob = await r.blob();
    if (g !== gen || stopped) throw abortErr('locked');
    if (!/^image\//.test(blob.type)) throw new Error('not an image');
    reportFetch(performance.now() - t0, blob.size);
    e.url = URL.createObjectURL(blob); e.size = blob.size; e.state = 'ready'; e.usedAt = performance.now();
    bytes += blob.size; if (bytes > st.peak) st.peak = bytes;
    st.fetched++; count('images', 'fetch');
    for (const w of e.waiters) w.res(e.url); e.waiters.clear();
    for (const el of e.els) if (el.__want === e.id) show(el, e.url, e);
    e.els.clear();
    trim();
  } catch (err) {
    const aborted = err && err.name === 'AbortError';
    if (shelf.get(e.id) === e) shelf.delete(e.id);
    e.state = 'failed';
    if (aborted) { st.aborted++; count('images', 'abort'); } else { st.failed++; count('images', 'fail'); }
    for (const w of e.waiters) w.rej(err); e.waiters.clear();
    // a failed download (not a cancel, not a lock): the <img> loads the copy itself, exactly as in 4.x - nothing is lost
    if (!aborted && !stopped && g === gen && err.status !== 401 && err.status !== 403)
      for (const el of e.els) if (el.__want === e.id && el.isConnected) { el.__want = null; el.src = path(e.tier, e.key); st.fallback++; }
    e.els.clear();
  } finally {
    e.ctrl = null; running--;
    pump();
  }
}

/* ---------- the shelf: memory only, least recently used out first ---------- */
function inUse(e) {
  for (const el of e.shown) { if (!el.isConnected || el.getAttribute('src') !== e.url) e.shown.delete(el); }
  return e.shown.size > 0;
}
function trim() {
  const cap = budget().shelfMB * 1048576;
  if (bytes <= cap) return;
  const now = performance.now();
  for (const e of [...shelf.values()]) {
    if (bytes <= cap) break;
    if (e.state !== 'ready' || inUse(e) || now - (e.usedAt || 0) < FRESH) continue;
    shelf.delete(e.id); URL.revokeObjectURL(e.url); bytes -= e.size; e.url = null; e.state = 'failed';
    st.evicted++; count('images', 'evict');
  }
}

/** Everything goes: downloads aborted, blob: addresses revoked, the shelf emptied, every photo off the page.
 *  lock = true: new work is refused until the folder is opened again. */
export function wipe(reason = 'locked', lock = true) {
  if (lock) stopped = true;
  gen++; st.wiped++; count('images', 'wipe');
  for (const q of Object.values(queues)) q.length = 0;
  for (const e of shelf.values()) {
    if (e.ctrl) try { e.ctrl.abort(); } catch { }
    if (e.url) URL.revokeObjectURL(e.url);
    for (const w of e.waiters) w.rej(abortErr(reason));
    e.waiters.clear(); e.els.clear(); e.shown.clear(); e.url = null; e.state = 'failed';
  }
  shelf.clear(); bytes = 0; dropRegions();
  if (io) { io.disconnect(); io = null; }
  if (typeof document !== 'undefined')
    for (const el of document.querySelectorAll('img[data-src]')) {
      el.removeAttribute('src'); el.removeAttribute('srcset'); el.removeAttribute('data-src'); el.__want = null; el.__hub = null;
    }
}

/* 6.0 (WP-12): the part of one photo you have zoomed in on, at full detail. rect = {x,y,w,h} as fractions (0..1) of the picture.
   Memory only (a blob: address, revoked on lock or when the next region replaces it); same server only; the photo's key is checked. */
const regions = new Set();
export async function region(p, rect, px = 1600, signal) {
  if (stopped || !p || !KEY.test(p.key || '') || !rect) return null;
  const f = v => Math.max(0, Math.min(1, +v || 0)).toFixed(4);
  const x = +f(rect.x), y = +f(rect.y), w = Math.min(+f(rect.w), 1 - x), h = Math.min(+f(rect.h), 1 - y);
  if (!(w > 0.01 && h > 0.01)) return null;
  const myGen = gen;
  try {
    const res = await fetch('/z/' + p.key + '?x=' + x + '&y=' + y + '&w=' + w + '&h=' + h + '&px=' + Math.round(Math.min(2400, Math.max(256, px))), { credentials: 'same-origin', signal });
    if (!res.ok || myGen !== gen || stopped) return null;
    const blob = await res.blob();
    if (myGen !== gen || stopped) return null;
    const url = URL.createObjectURL(blob);
    regions.add(url);
    while (regions.size > 3) { const old = regions.values().next().value; regions.delete(old); URL.revokeObjectURL(old); }
    return url;
  } catch { return null; }
}
export function dropRegions() { for (const u of regions) URL.revokeObjectURL(u); regions.clear(); }

/** Numbers only (never a key or an address). */
export function stats() {
  let queued = 0; for (const q of Object.values(queues)) queued += q.length;
  return Object.assign({}, st, { shelf: [...shelf.values()].filter(e => e.state === 'ready').length, mb: +(bytes / 1048576).toFixed(2), running, queued, stopped, capMB: budget().shelfMB });
}

/* ---------- notices ---------- */
on('locked', d => wipe((d && d.reason) || 'locked', true));
on('session-ended', () => wipe('session-ended', true));
on('shutdown', () => wipe('shutdown', true));
on('reset', () => wipe('reset', false));                     // another folder was opened: forget the old one's photos
on('opened', () => { stopped = false; gen++; });
on('visible', () => pump());
onChange(() => { trim(); pump(); });
if (typeof addEventListener !== 'undefined')
  // leaving a page: downloads that only that page wanted are dropped / aborted (a tile still on screen keeps its own)
  addEventListener('hashchange', ev => {
    navAt = ev && ev.timeStamp ? ev.timeStamp : performance.now();
    setTimeout(() => {
      for (const e of [...shelf.values()]) {
        if (e.state !== 'queued' && e.state !== 'loading') continue;
        for (const el of e.els) if (!el.isConnected) e.els.delete(el);
        if (!e.els.size && e.wantedAt < navAt) cancel(e, 'left');
      }
      pump();
    }, 0);
  });
