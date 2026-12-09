/* Velora - js/gallery/bubbles.js: BUBBLES (4.5.5, phone). Photos float up as soft glass bubbles. Touch one and it wobbles; tap it and it POPS -
   the photo shows big for a moment (tap it to open it), and popping several in a row (within 1.5 s) builds a chain with a growing buzz.
   DOM + transforms only; motion off = the bubbles hang still. Contact Sheet photos are never used. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { display, tierFor } from './lib.js';
import { reduced, tint, pick } from './fx.js';
import * as Gpu from '../core/gpu.js';                                // 5.1: the GPU support engine
import { pool, shuffled, fitStage, stageTip } from './live.js';
import { attach } from '../core/images.js';
import { musicFor } from './music.js';
import { keepAwake } from './awake.js';

/** A chain grows while pops come within 1.5 s of each other; pure - the tests use it. */
export const chain = (prevAt, now, n) => (prevAt && now - prevAt <= 1500 ? n + 1 : 1);

export function page(root, _arg, ctx) {
  const photos = shuffled(pool());
  if (photos.length < 3) { root.append(h('div.card.empty', h('h2', 'Bubbles needs a few photos'), h('p', 'Open a folder with at least three photos.'))); return; }
  const mu = musicFor('ctl'), release = keepAwake(), still = reduced();
  const stage = h('div.lv-stage.bb-stage');
  const combo = h('div.bb-combo', { 'aria-live': 'polite' }), shown = h('button.bb-show', { type: 'button', hidden: true, 'aria-label': 'Open this photo' });
  const total = h('span.bb-total', 'Popped 0');
  stage.append(combo, shown, h('div.pu-bar', mu.button, total));
  // 5.0.1: the tip lives inside the stage and fades; the stage reaches down to the music bar
  root.append(h('div.bb-page', h('header.g-head', h('div', h('div.kicker', 'Bubbles'), h('h1', 'Pop a photo'))), stage));
  stageTip(stage, 'Tap to pop · pop quickly for a chain', 5000);

  let next = 0, W = 0, H = 0, popped = 0, lastPop = 0, n = 0, dead = false, raf = 0, last = 0, hideT = 0;
  const bubbles = [], seen = [];
  const take = () => photos[next++ % photos.length];
  const diam = () => Math.max(78, Math.min(132, W * .3));

  function make(y0) {
    const p = take(), d = diam() * (.75 + Math.random() * .4);
    const im = h('img', { alt: '', draggable: 'false', decoding: 'async' });
    attach(im, tierFor(d), p, { lazy: false });                              // 5.0.1: through the Image Hub (memory), each photo fetched once
    const el = h('button.bb', { type: 'button', 'aria-label': 'Pop this photo of ' + display(p.muse), style: { width: d + 'px', height: d + 'px', '--c': p.c ? (p.c[0] === '#' ? p.c : '#' + p.c) : '#9b8cff' } },
      im, h('i.bb-gl'));
    const b = { p, el, d, x: (.12 + Math.random() * .76) * W, y: y0, vy: 22 + Math.random() * 30, ph: Math.random() * 6.28, sw: 6 + Math.random() * 14, wob: 0, gone: false };
    el.addEventListener('pointerdown', () => { b.wob = 1; });
    el.addEventListener('click', e => { e.stopPropagation(); pop(b); });
    stage.append(el); bubbles.push(b); place(b, 0);
    return b;
  }
  function place(b, t) {
    const sx = Math.sin(t * .0012 + b.ph) * b.sw, sc = 1 + Math.sin(t * .02) * .06 * b.wob;
    b.el.style.transform = 'translate3d(' + (b.x + sx - b.d / 2).toFixed(1) + 'px,' + (b.y - b.d / 2).toFixed(1) + 'px,0) scale(' + (b.wob > 0 ? sc : 1).toFixed(3) + ')';
  }
  function fill() { while (bubbles.length < Math.max(6, Math.round(W / 46))) make(H * (.15 + Math.random() * .95)); }

  function pop(b) {
    if (b.gone) return; b.gone = true;
    const now = performance.now(); n = chain(lastPop, now, n); lastPop = now; popped++;
    total.textContent = 'Popped ' + popped;
    total.classList.remove('bump'); void total.offsetWidth; total.classList.add('bump');   // 5.0.1: the counter bumps
    const bx = b.x, by = b.y;
    const nd = Gpu.rich(12);
    for (let i = 0; i < nd; i++) {                                           // little droplets (more on a strong card)
      const a = i / nd * 6.283 + Math.random() * .4, dd = 34 + Math.random() * 46;
      const s = h('i.bb-drop', { style: { left: bx + 'px', top: by + 'px', '--dx': Math.cos(a) * dd + 'px', '--dy': Math.sin(a) * dd + 'px', '--c': b.el.style.getPropertyValue('--c') } });
      stage.append(s); setTimeout(() => s.remove(), 650);
    }
    const ring = h('i.bb-ring', { style: { left: bx + 'px', top: by + 'px', '--c': b.el.style.getPropertyValue('--c') } }); stage.append(ring); setTimeout(() => ring.remove(), 600);
    b.el.classList.add('pop'); setTimeout(() => b.el.remove(), 180);
    bubbles.splice(bubbles.indexOf(b), 1); make(H + diam() / 2);
    if (navigator.vibrate) navigator.vibrate(Math.min(40, 6 + n * 6));
    combo.textContent = n >= 2 ? 'x' + n + (n >= 5 ? ' !' : '') : ''; combo.classList.toggle('on', n >= 2);
    // the photo, big, for a moment
    seen.push(b.p);
    const big = h('img', { alt: '', draggable: 'false' }); attach(big, tierFor(Math.min(W, 380)), b.p, { lazy: false });
    shown.replaceChildren(big, h('span', display(b.p.muse)));
    shown.hidden = false; shown.classList.remove('in'); void shown.offsetWidth; shown.classList.add('in'); tint(b.p);
    shown.onclick = () => { const i = photos.indexOf(b.p); ctx.open(photos, Math.max(0, i), null); };
    clearTimeout(hideT); hideT = setTimeout(() => { shown.hidden = true; combo.classList.remove('on'); }, 1700);
  }

  function frame(t) {
    if (dead) return;
    raf = requestAnimationFrame(frame);
    if (document.hidden) { last = t; return; }
    const dt = Math.min(.05, (t - last) / 1000 || .016); last = t;
    for (const b of bubbles.slice()) {
      if (!still) { b.y -= b.vy * dt; if (b.wob > 0) b.wob = Math.max(0, b.wob - dt * 2.2); }
      if (b.y < -b.d) { b.el.remove(); bubbles.splice(bubbles.indexOf(b), 1); make(H + b.d / 2); continue; }
      place(b, t);
    }
  }
  const fit = fitStage(stage, { after: () => { W = stage.clientWidth; H = stage.clientHeight; fill(); } });
  const onRes = () => fit(); addEventListener('resize', onRes);
  fit(); setTimeout(fit, 300);
  raf = requestAnimationFrame(frame);
  onLeave(() => { dead = true; cancelAnimationFrame(raf); clearTimeout(hideT); removeEventListener('resize', onRes); release(); mu.leave(); });
}
