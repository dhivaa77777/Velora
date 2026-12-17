/* Velora - js/gallery/birthday.js: BIRTHDAY CARD (6.2, phone and PC). Give a muse a birthday (Muse page -> "Birthday") and on that day her page opens with a special card: her best photos
   (favourites and rated ones first) and a "years ago on this day" row from earlier years. In the 7 days before, a small line says how many days are left.
   7.0.0: the birthday is the Birthday column of Settings > People info - one source: the button here and the table always agree. It is kept inside the folder (.velora\people.txt) on the
   laptop, never sent anywhere; only the laptop can change it, a phone shows the card from what the laptop holds. The card is drawn from photos already on screen; nothing is
   notified - the card is simply there when you open her page. A Contact Sheet muse has none. */
import { h, icon } from '../core/dom.js';
import { isFav, display, ref } from './lib.js';
import { seeded, shuffled, monthOf, dayNumber } from './live.js';
import { featOn } from '../core/features.js';
import { rating } from './marks.js';
import { burst, img } from './fx.js';
import { show } from '../core/dialogs.js';
import { toast } from '../core/ui.js';
import { valueOf, setCells, table } from './people.js';

export const birthdayOf = name => valueOf(name, 'birthday');
/** Saves (or, with '', clears) her birthday in the table. Laptop only - the laptop refuses a phone. */
export async function setBirthday(name, value) { await setCells([{ who: name, col: 'birthday', value }]); }

/** '2001-03-14' | '03-14' -> { y, m, d } (y may be null), or null when it is not a real date. Pure. */
export function parseBirthday(v) {
  const m = /^(?:(\d{4})-)?(\d{2})-(\d{2})$/.exec(String(v || '')); if (!m) return null;
  const y = m[1] ? +m[1] : null, mo = +m[2], d = +m[3];
  if (mo < 1 || mo > 12 || d < 1 || d > new Date(2024, mo, 0).getDate()) return null;        // 2024 is a leap year: 29 Feb is allowed
  return { y, m: mo, d };
}
/** The day of this year the birthday falls on (29 Feb becomes 28 Feb in years without one). */
function inYear(b, year) { const last = new Date(year, b.m, 0).getDate(); return new Date(year, b.m - 1, Math.min(b.d, last)); }
/** Whole days from today to the next birthday: 0 = today. Pure (today is a Date). */
export function daysUntil(v, today = new Date()) {
  const b = parseBirthday(v); if (!b) return null;
  const t0 = new Date(today.getFullYear(), today.getMonth(), today.getDate());
  let n = inYear(b, t0.getFullYear()); if (n < t0) n = inYear(b, t0.getFullYear() + 1);
  return Math.round((n - t0) / 864e5);
}
/** The age she turns on the next birthday, or null when the year of birth is not known. */
export function turning(v, today = new Date()) {
  const b = parseBirthday(v); if (!b || !b.y) return null;
  const d = daysUntil(v, today); const next = new Date(today.getFullYear(), today.getMonth(), today.getDate() + d);
  return next.getFullYear() - b.y;
}
/** Photos taken within a day of this date in earlier years, oldest year first. Pure. */
export function yearsAgo(photos, v, today = new Date(), max = 8) {
  const b = parseBirthday(v); if (!b) return [];
  const y = today.getFullYear(), seen = new Set(), out = [];
  for (const p of photos.filter(x => x.t).sort((a, c) => a.t - c.t)) {
    const d = new Date(p.t), yy = d.getFullYear(); if (yy >= y) continue;
    if (Math.abs(inYear(b, yy) - new Date(yy, d.getMonth(), d.getDate())) <= 864e5 && !seen.has(yy + ':' + p.key)) { seen.add(yy + ':' + p.key); out.push(p); }
    if (out.length >= max) break;
  }
  return out;
}
/** Her best photos: hearted first, then by stars, then a steady shuffle for the day. Pure given the ratings. */
export function bestOf(photos, day = dayNumber(), loved = isFav, stars = rating, n = 6) {
  const rnd = seeded(day ^ 0xb1d); const order = new Map(shuffled(photos, rnd).map((p, i) => [p.key, i]));
  return photos.slice().sort((a, b) => (loved(b) - loved(a)) || (stars(b) - stars(a)) || (order.get(a.key) - order.get(b.key))).slice(0, n);
}

export const birthdayOn = () => featOn('birthday');

