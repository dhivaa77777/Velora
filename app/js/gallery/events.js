/* Velora - js/gallery/events.js (6.0, WP-24): EVENTS. The photos are grouped into events from the gaps between the dates they were
   taken (a corrected date from marks.js wins), each with a friendly title worked out from the dates alone - nothing is stored, nothing
   is read from the internet. Also: a year / month scrubber, and "On this day" (photos taken on today's date in earlier years).
   Behind the Settings switch "Events and On this day". Contact Sheet photos never take part (allPhotos leaves them out). */
import { h } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, allPhotos, tierFor, display } from './lib.js';
import { img, reveal, count } from './fx.js';
import { peekable } from './touch.js';
import { dateOf } from './marks.js';

const GAP = 6 * 3600e3;                         // a gap of 6 hours or more starts a new event
const MIN = 5;                                  // fewer photos than this is just a few photos, not an event
const DAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

/** A friendly title from the dates alone ("Saturday evening, 14 June 2025", "Weekend in June 2025", "A week in June 2025"). */
export function titleOf(a, b, mid) {
  const da = new Date(a), db = new Date(b), days = Math.round((Date.UTC(db.getFullYear(), db.getMonth(), db.getDate()) - Date.UTC(da.getFullYear(), da.getMonth(), da.getDate())) / 864e5) + 1;
  const month = MONTHS[da.getMonth()] + ' ' + da.getFullYear();
  if (days === 1) {
    const hr = new Date(mid).getHours(), part = hr < 5 ? 'night' : hr < 12 ? 'morning' : hr < 17 ? 'afternoon' : hr < 22 ? 'evening' : 'night';
    return DAYS[da.getDay()] + ' ' + part + ', ' + da.getDate() + ' ' + month;
  }
  const sameMonth = da.getMonth() === db.getMonth() && da.getFullYear() === db.getFullYear();
  if (days <= 3 && (da.getDay() === 6 || da.getDay() === 5 || da.getDay() === 0)) return 'Weekend in ' + month;
  if (days <= 3) return days + ' days in ' + month;
  if (days <= 9) return 'A week in ' + (sameMonth ? month : MONTHS[da.getMonth()] + ' and ' + MONTHS[db.getMonth()] + ' ' + db.getFullYear());
  return 'Around ' + (sameMonth ? month : MONTHS[da.getMonth()] + ' to ' + MONTHS[db.getMonth()] + ' ' + db.getFullYear());
}

/** Events of a list of photos, newest first: [{ start, end, photos (oldest first), title, year, month }]. */
export function eventsOf(list = allPhotos()) {
  const dated = list.map(p => [dateOf(p), p]).filter(x => x[0] > 0).sort((a, b) => a[0] - b[0]);
  const out = []; let cur = null;
  for (const [t, p] of dated) {
    if (!cur || t - cur.end >= GAP) { cur = { start: t, end: t, photos: [] }; out.push(cur); }
    cur.end = t; cur.photos.push(p);
  }
  return out.filter(e => e.photos.length >= MIN).map(e => {
    const mid = e.photos[e.photos.length >> 1], d = new Date(e.start);
    return { ...e, cover: mid, title: titleOf(e.start, e.end, dateOf(mid)), year: d.getFullYear(), month: d.getMonth() };
  }).reverse();
}

/** "On this day": photos taken on today's day and month in an earlier year, grouped by year (newest year first). */
export function onThisDay(list = allPhotos(), now = new Date()) {
  const m = now.getMonth(), d = now.getDate(), y = now.getFullYear(), by = new Map();
  for (const p of list) { const t = dateOf(p); if (!t) continue; const x = new Date(t); if (x.getMonth() === m && x.getDate() === d && x.getFullYear() < y) { if (!by.has(x.getFullYear())) by.set(x.getFullYear(), []); by.get(x.getFullYear()).push(p); } }
  return [...by].sort((a, b) => b[0] - a[0]).map(([year, photos]) => ({ year, ago: y - year, photos }));
}

export function page(root, _arg, ctx) {
  const evs = eventsOf(), tday = onThisDay();
  const tier = tierFor(matchMedia('(max-width: 760px)').matches ? innerWidth / 2 : 260);
  ctx.list = evs.length ? evs[0].photos : [];
  const years = [...new Set(evs.map(e => e.year))];
  const head = h('header.g-head', h('div', h('div.kicker', S.lib.folder), h('h1', 'Events'), h('p.muted', evs.length ? count(evs.length) + (evs.length === 1 ? ' event' : ' events') + ' worked out from the dates your photos were taken' : 'No events yet')));
  if (!evs.length) { root.append(head, h('section.card.empty', h('h2', 'Not enough dated photos'), h('p', 'Events need at least 5 photos taken within a few hours of each other.'))); return; }
  const rail = h('nav.t-rail', { 'aria-label': 'Years' }, years.map(y => h('a', { href: '#', onclick: e => { e.preventDefault(); const t = root.querySelector('[data-year="' + y + '"]'); if (t) t.scrollIntoView({ behavior: 'smooth', block: 'start' }); } }, String(y))));
  const card = ev => {
    const tile = h('button.ev-card.rv', { type: 'button', 'aria-label': ev.title + ', ' + ev.photos.length + ' photos', onclick: () => ctx.open(ev.photos, 0, tile) },
      h('span.ev-cover', { style: { background: ev.cover.c || '' } }, img(tier, ev.cover)), h('span.ev-txt', h('b', ev.title), h('small', count(ev.photos.length) + ' photos')));
    peekable(tile, () => ev.cover, () => ctx.open(ev.photos, 0, tile));
    return tile;
  };
  const sections = []; let last = null;
  for (const ev of evs) { if (ev.year !== last) { last = ev.year; sections.push(h('h2.ev-year', { 'data-year': ev.year }, String(ev.year))); sections.push(h('div.ev-grid')); } sections[sections.length - 1].append(card(ev)); }
  const today = tday.length ? h('section.ev-today', h('h2', 'On this day'), h('div.ev-grid', tday.map(t => {
    const tile = h('button.ev-card.rv', { type: 'button', 'aria-label': t.ago + ' years ago, ' + t.photos.length + ' photos', onclick: () => ctx.open(t.photos, 0, tile) },
      h('span.ev-cover', { style: { background: t.photos[0].c || '' } }, img(tier, t.photos[0])), h('span.ev-txt', h('b', t.ago === 1 ? 'A year ago' : t.ago + ' years ago'), h('small', t.year + ' · ' + count(t.photos.length) + ' photos · ' + display(t.photos[0].muse))));
    return tile;
  }))) : null;
  root.append(head, rail, today, ...sections);
  reveal(root);
}
