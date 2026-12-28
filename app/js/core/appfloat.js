/* Velora - js/core/appfloat.js (7.2.0): inside the Android app only - the floating window (picture in picture). Off unless the owner switched it
   on in Settings > This phone. The app is told when a photo or a slideshow is on screen; pressing Home then keeps it in a small window.
   The window shows the picture only (css: html.in-pip). A locked folder empties the screens as always, so nothing of it stays floating. */
import { prefs } from './ui.js';
import { onChange } from './prefs.js';

export function start() {
  const bridge = window.VeloraApp;
  if (!bridge || !bridge.setFloat) return;
  let last = '', due = 0;
  const tell = () => {
    due = 0;
    const wanted = prefs().app_float === 'on', possible = !!document.querySelector('.viewer, .reel');
    const now = wanted + '|' + possible;
    if (now !== last) { last = now; bridge.setFloat(wanted, possible); }
  };
  const soon = () => { if (!due) due = setTimeout(tell, 200); };
  new MutationObserver(soon).observe(document.body, { childList: true, subtree: true });
  onChange(soon);
  tell();
}
