/* Velora - js/gallery/spectrum.js: THE SPECTRUM (4.5.2). A way to look at the gallery that is about COLOUR instead of people or dates: drag along the rainbow
   and the whole room re-gathers itself around that colour - every photo that is closest to it floats to the front, and the room's glow changes with it.
   Made for 10,000+ photos: only the closest 160 are drawn at a time ("Show more" adds 160), every photo is whole in its own shape (justified rows, nothing
   cropped) from a sharp enough copy, and the tiles slide to their new places instead of jumping. The colour of each photo is Velora's own (p.c), computed
   on this PC; nothing leaves it. Works in the light and dark theme (the glow and the bar follow it). */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, on, photosOf, museOrder, isSheet, display, src } from './lib.js';
import { count } from './fx.js';
import { hslOf } from './canvas.js';

const STEP = 160, GAP = 6;
const PRESETS = [['Rainbow', null], ['Warm', 18], ['Sunny', 48], ['Fresh', 120], ['Sea', 190], ['Blue', 225], ['Violet', 275], ['Pink', 325]];
const tierFor = px => px <= 440 ? 't' : px <= 920 ? 'g' : px <= 1700 ? 'm' : 'o';
const ORDER = { t: 0, g: 1, m: 2, o: 3 };
const dist = (a, b) => { const d = Math.abs(a - b) % 360; return d > 180 ? 360 - d : d; };

/** which of the photos belong in the room: the colour wanted (a hue 0-359, or null = the whole rainbow), how light / how vivid, and whose. Pure - the tests use it. */
export function pick(items, want, limit) {
  let pool = items.filter(x => (want.light === 'any' || (want.light === 'dark' ? x.l < .36 : want.light === 'mid' ? x.l >= .36 && x.l <= .66 : x.l > .66))
    && (want.sat === 'any' || (want.sat === 'soft' ? x.s < .45 : x.s >= .45)) && (!want.who || x.p.muse === want.who));
  if (want.hue == null) {                                                   // the whole rainbow: in colour order, evenly spread
    pool.sort((a, b) => a.h - b.h || a.l - b.l);
    if (pool.length <= limit) return pool;
    const out = []; for (let k = 0; k < limit; k++) out.push(pool[Math.floor((k + .5) * pool.length / limit)]); return out;
  }
  const score = x => (x.s < .1 ? 180 : dist(x.h, want.hue)) + (1 - x.s) * 22;   // greys are far from every hue; washed-out colours a little farther
  pool = pool.map(x => ({ x, k: score(x) })).sort((a, b) => a.k - b.k).slice(0, limit).map(o => o.x);
  return pool;
}

/** justified rows (every photo whole, in its own shape) for a width: [{ x, y, w, h, p }] and the total height */
export function layoutRows(list, W, rowH) {
  const out = []; let cur = [], sumA = 0, y = 0;
  const close = last => {
    if (!cur.length) return;
    const fit = (W - GAP * (cur.length - 1)) / sumA;                          // the row height at which the photos exactly fill the width
    let rh = last ? rowH : fit; rh = Math.max(rowH * .6, Math.min(rh, rowH * 1.5));
    rh = Math.min(rh, fit);                                                  // never wider than the screen: a panorama alone in a row shrinks instead of overflowing (phones)
    let x = 0; for (const it of cur) { const w = rh * it.p.w / it.p.h; out.push({ x, y, w, h: rh, p: it.p }); x += w + GAP; }
    y += rh + GAP; cur = []; sumA = 0;
  };
  for (const it of list) { cur.push(it); sumA += it.p.w / it.p.h; if (sumA * rowH + GAP * (cur.length - 1) >= W) close(false); }
  close(true);
  return { tiles: out, height: Math.max(0, y - GAP) };
}

