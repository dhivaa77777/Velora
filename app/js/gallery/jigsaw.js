/* Velora - js/gallery/jigsaw.js (7.6.3): PHOTO JIGSAW & MEMORY FLIP, two small puzzle games played with your own photos.
   Jigsaw: one photo cut into a grid; click one piece then another to swap them, until every piece is back in its own place.
   Memory Flip: pairs of face-down cards - flip two, a match stays face-up, a miss turns back over - until every pair is found.
   Nothing is sent anywhere, nothing is saved: the board is forgotten the moment you leave. The shuffling/matching itself
   (isSolved, swapped, shuffleBoard, dealPairs, isMatch) is plain maths, exported so tests can use it - same pattern as shoot.js. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { display, tierFor } from './lib.js';
import { pool, fitStage, shuffled } from './live.js';
import { want } from '../core/images.js';
import { reduced, img } from './fx.js';

/* ------------------------------------------------------------------ pure logic (both games) */

/** Every piece back where it started? order[boardPos] = which piece's picture is showing there. */
export function isSolved(order) { return order.every((v, i) => v === i); }

/** A new order with the pieces at i and j swapped (the original is never changed). */
export function swapped(order, i, j) { const a = order.slice(); [a[i], a[j]] = [a[j], a[i]]; return a; }

/** A shuffle of 0..n-1 for a jigsaw of n pieces - tries again (same rnd, so still deterministic in a test) rather than
 *  ever handing back a board that is already solved; n < 2 has nothing to shuffle, so it is left as is. */
export function shuffleBoard(n, rnd = Math.random) {
  const start = Array.from({ length: n }, (_, i) => i);
  if (n < 2) return start;
  let order, tries = 0;
  do { order = shuffled(start, rnd); tries++; } while (isSolved(order) && tries < 20);
  return order;
}

/** Up to pairCount pairs of face-down cards, two for each of pairCount different photos, all shuffled together.
 *  Never asks for more pairs than there are photos to make them from. */
export function dealPairs(photos, pairCount, rnd = Math.random) {
  const n = Math.max(0, Math.min(pairCount, photos.length));
  const chosen = shuffled(photos, rnd).slice(0, n);
  const cards = chosen.flatMap((p, i) => [{ id: i + 'a', photo: p, pair: i }, { id: i + 'b', photo: p, pair: i }]);
  return shuffled(cards, rnd);
}

/** Two different cards of the same pair - never a card matched against itself. */
export const isMatch = (a, b) => !!a && !!b && a !== b && a.pair === b.pair;

/* ------------------------------------------------------------------ small shared bits */
const KEY = 'velora.jigsaw.';
const store = { get: (k, d) => { try { const v = localStorage.getItem(KEY + k); return v == null ? d : v; } catch { return d; } }, set: (k, v) => { try { localStorage.setItem(KEY + k, String(v)); } catch { /* not saved */ } } };
const chips = (label, opts, cur, set) => h('div.sh-row', h('span.sh-lab', label), h('div.sh-chips', { role: 'group', 'aria-label': label }, opts.map(([v, text]) => h('button.mo-chip', { type: 'button', 'aria-pressed': String(v === cur), onclick: e => { set(v); for (const b of e.currentTarget.parentNode.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); } }, text))));

