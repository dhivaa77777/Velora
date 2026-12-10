/* Velora - js/gallery/feed.js: FEED. Every muse's photos, one per screen, in random order - the ORIGINAL file each
   time. Double-tap = heart, tap the name to open that muse, the expand button opens the viewer. Loads a few at a time. */
import { h, icon } from '../core/dom.js';
import { onLeave, redraw } from '../core/router.js';
import { featOn } from '../core/features.js';
import { dateOf } from './marks.js';
import { eventsOf } from './events.js';
import { pick } from './rediscover.js';
import { allPhotos, noSheets, isFav, display, enc, src, ref } from './lib.js';
import { heart, tint, count } from './fx.js';

export function page(root, _arg, ctx) {
  // 6.0: Feed modes (Recent / Rediscover / Random) and the Moments rail - each behind its own Settings switch
  const modes = featOn('feedmodes');
  let mode = 'random'; try { mode = localStorage.getItem('velora.feedmode') || 'random'; } catch { }
  if (!modes || !['random', 'recent', 'rediscover', 'event'].includes(mode)) mode = 'random';
  if (mode === 'event' && !(window.__veloraFeed && window.__veloraFeed.length)) mode = 'random';
  if (mode === 'rediscover' && !featOn('rediscover')) mode = 'random';
  let all = noSheets(allPhotos());
  if (mode === 'recent') all = all.slice().sort((a, b) => dateOf(b) - dateOf(a));
  else if (mode === 'rediscover') all = noSheets(pick(Math.min(all.length, 200)));
  else if (mode === 'event') all = noSheets(window.__veloraFeed.slice());
  if (!all.length) all = noSheets(allPhotos());
  ctx.list = all;
  const setMode = m => { try { localStorage.setItem('velora.feedmode', m); } catch { } if (m !== 'event') window.__veloraFeed = null; redraw(); };
  const bar = [];
  if (modes) bar.push(h('div.f-modes', { role: 'group', 'aria-label': 'Feed order' }, [['random', 'Random'], ['recent', 'Recent'], ['rediscover', 'Rediscover']].filter(([m]) => m !== 'rediscover' || featOn('rediscover')).map(([m, t]) =>
    h('button.f-mode', { type: 'button', 'aria-pressed': String(mode === m), onclick: () => setMode(m) }, t))));
  if (featOn('rail')) {
    const ev = eventsOf(noSheets(allPhotos())).slice(0, 14);
    if (ev.length) bar.push(h('nav.f-rail', { 'aria-label': 'Moments' }, ev.map(e => h('button.f-moment', { type: 'button', title: e.title, onclick: () => { window.__veloraFeed = e.photos; setMode('event'); } },
      h('b', e.title), h('small', e.photos.length + ' photos')))));
  }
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
  root.append(h('h1.sr', 'Feed'), ...bar, feed);
  more();
}
