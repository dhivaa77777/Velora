/* Velora - js/gallery/sketch.js (6.1): SKETCH SEARCH. You remember how a photo LOOKED but not who or when: paint a rough picture with a few
   blocks of colour (blue on top, green below, a red patch on the left) and Velora shows the photos whose colours sit in the same places.
   It compares the 8 x 8 colour layout of every photo (gallery/analyse.js), worked out on this PC from the small copies and kept in memory
   only. No picture model, no internet, nothing stored; only the cells you paint count (an empty cell means "anything here").
   Made to be used, not just shown:  three brush sizes, undo / redo (Ctrl+Z / Ctrl+Y), ready-made sketches, a soft preview of what is being
   searched, a match strength on every result, "Sketch from this" (turn any result into the new sketch and refine), "Make a board" from the
   results, and the sketch is kept while you move around the gallery. The board is also a keyboard board (arrows + Space).
   Behind the Settings switch "Sketch search". Contact Sheet photos are never searched. PC first; analyse.js is shared so a phone page can follow. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { featOn } from '../core/features.js';
import { count, img } from './fx.js';
import { toast } from '../core/ui.js';
import * as A from './analyse.js';
import { museOrder, isSheet, display } from './lib.js';

const COLOURS = [['sky', '#6fb4ee'], ['deep blue', '#1f4f9c'], ['grass', '#5cb85c'], ['forest', '#1f6b3a'], ['sun', '#ffd23f'], ['orange', '#f08a24'], ['red', '#d6322b'], ['pink', '#f08ab8'],
  ['purple', '#7a4bc0'], ['brown', '#8a5a36'], ['skin', '#e2b394'], ['white', '#f4f4f4'], ['grey', '#8a8a8a'], ['black', '#161616']];
const hex = c => [parseInt(c.slice(1, 3), 16), parseInt(c.slice(3, 5), 16), parseInt(c.slice(5, 7), 16)];
const toHex = (r, g, b) => '#' + [r, g, b].map(v => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, '0')).join('');
const rows = (from, to, colour) => { const a = new Array(64).fill(null); for (let i = from * 8; i < to * 8; i++) a[i] = colour; return a; };
const mix = (...layers) => { const a = new Array(64).fill(null); for (const l of layers) l.forEach((c, i) => { if (c) a[i] = c; }); return a; };
const PRESETS = [
  ['Sky and grass', mix(rows(0, 3, '#6fb4ee'), rows(5, 8, '#5cb85c'))],
  ['Sunset', mix(rows(0, 2, '#7a4bc0'), rows(2, 4, '#f08a24'), rows(4, 5, '#ffd23f'), rows(5, 8, '#161616'))],
  ['Beach', mix(rows(0, 3, '#6fb4ee'), rows(3, 5, '#1f4f9c'), rows(5, 8, '#e2b394'))],
  ['Night', mix(rows(0, 6, '#161616'), rows(6, 8, '#1f4f9c'))],
  ['Forest', mix(rows(0, 2, '#6fb4ee'), rows(2, 8, '#1f6b3a'))],
  ['Indoors', mix(rows(0, 6, '#8a5a36'), rows(6, 8, '#8a8a8a'))]
];
let kept = null, keptMin = 50, keptWho = '';   // 7.1.0: whose photos the sketch searches (''= everyone, the start);                                     // the sketch (and how close a match must be) stay while you move around the gallery (memory only)

export function page(root, _arg, ctx) {
  let cells = kept ? kept.slice() : new Array(64).fill(null), brush = COLOURS[0][1], size = 1, down = false, erase = false, cur = 0, timer = 0, stop = false, shown = 48, minPct = keptMin;
  const past = [], future = [], ac = new AbortController();

  /* ---------- the board ---------- */
  const board = h('div.sk-board', { role: 'application', tabindex: '0', 'aria-label': 'Sketch board. Arrow keys move, Space paints, Delete rubs out.', 'aria-describedby': 'sk-help' });
  const els = Array.from({ length: 64 }, () => { const c = h('i.sk-cell'); board.append(c); return c; });
  const prev = h('canvas.sk-prev', { width: 8, height: 8, 'aria-hidden': 'true' });
  const draw = () => {
    const c = prev.getContext('2d'); c.clearRect(0, 0, 8, 8);
    cells.forEach((v, i) => { els[i].style.background = v || ''; els[i].classList.toggle('on', !!v); els[i].classList.toggle('cur', i === cur && document.activeElement === board); if (v) { c.fillStyle = v; c.fillRect(i % 8, (i / 8) | 0, 1, 1); } });
    undoBtn.disabled = !past.length; redoBtn.disabled = !future.length;
    clearBtn.disabled = !cells.some(Boolean);
  };
  const snap = () => { past.push(cells.slice()); if (past.length > 60) past.shift(); future.length = 0; };
  const commit = () => { kept = cells.some(Boolean) ? cells.slice() : null; later(); };
  const paintAt = i => {
    const r = (i / 8) | 0, c = i % 8, half = (size - 1) >> 1, lo = -half, hi = size - 1 - half;
    for (let dy = lo; dy <= hi; dy++) for (let dx = lo; dx <= hi; dx++) { const y = r + dy, x = c + dx; if (x >= 0 && x < 8 && y >= 0 && y < 8) cells[y * 8 + x] = erase ? null : brush; }
  };
  const cellAt = e => { const b = board.getBoundingClientRect(), x = Math.floor((e.clientX - b.left) / b.width * 8), y = Math.floor((e.clientY - b.top) / b.height * 8); return x < 0 || y < 0 || x > 7 || y > 7 ? -1 : y * 8 + x; };
  board.addEventListener('pointerdown', e => {
    if (e.button > 2) return; e.preventDefault(); board.focus({ preventScroll: true });
    const i = cellAt(e); if (i < 0) return;
    snap(); down = true; erase = e.button === 2 || brush === ''; cur = i; paintAt(i); draw(); try { board.setPointerCapture(e.pointerId); } catch { }
  });
  board.addEventListener('pointermove', e => { if (!down) return; const i = cellAt(e); if (i >= 0 && i !== cur) { cur = i; paintAt(i); draw(); } });
  const up = () => { if (down) { down = false; commit(); } };
  board.addEventListener('pointerup', up); board.addEventListener('pointercancel', up); board.addEventListener('contextmenu', e => e.preventDefault());
  board.addEventListener('focus', () => draw()); board.addEventListener('blur', () => draw());
  board.addEventListener('keydown', e => {
    const k = e.key;
    if (k === 'ArrowLeft' && cur % 8) cur--; else if (k === 'ArrowRight' && cur % 8 < 7) cur++; else if (k === 'ArrowUp' && cur > 7) cur -= 8; else if (k === 'ArrowDown' && cur < 56) cur += 8;
    else if (k === ' ' || k === 'Enter') { snap(); erase = brush === ''; paintAt(cur); commit(); }
    else if (k === 'Delete' || k === 'Backspace') { snap(); erase = true; paintAt(cur); commit(); }
    else if (!/^Arrow/.test(k)) return;
    e.preventDefault(); draw();
  });
  const undo = () => { if (!past.length) return; future.push(cells.slice()); cells = past.pop(); commit(); draw(); };
  const redo = () => { if (!future.length) return; past.push(cells.slice()); cells = future.pop(); commit(); draw(); };
  const keys = e => { if (!(e.ctrlKey || e.metaKey) || /input|select|textarea/i.test((e.target && e.target.tagName) || '')) return; if (e.key === 'z' || e.key === 'Z') { e.preventDefault(); if (e.shiftKey) redo(); else undo(); } else if (e.key === 'y' || e.key === 'Y') { e.preventDefault(); redo(); } };
  addEventListener('keydown', keys);
  const load = list => { snap(); cells = list.slice(); commit(); draw(); };

  /* ---------- tools ---------- */
  const chips = h('div.sk-chips', { role: 'group', 'aria-label': 'Colours' }, COLOURS.map(([n, c]) => h('button.sk-chip', { type: 'button', style: { background: c }, title: n, 'aria-label': n, 'data-c': c, onclick: () => { brush = c; mark(); } })),
    h('button.sk-chip.rub', { type: 'button', title: 'Rub out', 'aria-label': 'Rub out', 'data-c': '', onclick: () => { brush = ''; mark(); } }, icon('close')));
  const mark = () => { for (const b of chips.children) b.setAttribute('aria-pressed', String(b.dataset.c === brush)); };
  mark();
  const sizes = h('div.sk-sizes', { role: 'group', 'aria-label': 'Brush size' }, [[1, 'Small'], [2, 'Medium'], [3, 'Large']].map(([n, t]) => h('button.btn.sm.ghost', { type: 'button', 'aria-pressed': String(n === size), onclick: e => { size = n; for (const b of sizes.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); } }, t)));
  const undoBtn = h('button.btn.sm.ghost', { type: 'button', title: 'Undo (Ctrl+Z)', onclick: undo }, icon('undo'), 'Undo'), redoBtn = h('button.btn.sm.ghost', { type: 'button', title: 'Redo (Ctrl+Y)', onclick: redo }, 'Redo');
  const clearBtn = h('button.btn.sm.ghost', { type: 'button', onclick: () => { snap(); cells = new Array(64).fill(null); commit(); draw(); } }, 'Clear');
  const presets = h('div.sk-presets', PRESETS.map(([n, l]) => h('button.btn.sm.ghost', { type: 'button', onclick: () => load(l) }, n)));
  const showSel = h('select', { 'aria-label': 'How many results', onchange: e => { shown = +e.target.value; search(); } }, [24, 48, 96].map(n => h('option', { value: String(n), selected: n === shown || null }, n + ' results')));
  // 7.1.0 (owner): like the Spectrum - search everyone's photos (the start), or only one person's / one folder's. The colours of every photo are learned once; the choice only narrows who is compared.
  const muses = museOrder().filter(m => !isSheet(m) && m.photos.length);
  if (keptWho && !muses.some(m => m.name === keptWho)) keptWho = '';
  const who = h('select.select', { 'aria-label': 'Whose photos', 'data-sk-who': '', title: 'Search everyone, or only one person (one folder)', onchange: e => { keptWho = e.target.value; search(); } },
    h('option', { value: '' }, 'Everyone'), muses.map(m => h('option', { value: m.name, selected: m.name === keptWho || null }, display(m.name))));
  const poolNow = () => { if (!keptWho) return A.pool(); const m = muses.find(x => x.name === keptWho); return m ? m.photos : A.pool(); };
  const strict = h('select', { 'aria-label': 'How close a photo must be', title: 'A photo is listed only when it matches the sketch at least this much', onchange: e => { minPct = +e.target.value; keptMin = minPct; search(); } },
    [[40, 'Wide - 40% or more'], [50, 'Normal - 50% or more'], [65, 'Strict - 65% or more']].map(([v, t]) => h('option', { value: String(v), selected: v === minPct || null }, t)));

  /* ---------- results ---------- */
  const bar = h('progress.sk-learn', { max: 1, value: 0 }), status = h('p.muted.small', 'Learning the colours of your photos…'), results = h('div.sk-results', { 'aria-live': 'polite' });
  const toBoard = h('button.btn.sm', { type: 'button', hidden: !featOn('boards'), onclick: async () => { const { addDialog } = await import('./boards.js'); if (ctx.list.length) await addDialog(ctx.list); } }, icon('basket'), 'Make a board from these');
  root.append(h('header.g-head', h('div', h('div.kicker', 'Photo tools'), h('h1', 'Sketch search'), h('p.muted', 'Paint rough blocks of colour where you remember them. Velora finds photos that look like it - only the cells you paint count.')), who),
    h('section.card.sk-card', h('div.sk-left', board, h('p.small.muted#sk-help', 'Click or drag to paint. Right-click rubs out. Keys: arrows, Space, Delete.')),
      h('div.sk-side', h('div.sk-previewrow', h('div.sk-preview', prev), h('div.sk-tools', h('b.small', 'Searching for'), h('span.small.muted', 'This soft picture is what Velora looks for.'), h('div.row', undoBtn, redoBtn, clearBtn))),
        chips, sizes, h('b.small', 'Start from'), presets)),
    h('div.row.sk-bar', status, h('span.grow'), strict, showSel, toBoard), bar, results);
  onLeave(() => { stop = true; clearTimeout(timer); ac.abort(); removeEventListener('keydown', keys); });

  function search() {
    clearTimeout(timer); if (stop) return;
    const mask = new Uint8Array(64), want = new Uint8Array(192); let n = 0;
    cells.forEach((c, i) => { if (!c) return; mask[i] = 1; n++; const [r, g, b] = hex(c); want[i * 3] = r; want[i * 3 + 1] = g; want[i * 3 + 2] = b; });
    results.replaceChildren(); ctx.list = []; toBoard.disabled = true;
    if (!n) { results.append(h('div.sk-empty', h('b', 'Paint a block to start'), h('span.muted', 'Or pick a ready-made sketch on the right, then change it.'))); return; }
    /* 6.6: only REAL matches are listed. Before, the best N photos were shown whatever their score, so a sketch that fitted nothing still
       filled the page with photos that were 20-35 % alike (every photo shares some colour with every sketch). Now a photo must reach the
       chosen strength (Wide 40 / Normal 50 / Strict 65); when none does, the page says so and offers the next step. */
    const scored = [];
    for (const p of poolNow()) { const m = A.known(p); if (m) scored.push([A.sketchFit(m.grid, want, mask), p]); }
    scored.sort((a, b) => b[0] - a[0]);
    const learned = scored.length, real = scored.filter(x => x[0] >= minPct), top = real.slice(0, shown); ctx.list = top.map(x => x[1]); toBoard.disabled = !top.length;
    if (!learned) { results.append(h('p.muted', 'Still learning - the first matches appear in a moment.')); return; }
    if (!top.length) {
      const best = scored[0][0];
      results.append(h('div.sk-empty', h('b', 'No photo matches this sketch at ' + minPct + '% or more'),
        h('span.muted', 'The closest photo is ' + best + '% alike. Paint fewer or simpler blocks, or let weaker matches in.'),
        minPct > 40 ? h('button.btn.sm', { type: 'button', onclick: () => { minPct = 40; strict.value = '40'; search(); } }, 'Allow weaker matches (40%+)') : null));
      return;
    }
    const grid = h('div.sk-grid');
    top.forEach(([pct, p], i) => {
      const im = img('t', p, '', i < 12);
      grid.append(h('div.sk-hit.tool-in', { style: { '--i': Math.min(i, 18) } },
        h('button.sk-open', { type: 'button', 'aria-label': 'Open match ' + (i + 1) + ', ' + pct + ' percent', onclick: e => ctx.open(ctx.list, i, e.currentTarget) }, im),
        h('span.sk-pct', { title: 'How closely the colours sit where you painted' }, pct + '%'),
        h('button.sk-like', { type: 'button', title: 'Sketch from this photo: use its colours as the new sketch', 'aria-label': 'Sketch from this photo', onclick: () => { const m = A.known(p); if (!m) return; load(Array.from({ length: 64 }, (_, k) => toHex(m.grid[k * 3], m.grid[k * 3 + 1], m.grid[k * 3 + 2]))); toast('The sketch now follows that photo. Rub out what does not matter and search again.'); } }, icon('sparkle'))));
    });
    results.append(h('p.small.muted', 'Best matches first - ' + count(real.length) + (real.length === 1 ? ' photo matches' : ' photos match') + (real.length > top.length ? ' (showing ' + count(top.length) + ')' : '') + ' at ' + minPct + '% or more, out of ' + count(learned) + ' learned so far' + (keptWho ? ' in ' + display(keptWho) : '') + '.'), grid);
  }
  function later() { clearTimeout(timer); timer = setTimeout(search, 160); }

  const all = A.work();
  let lastShow = 0;
  const step = (d, t) => { if (stop) return; bar.max = Math.max(1, t); bar.value = d; bar.hidden = d >= t; status.textContent = d >= t ? 'All ' + count(t) + ' photos learned on this ' + A.device() + '.' + (A.capped() ? ' (A phone learns the first ' + count(A.PHONE_MAX) + '; the laptop learns every photo.)' : '') : 'Learning the colours of your photos: ' + count(d) + ' of ' + count(t) + '…'; if (d >= t || Date.now() - lastShow > 1500) { lastShow = Date.now(); later(); } };
  A.scan(all, step, ac.signal).then(() => { if (!stop) { step(all.length, all.length); search(); } });
  draw(); search();
}
