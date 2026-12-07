/* Velora - js/gallery/feed.js: FEED. Every muse's photos, one per screen, in random order - the ORIGINAL file each
   time. Double-tap = heart, tap the name to open that muse, the expand button opens the viewer. Loads a few at a time. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { allPhotos, noSheets, isFav, display, enc, src, ref } from './lib.js';
import { heart, tint, count } from './fx.js';

export function page(root, _arg, ctx) {
  const all = noSheets(allPhotos());
  ctx.list = all;
  let shown = 0;
  const feed = h('section.feed', { 'aria-label': 'Feed' });
  function card(p, i) {
    const pic = h('img.f-img', { alt: display(p.muse) + ', photo ' + (i + 1), loading: i < 2 ? 'eager' : 'lazy', decoding: 'async', draggable: 'false', src: src('o', p), 'data-photo': '' });
    const fav = heart(() => p, 'f-heart');
    const big = h('i.f-pop', { 'aria-hidden': 'true' }, icon('heartFill'));
    const c = h('article.f-card', { 'data-key': p.key, style: { '--glow': p.c || 'transparent' } },
      h('img.f-bg', { alt: '', src: src('t', p), loading: 'lazy', draggable: 'false', 'data-photo': '' }), pic, big,
      h('div.f-info', h('a.f-name', { href: '#/gallery/muse/' + ref(p.muse) }, display(p.muse)), h('small', (i + 1) + ' / ' + count(all.length))),
      h('div.f-side', fav, h('button.f-open', { type: 'button', 'aria-label': 'Open in the viewer', onclick: () => ctx.open(all, i, pic) }, icon('expand'))));
    let last = 0;
    c.addEventListener('click', e => {
      if (e.target.closest('a, button')) return;
      const now = Date.now();
      if (now - last < 320) { if (!isFav(p)) fav.click(); big.classList.remove('go'); void big.offsetWidth; big.classList.add('go'); last = 0; }
      else last = now;
    });
    return c;
  }
  const io = new IntersectionObserver(es => es.forEach(e => { if (e.isIntersecting) { io.unobserve(e.target); if (shown < all.length) more(); } }), { rootMargin: '1200px' });
  const tintIo = new IntersectionObserver(es => es.forEach(e => { if (e.isIntersecting && e.intersectionRatio > .6) { const p = all[[...feed.children].indexOf(e.target)]; if (p) tint(p); } }), { threshold: [.6] });
  function more() {
    for (const [i, p] of all.slice(shown, shown + 10).entries()) { const c = card(p, shown + i); feed.append(c); tintIo.observe(c); }
    shown += 10;
    if (feed.lastElementChild) io.observe(feed.lastElementChild);
  }
  document.documentElement.classList.add('feed-on');
  onLeave(() => { io.disconnect(); tintIo.disconnect(); document.documentElement.classList.remove('feed-on'); });
  root.append(h('h1.sr', 'Feed'), feed);
  more();
}
