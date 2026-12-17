/* Velora - js/core/devicekey.js (6.8.9): the phone's DEVICE KEY (layer L7 of docs/HOME-WIFI-PLAN.md).
   At pairing the phone makes a key pair that cannot be copied out of it (WebCrypto, not extractable, kept in this page's own IndexedDB) and
   sends only the PUBLIC half. Later it proves it still holds the private half by signing a fresh number from the laptop; the laptop answers
   with a short proof cookie (45 minutes), renewed here every 20 minutes. A stolen long cookie alone opens nothing.
   A browser without WebCrypto or IndexedDB, or a phone paired before keys existed, simply keeps working as before ('off').
   Nothing here leaves the page except to Velora's own address; no image is read or stored. */

const DB = 'velora-device', STORE = 'k', KEY = 'key';
const HEAD = { 'X-Velora': '1', 'X-Muse': '1' };
const realFetch = window.fetch.bind(window);          // the page's own fetch, before this file wraps it (so the proof routes never wrap themselves)
let me = '', proofAt = 0, busy = null, wrapped = false, timer = 0;

const can = () => !!(window.crypto && crypto.subtle && window.indexedDB);
const b64 = buf => { let s = ''; for (const b of new Uint8Array(buf)) s += String.fromCharCode(b); return btoa(s); };

function idb() {
  return new Promise((res, rej) => {
    const o = indexedDB.open(DB, 1);
    o.onupgradeneeded = () => o.result.createObjectStore(STORE);
    o.onsuccess = () => res(o.result);
    o.onerror = () => rej(o.error);
  });
}
async function load() {
  const db = await idb();
  return new Promise((res, rej) => {
    const t = db.transaction(STORE).objectStore(STORE).get(KEY);
    t.onsuccess = () => { db.close(); res(t.result || null); };          // the connection is closed after every use (a browser clearing its data is never blocked by this page)
    t.onerror = () => { db.close(); rej(t.error); };
  });
}
async function save(v) {
  const db = await idb();
  return new Promise((res, rej) => {
    const t = db.transaction(STORE, 'readwrite'); t.objectStore(STORE).put(v, KEY);
    t.oncomplete = () => { db.close(); res(); };
    t.onerror = () => { db.close(); rej(t.error); };
  });
}
async function make() {
  const kp = await crypto.subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, false, ['sign', 'verify']);   // false: the private half can never be exported
  const rec = { priv: kp.privateKey, spki: b64(await crypto.subtle.exportKey('spki', kp.publicKey)) };
  await save(rec);
  return rec;
}
async function json(r) { try { return await r.json(); } catch { return null; } }
async function state() { return json(await realFetch('/api/device/state', { credentials: 'same-origin', cache: 'no-store' })); }

/** The public half to send while pairing (the key is made now if this phone has none). Null when this browser cannot do keys. */
export async function forPairing() {
  if (!can()) return null;
  try { return (await load() || await make()).spki; } catch { return null; }
}

/** One proof: ask for a number, sign it, get the short cookie. 'ok', or 'rekey' when this browser's key is not the one the laptop knows. */
async function prove() {
  const rec = await load();
  if (!rec || !me) return 'rekey';
  const c = await realFetch('/api/device/challenge', { credentials: 'same-origin', cache: 'no-store' });
  const cd = await json(c);
  if (!c.ok || !cd || !cd.nonce) return c.status === 409 ? 'rekey' : 'off';
  const sig = await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, rec.priv, new TextEncoder().encode('velora-prove-v1|' + me + '|' + cd.nonce));
  const r = await realFetch('/api/device/prove?n=' + encodeURIComponent(cd.nonce) + '&s=' + encodeURIComponent(b64(sig)), { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: HEAD });
  if (r.ok) { proofAt = Date.now(); return 'ok'; }
  return r.status === 403 ? 'rekey' : 'off';
}

/** Renews the proof (one at a time). True when a fresh proof is in place. */
export function renew() {
  if (!busy) busy = prove().catch(() => 'off').then(v => { busy = null; return v; });
  return busy.then(v => v === 'ok');
}

function keep() {
  if (wrapped) return;
  wrapped = true;
  // a request the laptop answers with "prove yourself" (the proof ran out, e.g. the phone slept) is repeated once after a fresh proof; it never ran, so repeating is safe
  window.fetch = async (input, init) => {
    const r = await realFetch(input, init);
    if (r.status !== 401) return r;
    const d = await json(r.clone());
    if (!d || !d.proof || !(await renew())) return r;
    try { return await realFetch(input, init); } catch { return r; }
  };
  clearInterval(timer);
  timer = setInterval(() => { renew(); }, 20 * 60 * 1000);
  document.addEventListener('visibilitychange', () => { if (!document.hidden && Date.now() - proofAt > 10 * 60 * 1000) renew(); });
}

/** Called once before the app starts on a phone. 'off' = nothing to do (works as before), 'ok' = proven, 'rekey' = this phone must ask for a new key. */
export async function start() {
  if (!can()) return 'off';
  let st;
  try { st = await state(); } catch { return 'off'; }
  if (!st || !st.paired) return 'off';
  me = st.id || '';
  const rec = await load().catch(() => null);
  if (!st.keyed) {                                                   // paired before keys, or the key did not reach the laptop at pairing: set it up now
    let k = rec;
    try { k = k || await make(); } catch { return 'off'; }
    const r = await realFetch('/api/device/key?k=' + encodeURIComponent(k.spki), { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: HEAD });
    if (!r.ok && r.status !== 409) return 'off';
    if (r.status === 409) { const s2 = await state().catch(() => null); if (!s2 || !s2.keyed) return 'off'; }     // it already has one: prove with ours (or ask for a new one)
  } else if (!rec) return 'rekey';                                   // the laptop knows a key this browser no longer has
  const v = await prove().catch(() => 'off');
  if (v === 'ok') keep();
  return v;
}

/** The phone asks for a NEW key; the laptop asks its owner (same 4-digit number as in pairing). show(number) is called with the number. */
export async function rekey(show) {
  const rec = await make();
  const r = await realFetch('/api/device/rekey?k=' + encodeURIComponent(rec.spki), { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: HEAD });
  const d = await json(r);
  if (!r.ok || !d || !d.ticket) throw new Error((d && d.error) || 'The laptop could not start this.');
  show(d.number);
  const c = await realFetch('/api/device/rekey/claim?t=' + encodeURIComponent(d.ticket), { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: HEAD });
  if (!c.ok) throw new Error('The laptop did not allow a new key (say Yes on the laptop, or try again).');
  proofAt = Date.now(); keep();
}
