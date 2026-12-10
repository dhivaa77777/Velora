/* Velora - js/gallery/home.js: the gallery's home - a spotlight drifting through random photos (each glowing in its
   own colour), numbers that count up, Stories on the phone, then every muse as a card (random, most photos, A-Z;
   hovering a card flips through a few of their photos). */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, allPhotos, museOrder, photosOf, favPhotos, reshuffle, src, display, enc, tierFor, ref } from './lib.js';
import { img, reveal, countUp, burst, tint, reduced, count } from './fx.js';
import { storiesRow } from './stories.js';
import { peekable } from './touch.js';

const phone = () => matchMedia('(max-width: 760px)').matches;
// copies sized for what is on screen (tierFor: CSS width x pixel density -> 480 / 1000 / 1800 px / original)
const cardTier = () => tierFor(phone() ? innerWidth / 2 : 240);
const spotTier = tierFor(phone() ? innerWidth - 32 : 620);
let lastScroll = 0;
addEventListener('scroll', () => { lastScroll = performance.now(); }, { passive: true, capture: true });

export function page(root, _arg, ctx) {
  const list = S.muses;
  if (!list.length) {
    root.append(h('section.card.empty', h('h2', 'No photos yet'),
      h('p', 'Put each person\u2019s photos in their own sub-folder of \u201c' + S.lib.folder + '\u201d (for example \u201c' + S.lib.folder + '\\Karina\u201d). They appear here by themselves.')));
    return;
  }
  const all = allPhotos();
  ctx.list = all;

  // spotlight
  const a = h('img', { alt: '', draggable: 'false', 'data-photo': '' }), b = h('img', { alt: '', draggable: 'false', 'data-photo': '' });
  const name = h('a.sp-name'), dots = h('div.sp-dots', [0, 1, 2, 3, 4].map(() => h('i')));
  let front = 0, k = Math.floor(Math.random() * all.length), paused = false;
  const frame = h('button.sp-frame', { type: 'button', 'aria-label': 'Open this photo', onclick: () => ctx.open(all, (k - 1 + all.length) % all.length, frame) }, a, b, h('i.sp-shine'));
  const spot = h('section.spot', frame, h('div.sp-copy',
    h('div.kicker', 'Spotlight'), name, dots,
    h('div.row', { style: { marginTop: '18px' } },
      h('a.btn.primary', { href: '#/gallery/reel/*' }, icon('playFill'), 'Play all'),
      h('a.btn', { href: '#/gallery/deck' }, icon('layers'), 'Swipe'),
      h('a.btn', { href: '#/gallery/feed' }, icon('film'), 'Feed'),
      h('button.btn', { type: 'button', onclick: e => { burst(e); reshuffle(); } }, icon('dice'), 'Shuffle'))));
  function showSpot() {
    const p = all[k % all.length], fg = front ? a : b, other = front ? b : a; front = 1 - front;
    const after = all[(k + 1) % all.length];
    fg.onload = () => { fg.classList.add('on'); other.classList.remove('on'); new Image().src = src(spotTier, after); };   // the next one only after this one
    fg.src = src(spotTier, p);                            // a copy sharp at the spotlight's real size on this screen
    spot.style.setProperty('--glow', p.c || 'var(--lilac)');
    name.replaceChildren(h('span.small.muted', 'Now showing'), h('b', display(p.muse)));
    name.href = '#/gallery/muse/' + ref(p.muse);
    [...dots.children].forEach((d, i) => d.classList.toggle('on', i === k % 5));
    tint(p); k++;
  }
  spot.addEventListener('pointerenter', () => { paused = true; });
  spot.addEventListener('pointerleave', () => { paused = false; spot.style.removeProperty('--rx'); spot.style.removeProperty('--ry'); });
  spot.addEventListener('pointermove', e => {
    if (reduced()) return;
    const r = spot.getBoundingClientRect(), x = (e.clientX - r.left) / r.width - .5, y = (e.clientY - r.top) / r.height - .5;
    spot.style.setProperty('--rx', (-y * 5) + 'deg'); spot.style.setProperty('--ry', (x * 7) + 'deg');
  });
  const t = setInterval(() => { if (!paused && !document.hidden) showSpot(); }, 6500);
  onLeave(() => clearInterval(t));

  // numbers
  const stats = h('div.stats',
    h('div', countUp(h('b'), list.length), h('span', 'muses')),
    h('div', countUp(h('b'), S.lib.total), h('span', 'photos')),
    h('a', { href: '#/gallery/favs' }, countUp(h('b'), favPhotos().length), h('span', 'favourites')));

  // muse cards
  let sortBy = sessionStorage.getItem('velora.sort') || 'random';
  const q = h('input', { type: 'search', placeholder: 'Search muses\u2026', 'aria-label': 'Search muses' });
  const sel = h('select.select', { 'aria-label': 'Order of muses' }, h('option', { value: 'random' }, 'Random order'), h('option', { value: 'most' }, 'Most photos'), h('option', { value: 'az' }, 'A \u2192 Z'));
  sel.value = sortBy;
  const grid = h('section.mgrid');
  function draw() {
    const term = q.value.trim().toLowerCase();
    let shown = (sel.value === 'random' ? museOrder() : list.slice()).filter(m => !term || display(m.name).toLowerCase().includes(term));
    if (sel.value === 'az') shown.sort((x, y) => display(x.name).localeCompare(display(y.name)));
    if (sel.value === 'most') shown.sort((x, y) => y.photos.length - x.photos.length);
    grid.replaceChildren(...(shown.length ? shown.map(museCard) : [h('p.empty', 'No muse matches \u201c' + q.value + '\u201d.')]));
    reveal(grid);
  }
  q.addEventListener('input', draw);
  sel.addEventListener('change', () => { try { sessionStorage.setItem('velora.sort', sel.value); } catch { } draw(); });

  const warm = S.lib.warm && S.lib.warm[1] > 0 && S.lib.warm[0] < S.lib.warm[1]
    ? h('p.small.muted.g-warm', 'Preparing photos for instant browsing: ' + count(S.lib.warm[0]) + ' of ' + count(S.lib.warm[1]) + ' (only the first visit)') : null;
  const shelfSlot = h('div.rv-slot');
  import('./rediscover.js').then(m => m.shelf(ctx)).then(s => { if (s && shelfSlot.isConnected) shelfSlot.append(s); }).catch(() => { /* the shelves are optional */ });
  root.append(...[
    phone() ? storiesRow() : null,
    spot,
    memories(all, ctx),
    shelfSlot,
    h('section.g-head', h('div', h('div.kicker', S.lib.folder), h('h1', 'The Muses'), h('p.muted', 'every visit deals a new random order'), warm), stats),
    h('div.g-tools', h('label.field', icon('search'), q), sel),
    grid].filter(Boolean));                                     // (the DOM's append would print "null")
  showSpot(); draw();

  // phone: pull down at the top of the page to deal a new random order (as Muse had it)
  if (phone()) {
    const pull = h('div.pull', { 'aria-hidden': 'true' }, h('i', '↻'), h('span', 'Pull to shuffle'));
    document.body.append(pull);
    let y0 = null, dist = 0;
    const startT = e => { y0 = scrollY <= 0 && !document.querySelector('.viewer, .reel, .st-view') ? e.touches[0].clientY : null; dist = 0; };
    const moveT = e => {
      if (y0 == null) return;
      dist = e.touches[0].clientY - y0;
      if (dist <= 0) { pull.classList.remove('show'); return; }
      pull.style.transform = 'translate(-50%,' + Math.min(90, dist * .5 - 50) + 'px) rotate(' + dist * 2 + 'deg)';
      pull.classList.toggle('ready', dist > 140); pull.classList.add('show');
    };
    const endT = () => {
      if (y0 != null && dist > 140) { if (navigator.vibrate) navigator.vibrate(20); reshuffle(); }
      y0 = null; pull.classList.remove('show', 'ready'); pull.style.transform = '';
    };
    addEventListener('touchstart', startT, { passive: true }); addEventListener('touchmove', moveT, { passive: true }); addEventListener('touchend', endT);
    onLeave(() => { removeEventListener('touchstart', startT); removeEventListener('touchmove', moveT); removeEventListener('touchend', endT); pull.remove(); });
  }
}

