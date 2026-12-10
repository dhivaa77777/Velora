/* Velora - js/gallery/dates.js (6.1): DATE DETECTIVE. Photos that were copied, downloaded or restored all carry the day they ARRIVED, so the
   date pages (Events, Timeline, On this day, the Memory book) cannot tell when they were really taken. The laptop reads the FILE NAMES
   (core/DateHints.cs) and suggests a better date for each photo that has no date inside the picture:
     "From the file name"        IMG_20240301_101500, 2024-03-01 ..., PXL_20230709 ... -> that day
     "From neighbouring photos"  IMG_4521 sits between IMG_4520 and IMG_4522, which have a known day -> a day between them
   You see every guess next to the date the photo has now, tick the ones you trust and press Apply. The dates are kept as marks in the
   folder's .velora (the photo file is never touched) and can be undone at once or one by one in the viewer. Names never reach this page:
   only the key, the guessed date and the kind of clue. Behind the Settings switch "Date detective" (off at first).
   Contact Sheet photos are left out. A date that is only the file's date is exactly what this function exists to fix. */
import { h, icon } from '../core/dom.js';
import { get } from '../core/api.js';
import { onLeave } from '../core/router.js';
import { S, isSheet } from './lib.js';
import { count, img, reduced } from './fx.js';
import { toast } from '../core/ui.js';
import * as K from './marks.js';

const SHOW = 120;
const day = ms => new Date(ms).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
const mon = ms => new Date(ms).toLocaleDateString(undefined, { month: 'short', year: '2-digit' });
/** "2 years earlier", "5 days later" - how far the guess is from the date the photo carries now. */
export function offBy(from, to) {
  const d = Math.round((to - from) / 86400000), a = Math.abs(d);
  if (a < 1) return 'the same day';
  const n = a >= 730 ? Math.round(a / 365) + ' years' : a >= 60 ? Math.round(a / 30) + ' months' : a + (a === 1 ? ' day' : ' days');
  return n + (d < 0 ? ' earlier' : ' later');
}
/** Photos per month of the guessed dates, oldest first (for the little chart). */
export function byMonth(list) {
  const m = new Map();
  for (const x of list) { const d = new Date(x.ms), k = d.getFullYear() * 12 + d.getMonth(); m.set(k, (m.get(k) || 0) + 1); }
  return [...m].sort((a, b) => a[0] - b[0]).map(([k, n]) => [new Date(Math.floor(k / 12), k % 12, 1).getTime(), n]);
}

