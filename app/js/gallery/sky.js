/* Velora - js/gallery/sky.js: SKY (4.5.5, phone and PC). Every muse is a cluster of stars (one star per photo, in the colour Velora measured for it), joined into a
   little constellation, with her name beneath. Drag to look around, pinch or wheel to come closer; tap a cluster and the sky flies in - the stars become her photos;
   tap a photo to open it, "Whole sky" flies back out. The far stars shift a little as you move (depth). One canvas, plain 2D maths; motion off = no twinkle and no
   flight (it jumps). Contact Sheet photos are never used. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, isSheet, photosOf, display, tierFor } from './lib.js';
import { reduced, tint } from './fx.js';
import * as Gpu from '../core/gpu.js';                                // 5.1: the GPU support engine
import { shuffled, seeded, screenBottom } from './live.js';
import { musicFor } from './music.js';

const MAXSTARS = 36;
const hashOf = s => { let a = 7; for (let i = 0; i < s.length; i++) a = Math.imul(a ^ s.charCodeAt(i), 2654435761) >>> 0; return a; };
const hex = c => c ? (c[0] === '#' ? c : '#' + c) : '#cfd4ff';

/** The layout of the sky: one cluster per muse on a gentle spiral, her photos as stars around the middle. Pure (same muses = same sky) - the tests use it. */
export function layout(muses) {
  const R0 = 300, out = [];
  muses.forEach((m, i) => {
    const r = Math.sqrt(i + .35) * R0 * .85, a = i * 2.39996, cx = Math.cos(a) * r, cy = Math.sin(a) * r, rnd = seeded(hashOf(m.name || '' + i));
    const photos = shuffled(m.photos, rnd).slice(0, MAXSTARS), spread = 70 + Math.sqrt(photos.length) * 22;
    const stars = photos.map((p, k) => { const aa = rnd() * 6.283, rr = Math.sqrt(rnd()) * spread; return { p, x: cx + Math.cos(aa) * rr, y: cy + Math.sin(aa) * rr, ph: rnd() * 6.283, s: 2.4 + rnd() * 2.6 }; });
    // the constellation: the stars in order of the angle around the middle, joined one to the next (and a few across)
    const ring = stars.map((s, k) => ({ s, ang: Math.atan2(s.y - cy, s.x - cx) })).sort((p, q) => p.ang - q.ang).map(o => o.s);
    out.push({ m, name: m.name, cx, cy, spread, stars, ring });
  });
  return out;
}

