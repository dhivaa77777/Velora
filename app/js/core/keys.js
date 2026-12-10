/* Velora - js/core/keys.js: the side bar (hide / show, remembered), full screen, the keys everywhere (as Muse had
   them) and the "?" list of keys. Photos can't be saved by right-click or dragged out: saving goes through the
   Save button, as it always did in Muse. */
import { h, icon } from './dom.js';
import { show } from './dialogs.js';
import { viewOn } from '../gallery/modes.js';
import { typingNow } from './effects.js';

const RAIL_KEY = 'velora.rail';
const store = { get: k => { try { return localStorage.getItem(k); } catch { return null; } }, set: (k, v) => { try { localStorage.setItem(k, v); } catch { } } };

/* ---------- side bar ---------- */
export function railHidden() { return document.documentElement.dataset.rail === 'hidden'; }
export function setRail(hidden) {
  document.documentElement.dataset.rail = hidden ? 'hidden' : 'shown';
  store.set(RAIL_KEY, hidden ? 'hidden' : 'shown');
  for (const b of document.querySelectorAll('[data-rail-toggle]')) { b.setAttribute('aria-pressed', String(hidden)); b.title = hidden ? 'Show the side bar ( [ )' : 'Hide the side bar ( [ )'; }
}
export function toggleRail() { setRail(!railHidden()); }
export function railButton(cls) {
  return h('button.btn.ghost.sm.rail-toggle' + (cls || ''), { type: 'button', 'data-rail-toggle': '', 'aria-label': 'Hide or show the side bar', onclick: toggleRail }, icon('sidebar'));
}

/* ---------- full screen ----------
   In Velora's own window the WINDOW goes full screen (no frame, over the taskbar): the page asks it directly, because
   WebView2 refuses a page's own full-screen request there. In a browser or on the phone: the browser's full screen. */
const host = window.chrome && window.chrome.webview;
let hostFull = false;
if (host) host.addEventListener('message', e => {
  const d = e.data || {};
  if (typeof d.full === 'boolean') { hostFull = d.full; document.documentElement.classList.toggle('is-full', hostFull); }
});
export function isFull() { return host ? hostFull : !!document.fullscreenElement; }
export function toggleFull(want) {
  const on = typeof want === 'boolean' ? want : !isFull();
  if (host) { host.postMessage({ kind: 'fullscreen', on }); return; }
  try { if (!on && document.fullscreenElement) document.exitFullscreen(); else if (on && !document.fullscreenElement) document.documentElement.requestFullscreen({ navigationUI: 'hide' }); } catch { }
}
export function fullButton(cls) {
  return h('button.btn.ghost.sm' + (cls || ''), { type: 'button', 'aria-label': 'Full screen (F11)', title: 'Full screen (F11)', onclick: () => toggleFull() }, icon('fullscreen'));
}

/* ---------- the list of keys ---------- */
const KEYS = [
  ['?', 'This list of keys'], ['[', 'Hide / show the side bar'], ['F11', 'Full screen'],
  ['H', 'Gallery home'], ['W', 'The Wall'], ['C', 'The Canvas (Windows)'], ['O', 'Orbit (when switched on in Settings)'], ['T', 'Timeline'], ['V', 'Favourites'],
  ['S', 'Surprise: a random muse'], ['R', 'Shuffle: deal a new random order'], ['P', 'Play the reel (on a muse page)'], ['B', 'Memory book (her own book on a muse page)'],
  ['← →', 'Previous / next photo'], ['Space', 'Play / pause (viewer, reel)'], ['Double-click, wheel, + −', 'Zoom in the viewer (drag to move)'],
  ['1–9', 'Looks in the viewer'], ['L', 'Favourite the photo (heart)'], ['M', 'Music on / off (everywhere)'], ['D', 'Save the photo'], ['I', 'Photo info'], ['F', 'Viewer full screen'], ['Esc', 'Close']];

let keysBox = null;
export function showKeys() {
  if (document.querySelector('.keys-help')) return;
  // 5.0: shown by the one dialog system (same look as every box; a lock closes it)
  const box = keysBox = show(h('div', { 'aria-label': 'Keys' }, h('h2', 'Keys'),
    h('dl.keys', KEYS.map(([k, d]) => [h('dt', h('kbd', k)), h('dd', d)])),
    h('p.small.muted', 'Looks only change how photos appear here. Saving gives you the original file.'),
    h('div.row', { style: { justifyContent: 'flex-end', marginTop: '16px' } }, h('button.btn.primary', { type: 'button', onclick: () => box.close() }, 'Got it'))));
  box.scrim.classList.add('keys-help');
}

/* ---------- keys everywhere (not while typing, not with Ctrl/Alt, not while a viewer / reel / story is open) ---------- */
export function startKeys(actions) {
  addEventListener('keydown', e => {
    if (e.key === 'F11') { e.preventDefault(); toggleFull(); return; }
    if (e.ctrlKey || e.metaKey || e.altKey || /INPUT|SELECT|TEXTAREA/.test(e.target.tagName) || e.target.isContentEditable) return;
    if (e.key === 'Escape' && host && hostFull && !document.querySelector('.viewer, .reel, .st-view, .scrim')) { toggleFull(false); return; }
    if (document.querySelector('.viewer, .reel, .st-view, .scrim')) { if (e.key === 'Escape' && keysBox && !keysBox.dlg.contains(e.target)) keysBox.close(); return; }
    if (e.key.length === 1 && typingNow()) return;                      // 6.1: a name is being typed - its letters are not shortcuts
    const k = e.key.length === 1 ? e.key.toLowerCase() : e.key;
    const hash = location.hash || '#/';
    const go = to => { if (location.hash !== to) location.hash = to; };
    if (e.key === '?') showKeys();
    else if (k === '[') toggleRail();
    else if (k === 'h') go('#/gallery');
    else if (k === 'w' || k === 'o' || k === 'c' || k === 't' || k === 'v') {          // each way to look at the gallery, only while it is switched on in Settings
      const page = { w: 'wall', o: 'orbit', c: 'canvas', t: 'timeline', v: 'favs' }[k];
      if (viewOn(page)) go('#/gallery/' + page); else return;
    }
    else if (k === 's') actions.surprise(e);
    else if (k === 'r') { if (hash.startsWith('#/gallery') && !hash.startsWith('#/gallery/reel')) actions.shuffle(e); else return; }
    else if (k === 'b') { if (!viewOn('book')) return; const m = /^#\/gallery\/muse\/([^/]+)$/.exec(hash); go('#/gallery/book' + (m ? '/' + m[1] : '')); }
    else if (k === 'p') { const m = /^#\/gallery\/muse\/([^/]+)$/.exec(hash); if (m) go('#/gallery/reel/' + m[1]); else return; }
    else return;
    e.preventDefault();
  });
  // photos are for looking at here: no "Save image as" and no dragging them out (use Save, D)
  document.addEventListener('contextmenu', e => { if (e.target.tagName === 'IMG') e.preventDefault(); });
  document.addEventListener('dragstart', e => { if (e.target.tagName === 'IMG') e.preventDefault(); });
  document.addEventListener('fullscreenchange', () => document.documentElement.classList.toggle('is-full', isFull()));
}

export function applyRail() { document.documentElement.dataset.rail = store.get(RAIL_KEY) === 'hidden' ? 'hidden' : 'shown'; }
