/* Velora - views/settings/featgroups.js (6.0 WP-80): the folded groups of switches, built from the registry (core/features.js).
   Each group is one fold with a one-line summary ("5 of 7 on"); inside, one row per switch (a short label and one line).
   The switches use the same draft + "Save changes" bar as the page switches of 4.x, so nothing changes until saved. */
import { h } from '../../core/dom.js';
import { GROUPS, inGroup, groupSummary } from '../../core/features.js';
import { switchRow, saveBar } from './shared.js';

const opened = new Set();                                   // folds the person opened stay open when the page redraws

/** One fold for one group, or null when no function of it applies on this device. */
export function groupFold(group) {
  const list = inGroup(group);
  if (!list.length) return null;
  const g = GROUPS[group];
  const d = h('details.gfx-fold.feat-group', { 'data-group': group },
    h('summary', h('b', g.title), h('span.muted.feat-sum', groupSummary(group))),
    h('p.small.muted.feat-about', g.about),
    ...list.map(f => switchRow(['feat:' + f.id, f.label, f.what])));
  d.open = opened.has(group);
  d.addEventListener('toggle', () => { if (d.open) opened.add(group); else opened.delete(group); });
  return d;
}

/** A card holding the folds of a topic's groups plus ONE Save bar. Returns [] when nothing applies. */
export function groupsCard(groups, cls = '') {
  const folds = groups.map(groupFold).filter(Boolean);
  if (!folds.length) return [];
  return [h('section.card.glass.feat-card' + cls, ...folds, saveBar())];
}