export function page(root, _arg, ctx) {
  const muses = S.muses.filter(m => m.photos.length > 0 && !isSheet(m));
  if (!muses.length) { root.append(h('div.card.empty', h('h2', 'The sky is empty'), h('p', 'Open a folder with photos to light it up.'))); return; }
  const mu = musicFor('ctl'), still = reduced();
  const cv = h('canvas.lv-canvas', { role: 'img', 'aria-label': 'A sky of stars. Each cluster is a muse. Drag to look around, tap a cluster to fly in.' });
  const back = h('button.btn.sm.sk-back', { type: 'button', hidden: true, onclick: () => flyTo(null) }, icon('sky'), 'Whole sky');
  const label = h('div.sk-label');
  // 5.0.1: the hint sits inside the sky (and fades), so the sky reaches the bottom of the window - no empty band below it
  const hint = h('div.sk-hint', innerWidth < 760 ? 'Drag · pinch · tap a cluster' : 'Drag to look around · wheel to zoom · click a cluster to fly in');
  const stage = h('div.lv-stage.sk-stage', cv, label, hint, h('div.pu-bar', mu.button, back));
  root.append(h('div.sk-page', h('header.g-head', h('div', h('div.kicker', 'Sky'), h('h1', 'Every muse a constellation'))), stage));
  setTimeout(() => hint.classList.add('gone'), 7000);
  const g = cv.getContext('2d');
  const sky = layout(muses);
  const field = Array.from({ length: Gpu.rich(90) }, (_, i) => { const r = seeded(i * 977 + 5); return { x: r(), y: r(), z: .15 + r() * .5, s: .5 + r() * 1.1 }; });
  let W = 0, H = 0, dpr = 1, cam = { x: 0, y: 0, z: .5 }, goal = null, focus = null, dead = false, raf = 0, t0 = 0, mx = 0, my = 0;
  const pointers = new Map(); let pinch0 = 0, z0 = 1, drag = null;
  const imgs = new Map();
  const load = (p, w) => { let e = imgs.get(p.key); if (!e) { e = { im: new Image(), ok: false }; e.im.onload = () => { e.ok = true; }; e.im.src = '/' + tierFor(w) + '/' + p.key; imgs.set(p.key, e); } return e; };

  const extent = Math.max(...sky.map(c => Math.hypot(c.cx, c.cy) + c.spread)) + 60;
  const wholeZoom = () => Math.max(.12, Math.min(W, H) / 2 / extent);
  function size() { dpr = Gpu.sharpness(2); W = stage.clientWidth; H = stage.clientHeight; cv.width = Math.round(W * dpr); cv.height = Math.round(H * dpr); g.setTransform(dpr, 0, 0, dpr, 0, 0); }
  // the sky fills the window down to its bottom edge (or the phone's tab bar); measured from the page, not the screen, so a page
  // still sliding in (or scrolled) does not leave it short; measured again once the page has settled
  const fit = () => {
    const top = stage.getBoundingClientRect().top + (document.scrollingElement ? document.scrollingElement.scrollTop : scrollY), bottom = screenBottom();
    stage.style.height = Math.max(320, Math.floor(bottom - top - (innerWidth < 760 ? 16 : 20))) + 'px'; size();
    if (!goal && !focus) { cam.x = 0; cam.y = 0; cam.z = wholeZoom(); }
    else if (goal && !focus) goal.z = wholeZoom();                          // still drifting out: to the right size
  };
  const toScreen = (x, y) => ({ x: W / 2 + (x - cam.x) * cam.z, y: H / 2 + (y - cam.y) * cam.z });
  const toWorld = (sx, sy) => ({ x: cam.x + (sx - W / 2) / cam.z, y: cam.y + (sy - H / 2) / cam.z });

  function flyTo(c) {
    focus = c; back.hidden = !c; label.textContent = c ? display(c.name) + ' · ' + c.m.photos.length + ' photos' : '';
    label.classList.remove('in'); void label.offsetWidth; label.classList.add('in');          // 5.0.1: the name slides in
    const to = c ? { x: c.cx, y: c.cy, z: Math.min(W, H) / 2 / (c.spread + 40) } : { x: 0, y: 0, z: wholeZoom() };
    if (c) tint(c.stars[0] && c.stars[0].p);
    if (still) { cam = to; goal = null; return; }
    goal = to;
  }

  function draw(t) {
    g.clearRect(0, 0, W, H);
    // the far stars (depth: they move less than the clusters)
    for (const f of field) {
      const px = ((f.x * W - cam.x * cam.z * f.z * .1 - mx * 8 * f.z) % W + W) % W, py = ((f.y * H - cam.y * cam.z * f.z * .1 - my * 8 * f.z) % H + H) % H;
      g.globalAlpha = .25 + .35 * (still ? .5 : (Math.sin(t * .001 + f.x * 20) + 1) / 2); g.fillStyle = '#fff'; g.beginPath(); g.arc(px, py, f.s, 0, 6.283); g.fill();
    }
    g.globalAlpha = 1;
    const near = focus && cam.z > .8;                                       // zoomed in on one muse: her stars become photos
    labels.length = 0;
    for (const c of sky) {
      const o = toScreen(c.cx, c.cy), dim = focus && focus !== c ? .25 : 1;
      if (o.x < -c.spread * cam.z * 2 || o.x > W + c.spread * cam.z * 2 || o.y < -c.spread * cam.z * 2 || o.y > H + c.spread * cam.z * 2) continue;
      // the constellation lines
      g.globalAlpha = .22 * dim; g.strokeStyle = '#cfd4ff'; g.lineWidth = 1; g.beginPath();
      c.ring.forEach((s, i) => { const q = toScreen(s.x, s.y); if (i) g.lineTo(q.x, q.y); else g.moveTo(q.x, q.y); });
      g.closePath(); g.stroke();
      for (const s of c.stars) {
        const q = toScreen(s.x, s.y), tw = still ? 1 : .75 + .25 * Math.sin(t * .002 + s.ph);
        if (near && focus === c) {
          const w = Math.max(44, Math.min(120, s.s * cam.z * 9)), e = load(s.p, w);
          g.globalAlpha = 1; g.save(); g.beginPath(); g.arc(q.x, q.y, w / 2, 0, 6.283); g.fillStyle = hex(s.p.c); g.fill(); g.clip();
          if (e.ok) { const ar = e.im.naturalWidth / e.im.naturalHeight || 1, dw = ar > 1 ? w * ar : w, dh = ar > 1 ? w : w / ar; g.drawImage(e.im, q.x - dw / 2, q.y - dh / 2, dw, dh); }
          g.restore(); g.globalAlpha = .7; g.strokeStyle = '#fff'; g.lineWidth = 1.5; g.beginPath(); g.arc(q.x, q.y, w / 2, 0, 6.283); g.stroke();
        } else {
          const r = Math.max(1.6, s.s * Math.min(1.6, cam.z * 1.8)) * tw;
          g.globalAlpha = .18 * dim * tw; g.fillStyle = hex(s.p.c); g.beginPath(); g.arc(q.x, q.y, r * 3, 0, 6.283); g.fill();
          g.globalAlpha = .95 * dim; g.beginPath(); g.arc(q.x, q.y, r, 0, 6.283); g.fill();
        }
      }
      if (!near || focus !== c) labels.push({ c, x: o.x, y: o.y + (c.spread + 24) * cam.z, dim });
    }
    drawLabels();
    g.globalAlpha = 1;
  }
  /* 5.0.1: names never sit on top of each other. With many muses (54 at 10,000 photos) the biggest clusters - and the one under
     the pointer - get their name first; a name that would overlap one already written waits until you come closer. */
  const labels = [], order = sky.map((c, i) => i).sort((a, b) => sky[b].m.photos.length - sky[a].m.photos.length), rank = new Map(order.map((i, r) => [sky[i], r]));
  let hover = null;
  function drawLabels() {
    const fs = Math.max(11, Math.min(16, 12 + cam.z * 4));
    g.font = '600 ' + fs + 'px system-ui, sans-serif'; g.textAlign = 'center'; g.textBaseline = 'alphabetic';
    labels.sort((a, b) => (b.c === hover) - (a.c === hover) || (b.c === focus) - (a.c === focus) || rank.get(a.c) - rank.get(b.c));
    const taken = [];
    for (const l of labels) {
      const text = display(l.c.name), w = g.measureText(text).width + 10, box = { l: l.x - w / 2, r: l.x + w / 2, t: l.y - fs, b: l.y + 5 };
      if (box.r < 0 || box.l > W || box.b < 0 || box.t > H) continue;
      if (taken.some(o => box.l < o.r && box.r > o.l && box.t < o.b && box.b > o.t)) continue;
      taken.push(box);
      g.globalAlpha = .9 * l.dim; g.fillStyle = 'rgba(8,6,18,.55)';
      if (g.roundRect) { g.beginPath(); g.roundRect(box.l, box.t - 1, w, fs + 7, 6); g.fill(); }
      g.globalAlpha = (l.c === hover ? 1 : .88) * l.dim; g.fillStyle = '#fff'; g.fillText(text, l.x, l.y);
    }
  }
  function frame(t) {
    if (dead) return;
    raf = requestAnimationFrame(frame);
    if (document.hidden) return;
    if (goal) {
      const k = .12; cam.x += (goal.x - cam.x) * k; cam.y += (goal.y - cam.y) * k; cam.z += (goal.z - cam.z) * k;
      if (Math.abs(goal.x - cam.x) < .5 && Math.abs(goal.y - cam.y) < .5 && Math.abs(goal.z / cam.z - 1) < .004) { cam = goal; goal = null; }
    }
    draw(t);
  }

  // looking around: drag = move, pinch / wheel = zoom, tap = the cluster (or photo) under the finger
  const clamp = z => Math.max(wholeZoom() * .8, Math.min(6, z));
  cv.addEventListener('pointerdown', e => { cv.setPointerCapture(e.pointerId); pointers.set(e.pointerId, { x: e.clientX, y: e.clientY }); goal = null;
    if (pointers.size === 1) drag = { x: e.clientX, y: e.clientY, moved: 0, t: performance.now() };
    else { const [a, b] = [...pointers.values()]; pinch0 = Math.hypot(a.x - b.x, a.y - b.y); z0 = cam.z; drag = null; } });
  cv.addEventListener('pointermove', e => {
    const rc = cv.getBoundingClientRect(); mx = ((e.clientX - rc.left) / rc.width - .5) * 2; my = ((e.clientY - rc.top) / rc.height - .5) * 2;
    if (e.pointerType === 'mouse' && !pointers.size) hover = clusterAt(e.clientX - rc.left, e.clientY - rc.top);   // the name under the mouse always shows
    if (!pointers.has(e.pointerId)) return; pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    if (pointers.size === 2) { const [a, b] = [...pointers.values()]; cam.z = clamp(z0 * Math.hypot(a.x - b.x, a.y - b.y) / (pinch0 || 1)); return; }
    if (drag) { const dx = e.clientX - drag.x, dy = e.clientY - drag.y; drag.moved += Math.abs(dx) + Math.abs(dy); drag.x = e.clientX; drag.y = e.clientY; cam.x -= dx / cam.z; cam.y -= dy / cam.z; }
  });
  const end = e => {
    pointers.delete(e.pointerId);
    if (drag && drag.moved < 10 && performance.now() - drag.t < 500) tap(e);
    drag = null;
  };
  cv.addEventListener('pointerup', end); cv.addEventListener('pointercancel', e => { pointers.delete(e.pointerId); drag = null; });
  cv.addEventListener('wheel', e => { e.preventDefault(); const w = toWorld(e.offsetX, e.offsetY); cam.z = clamp(cam.z * Math.exp(-e.deltaY * .0015)); cam.x = w.x - (e.offsetX - W / 2) / cam.z; cam.y = w.y - (e.offsetY - H / 2) / cam.z; goal = null; }, { passive: false });
  function tap(e) {
    const rc = cv.getBoundingClientRect(), sx = e.clientX - rc.left, sy = e.clientY - rc.top;
    if (focus && cam.z > .8) {                                              // a photo of the muse we are in
      const list = focus.m.photos;
      let best = null, bd = 1e9;
      for (const s of focus.stars) { const q = toScreen(s.x, s.y), d = Math.hypot(q.x - sx, q.y - sy), w = Math.max(44, Math.min(120, s.s * cam.z * 9)); if (d < w / 2 && d < bd) { bd = d; best = s; } }
      if (best) { if (navigator.vibrate) navigator.vibrate(8); ctx.open(list, Math.max(0, list.indexOf(best.p)), null); return; }
    }
    const hit = clusterAt(sx, sy);                                          // the nearest cluster
    if (hit && hit !== focus) flyTo(hit); else if (!hit && focus) flyTo(null);
  }
  function clusterAt(sx, sy) {
    let hit = null, bd = 1e9;
    for (const c of sky) { const o = toScreen(c.cx, c.cy), d = Math.hypot(o.x - sx, o.y - sy), r = (c.spread + 30) * cam.z; if (d < r && d < bd) { bd = d; hit = c; } }
    return hit;
  }
  const onRes = () => fit(); addEventListener('resize', onRes);
  fit(); setTimeout(fit, 300); setTimeout(fit, 1000);
  // 5.0.1: the sky opens close up and drifts back to show every constellation (once; motion off = it simply stands there)
  if (!still) { cam.z = wholeZoom() * 2.6; goal = { x: 0, y: 0, z: wholeZoom() }; }
  cv.__velora = {                                                          // for the tests
    names: () => sky.map(c => c.name), focus: () => focus ? focus.name : null, zoom: () => cam.z,
    at: name => { const c = sky.find(x => x.name === name), o = toScreen(c.cx, c.cy), r = cv.getBoundingClientRect(); return { x: r.left + o.x, y: r.top + o.y }; },
    star: () => { const c = focus || sky[0], s = c.stars[0], o = toScreen(s.x, s.y), r = cv.getBoundingClientRect(); return { x: r.left + o.x, y: r.top + o.y }; }
  };
  raf = requestAnimationFrame(frame);
  onLeave(() => { dead = true; cancelAnimationFrame(raf); removeEventListener('resize', onRes); mu.leave(); imgs.clear(); });
}
