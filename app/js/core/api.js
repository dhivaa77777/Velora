/* Velora - js/core/api.js: the only place that talks to Velora's local server (/api/v1). Every change is a POST from
   this page's own origin with the X-Velora header; anything that needs a password is ASKED (a native Velora window
   appears) - this page never sees a password. */

const HEAD = { 'X-Velora': '1', 'X-Muse': '1' };

export class ApiError extends Error {
  constructor(status, message) { super(message); this.status = status; }
}

async function read(r) {
  let data = null;
  try { data = await r.json(); } catch { data = null; }
  if (!r.ok) throw new ApiError(r.status, (data && data.error) || (r.status === 401 ? 'Velora is locked.' : 'Something went wrong (' + r.status + ').'));
  return data;
}

export async function get(path, signal) {
  const r = await fetch(path, { credentials: 'same-origin', cache: 'no-store', signal });
  return read(r);
}

export async function post(path, params) {
  const q = params ? '?' + new URLSearchParams(params).toString() : '';
  const r = await fetch(path + q, { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: HEAD });
  return read(r);
}

/**
 * Asks Velora to show one of its native windows and waits for your answer there.
 * kind: open | explorer | browse | options | password | recovery | kit | activity | remove | protect | settings | session
 * Resolves to { state: 'allowed' | 'refused' | 'cancelled' | 'error' | 'busy', message, data, enter }.
 */
export async function ask(kind, folder, extra) {
  const params = { kind };
  if (folder) params.folder = folder;
  if (extra) Object.assign(params, extra);                      // 6.8.6: e.g. { entry } for rejector-unblock
  const q = '?' + new URLSearchParams(params).toString();
  const r = await fetch('/api/v1/prompts' + q, { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: HEAD });
  let first = null;
  try { first = await r.json(); } catch { /* */ }
  if (r.status === 409 || r.status === 429) return { state: 'busy', message: (first && first.error) || 'Velora is busy.' };
  if (!r.ok) throw new ApiError(r.status, (first && first.error) || 'Velora could not ask (' + r.status + ').');
  if (first.state && first.state !== 'waiting') return first;
  const secret = first.secret ? '&secret=' + encodeURIComponent(first.secret) : '';
  for (let i = 0; i < 60; i++) {                                         // up to ~25 minutes of patience
    const a = await get('/api/v1/prompts/' + first.id + '?wait=25' + secret);
    if (a.state !== 'waiting') return a;
  }
  return { state: 'cancelled', message: 'No answer.' };
}
