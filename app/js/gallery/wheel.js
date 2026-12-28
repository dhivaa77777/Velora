/* Velora - js/gallery/wheel.js: THUMB WHEEL (6.2, phone). On a long gallery page a small knob sits at the right edge, in reach of your thumb. Press it and push up or down like a jog wheel:
   the further you push, the faster the page scrolls (a long muse in a few seconds), with a tiny tick as you pass photos; let go and it stops. A bubble beside it names where you are:
   the month and year on a page of dated photos, the first letter on the muses page. It only scrolls the page (scrollBy) - it reads which tile is in the middle of the screen and changes nothing.
   It appears only when the page is long enough to need it, and only on a phone with "Thumb wheel" switched on. */
import { onPhone } from '../core/env.js';
import { h } from '../core/dom.js';
import { S, display } from './lib.js';
import { featOn } from '../core/features.js';
import { onLeave } from '../core/router.js';

export const REACH = 110;                      // how far the knob can be pushed (pixels)
/** Scroll speed (pixels per second) for a push of d pixels on a page of this much scrolling: a push of REACH crosses the whole page in about 2.5 s; a light push creeps. Pure. */
export function speedFor(d, scrollable) {
  const k = Math.max(-1, Math.min(1, d / REACH)), top = Math.max(1200, scrollable / 2.5);
  return Math.sign(k) * Math.pow(Math.abs(k), 1.7) * top;
}
/** The words for the middle of the screen: "March 2026" for a dated photo, a first letter for a muse tile, else ''. */
export function whereAmI(el, byKey = k => S.byKey.get(k)) {
  if (!el || !el.closest) return '';
  const t = el.closest('[data-key]'); const p = t && byKey(t.dataset.key);
  if (p && p.t) return new Date(p.t).toLocaleDateString(undefined, { month: 'long', year: 'numeric' });
  if (p) return display(p.muse);
  const m = el.closest('.muse'); const b = m && m.querySelector('b');
  return b ? (b.textContent || '').trim().slice(0, 1).toUpperCase() : '';
}

let wheel = null;
export const wheelOn = () => onPhone() && featOn('wheel');
export function unmountWheel() { if (wheel) { wheel.remove(); wheel = null; } }

/** Puts the wheel on the page when the page scrolls a lot. Call after a gallery page has been drawn. */
export function mountWheel() {
  unmountWheel(); if (!wheelOn()) return;
  const root = document.scrollingElement || document.documentElement;
  const knob = h('button.tw-knob', { type: 'button', 'aria-label': 'Thumb wheel: push up or down to scroll fast' }), bubble = h('div.tw-bubble'), box = h('div.tw-wheel', { hidden: '' }, bubble, knob);
  document.body.append(box); wheel = box;
  let d = 0, id = -1, raf = 0, last = 0, acc = 0, y0 = 0, tickAt = 0;
  const scrollable = () => root.scrollHeight - innerHeight;
  const relevant = () => { box.hidden = scrollable() < innerHeight * 1.8; };
  const loop = now => {
    raf = requestAnimationFrame(loop); const dt = Math.min(.05, (now - last) / 1000 || 0); last = now;
    const v = speedFor(d, scrollable()); if (!v) return;
    window.scrollBy(0, v * dt); acc += Math.abs(v * dt);
    if (acc > 140) { acc = 0; if (navigator.vibrate) navigator.vibrate(3); }
    if (now - tickAt > 120) { tickAt = now; const t = whereAmI(document.elementFromPoint(innerWidth / 2, innerHeight / 2)); bubble.textContent = t; bubble.classList.toggle('on', !!t); }
  };
  knob.addEventListener('pointerdown', e => { id = e.pointerId; knob.setPointerCapture(id); y0 = e.clientY; d = 0; box.classList.add('active'); last = performance.now(); raf = requestAnimationFrame(loop); e.preventDefault(); });
  knob.addEventListener('pointermove', e => { if (e.pointerId !== id) return; d = Math.max(-REACH, Math.min(REACH, e.clientY - y0)); knob.style.transform = 'translateY(' + d + 'px)'; });
  const end = e => { if (e.pointerId !== id) return; id = -1; d = 0; cancelAnimationFrame(raf); knob.style.transform = ''; box.classList.remove('active'); bubble.classList.remove('on'); };
  knob.addEventListener('pointerup', end); knob.addEventListener('pointercancel', end);
  relevant(); const t1 = setTimeout(relevant, 800), t2 = setTimeout(relevant, 2500); addEventListener('resize', relevant); const iv = setInterval(relevant, 4000);
  onLeave(() => { clearTimeout(t1); clearTimeout(t2); clearInterval(iv); cancelAnimationFrame(raf); removeEventListener('resize', relevant); unmountWheel(); });
}
