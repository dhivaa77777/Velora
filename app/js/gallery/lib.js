/* Velora - js/gallery/lib.js: the open folder's photo library.
     load()          reads /api/library (waits while the folder is still being read)
     keep-alive      a ping every 5 s keeps the folder open while Velora shows it; a change on disk refreshes the
                     library (new photos join their muse at the FRONT); when the folder locks every photo is wiped
     order           each muse is dealt in a random order that stays while you move around (Shuffle deals again)
     favourites      kept in the folder (.velora), the same on the laptop and on paired phones
   A photo is { key, w, h, t (taken, ms), c (colour), muse } - never a file name or a path. */
import { get, post } from '../core/api.js';
import { signal } from '../core/lifecycle.js';
import { ready } from '../core/images.js';

export const S = { lib: null, muses: [], byName: new Map(), byKey: new Map(), favs: new Set(), dups: [], locked: false, loading: false };
const listeners = new Set();
export function on(fn) { listeners.add(fn); return () => listeners.delete(fn); }
// a snapshot: a listener added while this runs (a page redrawing itself) must not be called in the same round
function emit(what, info) { for (const fn of [...listeners]) { try { fn(what, info); } catch (e) { console.error(e); } } }

/* ---------- random order (kept for this tab) ---------- */
let seed = +sessionStorage.getItem('velora.seed') || newSeed();
function newSeed() { const s = (Math.random() * 4294967296) >>> 0 || 1; try { sessionStorage.setItem('velora.seed', s); } catch { } return s; }
function rng(a) { return () => { a |= 0; a = a + 0x6D2B79F5 | 0; let t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
/** A person's name never goes into an address (browser history can be synced to an online account): a short code instead. */
export function ref(name) { return 'm' + hash(name).toString(16).padStart(8, '0'); }
function hash(s) { let x = 2166136261; for (let i = 0; i < s.length; i++) x = Math.imul(x ^ s.charCodeAt(i), 16777619); return x >>> 0; }
export function shuffle(arr, r = Math.random) { const a = arr.slice(); for (let i = a.length - 1; i > 0; i--) { const j = Math.floor(r() * (i + 1)); [a[i], a[j]] = [a[j], a[i]]; } return a; }
let dealt = new Map();
/* 6.0: ONE rule decides which photos the pages see (the filters, the tucked-away shelf). null = nothing is hidden, exactly as 5.2.3.
   allPhotos() / photosOf() answer through it, so every page that uses them follows it without changes. The photos themselves are
   never changed or removed - the rule only chooses what a page is handed. */
let vis = null, shown = new Map();
export function setVisibility(fn) {
  const next = typeof fn === 'function' ? fn : null;
  if (next === null && vis === null) return;                       // still nothing hidden: nothing to redo
  vis = next;
  shown = new Map(); allCache = null;
  emit('filter');
}
export const visible = p => !vis || vis(p);
export function photosOf(m) {
  const k = m.name + ':' + seed;
  if (!dealt.has(k)) dealt.set(k, shuffle(m.photos, rng(seed ^ hash(m.name))));
  const all = dealt.get(k);
  if (!vis) return all;
  if (!shown.has(k)) shown.set(k, all.filter(vis));
  return shown.get(k);
}
let allCache = null, museOrderCache = null;
// 4.5.2 (owner's rule): the Contact Sheet folder is for the Muses section ONLY - allPhotos() is what Play all, the Wall, Favourites, the home page and every
// new page use, so it never contains a Contact Sheet photo. (Its own Muse page reads the folder directly with photosOf.)
export function allPhotos() { if (!allCache) { const l = shuffle(S.muses.filter(m => !SHEET.test(m.name || '')).flatMap(m => m.photos), rng(seed ^ 0x5eed)); allCache = vis ? l.filter(vis) : l; } return allCache; }
/** The "Contact Sheet" folder (photos that are grids of many small photos): kept in the gallery and the grid, but never dealt
 *  into Swipe, Feed or Orbit - there a whole sheet is just a tiny crowd. */
const SHEET = /^contact[ _-]*sheets?$/i;
export const isSheet = m => !!m && SHEET.test(m.name || m.muse || '');
export const noSheets = list => list.filter(p => !SHEET.test(p.muse));
export function museOrder() { if (!museOrderCache) museOrderCache = shuffle(S.muses, rng(seed ^ 0xa11)); return museOrderCache; }
export function reshuffle() { seed = newSeed(); dealt = new Map(); shown = new Map(); allCache = null; museOrderCache = null; emit('shuffle'); }

/* ---------- reading the library ---------- */
function index(d) {
  S.lib = d; S.byName = new Map(); S.byKey = new Map();
  S.muses = d.muses.map(m => {
    const muse = { name: m.name, photos: m.photos.map(([key, w, h, t, c]) => ({ key, w, h, t, c, muse: m.name })) };
    S.byName.set(m.name, muse); S.byName.set(ref(m.name), muse);
    for (const p of muse.photos) S.byKey.set(p.key, p);
    return muse;
  });
  S.favs = new Set(d.favs || []);
  S.dups = (d.dups || []).map(g => g.map(k => S.byKey.get(k)).filter(Boolean)).filter(g => g.length > 1);
  allCache = null; museOrderCache = null; shown = new Map();
}

export async function load(progress) {
  if (S.lib && !S.locked) return S.lib;
  S.locked = false; S.loading = true;
  for (;;) {
    const d = await get('/api/library');
    if (!d.loading) { index(d); dealt = new Map(); break; }
    if (progress) progress(d.scanned || 0);
    await new Promise(r => setTimeout(r, 450));
  }
  S.loading = false;
  signal('opened');                                                    // 5.0: the Image Hub may fetch photos again
  migrateOldFavourites();
  startKeepAlive();
  return S.lib;
}

async function refresh() {
  let d;
  try { d = await get('/api/library'); } catch (e) { if (e.status === 401) lockDown('library-401'); return; }
  if (d.loading || !S.lib || d.v === S.lib.v) return;
  const seen = new Set(S.byKey.keys());
  const before = new Map([...dealt]);
  index(d);
  let added = 0, removed = 0;
  for (const k of S.byKey.keys()) if (!seen.has(k)) added++;
  for (const k of seen) if (!S.byKey.has(k)) removed++;
  // keep each muse's dealt order; new photos join at the front, removed ones leave
  dealt = new Map();
  for (const m of S.muses) {
    const k = m.name + ':' + seed, old = before.get(k);
    if (!old) continue;
    const fresh = m.photos.filter(p => !seen.has(p.key));
    dealt.set(k, fresh.concat(old.map(p => S.byKey.get(p.key)).filter(Boolean)));
  }
  emit('change', { added, removed });
}

/* ---------- keep-alive + lock-down ---------- */
let timer = null, misses = 0, pinging = false, lastInput = Date.now();
for (const ev of ['pointerdown', 'keydown', 'wheel', 'touchstart', 'scroll']) addEventListener(ev, () => { lastInput = Date.now(); }, { passive: true, capture: true });
function startKeepAlive() {
  if (timer) return;
  const ping = async () => {
    if (S.locked || pinging) return;
    pinging = true;
    // "active" only while the page is on screen AND someone touched / scrolled / typed in the last minute: a page left
    // open (or a phone in a pocket) never keeps the folder from auto-locking
    const active = !document.hidden && Date.now() - lastInput < 60000 ? 1 : 0;
    try {
      const d = await get('/api/ping?active=' + active);
      misses = 0;
      if (S.lib && d.v != null && d.v !== S.lib.v) refresh();                // photos added / removed, favourites, warm-up done
      else if (S.lib && d.warm && String(d.warm) !== String(S.lib.warm)) { S.lib.warm = d.warm; emit('change', { added: 0, removed: 0 }); }   // progress only: no download
    } catch (e) { if (e.status === 401) lockDown('ping-401'); else if (++misses >= 2) lockDown('ping-missed'); }
    finally { pinging = false; }
  };
  timer = setInterval(ping, 5000);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) ping(); });
}

