/* Velora - js/gallery/judge.js (6.1): BEST SHOT JUDGE. Two jobs, both done by measuring the small copy of each photo on this PC (gallery/analyse.js):
     Pick the best   photos that are the SAME shot (a burst, retakes, copies - found from their colour layout, so it works even when every file carries the
                     same date) are lined up with a sharpness meter; the sharpest wears "Best". One key keeps it: it gets Pick, the others get Reject.
                     Choose another one first if you disagree. Groups you already pick-marked are not shown again.
     Review list     the photos that look blurry, too dark or washed out, so you can look at them once and tuck away what you do not want.
   Only MARKS are written (Pick / Reject / tucked away - the same marks the viewer has) - never a change to a photo, never a deletion. Reject and tucking
   away hide nothing for good ("Show tucked away" in the filter bar brings them back) and the last action can always be undone here.
   Keys:  Enter keep the best   ← → choose another   S skip   Z undo.   Behind the Settings switch "Best shot judge". Contact Sheet photos are never
   judged. The numbers are guides, not verdicts: it says "looks blurry", never "is bad". */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { isSheet } from './lib.js';
import { count, img, reduced } from './fx.js';
import { toast, confirm } from '../core/ui.js';
import { stackOf } from './stacks.js';
import * as A from './analyse.js';
import * as K from './marks.js';
import { featOn } from '../core/features.js';

/** Merges lists of groups: groups that share a photo become one (at most 10 photos; a bigger chain is dropped). */
export function mergeGroups(...lists) {
  const parent = new Map(), photo = new Map();
  const find = k => { while (parent.get(k) !== k) { parent.set(k, parent.get(parent.get(k))); k = parent.get(k); } return k; };
  for (const l of lists) for (const g of l) { for (const p of g) { if (!parent.has(p.key)) { parent.set(p.key, p.key); photo.set(p.key, p); } } for (let i = 1; i < g.length; i++) { const a = find(g[0].key), b = find(g[i].key); if (a !== b) parent.set(b, a); } }
  const by = new Map();
  for (const [k, p] of photo) { const r = find(k); (by.get(r) || by.set(r, []).get(r)).push(p); }
  return [...by.values()].filter(g => g.length >= 2 && g.length <= 10);
}

/** The groups of similar shots in these photos: look-alike layouts plus the bursts / copies the gallery already stacks. */
export function groupsOf(list, tol = 11) {
  const stacks = [], seen = new Set();
  for (const p of list) {
    if (seen.has(p.key)) continue;
    const g = stackOf(p);
    if (!g) continue;
    g.forEach(q => seen.add(q.key));
    stacks.push(g.filter(q => !isSheet(q)));
  }
  return mergeGroups(A.similarGroups(list, tol), stacks);
}

/** Which of a group is the sharpest (needs every photo measured), or null. */
export function bestOf(group) {
  let best = null, top = -1;
  for (const p of group) { const m = A.known(p); if (!m) return null; if (m.sharp > top) { top = m.sharp; best = p; } }
  return best;
}

/** Why a photo is on the review list: 'blurry' | 'dark' | 'bright' | ''. `soft` = the sharpness below which only the softest few percent fall. */
export function concern(m, soft) {
  if (!m) return '';
  if (m.dark > .88 || m.mean < 22) return 'dark';
  if (m.bright > .8 || m.mean > 238) return 'bright';
  if (m.sharp < soft && m.sharp < 40) return 'blurry';
  return '';
}

const LEVELS = [['Strict', 7], ['Normal', 11], ['Loose', 15]];