/** ON THIS DAY: photos taken on today's date in earlier years (else within 3 days of it), newest year first. */
function memories(all, ctx) {
  const now = new Date(), y = now.getFullYear();
  const dayOf = d => Math.round((Date.UTC(2000, d.getMonth(), d.getDate()) - Date.UTC(2000, 0, 1)) / 86400000);
  const today = dayOf(now);
  const past = all.filter(p => p.t && new Date(p.t).getFullYear() < y);
  let list = past.filter(p => dayOf(new Date(p.t)) === today), exact = true;
  if (!list.length) { list = past.filter(p => { const d = Math.abs(dayOf(new Date(p.t)) - today); return Math.min(d, 366 - d) <= 3; }); exact = false; }
  if (!list.length) return null;
  list = list.sort((a, b) => b.t - a.t).slice(0, 24);
  const ago = p => { const n = y - new Date(p.t).getFullYear(); return n === 1 ? '1 year ago' : n + ' years ago'; };
  return h('section.memories',
    h('div.mem-head', h('h2', exact ? 'On this day' : 'This week, years ago'), h('span.muted.small', list.length + (list.length === 1 ? ' photo' : ' photos'))),
    h('div.mem-row', list.map((p, i) => {
      const t = h('button.mem-tile', { type: 'button', 'data-key': p.key, style: { background: p.c || '' }, 'aria-label': display(p.muse) + ', ' + ago(p), onclick: () => ctx.open(list, i, t) },
        img('t', p), h('span', h('b', ago(p)), h('small', display(p.muse))));
      peekable(t, () => p, () => ctx.open(list, i, t));
      return t;
    })));
}

