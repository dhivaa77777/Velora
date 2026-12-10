/* Velora - js/gallery/sorter.js: ONE-THUMB SORTER (6.2, phone). Photos that carry no pick / reject mark yet come up one at a time, big, and you sort them with one thumb:
   swipe UP = Pick, DOWN = Reject, LEFT = skip for now, RIGHT = choose a colour label (five big dots under your thumb). Undo takes back the last ones.
   It only sets the marks that already exist (gallery/marks.js: pick / reject flag, colour label) - they are saved in the folder's .velora by the laptop, never next to
   an original, and a Contact Sheet photo never takes a mark. With the "Stars, colours and picks" switch off the page says so instead. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { toast } from '../core/ui.js';
import { featOn } from '../core/features.js';
import { prefetch } from '../core/images.js';
import { img, reduced } from './fx.js';
import { tierFor, display } from './lib.js';
import { pool, monthOf } from './live.js';
import * as K from './marks.js';

/** The photos still to sort, newest first: no pick / reject flag yet, and allowed to take a mark. Pure given the marks, so tests can use it. */
export function toSort(photos, flagOf = K.flag, ok = K.markable) {
  return photos.filter(p => ok(p) && !flagOf(p)).sort((a, b) => (b.t || 0) - (a.t || 0) || (a.key < b.key ? -1 : 1));
}

/** What a swipe of (dx, dy) means: 'pick' | 'reject' | 'skip' | 'label' | '' (not far enough yet). min = how far it has to go. */
export function verdict(dx, dy, min = 90) {
  const ax = Math.abs(dx), ay = Math.abs(dy);
  if (Math.max(ax, ay) < min) return '';
  if (ay >= ax) return dy < 0 ? 'pick' : 'reject';
  return dx < 0 ? 'skip' : 'label';
}

