/* Velora - views/settings/shared.js (5.0): what every Settings topic uses.
     row()      one setting: name, a line about it, its control
     seg()      a 2-3 way choice that applies at once (Theme, Motion, Text size - as in 4.x)
     the SAVE MANAGER: switches that wait for "Save changes" (look add-ons, gallery pages, tools). The unsaved choices are
     ONE draft shared by every card and every Save bar, kept outside render() so a live redraw never loses them; leaving
     Settings drops them (as in 4.5.2). Saving goes through the Settings Manager (core/prefs.js via ui.setPref). */
import { h } from '../../core/dom.js';
import { prefs, setPref, toast, choose } from '../../core/ui.js';
import { on } from '../../core/lifecycle.js';
import { guardLeave } from '../../core/router.js';
import { viewOn, modeKey, toolOn, toolKey } from '../../gallery/modes.js';

export function row(title, text, control) {
  return h('div.setting', h('div.what', h('b', title), h('span', text)), control || null);
}

export function refreshView() { dispatchEvent(new HashChangeEvent('hashchange')); }

/** A choice that applies at once (onPick may refuse by returning false). */
export function seg(key, opts, label, onPick) {
  const p = prefs();
  return h('div.seg', { role: 'group', 'aria-label': label }, opts.map(([v, t]) =>
    h('button', { type: 'button', 'aria-pressed': String((p[key] ?? opts[0][0]) === v), onclick: async () => {
      if (onPick && await onPick(v) === false) return;
      setPref(key, v); refreshView();
    } }, t)));
}

/* ---------- the Save manager ---------- */
const LOOKS = ['glacier', 'neon'];                                     // Theme Engine add-ons: the look of the whole app
let draft = {}, asking = false;
// 5.0: leaving Settings with switches not saved asks first (Save and leave / Leave without saving / Stay) - a bottom sheet
// on the phone, a box on the PC. The router asks this first (guardLeave); the Settings address stays while it asks.
guardLeave(e => {
  if (/^#\/settings/.test(location.hash)) return false;
  const from = e.oldURL ? new URL(e.oldURL).hash : '';
  if (!Object.keys(draft).length || !/^#\/settings/.test(from)) { draft = {}; return false; }
  const to = location.hash;
  history.replaceState(null, '', from);                               // the router does not leave yet
  if (asking) return true;
  asking = true;
  const n = Object.keys(draft).length;
  choose({ title: 'Leave without saving?', text: n === 1 ? 'You changed 1 switch that is not saved yet.' : 'You changed ' + n + ' switches that are not saved yet.',
    options: [{ value: 'save', label: 'Save and leave', icon: 'check' }, { value: 'leave', label: 'Leave without saving', icon: 'undo', danger: true }],
    cancel: 'Stay' }).then(v => {
    asking = false;
    if (v !== 'save' && v !== 'leave') return;                         // Stay (or the box was closed): nothing changes
    if (v === 'save') saveDraft(); else draft = {};
    history.replaceState(null, '', to);
    dispatchEvent(new HashChangeEvent('hashchange'));                  // now the router shows where you were going
  });
  return true;
});
on('locked', () => { draft = {}; });                                   // a lock never waits for a question
on('session-ended', () => { draft = {}; });

function saveDraft() {
  const n = Object.keys(draft).length;
  for (const id of Object.keys(draft)) setPref(keyOf(id), draft[id] ? 'on' : 'off');
  draft = {};
  toast(n === 1 ? 'Saved: 1 change.' : 'Saved: ' + n + ' changes.');
}

const cur = id => LOOKS.includes(id) ? prefs()[id] === 'on' : id.startsWith('tool:') ? toolOn(id.slice(5)) : viewOn(id);
const keyOf = id => LOOKS.includes(id) ? id : id.startsWith('tool:') ? toolKey(id.slice(5)) : modeKey(id);
const want = id => id in draft ? draft[id] : cur(id);
let rows = new Map(), bars = [];

/** Called at the start of every render: the old rows and bars are gone from the page. */
export function startRender() { rows = new Map(); bars = []; }

/** A switch that waits for Save: [id, name, what]. */
export function switchRow([id, name, what]) {
  const sw = h('button.sw', { type: 'button', role: 'switch', 'aria-label': name, onclick: () => {
    const next = !want(id);
    if (next === cur(id)) delete draft[id]; else draft[id] = next;      // switching it back = no change at all
    sync();
  } }, h('i'));
  const el = row(name, what + (id === 'orbit' ? ' Off until you switch it on.' : ''), sw);
  rows.set(id, [el, sw]);
  return el;
}

/** A Save / Discard bar; every bar saves the whole draft. */
export function saveBar() {
  const el = h('div.set-save'), msg = h('span.set-msg', { role: 'status', 'aria-live': 'polite' });
  const discard = h('button.btn.sm.ghost', { type: 'button', onclick: () => { draft = {}; sync(); } }, 'Discard');
  const save = h('button.btn.sm.primary', { type: 'button', onclick: () => { saveDraft(); refreshView(); } }, 'Save changes');
  el.append(save, discard, msg); bars.push({ el, msg, save, discard });
  return el;
}

/** Brings every switch and bar up to date with the draft. */
export function sync() {
  for (const [id, [r, sw]] of rows) {
    const on = want(id), changed = id in draft;
    sw.setAttribute('aria-checked', String(on)); sw.classList.toggle('changed', changed); r.classList.toggle('changed', changed);
  }
  const n = Object.keys(draft).length;
  for (const b of bars) {
    b.msg.textContent = n ? (n === 1 ? '1 change not saved yet' : n + ' changes not saved yet') : 'Everything is saved';
    b.el.classList.toggle('dirty', n > 0); b.save.disabled = b.discard.disabled = !n;
  }
  // 5.1.1: the topic list's badges follow at once (Discard, a switch turned back)
  for (const el of document.querySelectorAll('.set-badge[data-for]')) { const k = unsaved(el.dataset.for); el.textContent = String(k); el.hidden = !k; }
}

/** How many changes are waiting (for the topic list's badge); with a topic: only that topic's (look = the add-ons, gallery = the rest). */
export function unsaved(topic) {
  const ids = Object.keys(draft);
  return topic === 'look' ? ids.filter(id => LOOKS.includes(id)).length : topic === 'gallery' ? ids.filter(id => !LOOKS.includes(id)).length : ids.length;
}
