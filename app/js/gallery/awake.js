/* Velora - js/gallery/awake.js (4.5.5): keep the screen from going dark while photos are playing by themselves (a slideshow, the reel).
   A phone dims and locks after a short while with no touch - bad for a slideshow. Several callers can ask at once; the screen is let go when the last one is done.
   Not every browser has this; where it is missing (or refused) nothing happens and the slideshow plays as before. */
import { toolOn } from './modes.js';
let lock = null, wanted = 0;

async function take() {
  try {
    if (!wanted || lock || !navigator.wakeLock || document.visibilityState !== 'visible' || !toolOn('awake')) return;      // the owner can switch it off (Settings -> Gallery)
    const l = await navigator.wakeLock.request('screen');
    if (!wanted) { l.release().catch(() => { }); return; }                 // everybody finished while we were waiting
    lock = l; l.addEventListener('release', () => { if (lock === l) lock = null; });
  } catch { lock = null; }
}
document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') take(); });   // the browser lets go when the page is hidden

/** Ask to keep the screen on. Returns the function to call when done (calling it twice is harmless). */
export function keepAwake() {
  let done = false;
  wanted++; take();
  return () => {
    if (done) return; done = true;
    if (--wanted <= 0) { wanted = 0; const l = lock; lock = null; if (l) l.release().catch(() => { }); }
  };
}
export const awakeState = () => ({ wanted, held: !!lock });   // for the tests
