/* Velora - js/gallery/marks.js (6.0): your marks on photos - star rating (r), colour label (l), pick / reject flag (f), tags (t),
   tucked away (h), corrected date (d), focus point (c), labelled pins (n), and the day last viewed (v).
   They live in the folder's .velora\marks.txt (written by the laptop through /api/marks, never next to an original, removed with
   .velora when protection is removed) and arrive inside /api/library as S.lib.marks = [[photoKey, kind, value], ...].
   Every function here is behind a Settings switch (core/features.js); with the switch off nothing here shows or changes a page.
   A Contact Sheet photo never takes a mark (owner rule). */
import { post } from '../core/api.js';
import { S, isSheet } from './lib.js';

export const LABELS = [['red', '#ff5c70'], ['yellow', '#ffc247'], ['green', '#3ddcb4'], ['blue', '#5cb6ff'], ['purple', '#b89cff']];
const MULTI = new Set(['t', 'n', 'b']);
const subs = new Set();
let M = null, built = null, tagCache = null;

/** fn(kind) after any mark changed (a page may redraw). Returns a function that stops listening. */
export function onMarks(fn) { subs.add(fn); return () => subs.delete(fn); }
const emit = kind => { tagCache = null; for (const fn of [...subs]) { try { fn(kind); } catch (e) { console.error(e); } } };

function fresh() { return { r: new Map(), l: new Map(), f: new Map(), h: new Set(), d: new Map(), c: new Map(), v: new Map(), t: new Map(), n: new Map(), b: new Map() }; }
function put(m, key, kind, val, on) {
  if (kind === 'h') { if (on) m.h.add(key); else m.h.delete(key); return; }
  if (MULTI.has(kind)) { const s = m[kind].get(key) || []; const i = s.indexOf(val); if (on && i < 0) s.push(val); if (!on && i >= 0) s.splice(i, 1); if (s.length) m[kind].set(key, s); else m[kind].delete(key); return; }
  if (!kind || !m[kind]) return;
  if (on && val !== '') m[kind].set(key, kind === 'r' || kind === 'd' || kind === 'v' ? +val : val); else m[kind].delete(key);
}
function get() {
  if (M && built === S.lib) return M;
  M = fresh(); built = S.lib; tagCache = null;
  for (const e of (S.lib && S.lib.marks) || []) put(M, e[0], e[1], e[2], true);
  return M;
}

export const markable = p => !!p && !isSheet(p);
export const rating = p => (p && get().r.get(p.key)) || 0;
export const label = p => (p && get().l.get(p.key)) || '';
export const flag = p => (p && get().f.get(p.key)) || '';               // 'pick' | 'reject' | ''
export const tagsOf = p => (p && get().t.get(p.key)) || [];
export const isTucked = p => !!p && get().h.has(p.key);
export const dateOf = p => { const d = p && get().d.get(p.key); return d ? d * 1000 : (p ? p.t : 0); };   // the fix is kept in seconds; photo times (p.t) are milliseconds   // a corrected date wins over the date read from the file
export const hasDateFix = p => !!p && get().d.has(p.key);
export const focusOf = p => { const v = p && get().c.get(p.key); if (!v) return null; const [x, y] = String(v).split(',').map(Number); return x >= 0 && y >= 0 ? [x, y] : null; };
export const pinsOf = p => ((p && get().n.get(p.key)) || []).map(s => { const [x, y, ...t] = s.split('|'); return { x: +x, y: +y, text: t.join('|'), raw: s }; });
export const seenDay = p => (p && get().v.get(p.key)) || 0;            // days since 1970 when last viewed (0 = never)
export function allTags() {
  if (tagCache) return tagCache;
  const c = new Map();
  for (const l of get().t.values()) for (const t of l) c.set(t, (c.get(t) || 0) + 1);
  return (tagCache = c);
}
/* ---- boards (6.1): named collections that cross people and folders. A board is just a name on photos (mark kind b, up to 10 per photo). ---- */
export const boardsOf = p => (p && get().b.get(p.key)) || [];
/** [[name, count], ...] biggest first (Contact Sheet photos never join a board). */
export function allBoards() {
  const c = new Map();
  for (const l of get().b.values()) for (const n of l) c.set(n, (c.get(n) || 0) + 1);
  return [...c].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0]));
}
export function boardPhotos(name) {
  const out = [];
  for (const [k, l] of get().b) if (l.includes(name)) { const p = S.byKey.get(k); if (p) out.push(p); }
  return out;
}
export const addToBoard = (photos, name) => setMark(photos, 'b', String(name).trim().slice(0, 32), true);
export const removeFromBoard = (photos, name) => setMark(photos, 'b', name, false);
export async function renameBoard(from, to) {
  const list = boardPhotos(from); to = String(to).trim().slice(0, 32);
  if (!to || to === from || !list.length) return false;
  await setMark(list, 'b', to, true);
  await setMark(list, 'b', from, false);
  return true;
}
export const deleteBoard = name => removeFromBoard(boardPhotos(name), name);
export const tuckedCount = () => get().h.size;
export const seenCount = () => get().v.size;

/** Sets (on) or clears (!on) one mark on one photo or a list of photos. The page shows it at once; the laptop saves it. */
export async function setMark(target, kind, value = '', on = true) {
  const list = (Array.isArray(target) ? target : [target]).filter(markable);
  if (!list.length) return false;
  const m = get(), was = list.map(p => ({ p, old: snapshot(m, p.key, kind) }));
  for (const p of list) put(m, p.key, kind, String(value), on);
  emit(kind);
  try {
    for (let i = 0; i < list.length; i += 200) {
      const part = list.slice(i, i + 200);
      await post('/api/marks', { keys: part.map(p => p.key).join(','), kind, value: String(value), on: on ? '1' : '0' });
    }
  } catch (e) {                                                         // not saved: put the old marks back
    for (const w of was) restore(m, w.p.key, kind, w.old);
    emit(kind); throw e;
  }
  return true;
}
const snapshot = (m, key, kind) => kind === 'h' ? m.h.has(key) : MULTI.has(kind) ? (m[kind].get(key) || []).slice() : m[kind].get(key);
function restore(m, key, kind, old) {
  if (kind === 'h') { if (old) m.h.add(key); else m.h.delete(key); } else if (MULTI.has(kind)) { if (old && old.length) m[kind].set(key, old); else m[kind].delete(key); } else if (old === undefined) m[kind].delete(key); else m[kind].set(key, old);
}

/** Records that these photos were viewed today (the Rediscover history): one batched call, never per photo. */
const pending = new Set(); let flushTimer = 0;
export function noteSeen(p) {
  if (!markable(p) || seenDay(p) === today()) return;
  pending.add(p.key);
  if (!flushTimer) flushTimer = setTimeout(flush, 15000);
}
export function today() { return Math.floor(Date.now() / 86400000); }
export async function flush() {
  flushTimer = 0;
  if (!pending.size || !S.lib || S.locked) return;
  const keys = [...pending]; pending.clear();
  const m = get(), d = today();
  for (const k of keys) m.v.set(k, d);
  try { for (let i = 0; i < keys.length; i += 200) await post('/api/marks', { keys: keys.slice(i, i + 200).join(','), kind: 'v', value: String(d), on: '1' }); } catch { /* try again with the next views */ }
}
/** "Forget what I viewed": clears the whole view history in this folder. */
export async function forgetSeen() {
  pending.clear();
  await post('/api/marks', { kind: 'v', forget: '1' });
  if (M) M.v = new Map();
  emit('v');
}
addEventListener('pagehide', () => { if (pending.size) flush(); });