export function page(root, _arg, ctx) {
  let stop = false; onLeave(() => { stop = true; });
  const status = h('p.muted', 'Reading the clues in the file names…'), body = h('div.dd-body');
  root.append(h('header.g-head', h('div', h('div.kicker', 'Photo tools'), h('h1', 'Date detective'), h('p.muted', 'Suggests the real day of photos that only carry the day they were copied. Nothing changes until you press Apply, and every change can be undone.'))), status, body);
  (async () => {
    let r;
    try { r = await get('/api/datehints'); } catch (e) { status.textContent = e.status === 404 ? 'This version of the laptop app cannot suggest dates.' : 'The clues could not be read just now.'; return; }
    if (stop) return;
    // photos you already gave a date yourself are left alone
    const hints = (r.hints || []).map(([k, ms, src]) => ({ p: S.byKey.get(k), ms, src })).filter(x => x.p && !isSheet(x.p) && K.markable(x.p) && K.dateOf(x.p) === x.p.t);
    status.textContent = count(r.untrusted || 0) + ' of ' + count(r.total || 0) + ' photos carry only the date of the file, not a date taken inside the picture.';
    if (!hints.length) {
      body.append(h('section.card.empty.tool-in', h('h2', 'No clear clue found'), h('p', (r.untrusted ? 'Their file names hold no date and their neighbours do not help.' : 'Every photo already has the date it was taken.') + ' You can still give photos a date one by one in the viewer.')));
      return;
    }
    const chosen = new Set(hints.filter(x => x.src === 'name').map(x => x.p.key)), cells = new Map(), done = new Set();
    let last = [], shownKind = 'all', busy = false;
    const apply = h('button.btn.sm.primary', { type: 'button', onclick: () => doApply() }), undo = h('button.btn.sm.ghost', { type: 'button', hidden: true, onclick: () => doUndo() }, icon('undo'), 'Undo');
    const date = h('input', { type: 'date', 'aria-label': 'One date for the selected photos' });
    const manual = h('button.btn.sm.ghost', { type: 'button', onclick: () => doManual() }, 'Give selected this date');
    const sync = () => {
      apply.textContent = 'Apply ' + count(chosen.size) + ' selected'; apply.disabled = !chosen.size || busy; manual.disabled = !chosen.size || !date.value || busy;
      for (const [k, c] of cells) { c.classList.toggle('on', chosen.has(k)); c.classList.toggle('done', done.has(k)); const cb = c.querySelector('input'); if (cb) cb.checked = chosen.has(k); }
    };
    /** Saves in one call per day (not per photo) and remembers what each photo had before, so Undo puts exactly that back. */
    async function put(items, secsOf) {
      const prior = new Map(items.map(p => [p, K.dateOf(p) !== p.t ? Math.round(K.dateOf(p) / 1000) : 0])), groups = new Map();
      for (const p of items) { const s = String(secsOf(p)); (groups.get(s) || groups.set(s, []).get(s)).push(p); }
      const ok = []; busy = true; sync();
      try { for (const [s, ps] of groups) { await K.setMark(ps, 'd', s, true); ok.push(...ps); } }
      catch (e) { toast(e && e.message ? e.message : 'The dates could not be saved.', true); }
      busy = false;
      return { ok, prior };
    }
    async function doApply() {
      const todo = hints.filter(x => chosen.has(x.p.key)); if (!todo.length) return;
      const ms = new Map(todo.map(x => [x.p, x.ms])), res = await put(todo.map(x => x.p), p => Math.floor(ms.get(p) / 1000));
      finish(res, 'Gave ' + count(res.ok.length) + ' photos a date.');
    }
    async function doManual() {
      const ms = Date.parse(date.value + 'T12:00:00'); if (!ms) return;
      const list = hints.filter(x => chosen.has(x.p.key)).map(x => x.p), res = await put(list, () => Math.floor(ms / 1000));
      finish(res, 'Gave ' + count(res.ok.length) + ' photos the date ' + day(ms) + '.');
    }
    function finish(res, msg) {
      last = res.ok.map(p => [p, res.prior.get(p)]); undo.hidden = !last.length;
      for (const p of res.ok) { chosen.delete(p.key); done.add(p.key); }
      if (res.ok.length) toast(msg + ' Undo is next to the button.');
      sync();
    }
    async function doUndo() {
      if (!last.length || busy) return; busy = true; sync();
      try {
        const back = new Map(); for (const [p, s] of last) (back.get(s) || back.set(s, []).get(s)).push(p);
        for (const [s, ps] of back) { if (s) await K.setMark(ps, 'd', String(s), true); else await K.setMark(ps, 'd', '', false); }
        toast('Put ' + count(last.length) + ' dates back.'); for (const [p] of last) done.delete(p.key); last = []; undo.hidden = true;
      } catch (e) { toast(e && e.message ? e.message : 'Could not undo.', true); }
      busy = false; sync();
    }
    date.addEventListener('input', sync);

    /* the little chart: where the guessed days fall (a quick sense check before you apply) */
    const months = byMonth(hints), peak = Math.max(...months.map(m => m[1])), shownM = months.slice(-36);
    const chart = h('section.card.dd-chart.tool-in', h('div.row', h('b', count(hints.length) + ' suggestions'), h('span.small.muted', 'where the suggested days fall' + (months.length > 36 ? ' (last 36 months)' : ''))),
      h('div.dd-bars', { role: 'img', 'aria-label': 'Suggested dates by month' }, shownM.map(([ms, n], i) => h('i', { title: mon(ms) + ': ' + n, style: { '--h': Math.max(6, Math.round(n / peak * 100)) + '%', '--i': i } }))),
      h('div.row.small.muted', h('span', mon(shownM[0][0])), h('span.grow'), h('span', mon(shownM[shownM.length - 1][0]))));

    const grids = h('div.dd-sections');
    const kinds = [['all', 'All'], ['name', 'From file names'], ['near', 'From neighbours']].filter(([k]) => k === 'all' || hints.some(x => x.src === k));
    const chips = h('div.dd-chips', kinds.map(([k, t]) => h('button.btn.sm.ghost', { type: 'button', 'aria-pressed': String(k === shownKind), onclick: e => { shownKind = k; for (const b of chips.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); list(); } }, t + (k === 'all' ? '' : ' (' + count(hints.filter(x => x.src === k).length) + ')'))));
    const pickAll = h('button.btn.sm.ghost', { type: 'button', onclick: () => { const v = hints.filter(x => (shownKind === 'all' || x.src === shownKind) && !done.has(x.p.key)).slice(0, SHOW), on = !v.every(x => chosen.has(x.p.key)); for (const x of v) { if (on) chosen.add(x.p.key); else chosen.delete(x.p.key); } sync(); } }, 'Tick / untick shown');
    function list() {
      grids.replaceChildren(); cells.clear();
      const v = hints.filter(x => shownKind === 'all' || x.src === shownKind), shown = v.slice(0, SHOW), grid = h('div.dd-grid');
      ctx.list = shown.map(x => x.p);
      shown.forEach((x, i) => {
        const cb = h('input', { type: 'checkbox', checked: chosen.has(x.p.key) || null, 'aria-label': 'Use this date' });
        const cell = h('div.dd-cell.tool-in', { style: { '--i': Math.min(i, 16) } },
          h('button.dd-pic', { type: 'button', title: 'Open', onclick: e => ctx.open(shown.map(y => y.p), i, e.currentTarget) }, img('t', x.p, '', i < 12), h('span.dd-kind.' + x.src, x.src === 'name' ? 'File name' : 'Estimated'), h('span.dd-ok', icon('check'))),
          h('label.dd-pick', cb, h('span', h('small.muted', 'now ' + day(K.dateOf(x.p))), h('b', day(x.ms)), h('small.muted', offBy(K.dateOf(x.p), x.ms)))));
        cb.addEventListener('change', () => { if (cb.checked) chosen.add(x.p.key); else chosen.delete(x.p.key); sync(); });
        cells.set(x.p.key, cell); grid.append(cell);
      });
      grids.append(grid, v.length > SHOW ? h('p.small.muted', 'Showing the first ' + SHOW + ' of ' + count(v.length) + '. Apply these and the rest follow.') : null);
      sync();
    }
    body.append(chart, h('div.row.dd-bar.dd-sticky', chips, h('span.grow'), pickAll, date, manual, undo, apply), grids);
    list();
  })();
}
