/* Velora - js/gallery/filters.js (6.0, WP-20/21/22/23): the ONE filter bar every gallery page shares, saved searches, the tuck-away
   shelf's visibility and the selection basket. Nothing is deleted or changed in a photo: a filter only decides which photos a
   page shows. It works through lib.js setVisibility(), so Wall, Feed, Timeline, Swipe, Sky ... all follow it without changes.
   With every one of the switches off no rule is set and the pages are exactly as in 5.2.3. Contact Sheet photos never take part. */
import { h, icon } from '../core/dom.js';
import { S, setVisibility, isFav, isSheet, on as onLib } from './lib.js';
import { featOn } from '../core/features.js';
import { DENSITIES, densityNow, cycleDensity } from '../core/effects.js';
import { redraw } from '../core/router.js';
import { input, toast } from '../core/ui.js';
import * as K from './marks.js';

const SAVED = 'velora.searches';
const blank = () => ({ stars: 0, labels: [], flag: '', tags: [], not: [], fav: false, shape: '', tone: '', size: '', never: false, any: false });
let F = blank(), showTucked = false, panelOpen = false;

export const filtersOn = () => featOn('marks') || featOn('tags') || featOn('filters');
export const active = () => filtersOn() && !!(F.stars || F.labels.length || F.flag || F.tags.length || F.not.length || F.fav || F.shape || F.tone || F.size || F.never);
export const count = () => [F.stars, F.labels.length, F.flag, F.tags.length, F.not.length, F.fav, F.shape, F.tone, F.size, F.never].filter(Boolean).length;