export function page(root, _arg, ctx) {
  const all = A.work();
  let stop = false, tab = 'best', tol = 11, softPct = 4, last = null, rows = [], at = 0, touched = false;
  const ac = new AbortController(), skipped = new Set();
  onLeave(() => { stop = true; ac.abort(); removeEventListener('keydown', keys); });

  const status = h('p.muted.small', 'Measuring your photos…'), bar = h('progress.jd-learn', { max: 1, value: 0 }), body = h('div.jd-body');
  const undoBtn = h('button.btn.sm.ghost', { type: 'button', hidden: true, onclick: () => undo() }, icon('undo'), 'Undo');
  const tabs = h('div.jd-tabs', { role: 'tablist' }, [['best', 'Pick the best'], ['review', 'Review list']].map(([id, label]) => h('button.btn.sm.ghost', { type: 'button', role: 'tab', 'aria-selected': String(id === tab),
    onclick: e => { tab = id; for (const b of tabs.children) b.setAttribute('aria-selected', String(b === e.currentTarget)); drawAll(); } }, label)));
  root.append(h('header.g-head', h('div', h('div.kicker', 'Photo tools'), h('h1', 'Best shot judge'), h('p.muted', 'Finds the sharpest of similar shots and the photos worth a second look. It only sets marks (Pick, Reject, Tuck away) - nothing is changed or deleted.'))),
    h('div.row.jd-top', tabs, h('span.grow'), undoBtn), status, bar, body);

  const flagTxt = p => K.flag(p);
  async function remember(label, doIt, undoIt) { await doIt(); last = { label, undoIt }; undoBtn.hidden = false; undoBtn.lastChild.textContent = ' Undo: ' + label; }
  async function undo() {
    if (!last) return; const l = last; last = null; undoBtn.hidden = true;
    try { await l.undoIt(); toast('Undone: ' + l.label + '.'); } catch (e) { toast((e && e.message) || 'It could not be undone.', true); }
    drawAll();
  }
  const fail = e => toast((e && e.message) || 'The marks could not be saved.', true);

  function drawAll() { body.replaceChildren(); if (tab === 'best') drawBest(); else drawReview(); }

  /* ---------- pick the best ---------- */
  function drawBest() {
    const level = h('select', { 'aria-label': 'How alike photos must be', onchange: e => { tol = +e.target.value; drawAll(); } }, LEVELS.map(([n, v]) => h('option', { value: String(v), selected: v === tol || null }, n + ' matching')));
    const done = A.knownCount() >= all.length;
    const groups = groupsOf(all, tol).filter(g => g.every(p => A.known(p)) && !skipped.has(g[0].key) && !g.some(p => flagTxt(p) === 'pick'));
    ctx.list = groups.flat();
    if (!groups.length) {
      body.append(h('div.row.jd-actions', level), h('section.card.empty', h('h2', done ? 'No similar shots left to judge' : 'Looking for similar shots…'),
        h('p', done ? 'Velora found no more retakes or look-alikes at this setting. Try “Loose matching”, or open the Review list.' : 'The first groups appear as soon as enough photos are measured.')));
      return;
    }
    rows = [];
    const top = h('div.row.jd-actions', h('b', count(groups.length) + (groups.length === 1 ? ' group' : ' groups') + ' of similar shots'), h('span.small.muted', 'Enter keeps the best · ← → choose another · S skips · Z undoes'), h('span.grow'), level,
      h('button.btn.sm', { type: 'button', onclick: () => keepAll(groups) }, icon('check'), 'Keep the best of every group…'));
    body.append(top);
    groups.slice(0, 40).forEach((g, i) => { const r = row(g, i); rows.push(r); body.append(r.el); });
    if (groups.length > 40) body.append(h('p.small.muted', 'Showing 40 of ' + count(groups.length) + ' groups. Handle these and the next ones appear.'));
    at = 0; focusRow();
  }

  function row(g, i) {
    const r = { g, best: bestOf(g), el: h('section.card.jd-row.tool-in', { style: { '--i': Math.min(i, 8) }, tabindex: '-1' }), tiles: h('div.jd-tiles') };
    const top = Math.max(...g.map(p => A.known(p).sharp)) || 1;
    r.draw = () => {
      r.tiles.replaceChildren(...g.map((p, k) => {
        const m = A.known(p), pct = Math.round(m.sharp / top * 100), isBest = p === r.best;
        return h('div.jd-tile' + (isBest ? '.best' : ''),
          h('button.jd-pic', { type: 'button', title: 'Open this photo', 'aria-label': 'Open photo ' + (k + 1) + ' of ' + g.length, onclick: e => ctx.open(g, k, e.currentTarget) }, img('t', p, '', i < 4),
            isBest ? h('span.jd-crown', icon('check'), 'Best') : null, flagTxt(p) ? h('span.jd-flag', flagTxt(p)) : null),
          h('div.jd-meter', { title: 'Sharpness compared with the sharpest in this group' }, h('i', { style: { width: Math.max(4, pct) + '%' } })),
          h('div.jd-meta', h('span.small.muted', pct + '% sharp'), isBest ? h('b.small', 'Your pick') : h('button.btn.sm.ghost', { type: 'button', onclick: () => { touched = true; r.best = p; r.draw(); } }, 'Choose this')));
      }));
    };
    r.draw();
    r.keep = async () => {
      const best = r.best, rest = g.filter(p => p !== best), hadFlag = new Map(g.map(p => [p, flagTxt(p)]));
      try {
        await remember('kept 1 of ' + g.length, async () => { await K.setMark(best, 'f', 'pick', true); if (rest.length) await K.setMark(rest, 'f', 'reject', true); },
          async () => { for (const [p, f] of hadFlag) { if (f) await K.setMark(p, 'f', f, true); else await K.setMark(p, 'f', flagTxt(p) || 'pick', false); } });
        toast('Kept 1, marked ' + rest.length + ' as Reject. Nothing is hidden or deleted.'); close(r);
      } catch (e) { fail(e); }
    };
    r.skip = () => { skipped.add(g[0].key); close(r); };
    r.el.append(r.tiles, h('div.row', h('button.btn.sm.primary', { type: 'button', onclick: r.keep }, icon('check'), 'Keep this one'), h('button.btn.sm.ghost', { type: 'button', onclick: r.skip }, 'Skip')));
    return r;
  }
  function close(r) {
    const i = rows.indexOf(r); if (i >= 0) rows.splice(i, 1);
    if (reduced()) { r.el.remove(); } else { r.el.style.maxHeight = r.el.offsetHeight + 'px'; r.el.getBoundingClientRect(); r.el.classList.add('gone'); setTimeout(() => r.el.remove(), 320); }
    at = Math.min(at, Math.max(0, rows.length - 1)); focusRow();
    if (!rows.length) setTimeout(drawAll, reduced() ? 0 : 340);
  }
  function focusRow() { rows.forEach((r, i) => r.el.classList.toggle('cur', i === at)); if (rows[at]) rows[at].el.scrollIntoView({ block: 'nearest', behavior: reduced() ? 'auto' : 'smooth' }); }
  async function keepAll(groups) {
    if (!(await confirm({ title: 'Keep the best of every group?', text: 'The sharpest photo of each of ' + count(groups.length) + ' groups gets Pick, the others get Reject. Only marks change, and you can undo the whole step here.', ok: 'Mark them', twoStep: groups.length > 20 }))) return;
    const before = []; for (const g of groups) for (const p of g) before.push([p, flagTxt(p)]);
    try {
      await remember('the best of ' + count(groups.length) + ' groups', async () => { for (const g of groups) { const b = bestOf(g); if (!b) continue; await K.setMark(b, 'f', 'pick', true); const rest = g.filter(p => p !== b); if (rest.length) await K.setMark(rest, 'f', 'reject', true); } },
        async () => { for (const [p, f] of before) { if (f) { if (flagTxt(p) !== f) await K.setMark(p, 'f', f, true); } else if (flagTxt(p)) await K.setMark(p, 'f', flagTxt(p), false); } });
      toast('Marked ' + count(groups.length) + ' groups.');
    } catch (e) { fail(e); }
    drawAll();
  }

  const keys = e => {
    if (tab !== 'best' || !rows.length || e.ctrlKey || e.metaKey || e.altKey || document.querySelector('.scrim, .viewer') || /input|select|textarea/i.test((e.target && e.target.tagName) || '')) return;
    const r = rows[at]; if (!r) return;
    if (e.key === 'Enter') { e.preventDefault(); r.keep(); }
    else if (e.key === 's' || e.key === 'S') { e.preventDefault(); r.skip(); }
    else if (e.key === 'z' || e.key === 'Z') { e.preventDefault(); undo(); }
    else if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') { e.preventDefault(); const i = r.g.indexOf(r.best), n = r.g.length; touched = true; r.best = r.g[(i + (e.key === 'ArrowRight' ? 1 : n - 1)) % n]; r.draw(); }
    else if (e.key === 'ArrowDown' && at < rows.length - 1) { e.preventDefault(); at++; focusRow(); }
    else if (e.key === 'ArrowUp' && at > 0) { e.preventDefault(); at--; focusRow(); }
  };
  addEventListener('keydown', keys);

  /* ---------- review list ---------- */
  function drawReview() {
    const ms = all.map(p => [p, A.known(p)]).filter(x => x[1]);
    const strict = h('select', { 'aria-label': 'How many soft photos to show', onchange: e => { softPct = +e.target.value; drawAll(); } }, [[2, 'Only the very softest'], [4, 'The softest 4 %'], [8, 'The softest 8 %']].map(([v, t]) => h('option', { value: String(v), selected: v === softPct || null }, t)));
    if (!ms.length) { body.append(h('p.muted', 'Measuring…')); return; }
    const sh = ms.map(x => x[1].sharp).sort((a, b) => a - b), soft = sh[Math.floor(sh.length * softPct / 100)] || 0;
    const by = { blurry: [], dark: [], bright: [] };
    for (const [p, m] of ms) { if (K.isTucked(p)) continue; const c = concern(m, soft + 1e-9); if (c) by[c].push(p); }
    const names = { blurry: ['Looks blurry', 'The softest photos: little fine detail. A soft look can be on purpose - look first.'], dark: ['Very dark', 'Almost black - a pocket shot or a lens cap?'], bright: ['Washed out', 'Almost white - too much light.'] };
    const total = by.blurry.length + by.dark.length + by.bright.length;
    body.append(h('div.row.jd-actions', h('b', total ? count(total) + ' photos worth a second look' : 'Nothing stands out'), h('span.grow'), strict));
    if (!total) { body.append(h('section.card.empty', h('h2', 'Nothing stands out'), h('p', 'No photo looks clearly blurry, too dark or washed out at this setting.'))); ctx.list = []; return; }
    let n = 0;
    for (const k of ['blurry', 'dark', 'bright']) {
      if (!by[k].length) continue;
      const list = by[k].slice(0, 60), chosen = new Set(), sec = h('section.card.jd-sec.tool-in', { style: { '--i': n++ } }), grid = h('div.jd-grid');
      const btn = h('button.btn.sm', { type: 'button', disabled: true, onclick: async () => {
        const picks = [...chosen];
        if (picks.length > 10 && !(await confirm({ title: 'Tuck away ' + count(picks.length) + ' photos?', text: 'They leave the pages but are never deleted; “Show tucked away” in the filter bar brings them back.', ok: 'Tuck away' }))) return;
        try { await remember('tucked away ' + count(picks.length), () => K.setMark(picks, 'h', '1', true), () => K.setMark(picks, 'h', '1', false)); toast('Tucked away ' + count(picks.length) + '. Nothing was deleted.'); drawAll(); } catch (e) { fail(e); }
      } }, icon('eyeOff'), 'Tuck away selected');
      const sync = () => { btn.disabled = !chosen.size; btn.lastChild.textContent = chosen.size ? ' Tuck away ' + count(chosen.size) : ' Tuck away selected'; };
      list.forEach((p, i) => {
        const cb = h('input', { type: 'checkbox', 'aria-label': 'Select this photo' }); cb.addEventListener('change', () => { if (cb.checked) chosen.add(p); else chosen.delete(p); sync(); });
        grid.append(h('div.jd-cell', h('button.jd-pic', { type: 'button', title: 'Open this photo', onclick: e => { ctx.list = list; ctx.open(list, i, e.currentTarget); } }, img('t', p, '', i < 12)), cb));
      });
      sec.append(h('h2', names[k][0] + ' (' + count(by[k].length) + ')'), h('p.small.muted', names[k][1]), grid,
        h('div.row', featOn('shelf') ? btn : h('span.small.muted', 'Switch on “Tuck away and fix dates” in Settings → Gallery to tuck photos away.'),
          h('button.btn.sm.ghost', { type: 'button', onclick: () => { const on = chosen.size < list.length; grid.querySelectorAll('input').forEach(c => { c.checked = on; c.dispatchEvent(new Event('change')); }); } }, 'Select all / none'),
          by[k].length > 60 ? h('span.small.muted', 'Showing 60 of ' + count(by[k].length)) : null));
      body.append(sec);
    }
    ctx.list = [];
  }

  const step = (d, t) => { if (stop) return; bar.max = Math.max(1, t); bar.value = d; bar.hidden = d >= t; status.textContent = d >= t ? 'All ' + count(t) + ' photos measured on this ' + A.device() + '.' + (A.capped() ? ' (A phone measures the first ' + count(A.PHONE_MAX) + '; the laptop measures every photo.)' : '') : 'Measuring your photos: ' + count(d) + ' of ' + count(t) + '…'; };
  let lastDraw = 0;
  // while photos are still being measured the page refreshes itself only when nothing is on it yet (or nothing was touched), never under your hands
  const refresh = () => { if (stop || document.querySelector('.scrim, .viewer')) return; if (tab === 'review' || (!rows.length) || (!touched && !last)) drawAll(); };
  A.scan(all, (d, t) => { step(d, t); if (Date.now() - lastDraw > 2500) { lastDraw = Date.now(); refresh(); } }, ac.signal)
    .then(() => { if (!stop) { step(all.length, all.length); refresh(); } });
  step(A.knownCount(), all.length); drawAll();
}