/** Another folder was opened: forget this library quietly (its photos leave the page). */
export function reset() {
  clearInterval(timer); timer = null;
  for (const img of document.querySelectorAll('img[data-photo]')) img.removeAttribute('src');
  signal('reset');                                                     // 5.0: the Image Hub forgets the old folder's photos
  S.lib = null; S.muses = []; S.byName = new Map(); S.byKey = new Map(); S.favs = new Set(); S.dups = []; S.forId = null;
  dealt = new Map(); allCache = null; museOrderCache = null;
}

/** The folder locked: every photo leaves the page at once. */
export function lockDown(reason = 'locked') {
  if (S.locked) return;
  S.locked = true; clearInterval(timer); timer = null;
  import('../sound/player.js').then(m => m.earcon('lock')).catch(() => { });
  for (const img of document.querySelectorAll('img[data-photo]')) { img.removeAttribute('src'); img.removeAttribute('srcset'); }
  S.lib = null; S.muses = []; S.byName = new Map(); S.byKey = new Map(); S.favs = new Set(); S.dups = []; dealt = new Map(); allCache = null; museOrderCache = null;
  if (document.fullscreenElement) try { document.exitFullscreen(); } catch { }
  emit('locked');
  signal('locked', { reason });                                       // 5.0: the Image Hub, tasks and pages clean up too
}

