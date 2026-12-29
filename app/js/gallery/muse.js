/* Velora - js/gallery/muse.js: ONE MUSE. Random order, All / Portrait / Wide / favourites, S / M / L grid (L = the original
   file on a laptop; on a phone each tile gets a copy sized to its real pixels), endless scrolling, next / previous
   muse, Add photos (button or drop anywhere). */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, photosOf, museOrder, isFav, reshuffle, display, enc, tierFor, on, ref, isSheet } from './lib.js';
import { viewOn } from './modes.js';
import { featOn } from '../core/features.js';
import { foldStacks, stackOf } from './stacks.js';
import { img, reveal, countUp, tint, burst, count } from './fx.js';
import { columns } from './columns.js';
import { addPhotos, dropInto } from './saveadd.js';
import { peekable, pinchGrid } from './touch.js';
import { setDensity, densityNow } from '../core/effects.js';
import { chip as birthdayChip, card as birthdayCard } from './birthday.js';
import { ensure as ensurePeople } from './people.js';
import { peopleCard } from './peoplecard.js';

const phone = () => matchMedia('(max-width: 760px)').matches;
function tierForSize(size) {
  if (!phone()) return size === 's' ? 't' : size === 'm' ? 'g' : 'o';
  return tierFor((innerWidth - 32) / (size === 's' ? 3 : size === 'm' ? 2 : 1));
}

