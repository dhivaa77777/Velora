/* Velora - js/gallery/favs.js: FAVOURITES. Every photo you gave a heart (kept in the folder, so your phone sees the
   same), with a reel of just them. */
import { h, icon } from '../core/dom.js';
import { onLeave, redraw } from '../core/router.js';
import { favPhotos, display, on } from './lib.js';
import { img, reveal, countUp, tint } from './fx.js';
import { peekable } from './touch.js';
import { columns } from './columns.js';

export function page(root, _arg, ctx) {
  const list = favPhotos();
  ctx.list = list;
  const head = h('section.g-head', h('div', h('div.kicker', 'Your picks'), h('h1', 'Favourites'),
    h('p.muted', list.length ? countUp(h('span'), list.length, list.length === 1 ? ' photo' : ' photos') : 'Nothing yet')));
  const off = on(w => { if (w === 'fav' && !document.querySelector('.viewer')) redraw(); });
  onLeave(off);
  if (!list.length) {
    root.append(head, h('section.card.empty', h('div.big-heart', icon('heartFill')),
      h('p', 'Open any photo and press the heart (or L) to keep it here.'), h('p.muted.small', 'Favourites are kept inside the folder - locked with it, and the same on your phone.'),
      h('p', { style: { marginTop: '16px' } }, h('a.btn.primary', { href: '#/gallery' }, 'Browse the muses'))));
    return;
  }
  const gal = columns(h('section.masonry', { 'data-size': 'm' }, list.map((p, i) => {
    const tile = h('button.gm.fav-tile.rv', { type: 'button', 'data-key': p.key, style: { '--i': i % 10, aspectRatio: p.w + ' / ' + p.h, background: p.c || '' }, 'aria-label': display(p.muse) + ', favourite ' + (i + 1),
      onclick: () => ctx.open(list, i, tile) }, img('g', p), h('span.fav-name', display(p.muse)));
    peekable(tile, () => p, () => ctx.open(list, i, tile));
    return tile;
  })));
  root.append(head, h('div.row', { style: { margin: '6px 0 22px' } }, h('a.btn.primary', { href: '#/gallery/reel/' + encodeURIComponent('♥') }, icon('playFill'), 'Play favourites'), h('a.btn', { href: '#/gallery/deck/' + encodeURIComponent('♥') }, icon('layers'), 'Swipe through them')), gal);
  tint(list[0]); reveal(gal);
}