export function page(root, _arg, ctx) {
  ctx.list = [];
  if (!featOn('marks')) { root.append(h('div.card.empty', h('h2', 'Marks are switched off'), h('p', 'The Sorter sets pick, reject and colour marks. Switch on "Stars, colours and picks" in Settings → Gallery.'), h('a.btn', { href: '#/settings/gallery' }, 'Open Settings'))); return; }
  let queue = toSort(pool()), i = 0, done = { pick: 0, reject: 0, label: 0, skip: 0 }; const undo = [];
  if (!queue.length) { root.append(h('div.card.empty', h('h2', 'Everything is sorted'), h('p', 'Every photo here already has a pick or reject mark. New photos will appear here when they arrive.'))); return; }
  const stage = h('div.so-stage'), stack = h('div.so-stack'), count = h('b.so-count'), hint = h('div.so-hint');
  const stamps = { pick: h('span.so-stamp.pick', icon('check'), 'Pick'), reject: h('span.so-stamp.reject', icon('close'), 'Reject'), skip: h('span.so-stamp.skip', 'Later'), label: h('span.so-stamp.label', icon('tag'), 'Colour') };
  const undoBtn = h('button.so-btn', { type: 'button', disabled: '', onclick: undoLast }, icon('undo'), 'Undo');
  const sheet = h('div.so-sheet', { hidden: '' });
  let card = null, drag = null, busy = false;

  const fitH = () => { const top = stage.getBoundingClientRect().top, tb = document.querySelector('.tabbar'), tr = tb && tb.getBoundingClientRect(), bottom = tr && tr.height > 0 && tr.top > 0 ? tr.top : innerHeight; stage.style.height = Math.max(340, Math.floor(bottom - top - 8)) + 'px'; };

  function show() {
    stack.replaceChildren();
    const left = queue.length - i;
    count.textContent = left > 0 ? left.toLocaleString() + ' to sort' : 'All sorted';
    if (i >= queue.length) { end(); return; }
    for (const k of [2, 1, 0]) {                                   // two cards peek out from under the first
      const p = queue[i + k]; if (!p) continue;
      const w = stack.clientWidth || 340, c = h('div.so-card' + (k ? '.back' : ''), { style: { '--k': k, '--c': p.c || '#444' } }, img(tierFor(w), p, 'so-photo', k === 0),
        k === 0 ? h('div.so-cap', h('b', display(p.muse)), monthOf(p) ? h('small', monthOf(p)) : null) : null);
      stack.prepend(c); if (k === 0) card = c;
    }
    for (const s of Object.values(stamps)) { s.style.opacity = 0; card.append(s); }
    prefetch(queue.slice(i + 1, i + 5), 'g');
    ctx.list = [queue[i]];
  }
  function end() {
    card = null;
    stack.append(h('div.so-end', h('h2', 'That is all of them'), h('p', done.pick + ' picked - ' + done.reject + ' rejected - ' + done.label + ' coloured - ' + done.skip + ' left for later.'),
      done.skip ? h('button.btn', { type: 'button', onclick: () => { queue = queue.filter(p => skipped.has(p.key)); i = 0; skipped.clear(); done.skip = 0; undo.length = 0; undoBtn.setAttribute('disabled', ''); show(); } }, 'Go through the skipped ones') : null,
      h('a.btn.primary', { href: '#/gallery/favs' }, 'See the picks'))); hint.textContent = '';
  }
  const skipped = new Set();

  async function apply(kind, value) {
    const p = queue[i]; if (!p || busy) return; busy = true;
    const was = { flag: K.flag(p), label: K.label(p) };
    try {
      if (kind === 'pick' || kind === 'reject') await K.setMark(p, 'f', kind, true);
      else if (kind === 'label') await K.setMark(p, 'l', value, true);
      else if (kind === 'skip') skipped.add(p.key);
      done[kind]++; undo.push({ p, kind, was, at: i });
      if (navigator.vibrate && featOn('vibrate')) navigator.vibrate(kind === 'reject' ? [8, 30, 8] : 10);
    } catch (e) { toast(e.message, true); busy = false; return; }
    i++; busy = false; undoBtn.disabled = false; undoBtn.removeAttribute('disabled'); show();
  }
  async function undoLast() {
    const u = undo.pop(); if (!u || busy) return; busy = true;
    try {
      if (u.kind === 'pick' || u.kind === 'reject') await K.setMark(u.p, 'f', u.kind, false);
      else if (u.kind === 'label') { await K.setMark(u.p, 'l', K.label(u.p), false); if (u.was.label) await K.setMark(u.p, 'l', u.was.label, true); }
      else skipped.delete(u.p.key);
      done[u.kind] = Math.max(0, done[u.kind] - 1); i = u.at;
    } catch (e) { toast(e.message, true); }
    busy = false; if (!undo.length) undoBtn.setAttribute('disabled', ''); show();
  }

  function fly(kind, dx, dy) {
    if (!card || reduced() || !card.animate) return apply(kind);
    const to = kind === 'pick' ? [0, -innerHeight] : kind === 'reject' ? [0, innerHeight] : [-innerWidth, 0];
    const el = card; el.style.pointerEvents = 'none';
    el.animate([{ transform: 'translate(' + dx + 'px,' + dy + 'px) rotate(' + dx * .04 + 'deg)', opacity: 1 }, { transform: 'translate(' + to[0] + 'px,' + to[1] + 'px) rotate(' + (to[0] / 20) + 'deg)', opacity: 0 }], { duration: 230, easing: 'ease-in', fill: 'forwards' }).onfinish = () => apply(kind);
  }
  function chooseLabel() {
    sheet.replaceChildren(h('p', 'Colour for this photo'), h('div.so-dots', K.LABELS.map(([n, hex]) => h('button.so-dot', { type: 'button', style: { '--d': hex }, 'aria-label': n, onclick: () => { sheet.hidden = true; apply('label', n); } }))),
      h('div.so-sheet-row', K.label(queue[i]) ? h('button.btn.sm', { type: 'button', onclick: async () => { sheet.hidden = true; try { await K.setMark(queue[i], 'l', K.label(queue[i]), false); } catch (e) { toast(e.message, true); } } }, 'No colour') : null, h('button.btn.sm.ghost', { type: 'button', onclick: () => { sheet.hidden = true; } }, 'Cancel')));
    sheet.hidden = false;
  }

  stack.addEventListener('pointerdown', e => {
    if (!card || busy || e.button > 0 || !sheet.hidden) return;
    drag = { x: e.clientX, y: e.clientY, dx: 0, dy: 0, id: e.pointerId }; stack.setPointerCapture(e.pointerId); card.style.transition = 'none';
  });
  stack.addEventListener('pointermove', e => {
    if (!drag || e.pointerId !== drag.id || !card) return;
    drag.dx = e.clientX - drag.x; drag.dy = e.clientY - drag.y;
    card.style.transform = 'translate(' + drag.dx + 'px,' + drag.dy + 'px) rotate(' + drag.dx * .04 + 'deg)';
    const v = verdict(drag.dx, drag.dy, 60), s = Math.min(1, Math.max(Math.abs(drag.dx), Math.abs(drag.dy)) / 90);
    for (const [k, el] of Object.entries(stamps)) el.style.opacity = k === v || (!v && k === verdict(drag.dx, drag.dy, 8)) ? s : 0;
  });
  const release = e => {
    if (!drag || e.pointerId !== drag.id) return;
    const d = drag; drag = null; const v = verdict(d.dx, d.dy, 90);
    if (!card) return;
    if (v === 'pick' || v === 'reject' || v === 'skip') fly(v, d.dx, d.dy);
    else {
      card.style.transition = 'transform .22s cubic-bezier(.2,.9,.3,1.2)'; card.style.transform = '';
      for (const s of Object.values(stamps)) s.style.opacity = 0;
      if (v === 'label') chooseLabel();
      else if (Math.hypot(d.dx, d.dy) < 8) ctx.open([queue[i]], 0, card);          // a plain tap looks at the photo
    }
  };
  stack.addEventListener('pointerup', release); stack.addEventListener('pointercancel', release);
  const onKey = e => { if (e.ctrlKey || e.metaKey || e.altKey || !card || document.querySelector('.viewer')) return; const m = { ArrowUp: 'pick', ArrowDown: 'reject', ArrowLeft: 'skip' }[e.key]; if (m) { e.preventDefault(); e.stopImmediatePropagation(); fly(m, 0, 0); } else if (e.key === 'ArrowRight') { e.preventDefault(); e.stopImmediatePropagation(); chooseLabel(); } else if (e.key === 'z' && undo.length) undoLast(); };
  addEventListener('keydown', onKey, true);

  const btn = (k, label, ic, cls) => h('button.so-btn' + (cls ? '.' + cls : ''), { type: 'button', onclick: () => k === 'label' ? chooseLabel() : fly(k, 0, 0) }, icon(ic), label);
  stage.append(h('div.so-top', h('div.kicker', 'Sorter'), count, undoBtn), stack, sheet,
    h('div.so-bar', btn('reject', 'Reject', 'close', 'bad'), btn('skip', 'Later', 'next'), btn('label', 'Colour', 'tag'), btn('pick', 'Pick', 'check', 'good')), hint);
  hint.textContent = 'Swipe up = pick - down = reject - left = later - right = colour';
  root.append(h('div.so-page', stage));
  show(); fitH(); setTimeout(fitH, 300); addEventListener('resize', fitH);
  const offMarks = K.onMarks(() => { /* the card shows no mark itself */ });
  onLeave(() => { removeEventListener('keydown', onKey, true); removeEventListener('resize', fitH); offMarks(); queue = []; });
}
