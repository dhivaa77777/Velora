/* Velora - js/gallery/places.js (6.0, WP-28): the PLACES board. Photos that carry a GPS position become dots on a plain canvas (no map
   tiles, no lookups, no internet): the dots are grouped in cells of about 11 km and you can give each group your own name.
   Behind the Settings switch "Places board", which is OFF until switched on: with it off, no location is ever read. The laptop reads the
   positions only when this page asks (core/MuseDoor.Places.cs), keeps them in memory only, and forgets them when the folder locks.
   The names you give are kept on this device (localStorage velora.places). Contact Sheet photos are left out. */
import { h } from '../core/dom.js';
import { get } from '../core/api.js';
import { onLeave } from '../core/router.js';
import { S, isSheet } from './lib.js';
import { input, toast } from '../core/ui.js';
import { palette } from '../core/theme.js';
import { count } from './fx.js';

const NAMES = 'velora.places';
const names = () => { try { return JSON.parse(localStorage.getItem(NAMES) || '{}') || {}; } catch { return {}; } };
const cell = (lat, lon) => Math.round(lat * 10) + ',' + Math.round(lon * 10);

export function page(root, _arg, ctx) {
  ctx.list = [];
  const status = h('p.muted', 'Reading the positions your photos carry…'), cv = h('canvas.pl-canvas', { width: 900, height: 520, role: 'img', 'aria-label': 'Places board' }), list = h('div.pl-list');
  root.append(h('header.g-head', h('div', h('div.kicker', S.lib.folder), h('h1', 'Places'), h('p.muted', 'A plain board of where photos were taken. No map is downloaded; nothing leaves this device.'))), status, cv, list);
  let stop = false; onLeave(() => { stop = true; });
  (async () => {
    let r;
    for (;;) {
      try { r = await get('/api/places'); } catch (e) { status.textContent = e.status === 404 ? 'This version of the laptop app cannot read places.' : 'Places could not be read just now.'; return; }
      if (stop) return;
      if (r.done >= r.total) break;
      status.textContent = 'Reading positions: ' + count(r.done) + ' of ' + count(r.total) + ' photos…';
      await new Promise(res => setTimeout(res, 700));
    }
    const pts = (r.points || []).map(([k, la, lo]) => ({ p: S.byKey.get(k), lat: la / 1e4, lon: lo / 1e4 })).filter(x => x.p && !isSheet(x.p));
    if (!pts.length) { status.textContent = 'None of these photos carries a location, so there is nothing to plot.'; cv.hidden = true; return; }
    status.textContent = count(pts.length) + ' photos with a place.';
    draw(pts);
  })();

  function draw(pts) {
    const groups = new Map();
    for (const x of pts) { const k = cell(x.lat, x.lon); const g = groups.get(k) || { k, lat: 0, lon: 0, photos: [] }; g.lat += x.lat; g.lon += x.lon; g.photos.push(x.p); groups.set(k, g); }
    const gs = [...groups.values()].map(g => ({ ...g, lat: g.lat / g.photos.length, lon: g.lon / g.photos.length }));
    const la = gs.map(g => g.lat), lo = gs.map(g => g.lon);
    const box = { a: Math.min(...la) - .3, b: Math.max(...la) + .3, c: Math.min(...lo) - .3, d: Math.max(...lo) + .3 };
    const W = cv.width, H = cv.height, sx = W / (box.d - box.c), sy = H / (box.b - box.a), s = Math.min(sx, sy);
    const ox = (W - (box.d - box.c) * s) / 2, oy = (H - (box.b - box.a) * s) / 2;
    const pos = g => [ox + (g.lon - box.c) * s, oy + (box.b - g.lat) * s];
    const paint = () => {
      const pal = palette(), c = cv.getContext('2d'), nm = names();
      c.clearRect(0, 0, W, H); c.fillStyle = pal.surface || 'rgba(255,255,255,.04)'; c.fillRect(0, 0, W, H);
      c.strokeStyle = pal.line || 'rgba(255,255,255,.1)'; c.lineWidth = 1;
      for (let i = 1; i < 6; i++) { c.beginPath(); c.moveTo(0, H * i / 6); c.lineTo(W, H * i / 6); c.moveTo(W * i / 6, 0); c.lineTo(W * i / 6, H); c.stroke(); }
      const max = Math.max(...gs.map(g => g.photos.length));
      for (const g of gs) {
        const [x, y] = pos(g), r = 5 + 16 * Math.sqrt(g.photos.length / max);
        c.fillStyle = (pal.accent || '#b89cff') + 'cc'; c.beginPath(); c.arc(x, y, r, 0, 6.2832); c.fill();
        c.fillStyle = pal.text || '#fff'; c.font = '12px system-ui'; c.textAlign = 'center';
        c.fillText(nm[g.k] || '', x, y - r - 5);
      }
    };
    paint();
    const at = e => { const r = cv.getBoundingClientRect(), x = (e.clientX - r.left) * W / r.width, y = (e.clientY - r.top) * H / r.height; let best = null, bd = 28; for (const g of gs) { const [gx, gy] = pos(g), d = Math.hypot(gx - x, gy - y); if (d < bd) { bd = d; best = g; } } return best; };
    cv.addEventListener('click', e => { const g = at(e); if (g) ctx.open(g.photos, 0, null); });
    cv.addEventListener('contextmenu', async e => { e.preventDefault(); const g = at(e); if (!g) return; await rename(g); });
    const rename = async g => { const n = await input({ title: 'Name this place', text: count(g.photos.length) + ' photos here.', label: 'Name', value: names()[g.k] || '', max: 30 }); if (n == null) return; const nm = names(); nm[g.k] = n; try { localStorage.setItem(NAMES, JSON.stringify(nm)); } catch { } paint(); listing(); };
    const listing = () => { const nm = names(); list.replaceChildren(...gs.sort((a, b) => b.photos.length - a.photos.length).slice(0, 24).map(g => h('div.pl-row', h('b', nm[g.k] || 'Unnamed place'), h('span.muted.small', count(g.photos.length) + ' photos'), h('button.btn.sm.ghost', { type: 'button', onclick: () => ctx.open(g.photos, 0, null) }, 'Open'), h('button.btn.sm.ghost', { type: 'button', onclick: () => rename(g) }, 'Name')))); };
    listing(); toast('Tap a dot to open its photos; Name gives it your own name.');
  }
}