/** A small box with a date field: resolves '' (remove), 'YYYY-MM-DD' / 'MM-DD' (save) or undefined (cancel). */
function pickDate(title, cur) {
  return new Promise(resolve => {
    let box; const done = v => { box.close(); resolve(v); };
    const b = parseBirthday(cur), p2 = n => String(n).padStart(2, '0');
    const field = h('input', { type: 'date', value: b ? (b.y || 2000) + '-' + p2(b.m) + '-' + p2(b.d) : '', 'aria-label': 'Birthday', max: new Date().toISOString().slice(0, 10) });
    const keep = h('input', { type: 'checkbox', checked: !b || !!b.y });
    const form = h('form', { onsubmit: e => { e.preventDefault(); const v = field.value; if (!v) { field.focus(); return; } done(keep.checked ? v : v.slice(5)); } },
      h('h2', title + "'s birthday"), h('p.muted', 'A special card opens her page on that day. It is kept in the folder, on this laptop only, and is the Birthday column of Settings > People info.'),
      h('div.field', { style: { marginTop: '14px' } }, field),
      h('label.row', { style: { gap: '8px', marginTop: '10px', alignItems: 'center' } }, keep, h('span', 'Keep the year (shows her age)')),
      h('div.actions', b ? h('button.btn.ghost', { type: 'button', onclick: () => done('') }, 'Remove') : null, h('button.btn.ghost', { type: 'button', onclick: () => done(undefined) }, 'Cancel'), h('button.btn.primary', { type: 'submit' }, 'Save')));
    box = show(h('div', form), { onDismiss: () => done(undefined), focus: field });
  });
}

/** The small "Birthday" button for a muse's page: sets or clears the date. onChange runs afterwards (the page redraws its card). */
export function chip(name, onChange) {
  const T = table(); if (!T || !T.canEdit) return null;                                  // a phone only reads
  const cur = birthdayOf(name), b = parseBirthday(cur);
  const label = b ? new Date(2024, b.m - 1, b.d).toLocaleDateString(undefined, { day: 'numeric', month: 'long' }) : 'Set birthday';
  return h('button.btn', { type: 'button', title: 'Give ' + display(name) + ' a birthday: a special card appears on her page that day', onclick: async () => {
    const r = await pickDate(display(name), cur);
    if (r === undefined) return;
    try { await setBirthday(name, r); } catch (e) { toast(e.message, true); return; }
    if (onChange) onChange();
  } }, icon('cake'), label);
}

/** The card for the top of a muse's page: the birthday itself (today), or a small countdown (the 7 days before). null when there is nothing to show. */
export function card(name, photos, open, today = new Date()) {
  if (!birthdayOn()) return null;
  const v = birthdayOf(name), n = daysUntil(v, today); if (n === null || n > 7) return null;
  const b = parseBirthday(v);
  if (n > 0) return h('div.bh-soon', icon('cake'), h('span', display(name) + (n === 1 ? "'s birthday is tomorrow" : "'s birthday is in " + n + ' days')));
  const age = turning(v, today), best = bestOf(photos), then = yearsAgo(photos, v, today);
  const tile = (p, list, i) => h('button.bh-tile', { type: 'button', 'aria-label': display(p.muse) + (monthOf(p) ? ', ' + monthOf(p) : ''), style: { '--c': p.c || '#444' }, onclick: () => open(list, i) }, img('g', p, 'bh-timg', i < 3), h('small', monthOf(p)));
  const el = h('section.bh-card', { 'aria-label': 'Birthday' },
    h('div.bh-head', icon('cake'), h('div', h('div.kicker', 'Today'), h('h2', 'Happy birthday, ' + display(name) + '!'), age ? h('p', 'Turning ' + age + (b.y ? ' - born ' + b.y : '')) : null)),
    best.length ? h('div.bh-row', best.map((p, i) => tile(p, best, i))) : null,
    then.length ? h('div.bh-then', h('h3', 'On this day, years ago'), h('div.bh-row', then.map((p, i) => tile(p, then, i)))) : null);
  try { const k = 'velora.birthday.seen.' + ref(name); if (localStorage.getItem(k) !== String(dayNumber(today))) { localStorage.setItem(k, String(dayNumber(today))); setTimeout(() => burst(el.querySelector('.bh-head'), ['sparkle', 'heartFill', 'sparkleFill']), 500); } } catch { /* no confetti twice is fine */ }
  return el;
}
