/* Velora - views/activity.js: a folder's sealed activity log (read after its Open password, kept in memory only):
   integrity badge, filters, search, day groups, details, export. */
import { h, icon, mark, clear } from '../core/dom.js';
import { folders, folder, state, keepActivity, isPhone } from '../core/store.js';
import { nativeAsk } from '../core/ui.js';
import { post } from '../core/api.js';
import { day, time } from '../core/format.js';
import { go, onLeave } from '../core/router.js';

export const live = false;            // keeps its own filters / search while it is open

const KINDS = [['all', 'All'], ['security', 'Security'], ['access', 'Openings & locks'], ['in', 'Added'], ['out', 'Copied / saved out'], ['beam', 'Beam'], ['settings', 'Settings']];

export function render([id]) {
  if (!id) return chooser();
  const f = folder(id), kept = state.activity.get(id);
  if (!f) return h('div.page', h('div.card.empty', h('h2', 'Folder not found')));
  if (!kept) return chooser(f);
  const data = kept.data;
  let kind = 'all', q = '';
  const list = h('div');
  const draw = () => {
    clear(list);
    const words = q.toLowerCase().split(/\s+/).filter(Boolean);
    const shown = data.entries.filter(e => (kind === 'all' || e.kind === kind) && words.every(w => (e.text + ' ' + e.detail + ' ' + e.folder).toLowerCase().includes(w)));
    if (!shown.length) { list.append(h('div.empty', h('p', data.entries.length ? 'Nothing matches.' : 'Nothing recorded yet.'))); return; }
    let lastDay = '', group = null;
    for (const e of shown) {
      const d = e.t ? day(e.t) : e.when;
      if (d !== lastDay) { lastDay = d; group = h('section.day', h('h3', d)); list.append(group); }
      const det = e.detail && e.detail !== e.text ? h('pre', { hidden: !e.shown }, e.detail) : null;
      const row = h('div.event', { role: 'button', tabindex: '0', 'aria-expanded': det ? String(!!e.shown) : null,
        onclick: () => toggle(e, row, det), onkeydown: ev => { if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); toggle(e, row, det); } } },
        h('time', e.t ? time(e.t) : ''), h('span.dot.' + e.kind), h('div', e.text, e.folder && e.folder !== f.name ? h('span.muted.small', ' · ' + e.folder) : null), det);
      group.append(row);
    }
  };
  const seg = h('div.seg', { role: 'group', 'aria-label': 'Show' }, KINDS.map(([k, label]) =>
    h('button', { type: 'button', 'aria-pressed': String(k === kind), onclick: ev => { kind = k; for (const b of seg.children) b.setAttribute('aria-pressed', String(b === ev.currentTarget)); draw(); } }, label)));
  const search = h('label.field', icon('search'), h('input', { type: 'search', placeholder: 'Search', 'aria-label': 'Search the activity', oninput: ev => { q = ev.target.value; draw(); } }));
  draw();
  const badge = () => {
    const ok = data.integrity === 'OK';
    return h('span.integrity.' + (ok ? 'ok' : 'bad'), icon(ok ? 'shield' : 'alert'), ok ? 'Sealed log verified - nothing was changed or removed' : 'Log integrity BROKEN' + (data.why ? ': ' + data.why : '') + '. Someone may have tried to hide what happened.');
  };
  let seal = badge();
  const note = h('p.muted.small.live-note', data.watch ? '● Live: new activity appears here by itself, for 10 minutes.' : '');
  if (data.watch) watch(data, () => { draw(); const next = badge(); seal.replaceWith(next); seal = next; }, () => {
    note.replaceChildren('Live updates have stopped (10 minutes). ', h('button.btn.sm', { type: 'button', onclick: () => read(f) }, 'Start again'));
  });
  return h('div.page',
    h('a.btn.ghost.sm', { href: '#/vault/' + id, style: { marginBottom: '16px' } }, icon('back'), f.name),
    h('header.page-head', h('div', h('div.kicker', 'Activity'), h('h1', f.name),
      h('p.sub', seal), note),
      h('button.btn', { type: 'button', onclick: () => exportLog(f, data) }, icon('export'), 'Export')),
    h('div.filters', seg, h('span.spacer'), search),
    h('section.card', list));
}

/* 7.3.0: the Activity watcher - asks only for what was written since the last look, while this page is on screen */
function watch(data, changed, ended) {
  let busy = false;
  const timer = setInterval(async () => {
    if (busy || document.hidden) return;
    busy = true;
    try {
      const d = await post('/api/v1/activity/live', { k: data.watch });
      if (d.entries && d.entries.length) { data.entries.unshift(...d.entries); data.integrity = d.integrity; data.why = d.why; changed(); }
    } catch (e) { if (e.status === 410) { clearInterval(timer); data.watch = null; ended(); } }
    busy = false;
  }, 3000);
  onLeave(() => clearInterval(timer));
}

function toggle(e, row, det) {
  if (!det) return;
  e.shown = det.hidden;
  det.hidden = !det.hidden;
  row.setAttribute('aria-expanded', String(!det.hidden));
}

function chooser(only) {
  const list = only ? [only] : folders();
  return h('div.page',
    h('header.page-head', h('div', h('div.kicker', 'Activity'), h('h1', 'Activity'),
      h('p.sub', 'Each folder keeps a sealed record of what happened. Reading it needs that folder’s password.'))),
    list.length ? h('div.folders', list.map(f => h('div.card.fcard',
      h('div.top', h('div.glyph', mark(f.state === 'open' ? 'open' : 'locked')), h('h3', f.name)),
      isPhone() ? h('p.muted.small', 'Read the activity on the laptop.')
        : h('div.acts', h('button.btn.sm.primary', { type: 'button', onclick: () => read(f) }, icon('activity'), 'Show activity')))))
      : h('div.card.empty', h('h2', 'Nothing to show yet'), h('p', 'Protect a folder first.')));
}

async function read(f) {
  const a = await nativeAsk('activity', f.id, f.name + '’s activity');
  if (a.state === 'allowed' && a.data) { keepActivity(f.id, a.data); go('#/activity/' + f.id); }
}

function exportLog(f, data) {
  const lines = ['Velora activity - ' + f.name, 'Integrity: ' + data.integrity + (data.why ? ' (' + data.why + ')' : ''), 'Exported: ' + new Date().toString(), ''];
  for (const e of data.entries) lines.push(e.when + '\t' + (e.folder || '(all)') + '\t' + e.text + (e.detail && e.detail !== e.text ? '\n\t' + e.detail.replace(/\n/g, '\n\t') : ''));
  const url = URL.createObjectURL(new Blob([lines.join('\r\n')], { type: 'text/plain;charset=utf-8' }));
  const a = h('a', { href: url, download: 'Velora activity - ' + f.name.replace(/[\\/:*?"<>|]/g, '_') + '.txt' });
  document.body.append(a); a.click(); a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 5000);
}
