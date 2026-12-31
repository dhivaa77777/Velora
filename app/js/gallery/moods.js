/* Velora - js/gallery/moods.js (7.6.3): MOOD COLLECTIONS. Every photo already has a colour Velora measured when the folder was
   read (gallery/live.js's colourOf, used by Spectrum and by Moments' "colour mood of the day"); this page gathers them into
   four always-there collections by that colour alone - Warm, Cool, Soft, Night - nothing new to measure, nothing sent
   anywhere. Moments (phone only) uses the same four moods for a once-a-day rotating feed; this is the browsable version,
   on PC and phone, that stays put like Favourites. */
import { h } from '../core/dom.js';
import { onLeave, redraw } from '../core/router.js';
import { display, on } from './lib.js';
import { img, reveal, tint } from './fx.js';
import { peekable } from './touch.js';
import { columns } from './columns.js';
import { pool, MOODS, inMood } from './live.js';

export function page(root, _arg, ctx) {
  let mood = MOODS[0][0];
  const chips = h('div.mo-chips', { role: 'group', 'aria-label': 'Mood' }, MOODS.map(([id, label]) => h('button.mo-chip', {
    type: 'button', 'data-mood': id, 'aria-pressed': String(id === mood), onclick: () => { mood = id; build(); }
  }, label)));
  const head = h('section.g-head', h('div', h('div.kicker', 'Gathered by colour'), h('h1', 'Mood Collections'),
    h('p.muted.small', 'Velora already measured each photo\u2019s colour when this folder was read - these collections cost nothing extra to show.')));
  const body = h('div.mo-body');
  root.append(head, chips, body);

  function build() {
    for (const b of chips.children) b.setAttribute('aria-pressed', String(b.dataset.mood === mood));
    const list = pool().filter(p => inMood(p, mood));
    ctx.list = list;
    if (!list.length) {
      body.replaceChildren(h('section.card.empty', h('p', 'No photo is in this mood yet.'), h('p.muted.small', 'Try another one above.')));
      return;
    }
    const gal = columns(h('section.masonry', { 'data-size': 'm' }, list.map((p, i) => {
      const tile = h('button.gm.mo-tile.rv', { type: 'button', 'data-key': p.key, style: { '--i': i % 10, aspectRatio: p.w + ' / ' + p.h, background: p.c || '' }, 'aria-label': display(p.muse) + ', photo ' + (i + 1),
        onclick: () => ctx.open(list, i, tile) }, img('g', p), h('span.fav-name', display(p.muse)));
      peekable(tile, () => p, () => ctx.open(list, i, tile));
      return tile;
    })));
    body.replaceChildren(h('p.muted.small', list.length === 1 ? '1 photo' : list.length.toLocaleString() + ' photos'), gal);
    tint(list[0]); reveal(gal);
  }
  const off = on(what => { if (what === 'change') build(); });
  onLeave(off);
  build();
}
