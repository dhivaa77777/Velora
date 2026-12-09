/* Velora - js/gallery/tunnel.js: TUNNEL (4.5.5, phone). You fly through your photos: they come out of the dark ahead, grow, and rush past.
     - swipe UP to go faster (it eases back to a gentle cruise), swipe DOWN to slow right down; hold = stop, so a photo can be looked at
     - tap a photo to open it (the nearest one under the finger); speed lines grow with the speed
   One canvas, plain 2D maths per frame (no WebGL); motion off = the photos stand still in a calm ring. Contact Sheet photos are never used. */
import { h } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { tierFor } from './lib.js';
import { reduced, tint } from './fx.js';
import * as Gpu from '../core/gpu.js';                                // 5.1: the GPU support engine
import { pool, shuffled, fitStage, stageTip } from './live.js';
import { want } from '../core/images.js';
import { musicFor } from './music.js';
import { keepAwake } from './awake.js';

const N = 9, CRUISE = .09, MAXV = .9;

/** Where a photo of the tunnel is on the screen: z = 1 (far, at the middle) to 0 (here); pure - the tests use it. */
export function project(z, ang, W, H) {
  const k = 1 / (1 + z * 6), R = Math.min(W, H) * .6;
  return { k, x: W / 2 + Math.cos(ang) * R * k * 1.15, y: H / 2 + Math.sin(ang) * R * k * .95, a: Math.max(0, Math.min(1, (1 - z) * 3.2)) * Math.min(1, z * 14) };
}

