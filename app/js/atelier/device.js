/* Velora - atelier/device.js (7.6.0, owner): how fine to paint. The laptop's window always paints at full size; a phone is looked
   at and given what it can carry, so there is nothing to set. If the phone's graphics chip gives up, it goes one step down and paints
   again.
     sheet  the long side of the painting and its video
     look   the long side of the copy the strokes are planned from
     seek   the long side of the grey copy the faces are looked for in */
import { isPhone } from '../core/store.js';

const LEVELS = [{ sheet: 960, look: 800, seek: 1400 }, { sheet: 1280, look: 950, seek: 1800 }, { sheet: 1600, look: 1100, seek: 2200 }];
let down = 0;

/** Which of the three a machine with this much memory (GB, as the browser rounds it) and this many cores gets. */
export const step = (memory, cores) => (memory >= 6 && cores >= 8 ? 2 : memory >= 4 ? 1 : 0);

export function level() {
  if (!isPhone()) return LEVELS[2];
  // a browser that does not say (iPhone) gets the middle one
  return LEVELS[Math.max(0, step(navigator.deviceMemory || 4, navigator.hardwareConcurrency || 4) - down)];
}

/** The chip stopped the drawing. True: there is a lighter step to try. */
export function stepDown() {
  if (!isPhone() || level() === LEVELS[0]) return false;
  down++;
  return true;
}
