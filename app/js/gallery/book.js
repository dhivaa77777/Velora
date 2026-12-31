/* Velora - js/gallery/book.js (5.1, PC and phone): THE MEMORY BOOK - a photo book whose pages really turn.
     #/gallery/book              everyone: a book of random memories (60 at a time; "Another book" deals new ones)
     #/gallery/book/<person>     one person's own book: ONLY her photos, every one of them, in a random order
   How it reads: the closed book opens by itself, then turn with a click on a page, by dragging a page (it follows your
   hand and falls the rest of the way), with the arrow keys or the wheel, or press Play and it turns by itself. The slider
   underneath jumps anywhere. Each page has its own layout (one big photo, two, a pile of three polaroids, or a date page),
   and when a spread lands its photos drop in, the tape and the stickers pop. Click a photo: the viewer, in full quality.
   Lively but kind: 3D page turns, a soft tilt that follows the mouse, light drifting behind the book - all off with
   Motion off; with no usable graphics chip (data-gpu="off") or a struggling PC (effects level below full) the pages turn
   flat and nothing drifts.
   Rules kept: Contact Sheet photos never come into a book (allPhotos(); a Contact Sheet "person" has no book); photos come
   through the Image Hub (memory only, wiped on lock - the gallery redraws the page when the folder locks); a photo is never
   cropped (each one keeps its own shape); no address carries a name (ref()). Only the pages near the open spread are
   built (a person with 1,500 photos is a 700-page book).
   ON A PHONE (an upright, narrow screen) the book shows ONE PAGE at a time, as big as the screen allows: swipe or tap the
   right / left half to go on / back. Between the two pages of a spread the view slides across; from a right page to the
   next the page really turns while the view follows it. Turned sideways, the phone shows both pages like the PC. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, allPhotos, photosOf, display, ref, isSheet, tierFor } from './lib.js';
import { attach } from '../core/images.js';
import { toast } from '../core/ui.js';
import { reduced, burst, tint, count } from './fx.js';
import * as Gpu from '../core/gpu.js';                                // 5.1: the GPU support engine
import { budget, watchFrames } from '../core/resources.js';
import { palette } from '../core/theme.js';
import * as P from '../sound/player.js';
import { songFor, setSongFor } from './booksong.js';

const COMMON = 60;                                   // memories in one "everyone" book
const NEAR = 3;                                      // leaves built on each side of the open spread
const MONTH = new Intl.DateTimeFormat(undefined, { month: 'long', year: 'numeric' });
const DAY = new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'long', year: 'numeric' });
const STICKERS = ['heartFill', 'sparkleFill', 'sparkle', 'heart', 'sun'];
// 5.1.2 (owner: "don't use date of when the photo is created use random date"): the book never shows a photo's own date.
// Each book gives every photo a made-up day (randomDates); "Another book" / "Shuffle the book" gives new ones.
const when = t => t > 0 ? MONTH.format(new Date(t)) : '';
const whenDay = t => t > 0 ? DAY.format(new Date(t)) : '';
const FROM = Date.UTC(2016, 0, 1);                   // made-up days fall between 1 Jan 2016 and today
/** A random day (noon) for each photo of a book, the same for the same seed. Exported for tests. */
export function randomDates(list, seed) {
  const r = rng(seed ^ 0xda7e), span = Math.max(1, Date.now() - FROM), out = new Map();
  for (const p of list) { const d = new Date(FROM + Math.floor(r() * span)); d.setHours(12, 0, 0, 0); out.set(p.key, d.getTime()); }
  return out;
}

