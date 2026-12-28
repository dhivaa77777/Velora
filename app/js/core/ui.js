/* Velora - js/core/ui.js: toasts, dialogs (focus trapped, focus returned), the "answer the Velora window" overlay,
   and appearance preferences (theme, motion, text size - kept on this device only). */
import { h, mark } from './dom.js';
import { ask } from './api.js';
import * as Prefs from './prefs.js';
import * as Theme from './theme.js';
import * as Dialogs from './dialogs.js';

/* ---------- toasts ---------- */
let toasts;
export function toast(text, bad) {
  if (!toasts) { toasts = h('div.toasts', { role: 'status', 'aria-live': 'polite' }); document.body.append(toasts); }
  for (const o of [...toasts.children]) if (o.textContent === text) o.remove();   // the same words are not stacked up
  const t = h('div.toast' + (bad ? '.bad' : ''), text);
  toasts.append(t);
  setTimeout(() => t.remove(), bad ? 6500 : 3800);
}

/* ---------- dialogs ---------- */
// 5.0: one dialog system (core/dialogs.js) - a box on the PC, a bottom sheet on the phone. These names stay for every caller.
export { confirm, choose, input } from './dialogs.js';

/** Keeps Tab inside a dialog and Escape closes it; returns a function that gives focus back. */
export function trapFocus(box, onEsc) { const restore = Dialogs.trap(box, onEsc); const f = box.querySelector('button, [href], input'); if (f) f.focus(); return restore; }

/* ---------- native questions ---------- */
const WAIT_TEXT = {
  open: 'Type the password in the Velora window.',
  session: 'Answer the question in the Velora window on this PC.',
  activity: 'Type the password in the Velora window to show the activity.',
  remove: 'Confirm in the Velora window. Nothing inside the folder is deleted.',
  protect: 'Follow the steps in the Velora window.',
  'music-add': 'Choose the folder with your songs in the Velora window. Nothing is copied or changed.',
  'atelier-folder': 'Choose the folder for your video in the Velora window.',
  'rejector-unblock': 'Type an Open password in the Velora window to let Velora use this network again.',
  'home-mark': 'Answer in the Velora window: is this your home network? Only you can say Yes, on this PC.'
};

/** Shows the waiting overlay while Velora's native window is open; resolves to the answer. */
export async function nativeAsk(kind, folder, label, extra) {
  const dlg = h('div.waiting', { 'aria-labelledby': 'w-t', tabindex: '-1' },
    mark('locked'), h('h2#w-t', label || 'Over to Velora'), h('p.muted', WAIT_TEXT[kind] || 'Answer in the Velora window that just opened.'),
    h('p.small.muted', { style: { marginTop: '12px' } }, 'Passwords are only ever typed into Velora’s own windows, never into this page.'));
  const box = Dialogs.show(dlg, { mustAnswer: true, focus: dlg });       // must be answered in the Velora window: no Escape, no tap-away
  try {
    const a = await ask(kind, folder, extra);
    if (a.state === 'busy') toast(a.message, true);
    else if (a.state === 'error') toast(a.message || 'That did not work.', true);
    else if (a.state === 'refused' && a.message) toast(a.message, true);
    return a;
  } catch (e) {
    toast(e.message, true);
    return { state: 'error', message: e.message };
  } finally { box.close(); }
}

/* ---------- appearance (this device only) ---------- */
// 5.0: reading, checking and saving live in the Settings Manager (core/prefs.js); these two names stay for every caller.
export function prefs() { return Prefs.all(); }
export function setPref(k, v) { applyPrefs(Prefs.set(k, v)); }
/** Puts the look on the page - 5.0: the Theme Engine (core/theme.js) does it; this name stays for every caller. */
export function applyPrefs(p = prefs()) { return Theme.apply(p); }
