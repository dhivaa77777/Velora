/* Velora - js/gallery/alike.js: LOOK-ALIKES (new). Photos that look the same (the same picture saved twice, a copy
   in another muse, a resized version), found by a fingerprint of each photo's light and shade. Velora never deletes
   anything: this page only shows them side by side, so you can decide in File Explorer. */
import { h } from '../core/dom.js';
import { S, display, isFav } from './lib.js';
import { img, reveal, count } from './fx.js';

export function page(root, _arg, ctx) {
  const groups = S.dups;
  const warming = S.lib.warm && S.lib.warm[0] < S.lib.warm[1];
  root.append(h('section.g-head', h('div', h('div.kicker', S.lib.folder), h('h1', 'Look-alikes'),
    h('p.muted', groups.length ? count(groups.length) + ' sets of photos that look the same · ' + count(groups.reduce((n, g) => n + g.length, 0)) + ' photos' : 'No look-alikes found.'),
    warming ? h('p.small.muted', 'Still checking: ' + count(S.lib.warm[0]) + ' of ' + count(S.lib.warm[1]) + ' photos fingerprinted.') : null,
    h('p.small.muted', 'Velora never deletes anything. Remove the ones you do not want in File Explorer.'))));
  const flat = groups.flat();
  ctx.list = flat;
  const list = h('div.alike');
  groups.forEach((g, gi) => {
    list.append(h('section.card.alike-set.rv', { style: { '--i': gi % 10 } },
      h('div.muted.small', 'Set ' + (gi + 1) + ' · ' + g.length + ' photos'),
      h('div.alike-row', g.map(p => {
        const k = flat.indexOf(p);
        const tile = h('button.alike-tile', { type: 'button', 'data-key': p.key, 'aria-label': display(p.muse) + ', ' + p.w + ' by ' + p.h, onclick: () => ctx.open(flat, k, tile) },
          img('t', p), h('span', h('b', display(p.muse)), h('small', p.w + ' × ' + p.h + (isFav(p) ? ' · ♥' : ''))));
        return tile;
      }))));
  });
  root.append(list);
  reveal(list);
}