function rng(a) { return () => { a |= 0; a = a + 0x6D2B79F5 | 0; let t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
function shuffled(list, r) { const a = list.slice(); for (let i = a.length - 1; i > 0; i--) { const j = Math.floor(r() * (i + 1)); [a[i], a[j]] = [a[j], a[i]]; } return a; }

/** The pages of a book: cover, opening page, photo pages, the end, the back cover (always an even number). Exported for tests. */
export function plan(photos, seed, title) {
  const r = rng(seed), pages = [{ kind: 'cover', photos: photos.slice(0, 1) }, { kind: 'intro', photos: [] }];
  let i = 0, last = '';
  while (i < photos.length) {
    const left = photos.length - i, roll = r();
    let kind = left === 1 ? (roll < .5 ? 'hero' : 'moment') : left === 2 ? 'duo' : roll < .3 ? 'hero' : roll < .56 ? 'duo' : roll < .82 ? 'trio' : 'moment';
    if (kind === last && left > 3) kind = kind === 'trio' ? 'duo' : 'trio';          // never the same layout twice in a row
    const n = { hero: 1, moment: 1, duo: 2, trio: 3 }[kind];
    pages.push({ kind, photos: photos.slice(i, i + n), r: r(), sticker: r() < .5 ? STICKERS[Math.floor(r() * STICKERS.length)] : null });
    i += n; last = kind;
  }
  if (pages.length % 2) pages.push({ kind: 'note', photos: [] });                    // the end must be a left page
  pages.push({ kind: 'end', photos: [] }, { kind: 'back', photos: [] });
  return { pages, title };
}

export function page(root, arg, ctx) {
  // which book: one person's, or everyone's
  const m = arg ? S.byName.get(arg) : null;
  if (arg && (!m || isSheet(m))) { root.append(h('section.card.empty', h('h2', 'No book here'), h('p', 'This person has no memory book.'), h('p', h('a.btn', { href: '#/gallery/book' }, icon('book'), 'Open the book of everyone')))); return; }
  const source = m ? photosOf(m) : allPhotos();
  if (!source.length) { root.append(h('section.card.empty', h('h2', 'No photos yet'), h('p', 'Add photos to see them in a book.'))); return; }
  let seed = (Math.random() * 4294967296) >>> 0 || 7, book, photos, s = 0, L = 0, playing = null, gone = false, busy = 0;
  let dates = new Map();                              // 5.1.2: photo key -> its made-up day in this book
  const tOf = p => (p && dates.get(p.key)) || 0;
  // one page at a time (a narrow, upright screen): side = which page of spread s is in view, 'L' or 'R'; pw = one page's width
  let one = false, side = 'R', pw = 0;

  /* ---------- the frame of the page ---------- */
  const title = m ? display(m.name) : 'Memories';
  const info = h('p.muted.small.bk-info');
  const playBtn = h('button.btn.sm.bk-play', { type: 'button', onclick: () => play(!playing) }, icon('playFill'), 'Play');
  const anotherBtn = h('button.btn.sm', { type: 'button', onclick: e => { burst(e); build(true); } }, icon('dice'), m ? 'Shuffle' : 'Another book');
  const back = m ? h('a.btn.sm.ghost', { href: '#/gallery/muse/' + ref(m.name) }, icon('back'), display(m.name)) : null;
  // 7.6.3 (Saved Story Soundtracks): only a named person's own book has a stable identity to remember a song for - "everyone"'s
  // book is a fresh shuffle every time it opens, so it is never offered one. Uses Velora's one shared music player (sound/player.js);
  // choosing a song here also saves it (through gallery/booksong.js) so the same one is offered again next time this book opens.
  let soundSel = null, soundBtn = null, soundBox = null;
  const currentId = () => { const l = (P.mine && P.mine.list) || []; const t = P.mine && P.mine.idx >= 0 ? l[P.mine.idx] : null; return t ? t.id : ''; };
  function syncSound() {
    if (!soundBtn) return;
    const on = P.st.source === 'mine' && P.st.playing && soundSel.value && currentId() === soundSel.value;
    soundBtn.classList.toggle('on', on);
    soundBtn.replaceChildren(icon(on ? 'pauseFill' : 'playFill'));
  }
  async function onPickSong() {
    const id = soundSel.value;
    try { await setSongFor(m.name, id); } catch { toast('Could not save the choice.', true); }
    if (id) { const idx = (P.mine.list || []).findIndex(t => t.id === id); if (idx >= 0) { soundBtn.hidden = false; await P.playMine(idx); } }
    else { soundBtn.hidden = true; if (P.st.source === 'mine') P.pause(); }
    syncSound();
  }
  function toggleSound() {
    if (P.st.source === 'mine' && P.st.playing && currentId() === soundSel.value) { P.pause(); return; }
    const idx = (P.mine.list || []).findIndex(t => t.id === soundSel.value);
    if (idx >= 0) P.playMine(idx);
  }
  if (m) {
    soundSel = h('select.select.sm.bk-sound-sel', { 'aria-label': 'Soundtrack for ' + display(m.name) + '\u2019s book', onchange: onPickSong }, h('option', { value: '' }, 'No soundtrack'));
    soundBtn = h('button.btn.sm.ghost.bk-sound-btn', { type: 'button', title: 'Play the soundtrack', hidden: true, onclick: toggleSound }, icon('playFill'));
    soundBox = h('span.bk-sound', icon('music'), soundSel, soundBtn);
    P.loadMine().then(mine => {
      if (gone || !mine.list.length) return;
      soundSel.append(...mine.list.map(t => h('option', { value: t.id }, t.title || t.name || 'Song')));
      const chosen = songFor(m.name);
      if (chosen && mine.list.some(t => t.id === chosen)) { soundSel.value = chosen; soundBtn.hidden = false; }
    });
    onLeave(P.subscribe(syncSound));
  }
  const scrub = h('input.bk-scrub', { type: 'range', min: '0', max: '1', step: '1', value: '0', 'aria-label': 'Go to page' });
  const where = h('span.muted.small.bk-where', { 'aria-live': 'polite' });
  const prevBtn = h('button.bk-arrow.prev', { type: 'button', 'aria-label': 'Previous page', onclick: () => step(-1) }, icon('back'));
  const nextBtn = h('button.bk-arrow.next', { type: 'button', 'aria-label': 'Next page', onclick: () => step(1) }, icon('chevron'));
  const bookEl = h('div.book', { role: 'region', 'aria-label': 'Memory book: ' + title, 'aria-roledescription': 'book' });
  const edgeL = h('i.bk-edge.l', { 'aria-hidden': 'true' }), edgeR = h('i.bk-edge.r', { 'aria-hidden': 'true' });
  const ribbon = h('i.bk-ribbon', { 'aria-hidden': 'true' });
  // 5.1.1 (owner: "the book design is too plain"): a real hardcover around the pages - two boards in the accent colour with
  // stitching and metal corners, a rounded spine, a slow light drifting over the paper, the book's reflection on the table
  const boardL = h('i.bk-board.l', { 'aria-hidden': 'true' }), boardR = h('i.bk-board.r', { 'aria-hidden': 'true' });
  const spine = h('i.bk-spine', { 'aria-hidden': 'true' }), light = h('i.bk-light', { 'aria-hidden': 'true' });
  // 5.1.2: the turning page throws its shadow on the page below it, and the cover opens with a soft burst of light
  const cast = h('i.bk-cast', { 'aria-hidden': 'true' }, h('i.l'), h('i.r')), burst = h('i.bk-burst', { 'aria-hidden': 'true' });
  const tilt = h('div.bk-tilt', bookEl, h('i.bk-floor', { 'aria-hidden': 'true' }));
  bookEl.append(boardL, boardR, spine, edgeL, edgeR, ribbon, light, cast, burst);
  const glow = h('canvas.bk-glow', { 'aria-hidden': 'true' });
  const stage = h('div.bk-stage', glow, tilt, prevBtn, nextBtn);
  root.append(h('section.bk-page',
    h('div.bar-tools', h('div.bk-head', h('div.kicker', m ? 'Memory book' : 'Memory book · everyone'), h('h1', m ? 'Memories of ' + title : 'Memories')),
      info, h('span.spacer'), back, soundBox, playBtn, anotherBtn),
    stage,
    h('div.bk-foot', where, scrub)));

  /* ---------- building the book ---------- */
  const leaves = new Map();                           // leaf index -> element (only those near the open spread)
  const flat = () => reduced() || Gpu.tier() === 'none' || budget().level !== 'full';
  function build(again) {
    if (again) seed = (seed * 1664525 + 1013904223) >>> 0 || 7;
    const r = rng(seed);
    photos = m ? shuffled(source, r) : shuffled(source, r).slice(0, COMMON);
    book = plan(photos, seed ^ 0x51ed, title);
    dates = randomDates(photos, seed);
    L = book.pages.length / 2;
    ctx.list = photos;
    for (const el of leaves.values()) el.remove();
    leaves.clear();
    s = 0; side = 'R'; scrub.max = String(L); scrub.value = '0';
    info.textContent = m ? count(photos.length) + ' photos · random order · ' + count(book.pages.length - 4) + ' pages'
      : count(photos.length) + ' of ' + count(source.length) + ' photos, chosen at random';
    tint(photos[0]);
    place(true);
    if (!again && !reduced()) setTimeout(() => { if (!gone && s === 0) step(1); }, 900);   // the closed book opens by itself
    else if (again) setTimeout(() => { if (!gone) step(1); }, 350);
  }

  /** A page's face (front = right page, back = left page). n = its page number in the book. */
  function face(pg, n, side) {
    const f = h('div.bk-face.' + side + '.k-' + pg.kind, { 'data-page': String(n) });
    const W = bookEl.clientWidth / 2 || 500, tier = tierFor(W * .82);
    const ph = (p, i, cls) => {
      const im = h('img', { alt: 'Photo', draggable: 'false', decoding: 'async', width: String(p.w), height: String(p.h) });
      im.addEventListener('load', () => im.classList.add('in'), { once: true });
      attach(im, pg.kind === 'cover' ? 'm' : tier, p, { lazy: false });
      const at = photos.indexOf(p);
      // a print: a white mat around the photo (sized to the photo's own shape by fit(), never cropped) + a strip of tape
      return h('button.bk-slot' + (cls ? '.' + cls : ''), { type: 'button', 'data-key': p.key, style: { '--i': i, '--r': ((pg.r || .5) - .5) * 5 * (i % 2 ? -1 : 1) + (pg.kind === 'trio' ? [-5, 4, -2][i] : 0) + 'deg' },
        'aria-label': 'Open this photo', onclick: e => { if (bookEl.dataset.dragged) return; e.stopPropagation(); ctx.open(photos, at, e.currentTarget); } },
        h('span.bk-print', h('span.bk-mat', im), pg.kind === 'trio' || pg.kind === 'duo' ? h('i.bk-tape', { 'aria-hidden': 'true' })
          : pg.kind === 'cover' ? null : h('i.bk-corners', { 'aria-hidden': 'true' })));
    };
    const sticker = pg.sticker ? h('i.bk-sticker', { 'aria-hidden': 'true', style: { '--sx': Math.round((pg.r || .5) * 70 + 10) + '%' } }, icon(pg.sticker)) : null;
    const folio = n > 1 && n < book.pages.length - 2 ? h('span.bk-folio', String(n - 1)) : null;
    const p0 = pg.photos[0];
    switch (pg.kind) {
      case 'cover':
        f.append(h('div.bk-cover-art', p0 ? ph(p0, 0, 'cover-ph') : null),
          h('div.bk-cover-title', h('small', m ? 'Memories of' : 'A book of'), h('b', m ? title : 'Memories'), h('span', count(photos.length) + ' photos')),
          h('i.bk-foil', { 'aria-hidden': 'true' }));
        break;
      case 'intro': {
        const ts = photos.map(tOf).filter(t => t > 0).sort((a, b) => a - b);
        const span = ts.length ? (MONTH.format(new Date(ts[0])) === MONTH.format(new Date(ts[ts.length - 1])) ? MONTH.format(new Date(ts[0])) : MONTH.format(new Date(ts[0])) + ' – ' + MONTH.format(new Date(ts[ts.length - 1]))) : '';
        f.append(h('div.bk-intro', icon('book'), h('h2', m ? 'Memories of ' + title : 'Memories'), h('p', m ? 'Every photo of ' + title + ', in a random order.' : count(photos.length) + ' moments, chosen at random from ' + count(S.muses.filter(x => !isSheet(x)).length) + ' people.'),
          span ? h('p.bk-span', span) : null, h('p.muted.small', 'Turn the page →')));
        break;
      }
      case 'hero': f.append(ph(p0, 0, 'hero'), h('p.bk-cap', when(tOf(p0)), !m && p0 ? h('b', display(p0.muse)) : null)); break;
      case 'moment': f.append(h('div.bk-date', h('b', whenDay(tOf(p0)) || 'A moment'), !m && p0 ? h('span', display(p0.muse)) : null), ph(p0, 0, 'moment')); break;
      case 'duo': {
        const wide = pg.photos.every(p => p.w > p.h);
        f.classList.add(wide ? 'stack' : 'side');
        pg.photos.forEach((p, i) => f.append(ph(p, i, 'd' + i)));
        f.append(h('p.bk-cap', when(tOf(p0))));
        break;
      }
      case 'trio': pg.photos.forEach((p, i) => f.append(ph(p, i, 't' + i))); f.append(h('p.bk-cap.low', when(tOf(p0)))); break;
      case 'note': f.append(h('div.bk-note', icon('sparkleFill'), h('p', 'More memories are waiting.'))); break;
      case 'end':
        f.append(h('div.bk-end', icon('heartFill'), h('h2', 'The end'), h('p', 'for now'),
          h('button.btn.primary', { type: 'button', onclick: e => { e.stopPropagation(); burst(e); build(true); } }, icon('dice'), m ? 'Shuffle the book' : 'Another book')));
        break;
      case 'back': f.append(h('div.bk-backcover', h('img.bk-mark', { src: '/app/icons/mark-open.svg', alt: '' }), h('span', 'Velora'))); break;
    }
    if (sticker) f.append(sticker);
    if (folio) f.append(folio);
    // 5.1.1: a fine printed frame with a small ornament on the quieter pages (not on the cover, the back or the busy ones)
    if (/^(hero|moment|intro|note|end)$/.test(pg.kind)) f.prepend(h('i.bk-frame', { 'aria-hidden': 'true' }));
    return f;
  }

  function leaf(i) {
    let el = leaves.get(i);
    if (el) return el;
    el = h('div.bk-leaf', { 'data-leaf': String(i) }, face(book.pages[2 * i], 2 * i, 'front'), face(book.pages[2 * i + 1], 2 * i + 1, 'back'));
    if (i === 0) el.classList.add('first');
    if (i === L - 1) el.classList.add('last');
    leaves.set(i, el);
    bookEl.append(el);
    fit(el);
    return el;
  }

  /** Each print takes its photo's own shape, as big as its place on the page allows (the photo is never cropped). */
  const MAT = 14;                                   // the white mat around a photo, both sides together (px)
  function fit(within) {
    for (const sl of within.querySelectorAll('.bk-slot')) {
      const im = sl.querySelector('img'), w = +im.getAttribute('width'), hh = +im.getAttribute('height');
      const bw = sl.clientWidth - MAT, bh = sl.clientHeight - MAT;
      if (!(w > 0 && hh > 0 && bw > 0 && bh > 0)) continue;
      const k = Math.min(bw / w, bh / hh);
      im.style.width = Math.floor(w * k) + 'px'; im.style.height = Math.floor(hh * k) + 'px';
    }
  }

  /** Puts every built leaf where it belongs for spread s (instant = no animation), builds the near ones, drops the far ones. */
  function place(instant) {
    for (let i = Math.max(0, s - NEAR); i < Math.min(L, s + NEAR); i++) leaf(i);
    for (const [i, el] of leaves) {
      if ((i < s - NEAR || i >= s + NEAR) && !el.classList.contains('moving')) { el.remove(); leaves.delete(i); continue; }
      if (instant) el.classList.add('still');
      el.classList.toggle('turned', i < s);
      if (!el.classList.contains('moving')) el.style.zIndex = String(i < s ? i + 1 : L - i + 1);
    }
    if (instant) requestAnimationFrame(() => { for (const el of leaves.values()) el.classList.remove('still'); });
    bookEl.classList.toggle('closed-front', s === 0);
    bookEl.classList.toggle('closed-back', s === L);
    edgeL.style.setProperty('--k', String(s / L)); edgeR.style.setProperty('--k', String((L - s) / L));
    scrub.value = String(s);
    prevBtn.disabled = one ? pageNow() === 0 : s === 0; nextBtn.disabled = one ? pageNow() === 2 * L - 1 : s === L;
    pan();
    where.textContent = one ? (pageNow() === 0 ? 'The cover' : pageNow() === 2 * L - 1 ? 'The back cover' : pageNow() === 1 ? 'The first page' : pageNow() >= 2 * L - 2 ? 'The end' : 'Page ' + (pageNow() - 1) + ' of ' + (book.pages.length - 4)) : s === 0 ? 'The cover' : s === L ? 'The back cover' : s === 1 ? 'The first page' : s === L - 1 ? 'The end' : 'Pages ' + (2 * s - 2) + '–' + (2 * s - 1) + ' of ' + (book.pages.length - 4);
    land();
  }

  /** The open spread: its photos drop in, tape and stickers pop (CSS: .landed). */
  function land() {
    for (const el of bookEl.querySelectorAll('.bk-face.landed')) el.classList.remove('landed');
    const l = leaves.get(s - 1), r = leaves.get(s);
    const faces = [l && l.querySelector('.bk-face.back'), r && r.querySelector('.bk-face.front')].filter(Boolean);
    requestAnimationFrame(() => faces.forEach(f => f.classList.add('landed')));
    const p = faces.map(f => f.querySelector('.bk-slot')).filter(Boolean)[0];
    if (p) tint(S.byKey.get(p.dataset.key));
  }

  /* ---------- one page at a time (phone) ---------- */
  // page n of the book: 0 = the cover (right page of spread 0), odd = the left page of spread (n+1)/2, even = the right of n/2
  const pageNow = () => side === 'R' ? 2 * s : 2 * s - 1;
  /** The view on the page in sight: slides the book so that page is in the middle (CSS .book.one uses --pan). */
  function pan() {
    bookEl.classList.toggle('one', one);
    bookEl.style.setProperty('--pan', one ? (side === 'L' ? pw / 2 : -pw / 2) + 'px' : '0px');
  }
  /** Shows page n (one page at a time): turns the page when it is on another spread, otherwise only slides across. */
  function show(n) {
    n = Math.max(0, Math.min(2 * L - 1, n));
    const t = n % 2 ? (n + 1) / 2 : n / 2, sd = n % 2 ? 'L' : 'R';
    if (t === s && sd === side) return;
    side = sd;
    if (t !== s) go(t); else { place(false); sound(); }
  }
  /** Next / previous: a page on the phone, a spread on the PC. */
  const step = d => one ? show(pageNow() + d) : go(s + d);

  /** Turn to spread t: one page at a time with an animation (a few in a row for a short jump), at once for a long jump. */
  function go(t) {
    t = Math.max(0, Math.min(L, t));
    if (t === s || gone) return;
    if (Math.abs(t - s) > 3 || flat()) { s = t; place(true); if (!flat()) return; bookEl.classList.add('flip'); setTimeout(() => bookEl.classList.remove('flip'), 360); return; }
    const dir = t > s ? 1 : -1;
    const step = () => {
      if (gone || s === t) return;
      const i = dir > 0 ? s : s - 1;
      const el = leaf(i);
      shade(dir, i === 0);
      el.classList.add('moving'); el.style.zIndex = String(5000 + ++busy);
      s += dir;
      place(false);
      sound();
      const done = () => { el.classList.remove('moving'); el.removeEventListener('transitionend', done); if (leaves.get(i) === el) el.style.zIndex = String(i < s ? i + 1 : L - i + 1); };
      el.addEventListener('transitionend', done);
      setTimeout(done, 1500);
      if (s !== t) setTimeout(step, 230);
    };
    step();
  }

  /** 5.1.2: the shadow of the page in motion sweeps over the page below (dir 1 = forward); opening the cover adds a light burst. */
  let shadeT = 0;
  function shade(dir, cover) {
    bookEl.classList.remove('cast-f', 'cast-b', 'opening', 'closing');
    void cast.offsetWidth;                                    // restart the animations
    bookEl.classList.add(dir > 0 ? 'cast-f' : 'cast-b');
    if (cover) bookEl.classList.add(dir > 0 ? 'opening' : 'closing');
    clearTimeout(shadeT);
    shadeT = setTimeout(() => bookEl.classList.remove('cast-f', 'cast-b', 'opening', 'closing'), 1600);
  }

  let lastSound = 0;
  function sound() {
    const now = Date.now(); if (now - lastSound < 350) return; lastSound = now;
    import('../sound/player.js').then(x => x.earcon('page')).catch(() => { });
  }

  /* ---------- turning by hand: drag a page ---------- */
  let drag = null;
  bookEl.addEventListener('pointerdown', e => {
    if (e.button !== 0) return;
    if (one) { drag = { x0: e.clientX, y0: e.clientY, one: true, id: e.pointerId }; return; }   // the phone: a swipe or a tap
    if (flat()) return;
    const box = bookEl.getBoundingClientRect(), right = e.clientX > box.left + box.width / 2;
    if ((right && s >= L) || (!right && s <= 0)) return;
    drag = { x0: e.clientX, right, i: right ? s : s - 1, w: box.width / 2, k: 0, moved: false, id: e.pointerId };
  });
  bookEl.addEventListener('pointermove', e => {
    if (!drag || e.pointerId !== drag.id || drag.one) return;
    const dx = e.clientX - drag.x0;
    if (!drag.moved && Math.abs(dx) < 8) return;
    if (!drag.moved) { drag.moved = true; bookEl.setPointerCapture(drag.id); drag.el = leaf(drag.i); drag.el.classList.add('moving', 'held'); drag.el.style.zIndex = '9000'; }
    drag.k = Math.max(0, Math.min(1, (drag.right ? -dx : dx) / (drag.w * 1.1)));
    const deg = drag.right ? -180 * drag.k : -180 * (1 - drag.k);
    drag.el.style.transform = 'rotateY(' + deg + 'deg)';
    drag.el.style.setProperty('--bend', String(Math.sin(drag.k * Math.PI)));
  });
  const endDrag = e => {
    if (!drag || (e && e.pointerId !== drag.id)) return;
    const d = drag; drag = null;
    if (d.one) {                                                          // the phone: swipe left = on, right = back; a tap: by the half
      if (!e) return;
      const dx = e.clientX - d.x0, dy = e.clientY - d.y0;
      if (Math.abs(dx) > 40 && Math.abs(dx) > Math.abs(dy) * 1.2) { bookEl.dataset.dragged = '1'; setTimeout(() => { delete bookEl.dataset.dragged; }, 60); step(dx < 0 ? 1 : -1); return; }
      if (Math.abs(dx) < 10 && Math.abs(dy) < 10 && !e.target.closest('.bk-slot, button, a')) { const b = stage.getBoundingClientRect(); step(e.clientX > b.left + b.width / 2 ? 1 : -1); }
      return;
    }
    if (!d.moved) {                                                       // a click on a page (not on a photo): turn it
      if (e && !e.target.closest('.bk-slot, button, a')) go(s + (d.right ? 1 : -1));
      return;
    }
    bookEl.dataset.dragged = '1'; setTimeout(() => { delete bookEl.dataset.dragged; }, 60);
    d.el.classList.remove('held'); d.el.style.transform = ''; d.el.style.removeProperty('--bend');
    if (d.k > .33) { s += d.right ? 1 : -1; sound(); }
    place(false);
    const done = () => { d.el.classList.remove('moving'); if (leaves.get(d.i) === d.el) d.el.style.zIndex = String(d.i < s ? d.i + 1 : L - d.i + 1); };
    d.el.addEventListener('transitionend', done, { once: true }); setTimeout(done, 1400);
  };
  bookEl.addEventListener('pointerup', endDrag);
  bookEl.addEventListener('pointercancel', endDrag);

  /* ---------- keys, wheel, slider ---------- */
  const key = e => {
    if (document.querySelector('.viewer, .scrim, .dialog') || /input|textarea|select/i.test(e.target.tagName) && e.target !== scrub) return;
    if (e.key === 'ArrowRight' || e.key === 'PageDown') { e.preventDefault(); step(1); }
    else if (e.key === 'ArrowLeft' || e.key === 'PageUp') { e.preventDefault(); step(-1); }
    else if (e.key === 'Home') { e.preventDefault(); side = 'R'; go(0); }
    else if (e.key === 'End') { e.preventDefault(); side = 'L'; go(L); }
    else if (e.key === ' ' && e.target === document.body) { e.preventDefault(); play(!playing); }
  };
  addEventListener('keydown', key);
  let wheelAt = 0;
  stage.addEventListener('wheel', e => {
    if (Math.abs(e.deltaY) < 8 && Math.abs(e.deltaX) < 8) return;
    e.preventDefault();
    const now = Date.now(); if (now - wheelAt < 420) return; wheelAt = now;
    step((e.deltaY || e.deltaX) > 0 ? 1 : -1);
  }, { passive: false });
  scrub.addEventListener('input', () => { s = +scrub.value; side = s === 0 ? 'R' : 'L'; place(true); });

  /* ---------- Play: turns by itself ---------- */
  function play(on) {
    if (playing) { clearInterval(playing); playing = null; }
    if (on && !gone) {
      if (s >= L - 1) { s = 0; side = 'R'; place(true); }
      playing = setInterval(() => { if (document.hidden || document.querySelector('.viewer')) return; if (s >= L - 1 && (!one || side === 'R')) { play(false); return; } step(1); }, one ? 3000 : 4200);
      step(1);
    }
    playBtn.replaceChildren(icon(playing ? 'pause' : 'playFill'), playing ? 'Pause' : 'Play');
    playBtn.classList.toggle('on', !!playing);
  }

  /* ---------- the living background: tilt + drifting light (GPU, full effects only) ---------- */
  let tx = 0, ty = 0, cx = 0, cy = 0, raf = 0, dots = [], sparks = [], stopFrames = null, rich = null;
  // 5.1: a SEPARATE graphics card draws (html[data-gpu="strong"], core/gpu.js): more light, twinkling sparks
  const strong = () => Gpu.tier() === 'strong';
  const g2d = glow.getContext('2d');
  stage.addEventListener('pointermove', e => {
    if ((drag && drag.moved) || one) return;                              // no tilt on one page (a finger is not a mouse)
    const b = stage.getBoundingClientRect();
    tx = ((e.clientY - b.top) / b.height - .5) * -5; ty = ((e.clientX - b.left) / b.width - .5) * 7;
  });
  stage.addEventListener('pointerleave', () => { tx = 0; ty = 0; });
  function loop(t) {
    raf = 0;
    if (gone) return;
    const live = !flat() && !document.hidden;
    cx += (tx - cx) * .06; cy += (ty - cy) * .06;
    tilt.style.transform = live ? 'rotateX(' + cx.toFixed(2) + 'deg) rotateY(' + cy.toFixed(2) + 'deg)' : '';
    const g = g2d, W = glow.width, H = glow.height;
    g.clearRect(0, 0, W, H);
    if (strong() !== rich) makeDots();
    if (live) {
      for (const d of dots) {
        d.y -= d.v; d.x += Math.sin(t / 1600 + d.p) * .25;
        if (d.y < -d.r) { d.y = H + d.r; d.x = Math.random() * W; }
        const a = .1 + .12 * Math.sin(t / 900 + d.p);
        const gr = g.createRadialGradient(d.x, d.y, 0, d.x, d.y, d.r);
        gr.addColorStop(0, d.c); gr.addColorStop(1, 'transparent');
        g.globalAlpha = Math.max(0, a); g.fillStyle = gr; g.beginPath(); g.arc(d.x, d.y, d.r, 0, Math.PI * 2); g.fill();
      }
      for (const k of sparks) {                       // strong card only: small bright sparks rising and twinkling
        k.y -= k.v; k.x += Math.sin(t / 700 + k.p) * .4;
        if (k.y < -4) { k.y = H + 4; k.x = Math.random() * W; }
        g.globalAlpha = Math.max(0, .25 + .75 * Math.sin(t / 260 + k.p * 3));
        g.shadowBlur = 8; g.shadowColor = k.c; g.fillStyle = '#fff';
        g.beginPath(); g.arc(k.x, k.y, k.r, 0, Math.PI * 2); g.fill();
      }
      g.shadowBlur = 0; g.globalAlpha = 1;
    }
    raf = requestAnimationFrame(loop);
  }
  function sizeGlow() {
    const b = stage.getBoundingClientRect();
    glow.width = Math.max(1, Math.round(b.width)); glow.height = Math.max(1, Math.round(b.height));
    makeDots();
    // the book: as big as the stage allows, two pages of 3:4 - or, on an upright narrow screen, ONE page as big as it allows
    const was = one;
    one = b.width < 700 && b.height > b.width;
    if (one) {
      pw = Math.floor(Math.min(b.width - 24, (b.height - 24) * .75));
      bookEl.style.width = 2 * pw + 'px'; bookEl.style.height = Math.round(pw / .75) + 'px';
      tx = 0; ty = 0;
    } else {
      const W = Math.min(b.width - 140, (b.height - 40) * 1.5, 1500);
      bookEl.style.width = Math.max(320, W) + 'px'; bookEl.style.height = Math.max(213, W / 1.5) + 'px';
    }
    if (was !== one && book) place(true); else pan();
    fit(bookEl);
  }
  function makeDots() {
    rich = strong();
    const pal = palette(), cols = [...pal.glow, pal.accent].filter(Boolean), W = glow.width, H = glow.height;
    dots = Array.from({ length: Gpu.rich(34) }, (_, i) => ({ x: Math.random() * W, y: Math.random() * H, r: 18 + Math.random() * (rich ? 90 : 60), v: .12 + Math.random() * .35, p: Math.random() * 6, c: cols[i % cols.length] || '#b89cff' }));
    sparks = rich ? Array.from({ length: Gpu.rich(28) }, (_, i) => ({ x: Math.random() * W, y: Math.random() * H, r: .8 + Math.random() * 1.8, v: .3 + Math.random() * .9, p: Math.random() * 6, c: cols[i % cols.length] || '#b89cff' })) : [];
  }
  const ro = new ResizeObserver(sizeGlow); ro.observe(stage);
  sizeGlow();
  if (!reduced()) { raf = requestAnimationFrame(loop); stopFrames = watchFrames(); }

  build(false);
  onLeave(() => { gone = true; play(false); removeEventListener('keydown', key); ro.disconnect(); if (raf) cancelAnimationFrame(raf); if (stopFrames) stopFrames(); });
}
