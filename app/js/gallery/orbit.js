/* Velora - js/gallery/orbit.js: ORBIT, a little solar system of your muses (4.3).
     - one SUN in the middle: a big photo in its own shape, glowing in its own colour; click it (or Enter) to open it
     - every RING is one PERSON: her photos travel on it, in their own shapes, passing in front of / behind the sun.
       The legend under the sky names each ring (hover = that ring lights up, click = open her page)
     - click a planet: it becomes the sun (the old sun takes its place on the ring)
     - drag sideways to spin (it keeps the push), wheel to come closer, move the mouse and the sky shifts in depth
     - with the music on (M) the sun glows and the rings turn faster with the sound
   Plain 2D maths per frame, transforms + opacity only (no WebGL); motion off = the rings stand still. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, isSheet, photosOf, shuffle, display, src, tierFor, ref } from './lib.js';
import { tint, reduced } from './fx.js';
import * as Gpu from '../core/gpu.js';                                // 5.1: the GPU support engine
import { musicFor } from './music.js';

const phoneLike = () => innerWidth < 700;

export function page(root, _arg, ctx) {
  const pool = S.muses.filter(m => m.photos.length > 0 && !isSheet(m));
  if (!pool.length) return;
  const mu = musicFor('ctl');
  let rings = [], sun = null, set = [], spin = 0, push = 0, zoom = 1, drag = null, raf = 0, hover = null;
  const aim = { x: 0, y: 0 }, now = { x: 0, y: 0 };                  // pointer depth: where the mouse is / where the sky is
  const stage = h('div.orbit-stage');
  const sunBox = h('button.orbit-sun', { type: 'button' });
  const sunName = h('div.orbit-sun-name');
  const centre = h('div.orbit-centre', sunBox, sunName);
  const legend = h('div.orbit-legend', { 'aria-label': 'The rings' });

  const shape = p => { const ar = p.w > 0 && p.h > 0 ? p.w / p.h : .75; return Math.max(.62, Math.min(1.6, ar)); };
  // rings: how many photos, size (share of the half-width), squash (tilt), roll (lean), speed (sign = direction)
  const plan = () => phoneLike()
    ? [{ n: 5, r: .62, sq: .9, roll: -.18, v: .0042 }, { n: 7, r: .92, sq: .8, roll: .12, v: -.0028 }]
    : [{ n: 5, r: .42, sq: .62, roll: -.16, v: .0034 }, { n: 8, r: .66, sq: .55, roll: .1, v: -.0022 }, { n: 11, r: .92, sq: .48, roll: -.05, v: .0014 }];

  function setSun(p, i) {
    sun = { p, i };
    sunBox.style.setProperty('--ar', shape(p));
    sunBox.style.setProperty('--glow', p.c ? (p.c[0] === '#' ? p.c : '#' + p.c) : 'rgba(255,255,255,.25)');
    sunBox.setAttribute('aria-label', 'Open this photo of ' + display(p.muse));
    const img = h('img', { alt: '', draggable: 'false', 'data-photo': '', decoding: 'async', src: src(tierFor(420), p) });
    img.addEventListener('load', () => { sunBox.replaceChildren(img); sunBox.classList.remove('swap'); void sunBox.offsetWidth; sunBox.classList.add('swap'); }, { once: true });
    if (!sunBox.firstChild) sunBox.append(img);
    sunName.textContent = display(p.muse);
    tint(p); mu.mood(p.c);
  }

  function deal() {
    stage.querySelectorAll('.orb, .orbit-ring').forEach(e => e.remove());
    legend.replaceChildren();
    rings = []; set = [];
    const cfg = plan(), muses = shuffle(pool).slice(0, cfg.length);
    const used = new Set();
    const take = p => { used.add(p.key); set.push(p); return set.length - 1; };
    const sunP = shuffle(photosOf(muses[0]))[0];
    setSun(sunP, take(sunP));
    cfg.forEach((c, j) => {
      const m = muses[j % muses.length];
      const photos = shuffle(photosOf(m)).filter(p => !used.has(p.key)).slice(0, c.n);
      const ring = { ...c, muse: m, line: h('div.orbit-ring', { 'aria-hidden': 'true' }), items: [], phase: Math.random() * Math.PI * 2 };
      stage.append(ring.line);
      photos.forEach((p, i) => {
        const idx = take(p);
        const el = h('button.orb', { type: 'button', 'aria-label': 'Make this photo of ' + display(p.muse) + ' the centre', style: { '--ar': shape(p), '--d': (j * 4 + i) * 35 + 'ms' } },
          h('img', { src: src('t', p), alt: '', draggable: 'false', loading: 'eager', 'data-photo': '' }));
        el.dataset.idx = idx; el.dataset.ring = j;
        el.addEventListener('pointerenter', () => { hover = el; });
        el.addEventListener('pointerleave', () => { if (hover === el) hover = null; });
        stage.append(el);
        ring.items.push({ el, a: (i / Math.max(1, photos.length)) * Math.PI * 2 });
      });
      rings.push(ring);
      const first = photosOf(m)[0];
      legend.append(h('a.orbit-key', { href: '#/gallery/muse/' + ref(m.name), 'data-ring': j, title: 'Open ' + display(m.name),
        onpointerenter: () => light(j), onpointerleave: () => light(-1), onfocus: () => light(j), onblur: () => light(-1) },
        h('i', { style: { background: first && first.c ? (first.c[0] === '#' ? first.c : '#' + first.c) : 'var(--lilac)' } }), display(m.name), h('small', ' ' + photosOf(m).length)));
    });
    stage.append(centre);
    ctx.list = set;
  }
  const light = j => rings.forEach((r, i) => r.line.classList.toggle('hot', i === j));

  /** A planet becomes the sun; the sun takes the planet's place on its ring. */
  function promote(el) {
    const idx = +el.dataset.idx, p = set[idx], old = sun;
    el.dataset.idx = old.i;
    el.style.setProperty('--ar', shape(old.p));
    el.setAttribute('aria-label', 'Make this photo of ' + display(old.p.muse) + ' the centre');
    el.querySelector('img').src = src('t', old.p);
    setSun(p, idx);
  }

  function frame() {
    raf = requestAnimationFrame(frame);
    const still = reduced(), lv = mu.level();
    now.x += (aim.x - now.x) * .06; now.y += (aim.y - now.y) * .06;
    if (!drag) { spin += (still ? 0 : 1 + lv * 1.6) + push; push *= .94; if (Math.abs(push) < .01) push = 0; }
    const W = stage.clientWidth, H = stage.clientHeight, cx = W / 2, cy = H / 2;
    const half = Math.min(W / 2 - 40, H * (phoneLike() ? .55 : 1.1)) * zoom;
    const planet = Math.max(40, Math.min(phoneLike() ? 54 : 78, H * .13)) * Math.sqrt(zoom);
    const sunH = Math.round((phoneLike() ? Math.min(H * .22, 190) : Math.min(H * .36, 340)) * Math.sqrt(zoom));   // smaller on a phone: the planets must stay visible
    sunBox.style.height = sunH + 'px';
    sunBox.style.setProperty('--pulse', lv.toFixed(3));                  // the sun breathes with the music
    centre.style.transform = `translate(-50%,-50%) translate(${(-now.x * 10).toFixed(1)}px,${(-now.y * 7).toFixed(1)}px)`;
    for (const ring of rings) {
      const Rx = half * ring.r, Ry = Math.min(Rx * ring.sq, H * .46), cr = Math.cos(ring.roll), sr = Math.sin(ring.roll);
      ring.line.style.width = 2 * Rx + 'px'; ring.line.style.height = 2 * Ry + 'px';
      ring.line.style.transform = `translate(${cx - Rx + now.x * 5}px,${cy - Ry + now.y * 4}px) rotate(${ring.roll}rad)`;
      for (const it of ring.items) {
        const a = it.a + ring.phase + spin * ring.v;
        const x0 = Math.cos(a) * Rx, y0 = Math.sin(a) * Ry;
        const x = x0 * cr - y0 * sr, y = x0 * sr + y0 * cr;
        const depth = (Math.sin(a) + 1) / 2;                            // 1 = nearest (lower half), 0 = far side
        const s = (.55 + depth * .55) * (it.el === hover ? 1.25 : 1);
        const st = it.el.style;
        st.height = planet + 'px';
        st.transform = `translate(${cx + x + now.x * (4 + depth * 14)}px,${cy + y + now.y * (3 + depth * 10)}px) translate(-50%,-50%) scale(${s.toFixed(3)})`;
        st.opacity = (.35 + depth * .65).toFixed(3);
        st.zIndex = depth > .5 ? 600 + Math.round(depth * 100) : 100 + Math.round(depth * 100);   // the sun sits at 400
        st.filter = depth < .3 && Gpu.blur() ? `blur(${((.3 - depth) * 5).toFixed(1)}px) saturate(.8)` : '';
      }
    }
  }

  stage.addEventListener('pointerdown', e => { drag = { x: e.clientX, y: e.clientY, moved: false, last: e.clientX }; try { stage.setPointerCapture(e.pointerId); } catch { } push = 0; });
  stage.addEventListener('pointermove', e => {
    const r = stage.getBoundingClientRect(); aim.x = ((e.clientX - r.left) / r.width - .5) * 2; aim.y = ((e.clientY - r.top) / r.height - .5) * 2;
    if (!drag) return;
    if (Math.abs(e.clientX - drag.x) + Math.abs(e.clientY - drag.y) > 5) drag.moved = true;
    const d = (e.clientX - drag.last) * .9; spin += d; push = d; drag.last = e.clientX;
  });
  stage.addEventListener('pointerleave', () => { aim.x = aim.y = 0; });
  stage.addEventListener('pointerup', e => {
    const d = drag; drag = null;
    if (!d || d.moved) return;
    const hit = document.elementFromPoint(e.clientX, e.clientY);
    const orb = hit && hit.closest && hit.closest('.orb');
    if (orb) promote(orb);
    else if (hit && hit.closest && hit.closest('.orbit-sun')) ctx.open(set, sun.i, sunBox);
  });
  stage.addEventListener('keydown', e => {
    if (e.key !== 'Enter' && e.key !== ' ') return;
    const orb = e.target.closest && e.target.closest('.orb');
    if (orb) { e.preventDefault(); promote(orb); }
    else if (e.target === sunBox) { e.preventDefault(); ctx.open(set, sun.i, sunBox); }
  });
  stage.addEventListener('wheel', e => { e.preventDefault(); zoom = Math.max(.7, Math.min(1.5, zoom * (e.deltaY < 0 ? 1.06 : 1 / 1.06))); }, { passive: false });

  stage.append(h('div.orbit-stars', { 'aria-hidden': 'true' }));
  root.append(h('section.orbit', h('div.bar-tools', h('h1', 'Orbit'),
    h('p.muted.small', phoneLike() ? 'Each ring is one person · tap a photo to bring it to the centre · tap the centre to open · drag to spin' : 'Each ring is one person · click a photo to bring it to the centre · click the centre to open it · drag to spin · wheel to come closer'),
    h('span.spacer'), mu.button, h('button.btn.sm', { type: 'button', onclick: deal }, icon('sparkle'), 'New sky')), stage, legend));
  deal();
  frame();
  onLeave(() => { cancelAnimationFrame(raf); mu.leave(); });
}
