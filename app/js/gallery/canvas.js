/* Velora - js/gallery/canvas.js: THE CANVAS (4.5, Windows). One endless space where every person is an island of their own photos.
   Drag to move, scroll to zoom, click a photo to open it, double-click to zoom in, arrow keys and + - too.

   The rules from the owner, built in:
   - EVERY PHOTO KEEPS ITS OWN SHAPE. A photo's box is exactly its own width : height - rows are justified by shape, nothing is cropped, stretched or
     squared up (the old problem of "every image the same size" cannot happen here).
   - QUALITY NEVER DROPS. Each photo is drawn from the smallest copy that is still sharp at its size on screen (480 / 1000 / 1800 px) and from the ORIGINAL
     file when it is big on screen; while a sharper copy loads, the best one already there is shown.
   - Photos too small to see (a speck on the whole-world view) are a colour block until you zoom in, so thousands of photos never flood the loader.
   - Contact Sheet photos stay out (as in Swipe, Feed and Orbit). Nothing leaves this PC; the page is drawn locally. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { prefs, setPref } from '../core/ui.js';
import { S, on, photosOf, museOrder, isSheet, display, src, ref } from './lib.js';
import { count, reduced } from './fx.js';
import * as Gpu from '../core/gpu.js';                                // 5.1: the GPU support engine

/* 4.5.2 - made for libraries of 10,000+ photos. THREE LEVELS OF DETAIL: far away every island is a cover card (a small mosaic of its photos, whole, in their own
   shapes, with the name and the count); as you zoom in the card melts into the island's rows; close up you see every photo. THREE LAYOUTS: People (an island each),
   Time (an island per year, or per month in a busy year) and Colour (an island per colour family). Every island can be MOVED (drag its name) and the place is
   remembered on this device (by code, never by name); "Tidy" puts them back. */
