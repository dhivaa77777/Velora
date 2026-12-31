/* Velora - js/gallery/booksong.js (7.6.3): SAVED STORY SOUNDTRACKS. A person's own Memory Book can remember one song from
   "My songs" as its soundtrack, so the same one plays each time that book is opened again. Saved in the folder's own
   .velora\booksong.txt (laptop and phone both see it) through /api/book-song; arrives inside /api/library as
   S.lib.booksongs = [[museName, trackId], ...]. The "everyone" random book has no stable identity (a fresh shuffle every
   open) so it is never offered a saved soundtrack - only a named person's own book is. */
import { post } from '../core/api.js';
import { S } from './lib.js';

let M = null, built = null;
function get() {
  if (M && built === S.lib) return M;
  M = new Map(); built = S.lib;
  for (const e of (S.lib && S.lib.booksongs) || []) M.set(e[0], e[1]);
  return M;
}

/** The saved track id for this person's book, or '' if none chosen. */
export const songFor = muse => (muse && get().get(muse)) || '';

/** Saves (trackId) or clears (trackId '') this person's book soundtrack. The page shows it at once; the laptop keeps it. */
export async function setSongFor(muse, trackId) {
  if (!muse) return false;
  const was = get().get(muse);
  if (trackId) get().set(muse, trackId); else get().delete(muse);
  try { await post('/api/book-song', { muse, track: trackId || '' }); return true; }
  catch (e) { if (was) get().set(muse, was); else get().delete(muse); throw e; }
}
