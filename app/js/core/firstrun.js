/* Velora - js/core/firstrun.js (6.0, WP-33): the one-time question on a new device ("how lively should Velora be?") and the shortcut
   card (press ? in the viewer or the gallery). The answer is only the Animation level preference stored on this device; the card is
   plain text. Nothing is sent anywhere. */
import { onPhone } from './env.js';
import { choose } from './dialogs.js';
import { show } from './dialogs.js';
import { h } from './dom.js';
import * as Prefs from './prefs.js';

const KEY = 'velora.firstrun';

export async function askOnce() {
  try { if (localStorage.getItem(KEY)) return; } catch { return; }
  if (document.querySelector('.scrim')) return;                         // never over a password box
  const phone = onPhone();
  const v = await choose({ title: 'How lively should Velora be?', text: 'You can change this any time in Settings → Look.', cancel: 'Decide later', options: [
    { value: 'full', label: 'Full', hint: phone ? 'All effects (uses more battery)' : 'All effects' },
    { value: 'gentle', label: 'Gentle', hint: 'Fewer, softer effects' },
    { value: 'off', label: 'Off', hint: 'No extra effects at all' }] });
  try { localStorage.setItem(KEY, '1'); } catch { }
  if (v) Prefs.set('anim', v);
}

const ROWS = [['← →', 'Previous / next photo'], ['Space', 'Play or pause'], ['F', 'Full screen'], ['I', 'Photo info'], ['D', 'Save the original'], ['1 – 9', 'A Look'], ['Esc', 'Close'], ['?', 'This card']];
export function shortcuts() {
  if (document.querySelector('.kb-card')) return;
  const box = show(h('div.kb-card', { 'aria-label': 'Keyboard shortcuts' }, h('h2', 'Keyboard shortcuts'),
    h('dl.kb-list', ROWS.map(([k, t]) => [h('dt', h('kbd', k)), h('dd', t)])), h('div.actions', h('button.btn.primary', { type: 'button', onclick: () => box.close() }, 'Close'))), {});
}
export function listen() {
  addEventListener('keydown', e => {
    if (e.key !== '?' || e.ctrlKey || e.metaKey || /^(input|textarea|select)$/i.test((e.target && e.target.tagName) || '')) return;
    // the gallery's own list of keys (core/keys.js) answers '?' first; this card is for the pages that have no list of their own
    setTimeout(() => { if (!document.querySelector('.scrim, .viewer, .reel, .st-view')) shortcuts(); }, 0);
  });
}
