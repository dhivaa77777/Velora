/* Velora - js/core/router.js: every view has an address (#/vault/<id>, #/gallery/muse/<name>/@<photo>, ...), so
   refresh, back and forward always restore it. Views are loaded on first use. "live" views redraw when Velora's
   status changes. A view may clean up after itself (onLeave) and may take over its own address changes (handles). */
import { onPhone } from './env.js';
import { clear } from './dom.js';
import { subscribe, state, isPhone } from './store.js';

const routes = [
  [/^#\/?$/, 'home'], [/^#\/home$/, 'home'],
  [/^#\/vault$/, 'vault'], [/^#\/vault\/([0-9a-f]{16})$/, 'folder'],
  [/^#\/activity$/, 'activity'], [/^#\/activity\/([0-9a-f]{16})$/, 'activity'],
  [/^#\/devices$/, 'devices'], [/^#\/beam$/, 'beam'], [/^#\/settings$/, 'settings'], [/^#\/settings\/([a-z-]+)$/, 'settings'], [/^#\/protect$/, 'protect'],
  [/^#\/gallery(\/.*)?$/, 'gallery'], [/^#\/atelier(\/.*)?$/, 'atelier']
];
const SECTION = { home: 'home', vault: 'vault', folder: 'vault', activity: 'activity', devices: 'devices', beam: 'beam', beamhold: 'gallery', settings: 'settings', protect: 'vault', gallery: 'gallery', atelier: 'atelier' };

/** 6.3 (Beam): while a transfer runs the phone's gallery is not available (the laptop keeps the hotspot for the transfer): a hold page stands in for it. */
const held = () => isPhone() && !!(state.status && state.status.beam && state.status.beam.running);

let outlet, current = null, currentKey = '', leaving = [];

/** Runs fn when the current view goes away (timers, listeners, observers). */
export function onLeave(fn) { leaving.push(fn); }
function leave() { const l = leaving; leaving = []; for (const fn of l) { try { fn(); } catch (e) { console.error(e); } } }

/** 5.0: a page may hold the way out (Settings asks "Leave without saving?"): fn(event) returns true when it took over. */
let guard = null;
export function guardLeave(fn) { guard = fn; }

export function start(el) {
  outlet = el;
  addEventListener('hashchange', e => {
    if (guard && guard(e)) return;
    const hash = location.hash || '#/';
    if (current && current.mod.handles && current.mod.handles(hash)) { currentKey = hash; return; }
    show(true);
  });
  subscribe(() => {
    if (current && (current.name === 'gallery' || current.name === 'beamhold') && (current.name === 'beamhold') !== held()) { show(false); return; }   // the hold starts / lifts
    if (current && current.live) draw(false);
  });
  show(false);
}

export function go(hash) { if (location.hash !== hash) location.hash = hash; else show(true); }
/** Redraws the current view from scratch (e.g. after the gallery's library changed). */
export function redraw() { draw(false); }

async function show(focus) {
  const hash = location.hash || '#/';
  let name = 'home', params = [];
  for (const [re, n] of routes) { const m = re.exec(hash); if (m) { name = n; params = m.slice(1); break; } }
  // a phone shows only the gallery (and its own appearance settings); everything else stays on the laptop
  if (onPhone() && name !== 'gallery' && name !== 'settings' && name !== 'beam' && name !== 'atelier') { location.replace('#/gallery'); return; }
  if (name === 'gallery' && held()) name = 'beamhold';
  const mod = await import('../views/' + name + '.js');
  // 7.2.0 (owner): picking another Settings item only changes what is on the right - the page does not fade out and in again as if it reloaded
  const within = name === 'settings' && !!current && current.name === 'settings' && !isPhone();
  leave();
  current = { mod, params, live: !!mod.live, name, drawn: within };
  currentKey = hash;
  document.documentElement.dataset.section = SECTION[name] || name;   // 5.2.3: lets CSS know the section (the copyright line is not shown in the gallery)
  for (const a of document.querySelectorAll('[data-section]')) { if (a.dataset.section === SECTION[name]) a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current'); }
  draw(focus);
  if (!mod.keepsScroll) scrollTo(0, 0);
}

const motionOn = () => { const m = document.documentElement.dataset.motion; return m === 'on' || (m !== 'off' && !matchMedia('(prefers-reduced-motion: reduce)').matches); };
/** cards, tiles and photos of a page you arrive on rise in one after the other (the first 28 only; the rest are simply there) */
function stagger() {
  if (!motionOn()) return;
  const els = outlet.querySelectorAll('.mgrid > *, .wall-grid > *, .t-grid > *, .grid > *, .fcard, .card');
  for (let i = 0; i < els.length && i < 28; i++) { els[i].style.setProperty('--i', i); els[i].classList.add('rise'); }
}
function draw(focus) {
  if (!current) return;
  const key = currentKey;
  const y = scrollY;
  // a live redraw keeps keyboard focus where it was (same position among the page's controls)
  const sel = 'button, [href], input, select, [tabindex]:not([tabindex="-1"])';
  const before = [...outlet.querySelectorAll(sel)].indexOf(document.activeElement);
  const onHeading = !focus && document.activeElement && document.activeElement.tagName === 'H1' && outlet.contains(document.activeElement);
  if (!focus) leave();
  const view = current.mod.render(current.params);
  if (key !== currentKey) return;
  // the page's entrance (fade + rise) plays when you ARRIVE on it, never when it updates in place - otherwise every
  // update made the whole page vanish and fade back in (it looked like blinking / reloading)
  if (current.drawn && view && view.classList) view.classList.add('no-enter');
  current.drawn = true;
  const finish = () => {
    if (!focus && before >= 0) { const again = outlet.querySelectorAll(sel)[before]; if (again) again.focus({ preventScroll: true }); }
    const h1 = outlet.querySelector('h1');
    // on the phone the title is always just "Velora": a browser may sync its history (titles) to an online account
    document.title = onPhone() ? 'Velora' : (h1 && current.name !== 'home' ? h1.textContent + ' · ' : '') + 'Velora';
    if ((focus || onHeading) && h1) { h1.setAttribute('tabindex', '-1'); h1.focus({ preventScroll: true }); }   // a live update keeps focus on the heading too
    else if (!focus) scrollTo(0, y);
  };
  const swap = () => { clear(outlet).append(view); if (arriving) stagger(); finish(); };
  const arriving = focus && !view.classList.contains('no-enter');
  swap();                                              // the page's own entrance (fade + rise, and the staggered cards) plays on arrival; no View-Transition snapshot is taken, so a busy page can never stall
}