/* ------------------------------------------------------------------ the page */
export function page(root, _arg, ctx) {
  const all = pool();
  if (all.length < 4) { root.append(h('div.card.empty', h('h2', 'Not enough photos yet'), h('p', 'Jigsaw and Memory Flip need at least a handful of photos in the open folder.'))); ctx.list = []; return; }
  ctx.list = [];
  let game = store.get('game', 'jigsaw') === 'memory' ? 'memory' : 'jigsaw';

  const stage = h('div.jg-stage');
  const tabs = h('div.seg.jg-tabs', { role: 'group', 'aria-label': 'Which game' },
    h('button', { type: 'button', 'data-game': 'jigsaw', 'aria-pressed': String(game === 'jigsaw'), onclick: () => switchTo('jigsaw') }, icon('grid'), 'Jigsaw'),
    h('button', { type: 'button', 'data-game': 'memory', 'aria-pressed': String(game === 'memory'), onclick: () => switchTo('memory') }, icon('layers'), 'Memory Flip'));
  const page2 = h('div.jg-page', tabs, stage);
  root.append(page2);
  const measure = fitStage(stage, { min: 320, gap: 10 });
  let teardown = () => {};
  function switchTo(id) {
    if (id === game && stage.childElementCount) return;
    game = id; store.set('game', id);
    for (const b of tabs.children) b.setAttribute('aria-pressed', String(b.dataset.game === id));
    teardown(); teardown = game === 'jigsaw' ? jigsaw(stage, measure) : memory(stage, measure);
  }
  teardown = game === 'jigsaw' ? jigsaw(stage, measure) : memory(stage, measure);
  const onResize = () => measure();
  addEventListener('resize', onResize);
  onLeave(() => { teardown(); removeEventListener('resize', onResize); });
}

/* ------------------------------------------------------------------ Jigsaw */
const JG_SIZES = [[3, '3 × 3'], [4, '4 × 4'], [5, '5 × 5']];

function jigsaw(stage, measure) {
  let size = [3, 4, 5].includes(+store.get('jgSize', 4)) ? +store.get('jgSize', 4) : 4;
  let photo = null, order = [], selected = null, moves = 0, url = '', solved = false, timer = 0;

  function start() {
    photo = shuffled(pool())[0];
    order = shuffleBoard(size * size);
    selected = null; moves = 0; solved = false; url = '';
    want(tierFor(Math.min(680, innerWidth)), photo, { lane: 'now' }).then(u => { url = u; render(); }).catch(() => { /* a lock: the page closes */ });
    render();
  }

  function pick(pos) {
    if (solved) return;
    if (selected === null) { selected = pos; render(); return; }
    if (selected === pos) { selected = null; render(); return; }
    order = swapped(order, selected, pos); moves++;
    selected = null;
    if (isSolved(order)) solved = true;
    render();
  }

  function tile(pos) {
    const n = size, row = Math.floor(pos / n), col = pos % n, piece = order[pos];
    const pr = Math.floor(piece / n), pc = piece % n;
    const style = url ? { backgroundImage: 'url(' + url + ')', backgroundSize: (n * 100) + '% ' + (n * 100) + '%', backgroundPosition: (pc * 100 / (n - 1 || 1)) + '% ' + (pr * 100 / (n - 1 || 1)) + '%' } : {};
    return h('button.jg-piece' + (selected === pos ? '.sel' : '') + (solved ? '.done' : ''), { type: 'button', style, 'aria-label': 'Piece, row ' + (row + 1) + ', column ' + (col + 1), onclick: () => pick(pos) });
  }

  function render() {
    const n = size, ratio = photo && photo.w && photo.h ? photo.w / photo.h : 1;
    stage.replaceChildren(
      solved ? winScreen() : null,
      h('div.jg-hud', h('div.sh-pill', icon('grid'), h('b.sh-n', String(moves)), h('span', 'moves')), h('span.sh-sp'),
        h('button.sh-ib', { type: 'button', 'aria-label': 'New photo', title: 'New photo', onclick: start }, icon('dice'))),
      h('div.jg-board', { style: { aspectRatio: String(ratio), gridTemplateColumns: 'repeat(' + n + ', 1fr)' } }, Array.from({ length: n * n }, (_, i) => tile(i))));
  }

  function winScreen() {
    return h('div.sh-screen', h('div.sh-glass.small', h('h2', 'Pieced together!'), h('p.muted', moves + (moves === 1 ? ' move' : ' moves') + ' - ' + display(photo.muse)),
      h('div.sh-go', h('button.btn.primary', { type: 'button', onclick: start }, icon('dice'), 'Another photo'))));
  }

  const setupScreen = () => h('div.sh-screen', h('div.sh-glass',
    h('div.kicker', 'Photo Jigsaw'), h('h2', 'Piece it back together'),
    h('p.muted', 'One of your photos, cut up and shuffled. Click one piece then another to swap them, until every piece is home.'),
    chips('Grid', JG_SIZES, size, v => { size = v; store.set('jgSize', v); }),
    h('div.sh-go', h('button.btn.primary.big', { type: 'button', onclick: () => { stage.replaceChildren(); start(); } }, icon('playFill'), 'Start'))));
  stage.replaceChildren(setupScreen());
  measure();
  timer = setTimeout(measure, 300);
  return () => { clearTimeout(timer); stage.replaceChildren(); };
}