/* ---------- favourites (in the folder) ---------- */
export const isFav = p => !!p && S.favs.has(p.key);
export function favPhotos() { return allPhotos().filter(isFav); }
export async function toggleFav(p) {
  if (!p) return false;
  const on = !S.favs.has(p.key);
  if (on) S.favs.add(p.key); else S.favs.delete(p.key);
  emit('fav', p);
  if (on) import('../sound/player.js').then(m => m.earcon('love')).catch(() => { });
  try { await post('/api/favs', { key: p.key, on: on ? '1' : '0' }); }
  catch (e) { if (on) S.favs.delete(p.key); else S.favs.add(p.key); emit('fav', p); throw e; }
  return on;
}

/** Favourites the old Muse app kept in this browser move into the folder, once. */
async function migrateOldFavourites() {
  let old;
  try { old = JSON.parse(localStorage.getItem('muse.favs') || 'null'); } catch { old = null; }
  if (!old || typeof old !== 'object') return;
  const keys = Object.keys(old).filter(k => /^[0-9a-f]{12}$/.test(k) && S.byKey.has(k) && !S.favs.has(k));
  try {
    if (keys.length) { await post('/api/favs', { keys: keys.join(','), on: '1' }); keys.forEach(k => S.favs.add(k)); emit('fav'); }
    localStorage.removeItem('muse.favs');
  } catch { /* try again next time */ }
}

/* ---------- pictures: always sharp, never larger than needed; the original wherever it matters ---------- */
/** Which copy a box of this CSS width needs on this screen (t 480, g 1000, m 1800, o = the original). */
export function tierFor(cssWidth) {
  const px = cssWidth * (devicePixelRatio || 1);
  return px <= 470 ? 't' : px <= 980 ? 'g' : px <= 1750 ? 'm' : 'o';
}
// 5.0: a copy the Image Hub already holds in memory (this size or sharper) is used at once; otherwise the address as in 4.x
// (originals 'o' are never taken from memory: the viewer always loads the file itself)
export const src = (tier, p) => ready(tier, p) || '/' + tier + '/' + p.key;
export const display = name => name === 'Unsorted' ? 'Unsorted' : name;
export const enc = s => encodeURIComponent(s);