export function page(root, _arg, ctx) {
  let muses = [], items = [], all = 0;
  const derive = () => {                                                      // only photos whose colour is measured join the room
    muses = museOrder().filter(m => !isSheet(m) && m.photos.length);
    const list = muses.flatMap(m => photosOf(m)); all = list.length;
    items = []; for (const p of list) { const v = hslOf(p.c); if (v) items.push({ p, h: v[0], s: v[1], l: v[2] }); }
  };
  derive();
  if (!all) { root.append(h('div.card.empty', h('h2', 'Nothing to show yet'), h('p', 'This folder has no photos.'))); return; }
  const want = { hue: null, light: 'any', sat: 'any', who: '' };
  let limit = STEP, matched = 0;

  const handle = h('i.sp-handle'), hueBar = h('div.sp-hues', { role: 'slider', tabindex: '0', 'aria-label': 'Colour', 'aria-valuemin': '0', 'aria-valuemax': '359', 'aria-valuetext': 'The whole rainbow' }, handle);
  const info = h('p.muted.small');
  const room = h('div.sp-room');
  const more = h('button.btn.sm', { type: 'button', onclick: () => { limit += STEP; update(true); } }, 'Show more');
  const chips = PRESETS.map(([name, hue]) => h('button.sp-chip', { type: 'button', style: { '--c': hue == null ? 'var(--acc)' : 'hsl(' + hue + ' var(--sp-s) var(--sp-l))' }, 'aria-pressed': String(hue === want.hue), onclick: () => setHue(hue) }, h('i'), name));
  const seg = (label, key, opts) => h('div.seg', { role: 'group', 'aria-label': label }, opts.map(([v, t]) => h('button', { type: 'button', 'aria-pressed': String(want[key] === v), onclick: e => { want[key] = v; for (const b of e.currentTarget.parentNode.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); limit = STEP; update(true); } }, t)));
  const who = h('select.select', { 'aria-label': 'Whose photos', onchange: e => { want.who = e.target.value; limit = STEP; update(true); } }, h('option', { value: '' }, 'Everyone'), muses.map(m => h('option', { value: m.name }, display(m.name))));
  const page = h('section.sp-page', { style: { '--sp-h': 265 } },
    h('div.bar-tools', h('h1', 'The Spectrum'), h('p.muted.small', count(all) + ' photos · drag along the rainbow'), h('span.spacer'), who),
    h('div.sp-ctl', hueBar, h('div.sp-chips', chips), h('div.sp-seg', seg('Lightness', 'light', [['any', 'Any light'], ['dark', 'Dark'], ['mid', 'Mid'], ['light', 'Light']]), seg('Colour strength', 'sat', [['any', 'Any strength'], ['soft', 'Soft'], ['vivid', 'Vivid']]))),
    info, room, h('div.sp-more', more));
  root.append(page);

  /* ---- the tiles: elements are reused, so a tile glides to its new place and its picture is never loaded twice ---- */
  const els = new Map(); let W = 0, order = [];
  function tileEl(p) {
    let e = els.get(p.key); if (e) return e;
    const img = h('img', { alt: '', draggable: 'false', decoding: 'async' }); img.setAttribute('data-photo', '');
    const el = h('button.sp-tile', { type: 'button', 'aria-label': 'Open this photo', onclick: () => { const list = order.map(x => x.p); ctx.list = list; ctx.open(list, list.indexOf(p), null); } }, img);
    e = { el, img, tier: null, p, fresh: true }; els.set(p.key, e); room.append(el); return e;
  }
  function paint() {
    if (!W) return;
    const rowH = Math.max(140, Math.min(230, W / 6.2)), L = layoutRows(order, W, rowH), dpr = Math.max(1, devicePixelRatio || 1), alive = new Set();
    room.style.height = L.height + 'px';
    for (const t of L.tiles) {
      alive.add(t.p.key); const e = tileEl(t.p), need = tierFor(t.w * dpr);
      if (!e.tier || ORDER[need] > ORDER[e.tier]) { e.tier = need; e.img.src = src(need, t.p); }           // a sharper copy only ever replaces a softer one
      e.el.style.width = t.w + 'px'; e.el.style.height = t.h + 'px'; e.el.style.transform = 'translate(' + t.x + 'px,' + t.y + 'px)';
      if (e.fresh) { e.fresh = false; e.el.classList.add('new'); requestAnimationFrame(() => requestAnimationFrame(() => e.el.classList.remove('new'))); }
      e.el.classList.remove('gone');
    }
    for (const [k, e] of els) if (!alive.has(k)) { e.el.classList.add('gone'); setTimeout(() => { if (e.el.classList.contains('gone')) { e.el.remove(); els.delete(k); } }, 420); }
  }
  let pend = false;
  function update(keepScroll) {
    order = pick(items, want, limit);
    matched = items.length;
    const first = order[0];
    page.style.setProperty('--sp-h', want.hue == null ? (first ? Math.round(first.h) : 265) : want.hue);
    const measuring = all - items.length;
    info.textContent = measuring > 0 ? 'Measuring colours: ' + count(items.length) + ' of ' + count(all) + ' photos so far - the rest join the room as they are measured (only the first visit). ' + (want.hue == null ? '' : count(order.length) + ' closest shown.') : want.hue == null ? 'The whole rainbow, evenly spread - drag the colour bar, or tap a colour.' : count(order.length) + ' photos closest to this colour' + (order.length >= limit ? ' · "Show more" for more' : '');
    more.hidden = order.length < limit;
    if (!pend) { pend = true; requestAnimationFrame(() => { pend = false; paint(); }); }
  }
  function setHue(hue) {
    want.hue = hue; limit = STEP;
    handle.style.left = hue == null ? '0%' : (hue / 360 * 100) + '%'; hueBar.classList.toggle('any', hue == null);
    if (hue != null) hueBar.style.setProperty('--sp-hh', Math.round(hue));                // the thumb wears the colour it has picked
    hueBar.setAttribute('aria-valuetext', hue == null ? 'The whole rainbow' : 'Colour ' + Math.round(hue) + ' degrees');
    PRESETS.forEach(([, v], k) => chips[k].setAttribute('aria-pressed', String(v === hue)));
    update();
  }
  const fromX = e => { const r = hueBar.getBoundingClientRect(); return Math.max(0, Math.min(359, (e.clientX - r.left) / r.width * 360)); };
  // A real slider (4.5.3): the thumb sticks to the pointer while it is held (no gliding behind it), the room follows once per frame, and letting go
  // anywhere - even outside the bar - ends the drag. (Before, the thumb glided to every new place, so dragging felt like a series of clicks.)
  let dragging = false, moveRaf = 0, lastX = null;
  const stop = e => { if (!dragging) return; dragging = false; hueBar.classList.remove('drag'); try { hueBar.releasePointerCapture(e.pointerId); } catch { } };
  hueBar.addEventListener('pointerdown', e => {
    if (e.button != null && e.button > 0) return;
    dragging = true; hueBar.classList.add('drag'); try { hueBar.setPointerCapture(e.pointerId); } catch { }
    e.preventDefault(); setHue(fromX(e));
  });
  hueBar.addEventListener('pointermove', e => {
    if (!dragging) return;
    lastX = e.clientX;
    if (!moveRaf) moveRaf = requestAnimationFrame(() => { moveRaf = 0; if (dragging && lastX != null) setHue(fromX({ clientX: lastX })); });
  });
  hueBar.addEventListener('pointerup', e => { if (dragging) setHue(fromX(e)); stop(e); }); hueBar.addEventListener('pointercancel', stop); hueBar.addEventListener('lostpointercapture', stop);
  hueBar.addEventListener('keydown', e => {
    const cur = want.hue == null ? 0 : want.hue; let v = null;
    if (e.key === 'ArrowRight' || e.key === 'ArrowUp') v = (cur + 12) % 360; else if (e.key === 'ArrowLeft' || e.key === 'ArrowDown') v = (cur + 348) % 360; else if (e.key === 'Escape' || e.key === 'Home') v = -1;
    if (v == null) return; e.preventDefault(); setHue(v === -1 ? null : v);
  });
  const ro = new ResizeObserver(() => { const w = Math.floor(room.getBoundingClientRect().width); if (w && Math.abs(w - W) > 2) { W = w; paint(); } });
  ro.observe(room);
  const off = on(what => { if (what === 'change') { derive(); update(); } });
  onLeave(() => { off(); ro.disconnect(); els.clear(); });
  // for the tests
  room.__velora = { pick: () => order.map(x => x.p), setHue, want, tiles: () => [...els.values()].filter(e => !e.el.classList.contains('gone')).map(e => ({ key: e.p.key, w: parseFloat(e.el.style.width), h: parseFloat(e.el.style.height), pw: e.p.w, ph: e.p.h, tier: e.tier })) };
  update();
}
