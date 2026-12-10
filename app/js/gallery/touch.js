/* Velora - js/gallery/touch.js: the phone's own gestures.
     peekable()   HOLD a photo: a large preview; slide up to open it, let go to close (a short buzz).
                  6.2 (switch "Peek and browse"): while it is open, slide SIDEWAYS to peek at the photos next to it - slide up then opens the one you are looking at
     pinchGrid()  PINCH a photo grid: two fingers apart = bigger tiles, together = smaller
     startShake() SHAKE the phone: a surprise (a random muse) - switched on / off in Settings
   All of it runs on the phone itself; no sensor reading ever leaves it. */
import { h } from '../core/dom.js';
import { S, display, src } from './lib.js';
import { featOn } from '../core/features.js';

const buzz = ms => { try { if (navigator.vibrate) navigator.vibrate(ms); } catch { } };

/* ---------- hold to peek ---------- */
export function peekable(el, photo, open) {
  let timer = null, sx = 0, sy = 0, box = null, fired = false, around = null, at = 0, steps = 0;
  const show = () => {
    timer = null; fired = true; buzz(12);
    const p = photo();
    box = h('div.peek', { 'aria-hidden': 'true' },
      h('div.peek-card', h('img', { alt: '', draggable: 'false', 'data-photo': '', src: src('m', p) }),
        h('p', h('b', display(p.muse)), h('span', featOn('peek') ? 'Slide sideways for the next ones · up to open · let go to close' : 'Slide up to open · let go to close'))));
    document.body.append(box);
    around = null;
    if (featOn('peek')) {                                   // 6.2: the photos of this grid, in order, so a sideways slide can browse them
      const grid = el.closest('.masonry, .t-grid, .mem-grid, .mgrid') || el.parentElement, tiles = grid ? [...grid.querySelectorAll('[data-key]')] : [], list = tiles.map(x => S.byKey.get(x.dataset.key)), i = list.indexOf(p);
      if (i >= 0 && list.length > 1) { around = { tiles, list }; at = i; steps = 0; }
    }
  };
  const look = n => {                                       // show neighbour n inside the open peek
    const p = around.list[n]; if (!p || !box) return;
    const im = box.querySelector('img'); im.src = src('m', p); im.dataset.src = '/m/' + p.key;
    const b = box.querySelector('p b'); if (b) b.textContent = display(p.muse);
    at = n; buzz(4);
  };
  const end = () => {
    clearTimeout(timer); timer = null;
    if (!box) return;
    const go = box.classList.contains('go'), moved = around && around.tiles[at] !== el ? around.tiles[at] : null;
    box.remove(); box = null; around = null;
    if (go) { buzz(8); if (moved) moved.click(); else open(); }
  };
  el.addEventListener('touchstart', e => {
    if (e.touches.length !== 1) { clearTimeout(timer); timer = null; return; }
    sx = e.touches[0].clientX; sy = e.touches[0].clientY; fired = false;
    timer = setTimeout(show, 380);
  }, { passive: true });
  el.addEventListener('touchmove', e => {
    const t = e.touches[0];
    if (box) {                                                                                  // a peek is open: the page does not scroll
      e.preventDefault(); box.classList.toggle('go', sy - t.clientY > 70);
      if (around) { const s = Math.trunc((t.clientX - sx) / 70); if (s !== steps) { const n = Math.max(0, Math.min(around.list.length - 1, at + s - steps)); steps = s; if (n !== at) look(n); } }
      return;
    }
    if (timer && Math.hypot(t.clientX - sx, t.clientY - sy) > 10) { clearTimeout(timer); timer = null; }
  }, { passive: false });
  el.addEventListener('touchend', end);
  el.addEventListener('touchcancel', end);
  // the tap that ends a peek is not also a click
  el.addEventListener('click', e => { if (fired) { fired = false; e.preventDefault(); e.stopImmediatePropagation(); } }, true);
}

/* ---------- pinch the grid ---------- */
export function pinchGrid(el, sizes, get, set) {
  // While the fingers are down only the tile SIZE changes (el.dataset.size: instant, nothing rebuilt - rebuilding would
  // take away the tile under the fingers and the rest of the pinch would be lost). The grid is rebuilt once at the end.
  let d0 = 0, now = null;
  const dist = t => Math.hypot(t[0].clientX - t[1].clientX, t[0].clientY - t[1].clientY);
  el.addEventListener('touchstart', e => { if (e.touches.length === 2) { d0 = dist(e.touches); now = get(); } }, { passive: true });
  el.addEventListener('touchmove', e => {
    if (e.touches.length !== 2 || !d0) return;
    e.preventDefault();                                                   // two fingers on the grid size the tiles, not the page
    const r = dist(e.touches) / d0, i = sizes.indexOf(now);
    if (r > 1.3 && i < sizes.length - 1) { now = sizes[i + 1]; el.dataset.size = now; d0 = dist(e.touches); buzz(10); }
    else if (r < 0.77 && i > 0) { now = sizes[i - 1]; el.dataset.size = now; d0 = dist(e.touches); buzz(10); }
  }, { passive: false });
  const end = e => { if (e.touches.length >= 2 || !d0) return; d0 = 0; if (now && now !== get()) set(now); now = null; };
  el.addEventListener('touchend', end); el.addEventListener('touchcancel', end);
}

/* ---------- shake ---------- */
let shakeOn = false;
export function startShake(onShake) {
  if (shakeOn || !('DeviceMotionEvent' in window)) return;
  shakeOn = true;
  let peaks = [], quietUntil = 0;
  addEventListener('devicemotion', e => {
    const a = e.acceleration && e.acceleration.x != null ? e.acceleration : null;
    const g = e.accelerationIncludingGravity;
    const mag = a ? Math.hypot(a.x, a.y, a.z) : g && g.x != null ? Math.abs(Math.hypot(g.x, g.y, g.z) - 9.81) : 0;
    const now = performance.now();
    if (now < quietUntil || mag < 17) return;                             // a real shake, not walking or putting it down
    peaks = peaks.filter(t => now - t < 800); peaks.push(now);
    if (peaks.length >= 3) { peaks = []; quietUntil = now + 2500; buzz([20, 50, 20]); onShake(); }
  });
}

/** iPhone asks once before motion can be read (it must come from a tap); others need nothing. */
export async function askMotion() {
  try { if (typeof DeviceMotionEvent !== 'undefined' && typeof DeviceMotionEvent.requestPermission === 'function') return (await DeviceMotionEvent.requestPermission()) === 'granted'; }
  catch { return false; }
  return true;
}
