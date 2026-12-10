/* Velora - js/core/effects.js (6.0, Phase 3b): the small page effects, each behind its Settings switch (core/features.js) and
   every one silenced by Animation level "Off", Motion off / reduced motion, and the calm battery level (features.effect()).
     reveal    photos rise softly into view as they scroll in      (CSS scroll-driven animation; html[data-fx-reveal])
     glow      the photo's own colour glows behind the viewer      (CSS, uses --photo set by gallery/fx.js tint(); html[data-fx-glow])
     tilt      the phone's tilt leans canvases a little            (phone only; off by default; html[data-fx-tilt])
     gridzoom  Ctrl + wheel resizes the photo grid smoothly       (grid size is kept on this device only)
   Nothing is fetched, stored (except the grid size) or sent. */
import { effect, featOn } from './features.js';
import * as Prefs from './prefs.js';
import { onChange } from './resources.js';

const KEY = 'velora.gridmin';
let tiltOn = false;

function flags() {
  const r = document.documentElement.dataset;
  const set = (k, on) => { if (on) r[k] = '1'; else delete r[k]; };
  set('fxReveal', effect('reveal') > 0);
  set('fxGlow', effect('glow') > 0);
  set('fxShow', effect('showplus') > 0);
  const t = effect('tilt') > 0;
  set('fxTilt', t);
  if (t && !tiltOn) { tiltOn = true; addEventListener('deviceorientation', tiltMove, { passive: true }); }
  if (!t && tiltOn) { tiltOn = false; removeEventListener('deviceorientation', tiltMove); document.documentElement.style.removeProperty('--tilt-x'); document.documentElement.style.removeProperty('--tilt-y'); }
  applyGrid();
}
function tiltMove(e) {
  const x = Math.max(-1, Math.min(1, (e.gamma || 0) / 30)), y = Math.max(-1, Math.min(1, ((e.beta || 0) - 40) / 30));
  const s = document.documentElement.style; s.setProperty('--tilt-x', x.toFixed(3)); s.setProperty('--tilt-y', y.toFixed(3));
}
function applyGrid() {
  const s = document.documentElement.style;
  let v = 0; try { v = +localStorage.getItem(KEY) || 0; } catch { }
  if (featOn('gridzoom') && v >= 110 && v <= 420) s.setProperty('--tile-min', v + 'px'); else s.removeProperty('--tile-min');
}
function wheel(e) {
  if (!e.ctrlKey || !featOn('gridzoom') || !e.target.closest || !e.target.closest('.mgrid, .g-grid')) return;
  e.preventDefault();
  const cur = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--tile-min')) || 200;
  const v = Math.round(Math.max(110, Math.min(420, cur * (e.deltaY > 0 ? 0.9 : 1.1))));
  try { localStorage.setItem(KEY, String(v)); } catch { }
  document.documentElement.style.setProperty('--tile-min', v + 'px');
}
/* 6.1 (WP-34): three grid densities with one button, the same size the Ctrl + wheel zoom keeps on this device. */
export const DENSITIES = [['Compact', 140], ['Comfortable', 200], ['Large', 300]];
export function densityNow() {
  let v = 0; try { v = +localStorage.getItem(KEY) || 0; } catch { }
  let best = 1, d = 1e9; DENSITIES.forEach(([, n], i) => { const x = Math.abs((v || 200) - n); if (x < d) { d = x; best = i; } });
  return best;
}
/** Sets one of the three sizes (0 Compact, 1 Comfortable, 2 Large) for every page. Tells the open page (a muse keeps its own S / M / L, the filter bar its label). */
export function setDensity(i) {
  i = Math.max(0, Math.min(DENSITIES.length - 1, i | 0)); const v = DENSITIES[i][1];
  try { localStorage.setItem(KEY, String(v)); } catch { }
  document.documentElement.style.setProperty('--tile-min', v + 'px');
  try { window.dispatchEvent(new CustomEvent('velora-density', { detail: { index: i, name: DENSITIES[i][0] } })); } catch { }
  return DENSITIES[i][0];
}
export function cycleDensity() { return setDensity((densityNow() + 1) % DENSITIES.length); }

/* 6.1 (WP-34): type-to-jump. Type the first letters of a name on a gallery page and the matching tile gets the focus. */
let typed = '', typedAt = 0;
/** The letters that are keyboard shortcuts of the gallery (core/keys.js): they keep working, so a name cannot START with one of them. */
const SHORTCUT_KEYS = 'hwoctvsrbp[';
/** True while a name is being typed (a letter in the last second): the shortcut keys then belong to the name, not to the shortcuts. */
export const typingNow = () => !!typed && Date.now() - typedAt < 900 && featOn('typejump') && /^#\/gallery/.test(location.hash);
function jump(e) {
  if (!featOn('typejump') || e.ctrlKey || e.metaKey || e.altKey || e.key.length !== 1 || e.key === ' ') return;
  if (!typingNow() && SHORTCUT_KEYS.includes(e.key.toLowerCase())) return;                 // a shortcut, not the start of a name
  const t = e.target, tag = (t && t.tagName) || '';
  if (/input|select|textarea/i.test(tag) || (t && t.isContentEditable) || document.querySelector('.scrim, .viewer')) return;
  if (!/^#\/gallery/.test(location.hash)) return;
  const now = Date.now(); typed = (now - typedAt > 900 ? '' : typed) + e.key.toLowerCase(); typedAt = now;
  const tiles = [...document.querySelectorAll('main a.muse, main .g-tile a, main a.person')];
  const hit = tiles.find(a => (a.textContent || '').trim().toLowerCase().startsWith(typed)) || tiles.find(a => (a.textContent || '').toLowerCase().includes(typed));
  if (hit) { e.preventDefault(); hit.focus({ preventScroll: true }); hit.scrollIntoView({ block: 'center', behavior: document.documentElement.dataset.motion === 'off' ? 'auto' : 'smooth' }); }
}
export function start() {
  addEventListener('keydown', jump);
  flags();
  Prefs.onChange(() => flags());
  onChange(() => flags());
  addEventListener('wheel', wheel, { passive: false });
}