/* ------------------------------------------------------------------ Memory Flip */
const MF_LEVELS = [[6, 'Easy (6 pairs)'], [8, 'Medium (8 pairs)'], [12, 'Hard (12 pairs)']];

function memory(stage, measure) {
  let pairCount = [6, 8, 12].includes(+store.get('mfPairs', 8)) ? +store.get('mfPairs', 8) : 8;
  let cards = [], flipped = [], matched = new Set(), moves = 0, busy = false, timer = 0;

  function start() {
    const n = Math.min(pairCount, Math.floor(pool().length));
    cards = dealPairs(pool(), n, Math.random);
    flipped = []; matched = new Set(); moves = 0; busy = false;
    render();
  }

  function flip(i) {
    if (busy || matched.has(i) || flipped.includes(i)) return;
    flipped.push(i); render();
    if (flipped.length < 2) return;
    moves++; busy = true;
    const [a, b] = flipped;
    if (isMatch(cards[a], cards[b])) { matched.add(a); matched.add(b); flipped = []; busy = false; render(); }
    else timer = setTimeout(() => { flipped = []; busy = false; render(); }, reduced() ? 1 : 700);
  }

  function card(i) {
    const up = matched.has(i) || flipped.includes(i);
    const c = cards[i];
    const face = up ? h('span.jg-face', img('t', c.photo, 'jg-thumb', true)) : h('span.jg-back', icon('sparkle'));
    return h('button.jg-card' + (up ? '.up' : '') + (matched.has(i) ? '.matched' : ''), { type: 'button', 'aria-label': up ? 'A photo from ' + display(c.photo.muse) : 'Face-down card', onclick: () => flip(i) }, face);
  }

  function render() {
    const n = cards.length, cols = n <= 12 ? 4 : n <= 16 ? 4 : 6, solved = matched.size === n && n > 0;
    stage.replaceChildren(
      solved ? winScreen() : null,
      h('div.jg-hud', h('div.sh-pill', icon('layers'), h('b.sh-n', String(moves)), h('span', 'moves')), h('span.sh-sp'),
        h('button.sh-ib', { type: 'button', 'aria-label': 'New game', title: 'New game', onclick: start }, icon('dice'))),
      h('div.jg-board.jg-cards', { style: { gridTemplateColumns: 'repeat(' + cols + ', 1fr)' } }, cards.map((_, i) => card(i))));
  }

  function winScreen() {
    return h('div.sh-screen', h('div.sh-glass.small', h('h2', 'Every pair found!'), h('p.muted', moves + (moves === 1 ? ' move' : ' moves')),
      h('div.sh-go', h('button.btn.primary', { type: 'button', onclick: start }, icon('dice'), 'Play again'))));
  }

  const setupScreen = () => h('div.sh-screen', h('div.sh-glass',
    h('div.kicker', 'Memory Flip'), h('h2', 'Find every pair'),
    h('p.muted', 'Flip two cards at a time. A match stays face up; a miss turns back over.'),
    chips('How many pairs', MF_LEVELS, pairCount, v => { pairCount = v; store.set('mfPairs', v); }),
    h('div.sh-go', h('button.btn.primary.big', { type: 'button', onclick: () => { stage.replaceChildren(); start(); } }, icon('playFill'), 'Start'))));
  stage.replaceChildren(setupScreen());
  measure();
  timer = setTimeout(measure, 300);
  return () => { clearTimeout(timer); stage.replaceChildren(); };
}
