/* Velora - js/core/lock.js (5.0 step 3b): the two ways to lock, in one place for every button that locks.
   Locking is always ONE tap - no question in the way (the faster the better when someone walks in).
   lockAll(): the PC - every folder at once (the same as the panic key).
   lockOpen(): a phone - the folders open for this phone (the only lock the laptop accepts from a phone). */
import { post } from './api.js';
import { folders, isPhone } from './store.js';
import { toast } from './ui.js';

export async function lockAll() {
  if (isPhone()) return lockOpen();                                  // the laptop refuses lock-all from a phone (by design)
  try { await post('/api/v1/lock-all'); toast('Everything is locked.'); } catch (e) { toast(e.message, true); }
}

export async function lockOpen() {
  const open = folders().filter(f => f.state === 'open');
  if (!open.length) { toast('Nothing is open.'); return; }
  try { for (const f of open) await post('/api/v1/folders/' + f.id + '/lock'); if (navigator.vibrate) navigator.vibrate([14, 50, 14]); toast(open.map(f => f.name).join(', ') + ' locked.'); }   // 4.5.5: two short buzzes = locked
  catch (e) { toast(e.message, true); }
}
