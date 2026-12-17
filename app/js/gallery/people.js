/* Velora - js/gallery/people.js (7.0.0): PEOPLE INFO on the page side - the table the laptop keeps for the people of the open folder (core/PeopleInfo.cs),
   read by every person's page and edited in Settings > People info (laptop only: a phone only reads, the laptop refuses a phone's change).
   The table lives inside the folder (.velora\people.txt), so it is locked, protected and carried with the folder; the page asks the laptop for it
   (GET /api/people), keeps it in memory for this visit and forgets it when the folder locks. Only the people the gallery shows are sent.
   A person whose row is switched off in the table has no details card and no birthday card. */
import { on as onLib } from './lib.js';

const HEAD = { 'X-Velora': '1', 'X-Muse': '1' };
let T = null, loading = null;
const subs = new Set();
const tell = () => subs.forEach(f => { try { f(T); } catch { /* a page that is gone */ } });
export const onPeople = fn => { subs.add(fn); return () => subs.delete(fn); };

/** The table as last read ({ folder, canEdit, columns, people, rows }), or null (nothing read yet / the folder is locked). */
export const table = () => T;
export const forget = () => { T = null; tell(); };

/** Reads the table once (again with force). Resolves to the table, or null when the folder is not open. */
export function ensure(force) {
  if (T && !force) return Promise.resolve(T);
  if (loading) return loading;
  loading = (async () => {
    try {
      const r = await fetch('/api/people', { credentials: 'same-origin', cache: 'no-store' });
      T = r.ok ? await r.json() : null;
    } catch { T = null; }
    loading = null; tell();
    if (T && T.canEdit) migrateLocalBirthdays();
    return T;
  })();
  return loading;
}

async function send(path, body) {
  const r = await fetch(path, { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: { ...HEAD, 'Content-Type': 'text/plain; charset=utf-8' }, body });
  const data = await r.json().catch(() => null);
  if (!r.ok) throw new Error((data && data.error) || (r.status === 401 ? 'The folder is locked.' : 'That could not be saved (' + r.status + ').'));
  if (data && data.table) { T = data.table; tell(); }
  return data;
}
/** One field the way the laptop's file writes it: tab, new line and backslash are escaped. */
export const esc = s => String(s == null ? '' : s).replace(/\\/g, '\\\\').replace(/\t/g, '\\t').replace(/\n/g, '\\n').replace(/\r/g, '');

/** cells: [{ who, col (a column id or '_on'), value }]. Resolves { set, rejected }. */
export async function setCells(cells) {
  let set = 0, rejected = 0;
  for (let i = 0; i < cells.length; i += 4000) {                       // a big sheet goes in pieces
    const d = await send('/api/people/cells', cells.slice(i, i + 4000).map(c => [esc(c.who), esc(c.col), esc(c.value)].join('\t')).join('\n'));
    set += d.set; rejected += d.rejected;
  }
  return { set, rejected };
}
/** cols: [{ id ('' = new), type, name, options: [] }] - the whole list, in order. */
export const setColumns = cols => send('/api/people/columns', cols.map(c => [esc(c.id || ''), c.type, esc(c.name), esc((c.options || []).join('|'))].join('\t')).join('\n'));

export const column = id => (T && T.columns.find(c => c.id === id)) || null;
const rowOf = who => (T && T.rows[who]) || null;
/** Is this person's row switched on (the tick in the table)? Everybody is until the owner unticks. */
export const rowOn = who => { const r = rowOf(who); return !r || r._on !== '0'; };
/** The value of one cell ('' when empty or the row is switched off). */
export const valueOf = (who, colId) => { const r = rowOf(who); return r && rowOn(who) && r[colId] != null ? r[colId] : ''; };

/* The birthday is the table's Birthday column (the same data as the old "Set birthday" button). Birthdays that were kept on THIS laptop's browser before
   7.0.0 move into the table once, only into empty cells; the old list is left where it is. */
function migrateLocalBirthdays() {
  try {
    if (!T) return;
    const raw = localStorage.getItem('velora.birthdays');
    if (!raw) return;
    const old = JSON.parse(raw), cells = [], done = [];
    if (!old || typeof old !== 'object') { localStorage.removeItem('velora.birthdays'); return; }
    for (const [who, v] of Object.entries(old)) {
      if (!T.people.includes(who)) continue;                                              // someone of another folder: left for when that folder is open
      if (T.rows[who] && T.rows[who].birthday) done.push(who);                              // the table already has one: the table wins
      else if (typeof v === 'string' && /^(\d{4}-)?\d{2}-\d{2}$/.test(v)) { cells.push({ who, col: 'birthday', value: v }); done.push(who); }
    }
    // the old list keeps people's NAMES in this browser, outside the folder: once their birthdays are safely in the table the old entries are removed
    const forget = () => { try { for (const w of done) delete old[w]; if (Object.keys(old).length) localStorage.setItem('velora.birthdays', JSON.stringify(old)); else localStorage.removeItem('velora.birthdays'); } catch { /* nothing to forget */ } };
    if (cells.length) setCells(cells).then(forget).catch(() => { /* kept: tried again next time */ }); else forget();
  } catch { /* nothing to move */ }
}

// the table belongs to the open folder: forget it when the folder locks or changes
onLib(what => { if (what === 'locked') { T = null; tell(); } });