export function page(root, name, ctx) {
  const m = S.byName.get(name);
  if (!m) { root.append(h('section.card.empty', h('h2', 'Not found'), h('p', h('a.btn', { href: '#/gallery' }, 'See all muses')))); return; }
  let mode = sessionStorage.getItem('velora.filter') || 'all', size = sessionStorage.getItem('velora.size') || (featOn('gridzoom') ? ['s', 'm', 'l'][densityNow()] : 'm');
  const ps = photosOf(m);
  let ids = ps, shown = 0;
  const stacksOn = featOn('stacks') && !isSheet(m);                 // 6.0: bursts and look-alikes folded into one tile (view only)
  let found = 0;
  const filtered = () => { const l = ps.filter(p => mode === 'all' || (mode === 'fav' ? isFav(p) : mode === 'tall' ? p.h >= p.w : p.w > p.h)); found = l.length; return stacksOn ? foldStacks(l) : l; };
  const gal = columns(h('section.masonry')), sentinel = h('div.sentinel'), info = h('p.muted.small');
  function more() {
    for (const [i, p] of ids.slice(shown, shown + 40).entries()) {
      const k = shown + i;
      const tile = h('button.gm.rv', { type: 'button', 'data-key': p.key, style: { '--i': i % 10, aspectRatio: p.w + ' / ' + p.h, background: p.c || '' }, 'aria-label': 'Open photo ' + (k + 1),
        onclick: () => { const g = stacksOn ? stackOf(p) : null; ctx.open(g || ids, g ? 0 : k, tile); } }, img(tierForSize(size), p), isFav(p) ? h('i.fav-mark', icon('heartFill')) : null, stacksOn && stackOf(p) ? h('i.stack-badge', { title: 'A stack of similar shots' }, String(stackOf(p).length)) : null);
      peekable(tile, () => p, () => ctx.open(ids, k, tile));       // phone: hold to peek, slide up to open
      gal.append(tile);
    }
    shown += 40; reveal(gal);
    // still near the end (small tiles, a tall screen): look again, or nothing more would come until you scrolled away and back
    if (io) { io.unobserve(sentinel); if (shown < ids.length) io.observe(sentinel); }
  }
  function redraw() {
    ids = filtered(); ctx.list = ids; shown = 0; gal.replaceChildren(); gal.dataset.size = size; more(); if (io) io.observe(sentinel);
    info.textContent = count(found) + (mode === 'all' ? '' : ' of ' + count(ps.length)) + (found === 1 ? ' photo' : ' photos') + ' · random order' + (ids.length < found ? ' · similar shots are stacked, tap a number to see them' : '');
    if (!ids.length) gal.append(h('p.empty', mode === 'fav' ? 'No favourites here yet. Open a photo and press the heart.' : 'Nothing here.'));
    for (const b of seg1.children) b.setAttribute('aria-pressed', String(b.dataset.v === mode));
    for (const b of seg2.children) b.setAttribute('aria-pressed', String(b.dataset.v === size));
  }
  const segBtn = (v, label, set) => h('button', { type: 'button', 'data-v': v, onclick: () => { set(v); redraw(); if (featOn('gridzoom') && ['s', 'm', 'l'].includes(v)) setDensity(['s', 'm', 'l'].indexOf(v)); } }, label);
  const seg1 = h('div.seg', { role: 'group', 'aria-label': 'Show' }, [['all', 'All'], ['tall', 'Portrait'], ['wide', 'Wide'], ['fav', icon('heartFill')]].map(([v, l]) => segBtn(v, l, x => { mode = x; sessionStorage.setItem('velora.filter', x); })));
  const seg2 = h('div.seg', { role: 'group', 'aria-label': 'Tile size' }, [['s', 'S'], ['m', 'M'], ['l', 'L']].map(([v, l]) => segBtn(v, l, x => { size = x; sessionStorage.setItem('velora.size', x); })));
  const picker = h('input', { type: 'file', multiple: true, accept: 'image/*,.heic,.heif', hidden: true, onchange: () => { addPhotos(m, picker.files); picker.value = ''; } });
  const stack = h('div.m-stack', ps.slice(0, 3).map((p, i) => h('div.m-card', { style: { '--i': i } }, img('m', p, '', true))));

  // 6.2: a birthday for this muse (kept on this device): a button here, and a special card on her page that day
  const bdChip = h('span'), bdHost = h('div.bh-host'), detHost = h('div.pi-host');           // 7.0.0: detHost = the details card (People info)
  const drawBd = () => {
    const bc = birthdayChip(m.name, drawBd);
    bdChip.replaceChildren(...(bc ? [bc] : []));
    detHost.replaceChildren(...(peopleCard(m.name) ? [peopleCard(m.name)] : []));
    const c = birthdayCard(m.name, ps, (list, i) => ctx.open(list, i));
    bdHost.replaceChildren(...(c ? [c] : []));
  };
  const order = museOrder(), at = order.indexOf(m);
  const prev = order[(at - 1 + order.length) % order.length], next = order[(at + 1) % order.length];
  root.append(
    h('section.m-hero', { style: { '--glow': ps[0].c || 'var(--lilac)' } }, stack,
      h('div.m-copy', h('div.kicker', 'Muse'), h('h1', display(m.name)), h('p.muted', countUp(h('span'), m.photos.length, ' photos')),
        h('div.row', { style: { marginTop: '18px' } },
          h('a.btn.primary', { href: '#/gallery/reel/' + ref(m.name) }, icon('playFill'), 'Play slideshow'),
          h('a.btn', { href: '#/gallery/deck/' + ref(m.name) }, icon('layers'), 'Swipe deck'),
          !isSheet(m) ? h('a.btn', { href: '#/gallery/terra/' + ref(m.name), title: display(m.name) + ' as a globe you can turn', 'data-terra-link': '' }, icon('globe'), 'Terra') : null,
          viewOn('book') && !isSheet(m) ? h('a.btn', { href: '#/gallery/book/' + ref(m.name), title: 'A photo book of ' + display(m.name) + ', in random order' }, icon('book'), 'Memory book') : null,
          h('button.btn', { type: 'button', onclick: e => { burst(e); reshuffle(); } }, icon('dice'), 'Shuffle'),
          h('button.btn', { type: 'button', onclick: () => { const l = filtered(); if (l.length) ctx.open(l, Math.floor(Math.random() * l.length)); } }, icon('sparkle'), 'Random photo'),
          S.lib.canAdd ? h('button.btn', { type: 'button', onclick: () => picker.click(), title: 'Add photos to this muse' }, icon('plus'), 'Add photos') : null,
          featOn('birthday') && !isSheet(m) ? bdChip : null),
        order.length > 1 ? h('div.nb', h('a', { href: '#/gallery/muse/' + ref(prev.name) }, '‹ ' + display(prev.name)), h('span.muted', '·'), h('a', { href: '#/gallery/muse/' + ref(next.name) }, display(next.name) + ' ›')) : null)),
    bdHost, detHost,
    h('div.bar-tools', h('h2', 'All photos'), seg1, seg2, info),
    gal, sentinel, picker);

  ensurePeople().then(() => { if (root.isConnected) drawBd(); });                    // 7.0.0: the table (birthday, details) comes from the laptop, then the birthday button and the cards are drawn
  const parallax = () => stack.style.setProperty('--py', Math.min(120, scrollY * .25) + 'px');
  addEventListener('scroll', parallax, { passive: true });
  const stopDrop = dropInto(m);
  // phone: pinch the grid - fingers apart = bigger tiles, together = smaller
  pinchGrid(gal, ['s', 'm', 'l'], () => size, x => { size = x; sessionStorage.setItem('velora.size', x); redraw(); });
  // 6.1: the filter bar's Compact / Comfortable / Large button also sizes the photos of a muse (it only moved the front page before)
  const onDensity = e => { const x = ['s', 'm', 'l'][e.detail.index]; if (x && x !== size) { size = x; sessionStorage.setItem('velora.size', x); redraw(); } };
  addEventListener('velora-density', onDensity);
  let io = null;
  if ('IntersectionObserver' in window) { io = new IntersectionObserver(es => { if (es[0].isIntersecting) more(); }, { rootMargin: '900px' }); io.observe(sentinel); }
  const off = on(w => { if (w === 'fav' && mode === 'fav') redraw(); });
  onLeave(() => { removeEventListener('velora-density', onDensity); removeEventListener('scroll', parallax); stopDrop(); if (io) io.disconnect(); off(); });
  tint(ps[0]);
  redraw();
}
