/* Velora - js/gallery/pocket.js: POCKET MOMENTS (6.2, phone). A short story of this day, made to watch once: it opens with today's date, travels back through the same
   days of earlier years (oldest first), then today's muse, then something you loved. Tap the right side for the next photo, the left for the one before, hold to pause,
   swipe down to leave. Each photo stays about 4.5 seconds with a slow drift; the progress bars at the top are the story's length. Contact Sheet photos are never used.
   The set is worked out from the library on screen (same day = same story, like Moments); nothing leaves the PC. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { isFav, display, tierFor } from './lib.js';
import { img } from './fx.js';
import { pool, seeded, dayNumber, shuffled, monthOf, fitStage } from './live.js';
import { keepAwake } from './awake.js';

export const SECS = 4.5;

/** The story for one day: [{ p, why, years }] - the same days of earlier years first (oldest first), then the muse of the day, then loved ones, then surprises. Pure. */
export function storySet(photos, day, isLoved = () => false, size = 10) {
  const rnd = seeded(day ^ 0x2e), out = [], seen = new Set();
  const add = (p, why, years = 0) => { if (p && !seen.has(p.key) && out.length < size) { seen.add(p.key); out.push({ p, why, years }); } };
  if (!photos.length) return out;
  const y = day / 10000 | 0, now = new Date(y, (day / 100 | 0) % 100 - 1, day % 100), DAY = 864e5;
  const near = photos.filter(p => { if (!p.t) return false; const d = new Date(p.t); if (d.getFullYear() >= y) return false; const a = new Date(y, d.getMonth(), d.getDate()); return Math.abs(a - now) <= 2 * DAY; });
  const byYear = new Map(); for (const p of near) { const k = new Date(p.t).getFullYear(); if (!byYear.has(k)) byYear.set(k, []); byYear.get(k).push(p); }
  [...byYear.keys()].sort((a, b) => a - b).slice(0, 5).forEach(k => { const p = shuffled(byYear.get(k), rnd)[0]; add(p, (y - k === 1 ? '1 year ago' : (y - k) + ' years ago'), y - k); });
  const by = new Map(); for (const p of photos) { if (!by.has(p.muse)) by.set(p.muse, []); by.get(p.muse).push(p); }
  const names = [...by.keys()].sort(), rich = names.filter(n => by.get(n).length >= 3), mn = (rich.length ? rich : names)[Math.floor(rnd() * (rich.length ? rich.length : names.length))];
  shuffled(by.get(mn), rnd).slice(0, 3).forEach(p => add(p, 'Muse of the day'));
  shuffled(photos.filter(isLoved), rnd).slice(0, 2).forEach(p => add(p, 'Something you loved'));
  for (const p of shuffled(photos, rnd)) { if (out.length >= size) break; add(p, monthOf(p) ? 'From ' + monthOf(p) : 'A surprise'); }
  return out;
}

