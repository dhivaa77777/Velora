/* Velora - js/gallery/select.js: SELECT SEVERAL (4.5.5, phone and PC). Press and hold a photo in a grid (Muse, Favourites, Timeline) - or Ctrl / Shift-click on a PC -
   and it is picked; then tap more to pick or un-pick them. A bar offers: heart them all, look at them together, or clear. Escape or leaving the page clears.
   It is one listener for the whole gallery (installed once), a switch in Settings ("Select several"). Never touches a photo - it only reads which tiles were touched. */
import { h, icon } from '../core/dom.js';
import { toast } from '../core/ui.js';
import { S, isFav, toggleFav } from './lib.js';
import { toolOn } from './modes.js';

const TILE = 'button.gm[data-key], button.t-tile[data-key], button.mem-tile[data-key]';
const picked = new Set();
let bar = null, count = null, timer = 0, suppress = false, down = null, installed = false, baseHash = '';

const pathOf = () => location.hash.replace(/\/@[0-9a-f]{12}$/, '');
const tileOf = e => e.target && e.target.closest ? e.target.closest(TILE) : null;
export const selecting = () => picked.size > 0;

function mark(tile, on) { tile.classList.toggle('sel-on', on); tile.setAttribute('aria-pressed', String(on)); }
function paint() { document.querySelectorAll('.sel-on').forEach(t => { if (!picked.has(t.dataset.key)) mark(t, false); }); picked.forEach(k => document.querySelectorAll('[data-key="' + k + '"]').forEach(t => { if (t.matches(TILE)) mark(t, true); })); }

function ensureBar() {
  if (bar) return;
  count = h('b.sel-n');
  const all = async () => {
    const ps = [...picked].map(k => S.byKey.get(k)).filter(Boolean).filter(p => !isFav(p));
    try { for (const p of ps) await toggleFav(p); toast(ps.length ? 'Hearted ' + ps.length + (ps.length === 1 ? ' photo.' : ' photos.') : 'They are all favourites already.'); if (navigator.vibrate) navigator.vibrate(12); }
    catch (e) { toast(e.message, true); }
    clear();
  };
  const view = async () => {
    const list = [...picked].map(k => S.byKey.get(k)).filter(Boolean); if (!list.length) return;
    const v = await import('./viewer.js'); v.openViewer(list, 0, null, null);
  };
  bar = h('div.sel-bar', { role: 'toolbar', 'aria-label': 'Selected photos' }, count,
    h('button.btn.sm.primary', { type: 'button', onclick: all }, icon('heart'), 'Heart'),
    h('button.btn.sm', { type: 'button', onclick: view }, icon('film'), 'View'),
    h('button.btn.sm.ghost', { type: 'button', onclick: () => clear() }, 'Clear'));
  document.body.append(bar);
}
function update() {
  if (!picked.size) { if (bar) { bar.remove(); bar = null; } document.documentElement.classList.remove('selecting'); paint(); return; }   // paint(): the ticks leave the tiles too
  ensureBar(); count.textContent = picked.size + ' selected'; document.documentElement.classList.add('selecting'); paint();
}
export function clear() { picked.clear(); update(); }
function toggle(tile) {
  const k = tile.dataset.key; if (picked.has(k)) picked.delete(k); else { picked.add(k); baseHash = pathOf(); if (navigator.vibrate) navigator.vibrate(8); }
  update();
}

export function installSelect() {
  if (installed) return; installed = true;
  document.addEventListener('pointerdown', e => {
    if (!toolOn('select') || e.pointerType === 'mouse' || e.button > 0) return;
    const t = tileOf(e); if (!t) return;
    down = { x: e.clientX, y: e.clientY };
    clearTimeout(timer); timer = setTimeout(() => { if (!down) return; suppress = true; toggle(t); down = null; }, 480);
  }, true);
  document.addEventListener('pointermove', e => { if (down && Math.hypot(e.clientX - down.x, e.clientY - down.y) > 10) { clearTimeout(timer); down = null; } }, true);
  const stop = () => { clearTimeout(timer); down = null; if (suppress) setTimeout(() => { suppress = false; }, 350); };   // a long press may end with no click at all: never swallow the NEXT tap
  document.addEventListener('pointerup', stop, true); document.addEventListener('pointercancel', stop, true);
  document.addEventListener('contextmenu', e => { if (toolOn('select') && tileOf(e)) e.preventDefault(); }, true);   // the phone's long-press menu must not open over a tile
  document.addEventListener('click', e => {
    const t = tileOf(e); if (!t) return;
    if (suppress) { suppress = false; e.preventDefault(); e.stopPropagation(); return; }              // the click that ends the long-press
    if (!toolOn('select')) return;
    if (selecting() || e.ctrlKey || e.metaKey || e.shiftKey) { e.preventDefault(); e.stopPropagation(); toggle(t); }
  }, true);
  addEventListener('keydown', e => { if (e.key === 'Escape' && selecting() && !document.querySelector('.viewer')) clear(); });
  addEventListener('hashchange', () => { if (selecting() && pathOf() !== baseHash) clear(); });
}
