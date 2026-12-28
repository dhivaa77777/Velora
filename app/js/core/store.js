/* Velora - js/core/store.js: what Velora knows right now (status, phone), kept fresh by one long-poll on /events:
   the server answers the moment anything changes, so pages update at once without polling every few seconds. */
import { onPhone } from './env.js';
import { get } from './api.js';
import { signal } from './lifecycle.js';

const listeners = new Set();
export const state = { hello: null, status: null, phone: null, activity: new Map(), error: null };

export function subscribe(fn) { listeners.add(fn); return () => listeners.delete(fn); }
function emit() { for (const fn of [...listeners]) { try { fn(state); } catch (e) { console.error(e); } } }

// gives up after 6 s: when the laptop cannot be reached a request would otherwise hang for a minute and the phone would
// sit on a blank screen (gap 48) - main.js then says plainly that phone and laptop are not connected
export async function hello() { state.hello = await get('/api/v1/hello', AbortSignal.timeout(6000)); return state.hello; }

let shown = '';
export async function refresh() {
  try {
    state.status = await get('/api/v1/status');
    state.error = null;
    if (!isPhone()) { try { state.phone = await get('/api/v1/phone'); } catch { state.phone = null; } }
  } catch (e) {
    state.error = e;
    if (e.status === 401) { signal('session-ended'); location.reload(); return; }   // the session ended: back to the door
  }
  // pages are redrawn only when what they show changed (never for an identical status: no reloading, no jumping)
  // (the status's own version number "v" moves on every wake-up, so it is not part of the comparison)
  const st = state.status ? Object.assign({}, state.status, { v: 0 }) : null;
  const now = JSON.stringify([st, state.phone, state.error && state.error.message]);
  if (now === shown) return;
  shown = now;
  emit();
}

/**
 * Velora was updated on the laptop (it reports a new version): this page - on the laptop or an installed phone app -
 * reloads itself at once, so it always runs the newest Velora. True when a reload was started.
 */
export async function checkUpdate() {
  const was = state.hello && state.hello.version;
  let now;
  try { now = (await get('/api/v1/hello')).version; } catch { return false; }
  if (!was || !now || now === was) return false;
  try { sessionStorage.setItem('velora.updated', now); } catch { }
  location.reload();
  return true;
}

/**
 * The manual "Check for updates" button (Settings): asks the laptop which Velora it runs now.
 * Resolves to { state: 'updating' | 'current' | 'unreachable', version }; 'updating' reloads this page into the new one
 * (and asks the browser to look for a newer service worker first, so an installed phone app gets the new files too).
 */
export async function checkUpdateNow() {
  const was = state.hello && state.hello.version;
  let now;
  try { now = (await get('/api/v1/hello', AbortSignal.timeout(8000))).version; } catch { return { state: 'unreachable', version: was }; }
  if (!now || !was || now === was) return { state: 'current', version: now || was };
  try { sessionStorage.setItem('velora.updated', now); } catch { }
  try { const reg = await navigator.serviceWorker.getRegistration(); if (reg) await reg.update(); } catch { }
  setTimeout(() => location.reload(), 600);
  return { state: 'updating', version: now };
}

let running = false;
export async function live() {
  if (running) return; running = true;
  await refresh();
  let v = state.status ? state.status.v : 0;
  // an installed app brought back to the front (maybe hours later) checks for an update first
  document.addEventListener('visibilitychange', () => { if (!document.hidden) checkUpdate(); });
  for (;;) {
    try {
      const e = await get('/api/v1/events?since=' + v);
      signal('online');                                                 // 5.0 lifecycle (passed on only when it changes)
      if (e.v !== v) { v = e.v; await refresh(); }
    } catch (err) {
      if (err.status === 401) { signal('session-ended'); location.reload(); return; }
      signal('offline');
      await new Promise(r => setTimeout(r, 3000));                      // Velora restarting (an update?): try again shortly
      if (await checkUpdate()) return;                                  // it came back as a newer Velora: reload into it
      await refresh();
    }
  }
}

export function folders() { return (state.status && state.status.host && state.status.host.folders) || []; }
export function folder(id) { return folders().find(f => f.id === id) || null; }
export function host() { return (state.status && state.status.host) || {}; }
export function isPhone() { return onPhone(); }
export function session() { return state.status ? state.status.session : state.hello && state.hello.session; }

/* activity read after a password is kept in this page's memory only, and forgotten after 10 minutes */
export function keepActivity(id, data) {
  state.activity.set(id, { data, at: Date.now() });
  setTimeout(() => { const a = state.activity.get(id); if (a && Date.now() - a.at >= 600000) { state.activity.delete(id); emit(); } }, 600000);
}
