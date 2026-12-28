/* Velora - js/core/prefs.js (5.0 Settings Manager): the ONE place that reads, checks, saves and migrates this device's
   preferences (localStorage "velora.prefs", the same key and format as 4.x, so nothing a device has chosen is lost).
   Known keys are checked against their allowed values (a wrong value falls back to its default); keys it does not know
   are kept exactly as they are. Nothing here is a secret: no password, folder name or photo is ever stored here. */

const KEY = 'velora.prefs';
const ONOFF = ['on', 'off'];
/** Allowed values of the known keys (the first is the default). Earlier owner rule: the only themes are System, Dark, Light. */
export const SCHEMA = {
  theme: ['system', 'dark', 'light'],
  motion: ['system', 'on', 'off'],
  text: ['1', '1.125', '1.25'],
  shake: ONOFF,
  glacier: ['off', 'on'],
  neon: ['off', 'on'],                                 // 5.0 Neon add-on (mixes with Glacier and with Dark / Light)
  accent: ['veil', 'jade', 'red', 'blue', 'amber', 'pink'],   // 5.1 accent colour (css/theme/accent.css); Veil = Velora's own
  orbit: ONOFF,
  terra_look: ['theme', 'ocean', 'earth', 'night', 'sunset'],   // 7.0.0 Terra: what shows between the photos (the default follows the theme colour)
  app_float: ['off', 'on'],                            // 7.2.0 Android app: the floating window for a photo or slideshow (default off)
  terra_names: ['off', 'on'],                          // 7.1.0 Terra: names on the globe (default off: the photos alone, nothing hides them)
  terra_size: ['grand', 'compact'],                    // 7.0.0 Terra: Grand (up to 120 photos, the default) or Compact (up to 200)
  canvas_layout: ['people', 'time', 'colour'],
  songs_analyse: ONOFF,                                // 6.4 My songs: listen to new songs by itself and let the Beat reel use what was heard (default on)
  assist_calm: ONOFF,                                  // 5.0 Phone Assist: low battery / Data Saver -> calmer effects (default on)
  anim: ['full', 'gentle', 'off'],                     // 6.0 Animation level for every Effect (absent = Full on a PC, Gentle on a phone; see core/features.js)
  datasaver: ['auto', 'on', 'off']                     // 6.0 phone: smaller photos on a slow link (absent = auto)
};
const ONOFF_PREFIX = /^(view|tool|feat)_[a-z0-9_]+$/;       // gallery pages and tools: on/off each (modes.js); 6.0: feat_ = the switch registry (features.js)
/** 5.1: the accent colours for Settings - [value, name, swatch (the Dark trio as a gradient)]. Veil is first (the default). */
export const ACCENTS = [
  ['veil', 'Veil', 'linear-gradient(135deg, #ffb3dc, #b89cff 50%, #7cc0ff)'],
  ['jade', 'Jade', 'linear-gradient(135deg, #a6f5c9, #3ddcb4 50%, #5cb6ff)'],
  ['red', 'Red', 'linear-gradient(135deg, #ffb020, #ff5c70 50%, #ff8fb8)'],
  ['blue', 'Blue', 'linear-gradient(135deg, #7cf2ff, #5cb6ff 50%, #9aa5ff)'],
  ['amber', 'Amber', 'linear-gradient(135deg, #ff8f73, #ffc247 50%, #ffe066)'],
  ['pink', 'Pink', 'linear-gradient(135deg, #ffb3dc, #ff6fb5 50%, #c49cff)']
];
export const DEFAULTS = { theme: 'system', motion: 'system', text: '1' };   // what prefs() always contained in 4.x

const listeners = new Set();
/** Called with (prefs, changedKeys) after every save. Returns a function that stops listening. */
export function onChange(fn) { listeners.add(fn); return () => listeners.delete(fn); }

/** Checks one value; returns the value to keep (the default when it is not allowed, undefined = drop it). */
export function check(k, v) {
  if (SCHEMA[k]) return SCHEMA[k].includes(v) ? v : (k in DEFAULTS ? DEFAULTS[k] : undefined);
  if (ONOFF_PREFIX.test(k)) return ONOFF.includes(v) ? v : undefined;
  return v;                                            // unknown key: kept as it is (upgrade, never lose a setting)
}

/** A clean copy of any stored object: known keys checked, unknown keys kept, the defaults filled in. */
export function validate(raw) {
  const out = Object.assign({}, DEFAULTS);
  if (raw && typeof raw === 'object' && !Array.isArray(raw)) for (const [k, v] of Object.entries(raw)) {
    const c = check(k, v);
    if (c !== undefined) out[k] = c; else if (k in DEFAULTS) out[k] = DEFAULTS[k];
  }
  return out;
}

function read() { try { return JSON.parse(localStorage.getItem(KEY) || '{}'); } catch { return {}; } }
function write(p) { try { localStorage.setItem(KEY, JSON.stringify(p)); } catch { /* private mode: still applied for now */ } }

/** All preferences (always a fresh object, safe to change). */
export function all() { return validate(read()); }
export function get(k) { return all()[k]; }

/** Saves several keys at once (one write, one notice); returns the new preferences. */
export function setMany(obj) {
  const p = all(), changed = [];
  for (const [k, v] of Object.entries(obj || {})) {
    const c = check(k, v);
    if (c === undefined) continue;
    if (p[k] !== c) { p[k] = c; changed.push(k); }
  }
  if (changed.length) { write(p); for (const fn of [...listeners]) { try { fn(p, changed); } catch (e) { console.error(e); } } }
  return p;
}
export function set(k, v) { return setMany({ [k]: v }); }

/** Puts keys back to their defaults (all known keys when none are named). Other keys stay. */
export function reset(keys) {
  const p = read(), list = keys || Object.keys(SCHEMA);
  for (const k of list) delete p[k];
  write(p);
  const now = all();
  for (const fn of [...listeners]) { try { fn(now, list); } catch (e) { console.error(e); } }
  return now;
}

/**
 * Unsaved changes for a Settings page: draft.set(k, v), draft.value(k), draft.dirty(), draft.save(), draft.discard().
 * Switching a value back to what is saved removes it from the draft (no false "unsaved changes").
 */
export function draft() {
  const d = new Map();
  return {
    set(k, v) { const c = check(k, v); if (c === undefined) return; if (c === get(k)) d.delete(k); else d.set(k, c); },
    value(k) { return d.has(k) ? d.get(k) : get(k); },
    dirty() { return d.size > 0; },
    keys() { return [...d.keys()]; },
    save() { const r = setMany(Object.fromEntries(d)); d.clear(); return r; },
    discard() { d.clear(); }
  };
}

/** One-time tidy of the stored object (run at start): known keys with values that are not allowed are corrected. */
export function migrate() {
  const raw = read(), clean = validate(raw);
  // only rewrite when something really changed (no write on every start)
  const same = Object.keys(raw).length === Object.keys(clean).length && Object.entries(clean).every(([k, v]) => raw[k] === v);
  if (!same && Object.keys(raw).length) write(clean);
  return clean;
}