function museCard(m, i) {
  const ps = photosOf(m);
  const cover = img(cardTier(), ps[0], '', i < 6);                // sized for the card on this screen; the first row first
  let k = 0, timer = null;
  const card = h('a.muse.rv', { href: '#/gallery/muse/' + ref(m.name), style: { '--i': i % 12, '--glow': ps[0].c || 'var(--lilac)' } },
    cover, h('div.lab', h('b', display(m.name)), h('small', count(m.photos.length) + ' photos')), h('i.card-shine'));
  card.addEventListener('pointermove', e => {
    if (reduced()) return;
    const r = card.getBoundingClientRect(), x = (e.clientX - r.left) / r.width, y = (e.clientY - r.top) / r.height;
    card.style.setProperty('--mx', x * 100 + '%'); card.style.setProperty('--my', y * 100 + '%');
    card.style.setProperty('--rx', ((.5 - y) * 9) + 'deg'); card.style.setProperty('--ry', ((x - .5) * 11) + 'deg');
  });
  // Hovering flips through a few photos. Each next photo is loaded and decoded FIRST and only then swapped in, so the
  // card never shows an empty frame (it used to blink while a copy was still on its way); and nothing starts while the
  // page is scrolling under a resting mouse - only when the mouse itself rests on the card.
  let alive = true;
  const swapTo = (i, then) => {
    const url = src(cardTier(), ps[i]), pre = new Image();
    pre.src = url;
    (pre.decode ? pre.decode() : new Promise((ok, no) => { pre.onload = ok; pre.onerror = no; }))
      .then(() => { if (!alive) return; cover.src = url; card.style.setProperty('--glow', ps[i].c || 'var(--lilac)'); if (then) then(); })
      .catch(() => { if (then) then(); });
  };
  const step = () => { if (!timer) return; const n = (k + 1) % Math.min(ps.length, 6); swapTo(n, () => { k = n; if (timer) timer = setTimeout(step, 1100); }); };
  const begin = () => { if (timer || ps.length < 2 || reduced() || performance.now() - lastScroll < 400) return; timer = setTimeout(step, 700); };
  card.addEventListener('pointerenter', begin);
  card.addEventListener('pointermove', begin);                    // entered while scrolling, then the mouse moved on it
  card.addEventListener('pointerleave', () => {
    clearTimeout(timer); timer = null; card.style.removeProperty('--rx'); card.style.removeProperty('--ry');
    if (k) { k = 0; swapTo(0); }
  });
  onLeave(() => { alive = false; clearTimeout(timer); timer = null; });
  return card;
}
