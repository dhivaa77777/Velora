/* Velora - js/gallery/muse.js: ONE MUSE. Random order, All / Portrait / Wide / favourites, S / M / L grid (L = the original
   file on a laptop; on a phone each tile gets a copy sized to its real pixels), endless scrolling, next / previous
   muse, Add photos (button or drop anywhere). */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, photosOf, museOrder, isFav, reshuffle, display, enc, tierFor, on, ref, isSheet } from './lib.js';
import { viewOn } from './modes.js';
import { img, reveal, countUp, tint, burst, count } from './fx.js';
import { addPhotos, dropInto } from './saveadd.js';
import { peekable, pinchGrid } from './touch.js';

const phone = () => matchMedia('(max-width: 760px)').matches;
function tierForSize(size) {
  if (!phone()) return size === 's' ? 't' : size === 'm' ? 'g' : 'o';
  return tierFor((innerWidth - 32) / (size === 's' ? 3 : size === 'm' ? 2 : 1));
}

export function page(root, name, ctx) {
  const m = S.byName.get(name);
  if (!m) { root.append(h('section.card.empty', h('h2', 'Not found'), h('p', h('a.btn', { href: '#/gallery' }, 'See all muses')))); return; }
  let mode = sessionStorage.getItem('velora.filter') || 'all', size = sessionStorage.getItem('velora.size') || 'm';
  const ps = photosOf(m);
  let ids = ps, shown = 0;
  const filtered = () => ps.filter(p => mode === 'all' || (mode === 'fav' ? isFav(p) : mode === 'tall' ? p.h >= p.w : p.w > p.h));
  const gal = h('section.masonry'), sentinel = h('div.sentinel'), info = h('p.muted.small');
  function more() {
    for (const [i, p] of ids.slice(shown, shown + 40).entries()) {
      const k = shown + i;
      const tile = h('button.gm.rv', { type: 'button', 'data-key': p.key, style: { '--i': i % 10, aspectRatio: p.w + ' / ' + p.h, background: p.c || '' }, 'aria-label': 'Open photo ' + (k + 1),
        onclick: () => ctx.open(ids, k, tile) }, img(tierForSize(size), p), isFav(p) ? h('i.fav-mark', icon('heartFill')) : null);
      peekable(tile, () => p, () => ctx.open(ids, k, tile));       // phone: hold to peek, slide up to open
      gal.append(tile);
    }
    shown += 40; reveal(gal);
    if (shown >= ids.length && io) io.unobserve(sentinel);
  }
  function redraw() {
    ids = filtered(); ctx.list = ids; shown = 0; gal.replaceChildren(); gal.dataset.size = size; more(); if (io) io.observe(sentinel);
    info.textContent = count(ids.length) + (mode === 'all' ? '' : ' of ' + count(ps.length)) + ' photos · random order';
    if (!ids.length) gal.append(h('p.empty', mode === 'fav' ? 'No favourites here yet. Open a photo and press the heart.' : 'Nothing here.'));
    for (const b of seg1.children) b.setAttribute('aria-pressed', String(b.dataset.v === mode));
    for (const b of seg2.children) b.setAttribute('aria-pressed', String(b.dataset.v === size));
  }
  const segBtn = (v, label, set) => h('button', { type: 'button', 'data-v': v, onclick: () => { set(v); redraw(); } }, label);
  const seg1 = h('div.seg', { role: 'group', 'aria-label': 'Show' }, [['all', 'All'], ['tall', 'Portrait'], ['wide', 'Wide'], ['fav', icon('heartFill')]].map(([v, l]) => segBtn(v, l, x => { mode = x; sessionStorage.setItem('velora.filter', x); })));
  const seg2 = h('div.seg', { role: 'group', 'aria-label': 'Tile size' }, [['s', 'S'], ['m', 'M'], ['l', 'L']].map(([v, l]) => segBtn(v, l, x => { size = x; sessionStorage.setItem('velora.size', x); })));
  const picker = h('input', { type: 'file', multiple: true, accept: 'image/*,.heic,.heif', hidden: true, onchange: () => { addPhotos(m, picker.files); picker.value = ''; } });
  const stack = h('div.m-stack', ps.slice(0, 3).map((p, i) => h('div.m-card', { style: { '--i': i } }, img('m', p, '', true))));

  const order = museOrder(), at = order.indexOf(m);
  const prev = order[(at - 1 + order.length) % order.length], next = order[(at + 1) % order.length];
  root.append(
    h('section.m-hero', { style: { '--glow': ps[0].c || 'var(--lilac)' } }, stack,
      h('div.m-copy', h('div.kicker', 'Muse'), h('h1', display(m.name)), h('p.muted', countUp(h('span'), m.photos.length, ' photos')),
        h('div.row', { style: { marginTop: '18px' } },
          h('a.btn.primary', { href: '#/gallery/reel/' + ref(m.name) }, icon('playFill'), 'Play slideshow'),
          h('a.btn', { href: '#/gallery/deck/' + ref(m.name) }, icon('layers'), 'Swipe deck'),
          viewOn('book') && !isSheet(m) ? h('a.btn', { href: '#/gallery/book/' + ref(m.name), title: 'A photo book of ' + display(m.name) + ', in random order' }, icon('book'), 'Memory book') : null,
          h('button.btn', { type: 'button', onclick: e => { burst(e); reshuffle(); } }, icon('dice'), 'Shuffle'),
          h('button.btn', { type: 'button', onclick: () => { const l = filtered(); if (l.length) ctx.open(l, Math.floor(Math.random() * l.length)); } }, icon('sparkle'), 'Random photo'),
          S.lib.canAdd ? h('button.btn', { type: 'button', onclick: () => picker.click(), title: 'Add photos to this muse' }, icon('plus'), 'Add photos') : null),
        order.length > 1 ? h('div.nb', h('a', { href: '#/gallery/muse/' + ref(prev.name) }, '‹ ' + display(prev.name)), h('span.muted', '·'), h('a', { href: '#/gallery/muse/' + ref(next.name) }, display(next.name) + ' ›')) : null)),
    h('div.bar-tools', h('h2', 'All photos'), seg1, seg2, info),
    gal, sentinel, picker);

  const parallax = () => stack.style.setProperty('--py', Math.min(120, scrollY * .25) + 'px');
  addEventListener('scroll', parallax, { passive: true });
  const stopDrop = dropInto(m);
  // phone: pinch the grid - fingers apart = bigger tiles, together = smaller
  pinchGrid(gal, ['s', 'm', 'l'], () => size, x => { size = x; sessionStorage.setItem('velora.size', x); redraw(); });
  let io = null;
  if ('IntersectionObserver' in window) { io = new IntersectionObserver(es => { if (es[0].isIntersecting) more(); }, { rootMargin: '900px' }); io.observe(sentinel); }
  const off = on(w => { if (w === 'fav' && mode === 'fav') redraw(); });
  onLeave(() => { removeEventListener('scroll', parallax); stopDrop(); if (io) io.disconnect(); off(); });
  tint(ps[0]);
  redraw();
}
