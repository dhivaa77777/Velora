/* Velora - js/gallery/peoplecard.js (7.0.0): the DETAILS card on a person's page - what was written for her in Settings > People info (birthday, born place, debut
   date, group ... whatever columns the owner made). Drawn from the table the laptop sent (gallery/people.js); a phone shows it too but cannot change it.
   Empty cells are not shown; a person whose row is switched off, or with nothing written, has no card. A link is shown as text (with a Copy button) and is never
   opened or fetched by Velora. Nothing is sent anywhere. */
import { h, icon } from '../core/dom.js';
import { table, rowOn } from './people.js';
import { toast } from '../core/ui.js';

const L = (iso, opts) => { const [y, m, d] = iso.split('-').map(Number); return new Date(y, (m || 1) - 1, d || 1).toLocaleDateString(undefined, opts); };
/** An ISO-ish date (yyyy, yyyy-MM, yyyy-MM-dd or MM-dd) the way the owner's own computer writes dates. Pure given the date. */
export function showDate(v) {
  if (/^\d{4}-\d{2}-\d{2}$/.test(v)) return L(v, { day: 'numeric', month: 'long', year: 'numeric' });
  if (/^\d{4}-\d{2}$/.test(v)) return L(v, { month: 'long', year: 'numeric' });
  if (/^\d{4}$/.test(v)) return v;
  if (/^\d{2}-\d{2}$/.test(v)) return new Date(2024, +v.slice(0, 2) - 1, +v.slice(3)).toLocaleDateString(undefined, { day: 'numeric', month: 'long' });
  return v;
}
/** "age 24" for a birthday, "3 years ago" for any other full date in the past; '' when there is nothing sensible to say. Pure given today. */
export function sinceNote(v, isBirthday, today = new Date()) {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(v); if (!m) return '';
  const y = +m[1], mo = +m[2], d = +m[3];
  let n = today.getFullYear() - y; if (today.getMonth() + 1 < mo || (today.getMonth() + 1 === mo && today.getDate() < d)) n--;
  if (n < 0) return '';
  if (isBirthday) return 'age ' + n;
  return n >= 1 ? n + (n === 1 ? ' year ago' : ' years ago') : '';
}

function value(col, v) {
  switch (col.type) {
    case 'date': { const note = sinceNote(v, col.id === 'birthday'); return h('span', showDate(v), note ? h('small.pi-since', ' · ' + note) : null); }
    case 'number': return h('span', Number(v).toLocaleString());
    case 'yesno': return h('span', v === '1' ? 'Yes' : 'No');
    case 'rating': { const n = +v; return h('span.pi-stars-ro', { role: 'img', 'aria-label': n + ' of 5 stars' }, '★'.repeat(n) + '☆'.repeat(5 - n)); }
    case 'tags': return h('span.pi-tags', v.split('|').map(t => h('span.pi-tag', t)));
    case 'choice': return h('span.pi-tag', v);
    case 'colour': return h('span.pi-colour-ro', h('i', { style: { background: v } }), v);
    case 'link': return h('span.pi-link', v, h('button.btn.ghost.sm', { type: 'button', 'aria-label': 'Copy the address', onclick: async () => { try { await navigator.clipboard.writeText(v); toast('Copied.'); } catch { toast('This window did not allow copying.', true); } } }, 'Copy'));
    case 'longtext': return h('span.pi-long', v);
    default: return h('span', v);
  }
}

/** The card for this person, or null when there is nothing to show (no table, row switched off, nothing written). */
export function peopleCard(name) {
  const T = table(); if (!T || !rowOn(name)) return null;
  const row = T.rows[name] || {};
  const items = T.columns.filter(c => row[c.id]);
  if (!items.length) return null;
  return h('section.card.pi-card', { 'aria-label': 'Details', 'data-pi-card': '' },
    h('div.pi-head', h('div.kicker', 'About'), T.canEdit ? h('a.btn.ghost.sm', { href: '#/settings/people', 'aria-label': 'Edit these details in Settings' }, icon('people'), 'Edit') : null),
    h('dl.pi-list', items.map(c => h('div.pi-row', { 'data-col': c.id }, h('dt', c.name), h('dd', value(c, row[c.id]))))));
}