export function page(root, _arg, ctx) {
  const all = pool();
  if (all.length < 3) { root.append(h('div.card.empty', h('h2', 'No photos yet'), h('p', 'Pocket Moments needs photos in the open folder.'))); ctx.list = []; return; }
  const day = dayNumber(), items = storySet(all, day, isFav), n = items.length;
  let at = -1, paused = false, t0 = 0, elapsed = 0, raf = 0, release = null, held = 0;
  const stage = h('div.pk-stage'), bars = h('div.pk-bars', items.map(() => h('i', h('b')))), view = h('div.pk-view'), cap = h('div.pk-cap');
  const when = new Date().toLocaleDateString(undefined, { weekday: 'long', day: 'numeric', month: 'long' });
  const close = h('a.pk-x', { href: '#/gallery', 'aria-label': 'Leave the story' }, icon('close'));
  stage.append(bars, close, view, cap);
  ctx.list = items.map(x => x.p);

  function paint() { [...bars.children].forEach((b, i) => { const f = i < at ? 1 : i === at ? Math.min(1, elapsed / (SECS * 1000)) : 0; b.firstChild.style.transform = 'scaleX(' + f + ')'; }); }
  function slide(i) {
    at = i; elapsed = 0; t0 = performance.now();
    if (i >= n) { end(); return; }
    const { p, why, years } = items[i], w = stage.clientWidth || 360;
    const next = items[i + 1]; if (next) import('../core/images.js').then(m => m.prefetch([next.p], 'g', { lane: 'next', max: 1 }));
    const photo = img(tierFor(w), p, 'pk-photo', true), back = img('t', p, 'pk-back', true);
    view.replaceChildren(h('div.pk-slide', { style: { '--c': p.c || '#444', '--dur': SECS + 's' } }, back, photo));
    cap.replaceChildren(h('b', why), h('span', display(p.muse) + (monthOf(p) && years ? ' - ' + monthOf(p) : '')));
    cap.classList.remove('in'); void cap.offsetWidth; cap.classList.add('in');
    paint();
  }
  function end() {
    elapsed = 0; paint(); cap.replaceChildren();
    view.replaceChildren(h('div.pk-end', h('h2', 'That was today'), h('p', n + ' moments'),
      h('div.pk-end-go', h('button.btn.primary', { type: 'button', onclick: () => slide(0) }, icon('playFill'), 'Watch again'), h('button.btn', { type: 'button', onclick: () => ctx.open(items.map(x => x.p), 0, null) }, icon('gallery'), 'See them all'))));
  }
  function title() {
    view.replaceChildren(h('div.pk-title', h('div.kicker', 'Pocket Moments'), h('h2', when), h('p', items.filter(x => x.years).length ? 'Today, in earlier years - and a few more.' : 'A few moments for today.'), h('button.btn.primary', { type: 'button', onclick: () => slide(0) }, icon('playFill'), 'Start')));
  }
  function tick(now) {
    raf = requestAnimationFrame(tick);
    if (paused || at < 0 || at >= n) { t0 = now - elapsed; return; }
    elapsed = now - t0; paint();
    if (elapsed >= SECS * 1000) slide(at + 1);
  }
  const setPause = v => { paused = v; stage.classList.toggle('paused', v); };
  stage.addEventListener('pointerdown', e => { if (e.target.closest('a,button')) return; held = performance.now(); setPause(true); });
  const lift = e => {
    if (!held) return; const long = performance.now() - held > 280; held = 0; setPause(false);
    if (long || e.target.closest('a,button') || at < 0) return;
    const r = stage.getBoundingClientRect(), left = e.clientX - r.left < r.width * .33;
    if (at >= n) return; slide(left ? Math.max(0, at - 1) : at + 1);
  };
  stage.addEventListener('pointerup', lift); stage.addEventListener('pointercancel', () => { held = 0; setPause(false); });
  let sy = null; stage.addEventListener('touchstart', e => { sy = e.touches[0].clientY; }, { passive: true });
  stage.addEventListener('touchend', e => { if (sy != null && e.changedTouches[0].clientY - sy > 120) location.hash = '#/gallery'; sy = null; }, { passive: true });
  const onKey = e => { if (e.key === 'ArrowRight' || e.key === ' ') { slide(Math.min(n, at + 1)); e.preventDefault(); } else if (e.key === 'ArrowLeft') { slide(Math.max(0, at - 1)); e.preventDefault(); } };
  addEventListener('keydown', onKey);
  const fit = fitStage(stage, { min: 420, gap: 8 }); fit(); setTimeout(fit, 300); addEventListener('resize', fit);
  root.append(h('div.pk-page', stage));
  release = keepAwake(); title(); raf = requestAnimationFrame(tick);
  onLeave(() => { cancelAnimationFrame(raf); if (release) release(); removeEventListener('keydown', onKey); removeEventListener('resize', fit); });
}
