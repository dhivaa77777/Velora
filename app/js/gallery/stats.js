/* Velora - js/gallery/stats.js (6.0, WP-24): the library statistics page. Counts only, worked out from what the gallery already
   knows; nothing is sent anywhere. Behind the Settings switch "Library statistics page". Contact Sheet photos are left out. */
import { h } from '../core/dom.js';
import { S, allPhotos, isFav } from './lib.js';
import { count } from './fx.js';
import * as K from './marks.js';
import { featOn } from '../core/features.js';

const bars = (rows, max = Math.max(1, ...rows.map(r => r[1]))) => h('div.sx-bars', rows.map(([name, n]) => h('div.sx-bar', h('span.sx-name', name), h('span.sx-track', h('i', { style: { width: Math.max(2, Math.round(n / max * 100)) + '%' } })), h('span.sx-n', count(n)))));
const card = (title, ...kids) => h('section.card.st-card', h('h2', title), ...kids);

export function page(root, _arg, ctx) {
  const all = allPhotos(), museCounts = S.muses.filter(m => !/^contact[ _-]*sheets?$/i.test(m.name)).map(m => [m.name, m.photos.length]).sort((a, b) => b[1] - a[1]);
  ctx.list = [];
  const years = new Map(), days = new Map(); let portrait = 0, land = 0, sq = 0, undated = 0, favs = 0, bw = 0;
  for (const p of all) {
    const t = K.dateOf(p);
    if (t) { const d = new Date(t), y = d.getFullYear(), k = d.toISOString().slice(0, 10); years.set(y, (years.get(y) || 0) + 1); days.set(k, (days.get(k) || 0) + 1); } else undated++;
    if (Math.abs(p.w - p.h) / Math.max(p.w, p.h) < .06) sq++; else if (p.h > p.w) portrait++; else land++;
    if (isFav(p)) favs++;
  }
  const busiest = [...days].sort((a, b) => b[1] - a[1]).slice(0, 5).map(([d, n]) => [new Date(d + 'T12:00:00').toLocaleDateString(undefined, { day: 'numeric', month: 'long', year: 'numeric' }), n]);
  const yr = [...years].sort((a, b) => a[0] - b[0]).map(([y, n]) => [String(y), n]);
  const big = (n, l) => h('div.st-big', h('b', count(n)), h('span', l));
  root.append(h('header.g-head', h('div', h('div.kicker', S.lib.folder), h('h1', 'Statistics'), h('p.muted', 'Counted on this device from what the gallery already knows. Nothing leaves it.'))),
    h('section.st-bigs', big(all.length, 'photos'), big(museCounts.length, 'people'), big(favs, 'favourites'), big(years.size, 'years'), big(undated, 'without a date')),
    card('Photos by year', yr.length ? bars(yr) : h('p.muted', 'No dates yet.')),
    card('Busiest days', busiest.length ? bars(busiest) : h('p.muted', 'No dates yet.')),
    card('Most photographed', bars(museCounts.slice(0, 8))),
    card('Shapes', bars([['Portrait', portrait], ['Landscape', land], ['Square', sq]])),
    featOn('marks') || featOn('tags') ? card('Your marks', bars([['Rated', all.filter(p => K.rating(p)).length], ['Labelled', all.filter(p => K.label(p)).length], ['Picked', all.filter(p => K.flag(p) === 'pick').length], ['Rejected', all.filter(p => K.flag(p) === 'reject').length], ['Tagged', all.filter(p => K.tagsOf(p).length).length], ['Tucked away', K.tuckedCount()]])) : null);
}