const sat = c => { const m = /^#([0-9a-f]{6})$/i.exec(c || ''); if (!m) return 99; const n = parseInt(m[1], 16), r = n >> 16, g = (n >> 8) & 255, b = n & 255; return Math.max(r, g, b) - Math.min(r, g, b); };
const mp = p => (p.w * p.h) / 1e6;

/** Does this photo pass the chosen filters? (several chosen: all of them, or any of them when "any" is on; "not" tags always exclude) */
export function passes(p) {
  if (F.not.length && K.tagsOf(p).some(t => F.not.includes(t))) return false;
  const tests = [];
  if (F.stars) tests.push(K.rating(p) >= F.stars);
  if (F.labels.length) tests.push(F.labels.includes(K.label(p)));
  if (F.flag) tests.push(F.flag === 'none' ? !K.flag(p) : K.flag(p) === F.flag);
  if (F.tags.length) tests.push(F.any ? F.tags.some(t => K.tagsOf(p).includes(t)) : F.tags.every(t => K.tagsOf(p).includes(t)));
  if (F.fav) tests.push(isFav(p));
  if (F.shape) tests.push(F.shape === 'square' ? Math.abs(p.w - p.h) / Math.max(p.w, p.h) < .06 : F.shape === 'portrait' ? p.h > p.w * 1.06 : p.w > p.h * 1.06);
  if (F.tone) tests.push(F.tone === 'bw' ? sat(p.c) < 18 : sat(p.c) >= 18);
  if (F.size) tests.push(F.size === 'small' ? mp(p) < 2 : F.size === 'large' ? mp(p) >= 8 : mp(p) >= 2 && mp(p) < 8);
  if (F.never) tests.push(K.seenDay(p) === 0);
  if (!tests.length) return true;
  return F.any ? tests.some(Boolean) : tests.every(Boolean);
}

/** What every page sees: tucked-away photos are left out (while the shelf is switched on), then the filters. */
function rule(p) {
  if (isSheet(p)) return true;                                        // a Contact Sheet photo is never filtered or hidden: it only lives in Muses
  if (featOn('shelf') && !showTucked && K.isTucked(p)) return false;
  return !active() || passes(p);
}
export function applyRule() {
  const need = (featOn('shelf') && K.tuckedCount() > 0 && !showTucked) || active();
  setVisibility(need ? rule : null);                                  // null = nothing hidden, exactly as 5.2.3
}
export function setFilter(patch) { Object.assign(F, patch); applyRule(); redraw(); }
export function clearFilter() { F = blank(); applyRule(); redraw(); }
export function showTuckedAway(on) { showTucked = !!on; applyRule(); redraw(); }
export const tuckedShown = () => showTucked;

K.onMarks(() => { applyRule(); });
onLib(w => { if (w === 'change' || w === 'locked') { if (w === 'locked') { F = blank(); showTucked = false; basket.clear(); } applyRule(); } });

/* ---------- saved searches (this device only) ---------- */
const saved = () => { try { const l = JSON.parse(localStorage.getItem(SAVED) || '[]'); return Array.isArray(l) ? l.filter(x => x && typeof x.n === 'string' && x.f && typeof x.f === 'object') : []; } catch { return []; } };
const keep = l => { try { localStorage.setItem(SAVED, JSON.stringify(l.slice(0, 20))); } catch { } };

/* ---------- the selection basket (WP-22): kept while you move between pages, in memory only ---------- */
const picks = new Set(), bsubs = new Set();
export const basket = {
  has: p => picks.has(p.key),
  toggle(p) { if (isSheet(p)) return false; if (picks.has(p.key)) picks.delete(p.key); else picks.add(p.key); bsubs.forEach(f => f()); return picks.has(p.key); },
  add(list) { for (const p of list) if (!isSheet(p)) picks.add(p.key); bsubs.forEach(f => f()); },
  clear() { picks.clear(); bsubs.forEach(f => f()); },
  size: () => picks.size,
  photos: () => [...picks].map(k => S.byKey.get(k)).filter(Boolean),
  on(f) { bsubs.add(f); return () => bsubs.delete(f); }
};

const chip = (text, on, fn, extra) => h('button.f-chip' + (on ? '.on' : ''), { type: 'button', 'aria-pressed': String(!!on), onclick: fn, ...(extra || {}) }, text);
const toggleIn = (arr, v) => arr.includes(v) ? arr.filter(x => x !== v) : arr.concat(v);

/** The filter bar (null when none of its functions is switched on). */
export function filterBar() {
  if (!filtersOn() || !S.lib) return null;
  const marks = featOn('marks'), tags = featOn('tags'), adv = featOn('filters');
  const total = S.muses.filter(m => !isSheet(m)).reduce((n, m) => n + m.photos.length, 0);
  const shown = active() || (featOn('shelf') && K.tuckedCount() && !showTucked) ? S.muses.filter(m => !isSheet(m)).reduce((n, m) => n + m.photos.filter(rule).length, 0) : total;
  const bar = h('div.f-bar');
  const toggle = h('button.btn.sm.ghost.f-toggle', { type: 'button', 'aria-expanded': String(panelOpen), onclick: () => { panelOpen = !panelOpen; panel.hidden = !panelOpen; toggle.setAttribute('aria-expanded', String(panelOpen)); } },
    icon('filter'), 'Filter', count() ? h('span.f-badge', String(count())) : null);
  const info = h('span.f-note.small.muted', active() || shown !== total ? shown.toLocaleString() + ' of ' + total.toLocaleString() + ' photos' : '');
  const panel = h('div.f-panel', { hidden: !panelOpen });
  const row = (title, ...kids) => h('div.f-row', h('b', title), h('div.f-chips', ...kids));
  if (marks) {
    panel.append(row('Stars', ...[1, 2, 3, 4, 5].map(n => chip(n + '★ +', F.stars === n, () => setFilter({ stars: F.stars === n ? 0 : n }))))),
    panel.append(row('Colour', ...K.LABELS.map(([n, c]) => chip(h('span.f-dot', { style: { background: c } }), F.labels.includes(n), () => setFilter({ labels: toggleIn(F.labels, n) }), { 'aria-label': n + ' label', title: n }))));
    panel.append(row('Flag', chip('Pick', F.flag === 'pick', () => setFilter({ flag: F.flag === 'pick' ? '' : 'pick' })), chip('Reject', F.flag === 'reject', () => setFilter({ flag: F.flag === 'reject' ? '' : 'reject' })), chip('Unflagged', F.flag === 'none', () => setFilter({ flag: F.flag === 'none' ? '' : 'none' }))));
  }
  if (tags) {
    const top = [...K.allTags()].sort((a, b) => b[1] - a[1]).slice(0, 14);
    panel.append(row('Tags', ...(top.length ? top.map(([t, n]) => chip(t + ' ' + n, F.tags.includes(t), () => setFilter({ tags: toggleIn(F.tags, t) }), { title: F.not.includes(t) ? 'Excluded' : '' })) : [h('span.small.muted', 'No tags yet. Open a photo and add some.')])));
    if (adv && top.length) panel.append(row('Without tag', ...top.slice(0, 8).map(([t]) => chip('not ' + t, F.not.includes(t), () => setFilter({ not: toggleIn(F.not, t) })))));
  }
  if (adv) {
    panel.append(row('More', chip('Favourites', F.fav, () => setFilter({ fav: !F.fav })), chip('Portrait', F.shape === 'portrait', () => setFilter({ shape: F.shape === 'portrait' ? '' : 'portrait' })),
      chip('Landscape', F.shape === 'landscape', () => setFilter({ shape: F.shape === 'landscape' ? '' : 'landscape' })), chip('Square', F.shape === 'square', () => setFilter({ shape: F.shape === 'square' ? '' : 'square' })),
      chip('Colour', F.tone === 'colour', () => setFilter({ tone: F.tone === 'colour' ? '' : 'colour' })), chip('Black & white', F.tone === 'bw', () => setFilter({ tone: F.tone === 'bw' ? '' : 'bw' })),
      chip('Small', F.size === 'small', () => setFilter({ size: F.size === 'small' ? '' : 'small' })), chip('Medium', F.size === 'medium', () => setFilter({ size: F.size === 'medium' ? '' : 'medium' })), chip('Large', F.size === 'large', () => setFilter({ size: F.size === 'large' ? '' : 'large' })),
      featOn('rediscover') ? chip('Never viewed', F.never, () => setFilter({ never: !F.never })) : null));
    panel.append(row('Match', chip('All of these', !F.any, () => setFilter({ any: false })), chip('Any of these', F.any, () => setFilter({ any: true }))));
    const list = saved();
    panel.append(row('Saved', ...list.map((s, i) => h('span.f-saved', chip(s.n, false, () => { F = Object.assign(blank(), s.f); applyRule(); redraw(); }),
      h('button.f-x', { type: 'button', 'aria-label': 'Forget the search ' + s.n, onclick: () => { const l = saved(); l.splice(i, 1); keep(l); redraw(); } }, '×'))),
      h('button.btn.sm.ghost', { type: 'button', disabled: !active() || null, onclick: async () => { const n = await input({ title: 'Save this search', label: 'Name', max: 30 }); if (!n) return; keep(saved().concat({ n, f: F })); toast('Search saved.'); redraw(); } }, 'Save this search')));
  }
  if (featOn('shelf') && K.tuckedCount()) panel.append(row('Tucked away', chip(K.tuckedCount() + ' hidden - show them', showTucked, () => showTuckedAway(!showTucked))));
  panel.append(h('div.f-row', h('button.btn.sm.ghost', { type: 'button', disabled: !active() || null, onclick: clearFilter }, 'Clear filters')));
  const dens = featOn('gridzoom') ? h('button.btn.sm.ghost.f-dens', { type: 'button', title: 'Photo size on the pages: Compact, Comfortable or Large', onclick: () => { cycleDensity(); } }, icon('grid'), DENSITIES[densityNow()][0]) : null;
  if (dens) { const sync = e => { if (!dens.isConnected) { removeEventListener('velora-density', sync); return; } dens.lastChild.textContent = e.detail.name; }; addEventListener('velora-density', sync); }
  bar.append(toggle, dens, info, panel);
  return bar;
}

/** The little "n picked" pill with what the basket can do (the page it sits on is the page you are on). */
export function basketPill() {
  if (!featOn('basket')) return null;
  const pill = h('div.f-basket', { hidden: true, role: 'region', 'aria-label': 'Selection basket' });
  const draw = () => {
    const n = basket.size(); pill.hidden = !n; if (!n) return;
    pill.replaceChildren(h('b', n + (n === 1 ? ' picked' : ' picked')),
      h('button.btn.sm', { type: 'button', onclick: async () => { const l = basket.photos(); const { toggleFav } = await import('./lib.js'); for (const p of l) if (!K.markable(p) || !S.favs.has(p.key)) { try { await toggleFav(p); } catch { } } toast('Hearted ' + l.length + '.'); } }, icon('heart'), 'Heart'),
      h('button.btn.sm', { type: 'button', onclick: () => { const l = basket.photos(); window.__veloraBasket = l; location.hash = '#/gallery/reel/basket'; } }, icon('play'), 'Play'),
      featOn('boards') ? h('button.btn.sm', { type: 'button', onclick: async () => { const { addDialog } = await import('./boards.js'); if (await addDialog(basket.photos())) basket.clear(); } }, icon('basket'), 'Add to board') : null,
      h('button.btn.sm.ghost', { type: 'button', onclick: () => basket.clear() }, 'Clear'));
  };
  const off = basket.on(draw); draw();
  pill.__off = off;
  return pill;
}
