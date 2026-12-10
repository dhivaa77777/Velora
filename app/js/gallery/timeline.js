/* Velora - js/gallery/timeline.js: TIMELINE (new). Every photo by the month it was taken (the photo's own date, else
   the file's), newest first, with a year rail to jump. Months fill in as you scroll. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, isFav, tierFor, noSheets, visible } from './lib.js';
import { dateOf } from './marks.js';
import { img, reveal, count } from './fx.js';
import { peekable } from './touch.js';

export function page(root, _arg, ctx) {
  // 6.0: follows the filters / tucked-away shelf (visible) and a corrected date (dateOf); with no marks both are exactly the old behaviour
  const all = noSheets(S.muses.flatMap(m => m.photos)).filter(p => visible(p) && dateOf(p)).sort((a, b) => dateOf(b) - dateOf(a));
  ctx.list = all;
  if (!all.length) { root.append(h('section.card.empty', h('h2', 'No dates yet'))); return; }
  const months = [];
  for (const p of all) {
    const d = new Date(dateOf(p)), key = d.getFullYear() * 100 + d.getMonth();
    if (!months.length || months[months.length - 1].key !== key) months.push({ key, year: d.getFullYear(), label: d.toLocaleDateString(undefined, { month: 'long', year: 'numeric' }), photos: [] });
    months[months.length - 1].photos.push(p);
  }
  const years = [...new Set(months.map(m => m.year))];
  const rail = h('nav.t-rail', { 'aria-label': 'Years' }, years.map(y => h('a', { href: '#', onclick: e => { e.preventDefault(); const t = root.querySelector('[data-year="' + y + '"]'); if (t) t.scrollIntoView({ behavior: 'smooth', block: 'start' }); } }, String(y))));
  const body = h('div.t-body');
  const tier = tierFor(matchMedia('(max-width: 760px)').matches ? innerWidth / 3 : 170);
  const at = new Map(all.map((p, i) => [p, i]));                        // photo -> its place (no search per tile)
  const seenYear = new Set();
  // drawn in steps of at most 150 photos, even inside one very full month (10,000+ photo libraries stay smooth)
  let mi = 0, pi = 0, grid = null;
  function more() {
    let budget = 150;
    while (budget > 0 && mi < months.length) {
      const m = months[mi];
      if (pi === 0) {
        const first = !seenYear.has(m.year); seenYear.add(m.year);
        grid = h('div.t-grid');
        body.append(h('section.t-month', first ? { 'data-year': m.year } : null, h('h2', m.label, h('span.muted.small', ' · ' + count(m.photos.length))), grid));
      }
      const part = m.photos.slice(pi, pi + budget);
      grid.append(...part.map((p, j) => {
        const i = pi + j, k = at.get(p);
        const tile = h('button.t-tile.rv', { type: 'button', 'data-key': p.key, style: { '--i': i % 12, background: p.c || '' }, 'aria-label': m.label + ', photo ' + (i + 1), onclick: () => ctx.open(all, k, tile) },
          img(tier, p), isFav(p) ? h('i.fav-mark', icon('heartFill')) : null);
        peekable(tile, () => p, () => ctx.open(all, k, tile));
        return tile;
      }));
      budget -= part.length; pi += part.length;
      if (pi >= m.photos.length) { mi++; pi = 0; }
    }
    reveal(body);
    if (mi >= months.length) io.disconnect();
  }
  const sentinel = h('div.sentinel');
  const io = new IntersectionObserver(es => { if (es[0].isIntersecting) more(); }, { rootMargin: '1200px' });
  onLeave(() => io.disconnect());
  root.append(h('header.g-head', h('div', h('div.kicker', S.lib.folder), h('h1', 'Timeline'), h('p.muted', count(all.length) + ' photos across ' + count(months.length) + (months.length === 1 ? ' month' : ' months')))), rail, body, sentinel);
  more(); io.observe(sentinel);
}
