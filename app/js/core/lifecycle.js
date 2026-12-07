/* Velora - js/core/lifecycle.js (5.0): one set of app-wide notices that every module can listen to.
   SECURITY: this file never DECIDES anything. The Helper and the server decide when a folder is locked, a session ends or
   a phone is refused; this page only learns it (the /events long-poll, the 5 s /api/ping, any 401 answer) and passes it on
   here, so the Image Hub, the Task Manager and the pages can clean up at once.
     locked        a folder's photos must leave the page now   { reason: 'ping-401' | 'ping-missed' | 'library-401' | ... }
     session-ended the session is over (the page goes back to the door)
     hidden/visible the page left / came back to the screen (screen off, app in the background, other tab)
     shutdown      the page is being closed or replaced
     offline/online the laptop could not be / can again be reached
     opened        a folder's library was read (photos may be fetched again)      reset  another folder replaced it
   generation() goes up on every "locked" and "session-ended": work that started before (a download, a decode) compares
   its number when it finishes and throws its answer away if it changed, so nothing can fill the page again after a lock. */

const listeners = new Map();
let gen = 1, hidden = typeof document !== 'undefined' && document.hidden, online = true;
const counts = Object.create(null);

/** Listen to one notice ('*' = every notice: fn(name, detail)). Returns a function that stops listening. */
export function on(name, fn) {
  if (!listeners.has(name)) listeners.set(name, new Set());
  listeners.get(name).add(fn);
  return () => listeners.get(name).delete(fn);
}

/** Passes a notice on. Only the modules that LEARN of an event call this (lib.js, store.js, this file). */
export function signal(name, detail = {}) {
  if (name === 'locked' || name === 'session-ended') gen++;
  if (name === 'offline') { if (!online) return; online = false; }
  if (name === 'online') { if (online) return; online = true; }
  counts[name] = (counts[name] || 0) + 1;
  for (const fn of [...(listeners.get(name) || [])]) { try { fn(detail); } catch (e) { console.error(e); } }
  for (const fn of [...(listeners.get('*') || [])]) { try { fn(name, detail); } catch (e) { console.error(e); } }
}

/** The current generation number (see the top of this file). */
export function generation() { return gen; }
/** True while the work that started at generation g may still show its result. */
export function current(g) { return g === gen; }
export function isHidden() { return hidden; }
export function isOnline() { return online; }
/** How often each notice was passed on (counts only; for diagnostics and tests). */
export function stats() { return Object.assign({}, counts, { generation: gen }); }

if (typeof document !== 'undefined') {
  document.addEventListener('visibilitychange', () => { if (document.hidden === hidden) return; hidden = document.hidden; signal(hidden ? 'hidden' : 'visible'); });
  // a page kept in the browser's back/forward memory (persisted) is not closed: it comes back as it was
  addEventListener('pagehide', e => { if (!e.persisted) signal('shutdown'); });
}