const ROW = 190, GAP = 8, PAD = 56, HEAD = 96, MAXZ = 12;
const COVER_MAX = 380, FULL_MIN = 620;                    // an island narrower than this on screen is a cover card; wider than FULL_MIN it is all photos
const TIERS = [['t', 440], ['g', 920], ['m', 1700], ['o', Infinity]];
const tierOf = need => { for (const [t, max] of TIERS) if (need <= max) return t; return 'o'; };
const ORDER = { t: 0, g: 1, m: 2, o: 3 };
const colourOf = p => (p && /^#[0-9a-f]{6}$/i.test(p.c || '')) ? p.c : '#2b2340';
const HUES = ['Reds', 'Oranges', 'Yellows', 'Limes', 'Greens', 'Mints', 'Cyans', 'Azures', 'Blues', 'Violets', 'Magentas', 'Roses'];
const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** [h 0-360, s 0-1, l 0-1] of a '#rrggbb' (null while Velora is still measuring it) */
export function hslOf(hex) {
  const m = /^#([0-9a-f]{6})$/i.exec(hex || ''); if (!m) return null;                      // null = this photo's colour is not measured yet
  const n = parseInt(m[1], 16), r = (n >> 16 & 255) / 255, g = (n >> 8 & 255) / 255, b = (n & 255) / 255, mx = Math.max(r, g, b), mn = Math.min(r, g, b), l = (mx + mn) / 2, d = mx - mn;
  if (!d) return [0, 0, l];
  const s = d / (1 - Math.abs(2 * l - 1)); let hh = mx === r ? ((g - b) / d) % 6 : mx === g ? (b - r) / d + 2 : (r - g) / d + 4; hh *= 60; if (hh < 0) hh += 360;
  return [hh, s, l];
}
/** which colour family a photo's colour belongs to: 0-11 a hue, 12 dark, 13 light, 14 grey */
export function colourFamily(hex) { const v = hslOf(hex); if (!v) return 15; const [hh, s, l] = v; return l < .16 ? 12 : l > .9 ? 13 : s < .12 ? 14 : Math.floor(((hh + 15) % 360) / 30); }
const FAMILY_NAME = f => f < 12 ? HUES[f] : f === 12 ? 'Darks' : f === 13 ? 'Lights' : f === 14 ? 'Greys' : 'Not measured yet';

/** the groups of photos for a layout: [{ key, name, list }] - People: one per person (in the gallery's order), Time, Colour */
export function groupsFor(mode, muses, photosFor) {
  if (mode === 'time') {
    const all = muses.flatMap(m => photosFor(m)), years = new Map();
    for (const p of all) { const y = p.t ? new Date(p.t).getFullYear() : 0; if (!years.has(y)) years.set(y, []); years.get(y).push(p); }
    const out = [];
    for (const y of [...years.keys()].sort((a, b) => b - a)) {
      const list = years.get(y).sort((a, b) => a.t - b.t);
      if (list.length > 2400 && y) {                                          // a busy year: an island per month
        const mo = new Map(); for (const p of list) { const k = new Date(p.t).getMonth(); if (!mo.has(k)) mo.set(k, []); mo.get(k).push(p); }
        for (const k of [...mo.keys()].sort((a, b) => b - a)) out.push({ key: 't' + y + '-' + k, name: MONTHS[k] + ' ' + y, list: mo.get(k) });
      } else out.push({ key: 't' + y, name: y ? String(y) : 'Undated', list });
    }
    return out;
  }
  if (mode === 'colour') {
    const fam = new Map(); for (const m of muses) for (const p of photosFor(m)) { const f = colourFamily(p.c); if (!fam.has(f)) fam.set(f, []); fam.get(f).push(p); }
    return [...fam.keys()].sort((a, b) => a - b).map(f => ({ key: 'c' + f, name: FAMILY_NAME(f), list: fam.get(f).sort((a, b) => (hslOf(a.c) || [0, 0, 0])[2] - (hslOf(b.c) || [0, 0, 0])[2]) }));
  }
  return muses.map(m => ({ key: ref(m.name), name: m.name, list: photosFor(m) })).filter(g => g.list.length);
}

/** the whole world: islands of justified rows, packed on shelves, each with a cover mosaic. Pure maths - no drawing.
    `groups` are [{ key, name, list }]; `saved` is { key: [x, y] } for islands the owner moved. Old call (muses, photosFor) still works. */
export function buildWorld(groups, photosFor, saved) {
  if (photosFor) groups = groups.map(m => ({ key: ref(m.name), name: m.name, list: photosFor(m) }));
  const isl = [];
  for (const gr of groups) {
    const list = gr.list; if (!list.length) continue;
    const asp = list.reduce((s, p) => s + p.w / p.h, 0) / list.length;
    const target = Math.max(3 * ROW, Math.min(2600, Math.sqrt(list.length * asp) * ROW * 1.25));
    const rows = []; let cur = [], sumA = 0;
    const close = last => {
      if (!cur.length) return;
      let rh = last ? ROW : (target - GAP * (cur.length - 1)) / sumA;
      rh = Math.max(ROW * .5, Math.min(rh, ROW * 1.6));
      rows.push({ h: rh, items: cur.map(p => ({ p, w: rh * p.w / p.h, h: rh })) });
      cur = []; sumA = 0;
    };
    for (const p of list) { cur.push(p); sumA += p.w / p.h; if (sumA * ROW + GAP * (cur.length - 1) >= target) close(false); }
    close(true);
    let y = HEAD, w = 0;
    for (const r of rows) { let x = 0; for (const it of r.items) { it.x = x; it.y = y; x += it.w + GAP; } r.x1 = x - GAP; w = Math.max(w, r.x1); r.y = y; y += r.h + GAP; }
    isl.push({ key: gr.key, name: gr.name, w, h: y - GAP, rows, n: list.length, list });
  }
  const area = isl.reduce((s, i) => s + (i.w + 2 * PAD) * (i.h + 2 * PAD), 0);
  const maxW = Math.max(0, ...isl.map(i => i.w)) + 2 * PAD, shelfW = Math.max(maxW, Math.sqrt(area) * 1.35);
  let x = 0, y = 0, rowH = 0;
  for (const i of isl) {
    if (x > 0 && x + i.w + 2 * PAD > shelfW) { x = 0; y += rowH; rowH = 0; }
    place(i, x + PAD, y + PAD); x += i.w + 2 * PAD; rowH = Math.max(rowH, i.h + 2 * PAD);
    cover(i);
  }
  for (const i of isl) if (saved && saved[i.key]) place(i, saved[i.key][0], saved[i.key][1]);      // the places the owner chose
  const world = { islands: isl, w: 0, h: 0 }; rebound(world);
  return world;
}
/** move an island (and every photo of it) so that its top-left corner is at (x, y) */
function place(i, x, y) {
  const dx = x - (i.x == null ? 0 : i.x), dy = y - (i.y == null ? 0 : i.y);
  i.x = x; i.y = y;
  for (const r of i.rows) { r.y += dy; for (const it of r.items) { it.x += dx; it.y += dy; } }
}
function rebound(world) { world.w = Math.max(10, ...world.islands.map(i => i.x + i.w + PAD)); world.h = Math.max(10, ...world.islands.map(i => i.y + i.h + PAD)); }
/** the cover: up to 9 photos spread over the island, whole and in their own shapes, justified in up to 3 rows inside the island's box (relative coordinates) */
function cover(i) {
  const n = Math.min(9, i.list.length), pick = []; for (let k = 0; k < n; k++) pick.push(i.list[Math.floor((k + .5) * i.list.length / n)]);
  const per = n <= 3 ? n : n <= 6 ? Math.ceil(n / 2) : 3, gap = i.w * .018, rows = [];
  for (let k = 0; k < n; k += per) rows.push(pick.slice(k, k + per));
  let H = 0; const built = rows.map(r => { const a = r.reduce((s, p) => s + p.w / p.h, 0), rh = (i.w - gap * (r.length - 1)) / a; H += rh; return { r, rh }; }); H += gap * (rows.length - 1);
  const k = Math.min(1, i.h / H), items = []; let yy = (i.h - H * k) / 2;
  for (const { r, rh } of built) { const hh = rh * k, tw = r.reduce((s, p) => s + hh * p.w / p.h, 0) + gap * k * (r.length - 1); let xx = (i.w - tw) / 2; for (const p of r) { const ww = hh * p.w / p.h; items.push({ p, rx: xx, ry: yy, w: ww, h: hh }); xx += ww + gap * k; } yy += hh + gap * k; }
  i.cover = items;
}

export function page(root, _arg, ctx) {
  const muses = museOrder().filter(m => !isSheet(m) && m.photos.length);
  const total = muses.reduce((a, m) => a + photosOf(m).length, 0);
  if (!total) { root.append(h('div.card.empty', h('h2', 'Nothing to show yet'), h('p', 'This folder has no photos.'))); return; }
  let mode = ['people', 'time', 'colour'].includes(prefs().canvas_layout) ? prefs().canvas_layout : 'people';
  const SAVE = 'velora.cv.';
  const saved = () => { try { return JSON.parse(localStorage.getItem(SAVE + mode) || '{}'); } catch { return {}; } };
  const keep = () => { try { const o = {}; for (const i of world.islands) o[i.key] = [Math.round(i.x), Math.round(i.y)]; localStorage.setItem(SAVE + mode, JSON.stringify(o)); } catch { /* private mode */ } };
  let world = buildWorld(groupsFor(mode, muses, photosOf), null, saved());

  const canvas = h('canvas.cv', { tabindex: '0', role: 'application', 'aria-label': 'Photo canvas. Drag to move, scroll to zoom, arrow keys move, plus and minus zoom, Enter opens the photo in the middle.' });
  const mini = h('canvas.cv-mini', { 'aria-hidden': 'true', width: 180, height: 120 });
  const tip = h('div.cv-tip', { hidden: true });
  const stage = h('div.cv-stage', canvas, tip, mini);
  const jump = h('select.select', { 'aria-label': 'Go to', onchange: e => { const i = world.islands.find(x => x.key === e.target.value); if (i) focusIsland(i); e.target.value = ''; } });
  // 5.0.1: the list is spread into the select (an array handed to replaceChildren as one item left the list empty - only "Go to…")
  const fillJump = () => jump.replaceChildren(h('option', { value: '' }, 'Go to…'), ...world.islands.map(i => h('option', { value: i.key }, display(i.name) + ' (' + count(i.n) + ')')));
  const sub = h('p.muted.small');
  const subtext = () => { sub.textContent = count(total) + ' photos · ' + count(world.islands.length) + (mode === 'people' ? ' people' : mode === 'time' ? ' years / months' : ' colour families') + ' · each photo in its own shape'; };
  const layoutBtns = [['people', 'People'], ['time', 'Time'], ['colour', 'Colour']].map(([k, t]) => h('button', { type: 'button', 'aria-pressed': String(k === mode), onclick: () => setMode(k) }, t));
  const seg = h('div.seg', { role: 'group', 'aria-label': 'Layout' }, layoutBtns);
  const fitBtn = h('button.btn.sm', { type: 'button', onclick: () => fit(true) }, icon('expand'), 'See everyone');
  const tidyBtn = h('button.btn.sm.ghost', { type: 'button', title: 'Put every island back where it started', onclick: () => { try { localStorage.removeItem(SAVE + mode); } catch { } world = buildWorld(groupsFor(mode, muses, photosOf), null, {}); refit(true); } }, 'Tidy');
  const zoomBtn = d => () => zoomAt(innerWidthOf() / 2, innerHeightOf() / 2, d);
  fillJump(); subtext();
  root.append(h('section.cv-page',
    h('div.bar-tools', h('h1', 'The Canvas'), sub, h('span.spacer'), seg,
      jump, h('button.btn.sm.ghost', { type: 'button', 'aria-label': 'Zoom out', onclick: zoomBtn(1 / 1.6) }, '−'), h('button.btn.sm.ghost', { type: 'button', 'aria-label': 'Zoom in', onclick: zoomBtn(1.6) }, '+'), tidyBtn, fitBtn),
    stage,
    h('p.muted.small.cv-hint', 'Drag to move · scroll to zoom · drag an island’s name to move it · click a photo to open it · double-click to zoom in · People / Time / Colour change how the photos are gathered')));

  const g = canvas.getContext('2d'), mg = mini.getContext('2d');
  let cw = 800, chh = 500, dpr = Gpu.sharpness(Math.max(1, devicePixelRatio || 1));
  const view = { x: world.w / 2, y: world.h / 2, z: .1 };
  let fitZ = .1, dirty = true, raf = 0, anim = null, vel = { x: 0, y: 0 }, hover = null, drag = null, locked = false;
  const innerWidthOf = () => cw, innerHeightOf = () => chh;
  const toWorld = (sx, sy) => ({ x: view.x + (sx - cw / 2) / view.z, y: view.y + (sy - chh / 2) / view.z });

  /* ---- pictures: the right copy for the size on screen ---- */
  const cache = new Map(); let bytes = 0, inflight = 0, queue = [];
  const get = (p, tier) => cache.get(tier + p.key);
  function request(p, tier, dist) { const k = tier + p.key; if (cache.has(k)) return; queue.push({ p, tier, dist, k }); }
  function pump() {
    queue.sort((a, b) => a.dist - b.dist);
    while (inflight < 6 && queue.length) {
      const q = queue.shift(); if (cache.has(q.k)) continue;
      const e = { img: new Image(), ok: false, bad: false, last: performance.now() }; cache.set(q.k, e); inflight++;
      e.img.decoding = 'async'; e.img.setAttribute('data-photo', '');
      e.img.onload = () => { inflight--; e.ok = true; bytes += e.img.naturalWidth * e.img.naturalHeight * 4; trim(); dirty = true; schedule(); pump(); };
      e.img.onerror = () => { inflight--; e.bad = true; pump(); };
      e.img.src = src(q.tier, q.p);
    }
  }
  function trim() {
    if (cache.size < 700 && bytes < 600e6) return;
    const now = performance.now();
    for (const [k, e] of cache) { if (cache.size < 560 && bytes < 420e6) break; if (now - e.last < 1500) continue; cache.delete(k); if (e.ok) bytes -= e.img.naturalWidth * e.img.naturalHeight * 4; e.img.onload = e.img.onerror = null; e.img.removeAttribute('src'); }
  }
  /** the best copy already loaded for this photo: the wanted tier, else a sharper one, else the next best below */
  function best(p, want) {
    const w = ORDER[want];
    for (let t = w; t <= 3; t++) { const e = get(p, 'tgmo'[t]); if (e && e.ok) { e.last = performance.now(); return e; } }
    for (let t = w - 1; t >= 0; t--) { const e = get(p, 'tgmo'[t]); if (e && e.ok) { e.last = performance.now(); return e; } }
    return null;
  }

  /* ---- drawing ---- */
  const visibleIslands = () => { const a = toWorld(0, 0), b = toWorld(cw, chh); return world.islands.filter(i => i.x < b.x && i.x + i.w > a.x && i.y < b.y && i.y + i.h > a.y); };
  let labels = [], cards = [], idrag = null;                  // name tags and cover cards on screen (to move an island, to zoom into one)
  let lastDraw = [];                                       // what is on screen (for clicks and for the tests)
  // colours follow the theme (tokens.css --cv-*): read from the page, re-read when the theme changes
  let pal = null;
  const palette = () => {
    if (!pal) { const c = getComputedStyle(canvas), v = n => c.getPropertyValue(n).trim(); pal = { pill: v('--cv-pill') || 'rgba(14,10,24,.72)', text: v('--cv-pill-text') || '#f5f2fb', hi: v('--cv-hi') || '#ffd6ee', mini: v('--cv-mini') || 'rgba(14,10,24,.8)', card: v('--cv-card') || 'rgba(255,255,255,.07)' }; }
    return pal;
  };
  const retheme = () => { pal = null; dirty = true; schedule(); };
  const themeWatch = new MutationObserver(retheme), scheme = matchMedia('(prefers-color-scheme: light)');
  themeWatch.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] }); scheme.addEventListener('change', retheme);
  function draw() {
    dirty = false;
    g.setTransform(dpr, 0, 0, dpr, 0, 0);
    g.clearRect(0, 0, cw, chh);
    if (locked) return;
    g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high';
    const z = view.z, a = toWorld(0, 0), b = toWorld(cw, chh), cx = view.x, cy = view.y, shown = [], need = [];
    labels = []; cards = [];
    for (const i of visibleIslands()) {
      const iw = i.w * z, aCover = iw < COVER_MAX ? 1 : iw < FULL_MIN ? 1 - (iw - COVER_MAX) / (FULL_MIN - COVER_MAX) : 0, aRows = 1 - aCover;
      if (aCover > 0) {                                           // the cover card: a mosaic of the island's photos, whole and in their own shapes
        const px = (i.x - a.x) * z, py = (i.y - a.y) * z, pad = Math.max(6, 22 * z);
        g.globalAlpha = aCover; g.fillStyle = palette().card; g.beginPath(); g.roundRect ? g.roundRect(px - pad, py - pad, iw + 2 * pad, i.h * z + 2 * pad, Math.min(26, pad * 1.6)) : g.rect(px - pad, py - pad, iw + 2 * pad, i.h * z + 2 * pad); g.fill();
        for (const c of i.cover) {
          const sx = px + c.rx * z, sy = py + c.ry * z, sw = c.w * z, sh = c.h * z; if (sx > cw || sy > chh || sx + sw < 0 || sy + sh < 0) continue;
          let tier = null, e = null;
          if (sw >= 20) { tier = tierOf(sw * dpr); e = best(c.p, tier); const have = e ? ['t', 'g', 'm', 'o'].find(t => get(c.p, t) === e) : null; if (aCover > .3 && (!have || ORDER[have] < ORDER[tier])) need.push([c, tier, Math.hypot(i.x + c.rx + c.w / 2 - cx, i.y + c.ry + c.h / 2 - cy)]); }
          if (e) g.drawImage(e.img, sx, sy, sw, sh); else { g.fillStyle = colourOf(c.p); g.fillRect(sx, sy, sw, sh); }
          if (hover === c) { g.lineWidth = 2; g.strokeStyle = palette().hi; g.strokeRect(sx + 1, sy + 1, sw - 2, sh - 2); }
          shown.push({ it: c, isl: i, sx, sy, sw, sh, tier });
        }
        g.globalAlpha = 1;
        cards.push({ i, x: px - pad, y: py - pad, w: iw + 2 * pad, h: i.h * z + 2 * pad });
      }
      if (aRows > 0) {
        g.globalAlpha = aRows;
        for (const r of i.rows) {
          if (r.y > b.y || r.y + r.h < a.y) continue;
          for (const it of r.items) {
            if (it.x > b.x || it.x + it.w < a.x) continue;
            const sx = (it.x - a.x) * z, sy = (it.y - a.y) * z, sw = it.w * z, sh = it.h * z;
            let tier = null, e = null;
            if (sw >= 26) {
              tier = tierOf(sw * dpr); e = best(it.p, tier);
              const have = e ? ['t', 'g', 'm', 'o'].find(t => get(it.p, t) === e) : null;
              if (aRows > .3 && (!have || ORDER[have] < ORDER[tier])) need.push([it, tier, Math.hypot(it.x + it.w / 2 - cx, it.y + it.h / 2 - cy)]);
            }
            if (e) g.drawImage(e.img, sx, sy, sw, sh); else { g.fillStyle = colourOf(it.p); g.fillRect(sx, sy, sw, sh); }
            if (hover === it) { g.lineWidth = 2; g.strokeStyle = palette().hi; g.strokeRect(sx + 1, sy + 1, sw - 2, sh - 2); }
            shown.push({ it, isl: i, sx, sy, sw, sh, tier });
          }
        }
        g.globalAlpha = 1;
      }
      // the name (drag it to move the island): big on a card, smaller over the photos
      const lx = (i.x - a.x) * z, ly = (i.y - a.y) * z, fs = Math.max(13, Math.min(aCover > .5 ? 34 : 46, aCover > .5 ? iw * .09 : 40 * z + 6));
      if (iw > 60) {
        g.font = '600 ' + fs + 'px "Roboto Flex", system-ui, sans-serif'; g.textBaseline = 'alphabetic';
        const label = display(i.name) + (aCover > .5 ? ' · ' + count(i.n) : ''), tw = Math.min(g.measureText(label).width + 20, iw), top = aCover > .5 ? ly + 6 : ly - fs - 12;
        g.fillStyle = palette().pill; g.beginPath(); g.roundRect ? g.roundRect(lx - 4, top, tw + 4, fs + 14, 10) : g.rect(lx - 4, top, tw + 4, fs + 14); g.fill();
        g.fillStyle = palette().text; g.fillText(label, lx + 6, top + fs + 2, iw - 12);
        labels.push({ i, x: lx - 4, y: top, w: tw + 4, h: fs + 14 });
      }
    }
    lastDraw = shown;
    for (const [it, tier, d] of need) request(it.p, tier, d);
    pump();
    drawMini();
    // keep the view honest: schedule again while loads are open or something moves
    if (queue.length || inflight) { dirty = true; }
  }
  function drawMini() {
    const mw = mini.width, mh = mini.height, k = Math.min(mw / world.w, mh / world.h), ox = (mw - world.w * k) / 2, oy = (mh - world.h * k) / 2;
    mg.clearRect(0, 0, mw, mh); mg.fillStyle = palette().mini; mg.fillRect(0, 0, mw, mh);
    for (const i of world.islands) { mg.fillStyle = colourOf(i.rows[0] && i.rows[0].items[0] && i.rows[0].items[0].p); mg.fillRect(ox + i.x * k, oy + i.y * k, Math.max(2, i.w * k), Math.max(2, i.h * k)); }
    const a = toWorld(0, 0), b = toWorld(cw, chh);
    mg.strokeStyle = palette().hi; mg.lineWidth = 1.5; mg.strokeRect(ox + a.x * k, oy + a.y * k, (b.x - a.x) * k, (b.y - a.y) * k);
    mini._map = { k, ox, oy };
  }
  function schedule() { if (!raf) raf = requestAnimationFrame(tick); }
  function tick(now) {
    raf = 0;
    if (anim) {
      const t = Math.min(1, (now - anim.t0) / anim.d), e = t < .5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
      view.x = anim.x0 + (anim.x1 - anim.x0) * e; view.y = anim.y0 + (anim.y1 - anim.y0) * e; view.z = Math.exp(Math.log(anim.z0) + (Math.log(anim.z1) - Math.log(anim.z0)) * e);
      dirty = true; if (t >= 1) anim = null;
    } else if (!drag && (Math.abs(vel.x) > .03 || Math.abs(vel.y) > .03)) {
      view.x -= vel.x / view.z; view.y -= vel.y / view.z; vel.x *= .92; vel.y *= .92; clampView(); dirty = true;
    }
    if (dirty) draw();
    if (dirty || anim || Math.abs(vel.x) > .03 || Math.abs(vel.y) > .03 || queue.length || inflight) schedule();
  }
  function clampView() {
    view.z = Math.max(fitZ * .85, Math.min(MAXZ, view.z));
    view.x = Math.max(-200, Math.min(world.w + 200, view.x)); view.y = Math.max(-200, Math.min(world.h + 200, view.y));
  }
  function goTo(x, y, z, animate) {
    z = Math.max(fitZ * .85, Math.min(MAXZ, z));
    if (!animate || reduced()) { view.x = x; view.y = y; view.z = z; anim = null; dirty = true; schedule(); return; }
    anim = { x0: view.x, y0: view.y, z0: view.z, x1: x, y1: y, z1: z, t0: performance.now(), d: 650 }; schedule();
  }
  function fit(animate) { goTo(world.w / 2, world.h / 2, fitZ, animate); }
  function refit(animate) { fitZ = Math.min(cw / world.w, chh / world.h) * .92; fillJump(); subtext(); dirty = true; fit(animate); }
  function setMode(k) { if (k === mode) return; mode = k; setPref('canvas_layout', k); layoutBtns.forEach((b, n) => b.setAttribute('aria-pressed', String(['people', 'time', 'colour'][n] === k))); world = buildWorld(groupsFor(mode, muses, photosOf), null, saved()); refit(false); }
  function focusIsland(i) { goTo(i.x + i.w / 2, i.y + i.h / 2, Math.min(MAXZ, Math.min(cw / (i.w + 140), chh / (i.h + 200))), true); }
  function zoomAt(sx, sy, f) { const w0 = toWorld(sx, sy); view.z = Math.max(fitZ * .85, Math.min(MAXZ, view.z * f)); view.x = w0.x - (sx - cw / 2) / view.z; view.y = w0.y - (sy - chh / 2) / view.z; anim = null; clampView(); dirty = true; schedule(); }

  /* ---- size ---- */
  const ro = new ResizeObserver(() => {
    const r = stage.getBoundingClientRect(); cw = Math.max(320, Math.floor(r.width)); chh = Math.max(260, Math.floor(r.height)); dpr = Gpu.sharpness(Math.max(1, devicePixelRatio || 1));
    canvas.width = Math.round(cw * dpr); canvas.height = Math.round(chh * dpr); canvas.style.width = cw + 'px'; canvas.style.height = chh + 'px';
    const first = fitZ === .1; fitZ = Math.min(cw / world.w, chh / world.h) * .92; if (first) { view.z = fitZ; view.x = world.w / 2; view.y = world.h / 2; } else clampView();
    dirty = true; schedule();
  });
  ro.observe(stage);

  /* ---- pointer, wheel, keys ---- */
  const at = e => { const r = canvas.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top }; };
  const hit = (sx, sy) => { for (let i = lastDraw.length - 1; i >= 0; i--) { const d = lastDraw[i]; if (sx >= d.sx && sx <= d.sx + d.sw && sy >= d.sy && sy <= d.sy + d.sh) return d; } return null; };
  function open(it, isl) {
    isl = isl || world.islands.find(i => i.list.includes(it.p)); if (!isl) return;
    const list = isl.list; ctx.list = list;
    ctx.open(list, list.indexOf(it.p), null);
  }
  const tagAt = (x, y) => labels.find(l => x >= l.x && x <= l.x + l.w && y >= l.y && y <= l.y + l.h);
  canvas.addEventListener('pointerdown', e => { if (e.button !== 0) return; canvas.setPointerCapture(e.pointerId); const p = at(e); const tg = tagAt(p.x, p.y); if (tg) { idrag = { i: tg.i, x0: tg.i.x, y0: tg.i.y, p0: toWorld(p.x, p.y), moved: 0 }; canvas.style.cursor = 'move'; canvas.focus({ preventScroll: true }); return; } drag = { x: p.x, y: p.y, lx: p.x, ly: p.y, moved: 0, t: performance.now() }; vel = { x: 0, y: 0 }; anim = null; canvas.focus({ preventScroll: true }); });
  canvas.addEventListener('pointermove', e => {
    const p = at(e);
    if (idrag) { const w = toWorld(p.x, p.y); idrag.moved += 1; place(idrag.i, idrag.x0 + w.x - idrag.p0.x, idrag.y0 + w.y - idrag.p0.y); rebound(world); dirty = true; schedule(); return; }
    if (drag) {
      const dx = p.x - drag.lx, dy = p.y - drag.ly; drag.moved += Math.abs(dx) + Math.abs(dy); drag.lx = p.x; drag.ly = p.y;
      view.x -= dx / view.z; view.y -= dy / view.z; vel = { x: dx, y: dy }; clampView(); dirty = true; schedule(); canvas.style.cursor = 'grabbing'; return;
    }
    const d = hit(p.x, p.y), it = d ? d.it : null;
    if (!d && tagAt(p.x, p.y)) canvas.style.cursor = 'move';
    if (it !== hover) { hover = it; dirty = true; schedule(); canvas.style.cursor = it ? 'pointer' : 'grab'; if (d) { tip.hidden = false; tip.textContent = display(d.it.p.muse) + ' · ' + d.it.p.w + ' × ' + d.it.p.h; } else tip.hidden = true; }
    if (d) { tip.style.left = Math.min(cw - 200, p.x + 14) + 'px'; tip.style.top = Math.min(chh - 30, p.y + 16) + 'px'; }
  });
  canvas.addEventListener('pointerleave', () => { tip.hidden = true; if (hover) { hover = null; dirty = true; schedule(); } });
  canvas.addEventListener('pointerup', e => {
    if (idrag) { const was = idrag; idrag = null; canvas.style.cursor = 'grab'; if (was.moved > 2) { keep(); fitZ = Math.min(cw / world.w, chh / world.h) * .92; } else focusIsland(was.i); dirty = true; schedule(); return; }
    if (!drag) return; const p = at(e), wasClick = drag.moved < 6; drag = null; canvas.style.cursor = 'grab';
    if (wasClick) { const d = hit(p.x, p.y); vel = { x: 0, y: 0 }; if (d) open(d.it, d.isl); else { const cd = cards.find(c => p.x >= c.x && p.x <= c.x + c.w && p.y >= c.y && p.y <= c.y + c.h); if (cd) { focusIsland(cd.i); schedule(); return; } const w = toWorld(p.x, p.y), i = world.islands.find(x => w.x >= x.x && w.x <= x.x + x.w && w.y >= x.y - 60 && w.y <= x.y + 10); if (i) focusIsland(i); } }
    schedule();
  });
  canvas.addEventListener('dblclick', e => { const p = at(e); const w = toWorld(p.x, p.y); goTo(w.x, w.y, view.z * 2.4, true); });
  canvas.addEventListener('wheel', e => { e.preventDefault(); const p = at(e); zoomAt(p.x, p.y, Math.exp(-e.deltaY * (e.ctrlKey ? .01 : .0017))); }, { passive: false });
  canvas.addEventListener('keydown', e => {
    const s = 80 / view.z; let used = true;
    if (e.key === 'ArrowLeft') view.x -= s; else if (e.key === 'ArrowRight') view.x += s; else if (e.key === 'ArrowUp') view.y -= s; else if (e.key === 'ArrowDown') view.y += s;
    else if (e.key === '+' || e.key === '=') zoomAt(cw / 2, chh / 2, 1.4); else if (e.key === '-') zoomAt(cw / 2, chh / 2, 1 / 1.4);
    else if (e.key === '0' || e.key === 'Home') fit(true);
    else if (e.key === 'Enter') { const m = lastDraw.reduce((b, d) => { const k = Math.hypot(d.sx + d.sw / 2 - cw / 2, d.sy + d.sh / 2 - chh / 2); return !b || k < b.k ? { d, k } : b; }, null); if (m) open(m.d.it, m.d.isl); }
    else used = false;
    if (used) { e.preventDefault(); e.stopPropagation(); clampView(); dirty = true; schedule(); }
  });
  let mdrag = false;
  const mjump = e => { const r = mini.getBoundingClientRect(), m = mini._map; if (!m) return; const sx = (e.clientX - r.left) * mini.width / r.width, sy = (e.clientY - r.top) * mini.height / r.height; goTo((sx - m.ox) / m.k, (sy - m.oy) / m.k, view.z, false); };
  mini.addEventListener('pointerdown', e => { mdrag = true; mini.setPointerCapture(e.pointerId); mjump(e); });
  mini.addEventListener('pointermove', e => { if (mdrag) mjump(e); });
  mini.addEventListener('pointerup', () => { mdrag = false; });

  // Velora measures each photo's colour in the background the first time; the Colour layout regathers when more are measured
  let unmeasured = muses.reduce((n, m) => n + photosOf(m).filter(p => !hslOf(p.c)).length, 0);
  const offLib = on(what => {
    if (what !== 'change' || mode !== 'colour') return;
    const now = museOrder().filter(m => !isSheet(m)).reduce((n, m) => n + photosOf(m).filter(p => !hslOf(p.c)).length, 0);
    if (now !== unmeasured) { unmeasured = now; world = buildWorld(groupsFor(mode, museOrder().filter(m => !isSheet(m) && m.photos.length), photosOf), null, saved()); fillJump(); subtext(); dirty = true; schedule(); }
  });
  // a lock wipes every picture at once (as everywhere in the gallery)
  const off = on(what => { if (what === 'locked') { locked = true; for (const e of cache.values()) { e.img.onload = e.img.onerror = null; e.img.removeAttribute('src'); } cache.clear(); queue = []; bytes = 0; dirty = true; schedule(); } });
  // for the tests: what is on screen, in its own shape, from which copy
  canvas.__velora = {
    view, get world() { return world; }, count: () => lastDraw.length, setMode, labels: () => labels, cards: () => cards,
    shown: () => lastDraw.map(d => ({ key: d.it.p.key, w: d.it.p.w, h: d.it.p.h, bw: d.sw, bh: d.sh, tier: d.tier, have: ['t', 'g', 'm', 'o'].filter(t => { const e = get(d.it.p, t); return e && e.ok; }).join('') })),
    drawn: () => lastDraw.slice().sort((a, b) => b.sw - a.sw), zoomTo: (x, y, z) => goTo(x, y, z, false), draw
  };
  onLeave(() => { cancelAnimationFrame(raf); raf = 0; ro.disconnect(); offLib(); themeWatch.disconnect(); scheme.removeEventListener('change', retheme); off(); for (const e of cache.values()) { e.img.onload = e.img.onerror = null; e.img.removeAttribute('src'); } cache.clear(); queue = []; });
  schedule();
}
