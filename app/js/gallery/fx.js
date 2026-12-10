/* Velora - js/gallery/fx.js: the lively bits of the gallery - all decoration, all switched off with the motion
   setting (Velora's switch or Windows' "Animation effects").
     img()      a photo that fades in once loaded (lazy, async decode, marked so a lock wipes it)
     reveal()   tiles rise into view as you scroll       burst()   sparkles (shuffle, favourites)
     countUp()  numbers count up                         flyFrom() a photo flies from its tile into the viewer
     heart()    the heart button, kept in sync everywhere  tint()    the page glows in the photo's own colour */
import { h, icon } from '../core/dom.js';
import { isFav, toggleFav, on } from './lib.js';
import { attach } from '../core/images.js';
import { toast } from '../core/ui.js';
import { effect, featOn } from '../core/features.js';
import { focusOf } from './marks.js';

export const reduced = () => document.documentElement.dataset.motion === 'off' ||
  (document.documentElement.dataset.motion !== 'on' && matchMedia('(prefers-reduced-motion: reduce)').matches);
export const pick = a => a[Math.floor(Math.random() * a.length)];
export const count = n => n.toLocaleString();

export function img(tier, p, cls, eager) {
  const el = h('img.fade' + (cls ? '.' + cls : ''), { alt: '', draggable: 'false', decoding: 'async', 'data-photo': '' });
  el.addEventListener('load', () => el.classList.add('in'), { once: true });
  attach(el, tier, p, { lazy: !eager });                             // 5.0: through the Image Hub (once, in memory, on-screen first)
  if (p && featOn('focus')) { const f = focusOf(p); if (f) el.style.objectPosition = (f[0] * 100).toFixed(1) + '% ' + (f[1] * 100).toFixed(1) + '%'; }   // 6.0: the chosen spot stays in view in square / round tiles
  return el;
}

let io = null;
export function reveal(root) {
  if (reduced() || !('IntersectionObserver' in window)) { root.querySelectorAll('.rv').forEach(e => e.classList.add('in')); return; }
  if (!io) io = new IntersectionObserver(es => es.forEach(e => { if (e.isIntersecting) { e.target.classList.add('in'); io.unobserve(e.target); } }), { rootMargin: '80px' });
  root.querySelectorAll('.rv:not(.in)').forEach(e => io.observe(e));
}

/** Sparkles from a point: small drawn icons (never text symbols), a few at a time. glyphs = icon names. */
export function burst(from, glyphs = ['sparkle', 'heartFill', 'sparkleFill']) {
  if (reduced()) return;
  let x = innerWidth / 2, y = innerHeight / 2;
  const r = from && from.getBoundingClientRect ? from.getBoundingClientRect() : null;
  if (from && from.clientX != null && (from.clientX || from.clientY)) { x = from.clientX; y = from.clientY; }
  else if (r) { x = r.left + r.width / 2; y = r.top + r.height / 2; }
  for (let i = 0; i < 10; i++) {
    const a = Math.random() * Math.PI * 2, d = 50 + Math.random() * 100;
    const s = h('span.spark', { 'aria-hidden': 'true', style: { left: x + 'px', top: y + 'px', '--dx': Math.cos(a) * d + 'px', '--dy': Math.sin(a) * d - 30 + 'px', '--rot': (Math.random() * 240 - 120) + 'deg', '--d': (500 + Math.random() * 400) + 'ms', width: (12 + Math.random() * 10) + 'px', height: (12 + Math.random() * 10) + 'px' } }, icon(pick(glyphs)));
    document.body.append(s);
    setTimeout(() => s.remove(), 1000);
  }
}

export function countUp(el, to, suffix = '') {
  if (reduced() || to < 10) { el.textContent = count(to) + suffix; return el; }
  let t0 = null;
  const step = t => { if (!t0) t0 = t; const k = Math.min(1, (t - t0) / 900), e = 1 - Math.pow(1 - k, 3); el.textContent = count(Math.round(to * e)) + suffix; if (k < 1 && el.isConnected) requestAnimationFrame(step); };
  requestAnimationFrame(step);
  return el;
}

export function flyFrom(el, rect) {
  if (!rect || reduced() || !el.animate) return;
  let to = el.getBoundingClientRect();
  if (!to.width) return;
  // a photo drawn with object-fit: contain fills only part of its box (centred): fly to where the PICTURE is (no stretch)
  if (el.tagName === 'IMG' && el.naturalWidth && getComputedStyle(el).objectFit === 'contain') {
    const s = Math.min(to.width / el.naturalWidth, to.height / el.naturalHeight), w = el.naturalWidth * s, hh = el.naturalHeight * s;
    to = { left: to.left + (to.width - w) / 2, top: to.top + (to.height - hh) / 2, width: w, height: hh };
  }
  const sx = rect.width / to.width, sy = rect.height / to.height;
  el.animate([{ transform: `translate(${rect.left + rect.width / 2 - (to.left + to.width / 2)}px, ${rect.top + rect.height / 2 - (to.top + to.height / 2)}px) scale(${sx}, ${sy})`, borderRadius: '14px' },
    { transform: 'none', borderRadius: '0' }], { duration: 420, easing: 'cubic-bezier(.2,.8,.2,1)' });
}

/** The ♥ button for whatever photo get() returns now; every heart on the page follows changes. */
export function heart(get, cls) {
  const b = h('button.heart' + (cls ? '.' + cls : ''), { type: 'button' });
  const sync = () => { const p = get(), f = isFav(p); b.replaceChildren(icon(f ? 'heartFill' : 'heart')); b.classList.toggle('on', f); b.setAttribute('aria-pressed', String(f)); b.setAttribute('aria-label', f ? 'Remove from favourites (L)' : 'Add to favourites (L)'); };
  b.addEventListener('click', async e => {
    e.stopPropagation();
    try { const now = await toggleFav(get()); if (now && effect('burst')) burst(b, ['heartFill', 'sparkle']); if (featOn('vibrate') && navigator.vibrate) navigator.vibrate(10); }
    catch (err) { toast(err.message, true); }
  });
  const off = on(w => { if (w === 'fav') sync(); });
  b.sync = sync; b.off = off;
  sync();
  return b;
}

/** The page glows softly in the colour of the photo you are looking at (measured by Velora, no extra download). */
export function tint(p) {
  if (!p || !p.c) return;
  document.documentElement.style.setProperty('--photo', p.c);
}
