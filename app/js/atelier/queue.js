/* Velora - atelier/queue.js (7.3.0, owner): the Atelier queue agent. It starts in stages, so nothing costs anything before it is wanted:
     1. Velora opens      only this: the list of photos waiting. No engine is loaded, nothing is drawn.
     2. you enter Atelier  the drawing engine is loaded and stands by (views/atelier.js).
     3. you go inside      and press "Make the videos": only now does the graphics card work, one video after another.
   Leaving Atelier stops the work; the list waits. The list is kept in memory only, and goes when the folder locks.
   7.5.0 (owner): the queue saves nothing by itself. A video it has made waits in `ready`, in memory only, until you press Save. */
import { state, subscribe } from '../core/store.js';

export const waiting = [];                                     // { who, key, style }
const openNow = () => (state.status && state.status.gallery) || null;
let folder = openNow();

export const has = key => waiting.some(x => x.key === key);
export const add = item => { if (!has(item.key)) waiting.push(item); };
export const drop = key => { const i = waiting.findIndex(x => x.key === key); if (i >= 0) waiting.splice(i, 1); };
export const empty = () => { waiting.length = 0; };
export const ready = [];                                       // made, not saved unless asked: { who, style, blob, still, saved, sent }
export const unsaved = () => ready.filter(v => !v.saved && !v.sent).length;
/** The saved painting made from this photo this session, or null. In memory only - gone once the folder locks, same as the rest of this list. */
export const savedFrom = key => ready.find(v => v.key === key && v.saved) || null;

subscribe(() => {
  const host = state.status && state.status.host;              // a made video goes when the folder its photo is in is no longer open
  if (host && host.folders) for (let i = ready.length - 1; i >= 0; i--) if (!host.folders.some(f => f.id === ready[i].from && f.state === 'open') && ready[i].from !== openNow()) ready.splice(i, 1);
  const now = openNow();
  if (now === folder) return;
  if (folder) empty();                                         // the folder locked, or another one was opened
  folder = now;
});