export function page(root, _arg, ctx) {
  const photos = shuffled(pool());
  if (photos.length < 3) { root.append(h('div.card.empty', h('h2', 'Tunnel needs a few photos'), h('p', 'Open a folder with at least three photos.'))); return; }
  const mu = musicFor('ctl'), release = keepAwake(), still = reduced();
  const cv = h('canvas.lv-canvas', { 'aria-label': 'A tunnel of photos. Swipe up to go faster, hold to stop, tap a photo to open it.', role: 'img' });
  const stage = h('div.lv-stage.tu-stage', cv, h('div.pu-bar', mu.button));
  // 5.0.1: the tip lives inside the tunnel and fades; the tunnel reaches down to the music bar
  root.append(h('div.tu-page', h('header.g-head', h('div', h('div.kicker', 'Tunnel'), h('h1', 'Fly through your photos'))), stage));
  stageTip(stage, 'Swipe up = faster · down = slower · hold = stop', 6000);
  const g = cv.getContext('2d');
  let W = 0, H = 0, dpr = 1, next = 0, v = CRUISE, hold = false, dead = false, raf = 0, last = 0, drag = null;
  const items = [];
  const imgs = new Map();
  const tier = () => tierFor(Math.min(W, 420) * .8);
  // through the Image Hub: a photo met again (the tunnel loops) comes from memory, not the network
  const load = p => { let e = imgs.get(p.key); if (!e) { e = { im: new Image(), ok: false }; e.im.onload = () => { e.ok = true; }; imgs.set(p.key, e); want(tier(), p, { lane: 'next' }).then(u => { if (!dead) e.im.src = u; }).catch(() => { }); } return e; };
  const take = () => photos[next++ % photos.length];
  for (let i = 0; i < N; i++) items.push({ p: take(), z: (i + 1) / N * .98 + .02, ang: i * 2.399 });
  items.forEach(it => load(it.p));

  function size() {
    dpr = Gpu.sharpness(2); W = stage.clientWidth; H = stage.clientHeight;
    cv.width = Math.round(W * dpr); cv.height = Math.round(H * dpr); g.setTransform(dpr, 0, 0, dpr, 0, 0);
  }
  const fit = fitStage(stage, { after: () => size() });
  const rect = it => { const q = project(it.z, it.ang, W, H), ar = Math.max(.7, Math.min(1.4, (it.p.w > 0 && it.p.h > 0 ? it.p.w / it.p.h : .75))), w = Math.min(W, H) * .62 * q.k, hh = w / ar; return { ...q, w, h: hh, l: q.x - w / 2, t: q.y - hh / 2 }; };

  function draw(dt) {
    g.clearRect(0, 0, W, H);
    // speed lines from the middle
    const sp = Math.min(1, v / MAXV);
    g.save(); g.translate(W / 2, H / 2); g.lineCap = 'round';
    const ns = Gpu.rich(28);                                  // speed streaks: more on a strong card (the GPU engine)
    for (let i = 0; i < ns; i++) {
      const a = i / ns * Math.PI * 2 + (i % 3) * .05, r0 = Math.min(W, H) * (.12 + ((i * 37) % 10) / 40), len = (8 + sp * 160) * (.4 + (i % 5) / 5);
      g.strokeStyle = 'rgba(255,255,255,' + (.05 + sp * .28).toFixed(3) + ')'; g.lineWidth = 1 + sp * 1.5;
      g.beginPath(); g.moveTo(Math.cos(a) * r0, Math.sin(a) * r0); g.lineTo(Math.cos(a) * (r0 + len), Math.sin(a) * (r0 + len)); g.stroke();
    }
    g.restore();
    const order = items.slice().sort((a, b) => b.z - a.z);                   // far first
    for (const it of order) {
      const r = rect(it); if (r.a <= .01) continue;
      const e = load(it.p), rad = 14 * r.k + 4;
      g.save(); g.globalAlpha = r.a;
      g.shadowColor = it.p.c ? (it.p.c[0] === '#' ? it.p.c : '#' + it.p.c) : 'rgba(255,255,255,.6)'; g.shadowBlur = 24 * r.k;
      g.beginPath(); g.roundRect ? g.roundRect(r.l, r.t, r.w, r.h, rad) : g.rect(r.l, r.t, r.w, r.h);
      g.fillStyle = it.p.c ? (it.p.c[0] === '#' ? it.p.c : '#' + it.p.c) : '#333'; g.fill(); g.shadowBlur = 0;
      g.clip();
      if (e.ok) g.drawImage(e.im, r.l, r.t, r.w, r.h);
      g.restore();
      g.save(); g.globalAlpha = r.a * .5; g.strokeStyle = '#fff'; g.lineWidth = 1.5; g.beginPath(); g.roundRect ? g.roundRect(r.l, r.t, r.w, r.h, rad) : g.rect(r.l, r.t, r.w, r.h); g.stroke(); g.restore();
    }
  }
  function frame(t) {
    if (dead) return;
    raf = requestAnimationFrame(frame);
    if (document.hidden) { last = t; return; }
    const dt = Math.min(.05, (t - last) / 1000 || .016); last = t;
    if (!still) {
      const target = hold ? 0 : CRUISE; v += (target - v) * Math.min(1, dt * (hold ? 5 : 1.6));
      for (const it of items) {
        it.z -= v * dt; it.ang += dt * .05 * (hold ? 0 : 1);
        if (it.z <= .02) { it.p = take(); load(it.p); it.z = 1; it.ang = Math.random() * Math.PI * 2; tint(it.p); }
      }
    }
    draw(dt);
  }

  // touch: swipe up/down = speed, hold = stop, tap = open the photo under the finger
  cv.addEventListener('pointerdown', e => { cv.setPointerCapture(e.pointerId); drag = { x: e.clientX, y: e.clientY, ly: e.clientY, t: performance.now(), moved: 0 }; hold = false; drag.timer = setTimeout(() => { if (drag && drag.moved < 8) hold = true; }, 320); });
  cv.addEventListener('pointermove', e => { if (!drag) return; const dy = e.clientY - drag.ly; drag.ly = e.clientY; drag.moved += Math.abs(dy) + Math.abs(e.clientX - drag.x) * 0; if (Math.abs(dy) > 0) { hold = false; v = Math.max(0, Math.min(MAXV, v - dy * .006)); } });
  const up = e => {
    if (!drag) return; clearTimeout(drag.timer);
    const tap = drag.moved < 8 && performance.now() - drag.t < 320; drag = null; hold = false;
    if (tap) {
      const rc = cv.getBoundingClientRect(), x = e.clientX - rc.left, y = e.clientY - rc.top;
      const hit = items.slice().sort((a, b) => a.z - b.z).find(it => { const r = rect(it); return r.a > .2 && x >= r.l && x <= r.l + r.w && y >= r.t && y <= r.t + r.h; });
      if (hit) { const i = photos.indexOf(hit.p); if (navigator.vibrate) navigator.vibrate(8); ctx.open(photos, Math.max(0, i), null); }
    }
  };
  cv.addEventListener('pointerup', up);
  cv.addEventListener('pointercancel', () => { if (drag) clearTimeout(drag.timer); drag = null; hold = false; });
  const onRes = () => fit(); addEventListener('resize', onRes);
  fit(); setTimeout(fit, 300);
  raf = requestAnimationFrame(frame);
  onLeave(() => { dead = true; cancelAnimationFrame(raf); removeEventListener('resize', onRes); release(); mu.leave(); imgs.clear(); });
}
