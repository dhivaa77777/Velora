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
import { featOn, featKey, serverSide } from '../../core/features.js';
import { post } from '../../core/api.js';                 // 6.0 WP-80: the switch registry

export function row(title, text, control, find) {
  return h('div.setting', find ? { 'data-find': find } : null, h('div.what', h('b', title), h('span', brief(text))), control || null);
}

/** 7.3.0 (owner: "everything is too much wordy"): a long line shows its first sentence; "More" opens the rest - nothing is lost. */
export function brief(text) {
  if (typeof text !== 'string' || text.length <= 90) return text;
  const end = /[.!?][”"’)]?(?=\s+[A-Z“‘(])/g;
  let m;
  while ((m = end.exec(text))) {
    const cut = m.index + m[0].length;
    if (cut < 20) continue;                                             // ("Off." alone says too little)
    if (text.length - cut < 30) break;
    const rest = h('span', { hidden: true }, text.slice(cut));
    const more = h('button.more', { type: 'button', 'aria-expanded': 'false', onclick: ev => {
      ev.stopPropagation(); rest.hidden = !rest.hidden;
      more.textContent = rest.hidden ? 'More' : 'Less'; more.setAttribute('aria-expanded', String(!rest.hidden));
    } }, 'More');
    return [text.slice(0, cut), rest, ' ', more];
  }
  return text;
}

export function refreshView() { dispatchEvent(new HashChangeEvent('hashchange')); }

/** A choice that applies at once (onPick may refuse by returning false). */
export function seg(key, opts, label, onPick, dflt) {
  const p = prefs();
  return h('div.seg', { role: 'group', 'aria-label': label }, opts.map(([v, t]) =>
    h('button', { type: 'button', 'aria-pressed': String((p[key] ?? dflt ?? opts[0][0]) === v), onclick: async () => {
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
  for (const id of Object.keys(draft)) {
    if (id.startsWith('feat:') && serverSide(id.slice(5))) {            // 6.0: the laptop keeps the protection switches itself
      post('/api/v1/protect-options', { id: id.slice(5), on: draft[id] ? '1' : '0' }).catch(e => toast((e && e.message) || 'That protection setting could not be saved.', true));
      continue;
    }
    setPref(keyOf(id), draft[id] ? 'on' : 'off');
  }
  draft = {};
  toast(n === 1 ? 'Saved: 1 change.' : 'Saved: ' + n + ' changes.');
}

const cur = id => LOOKS.includes(id) ? prefs()[id] === 'on' : id.startsWith('feat:') ? featOn(id.slice(5)) : id.startsWith('tool:') ? toolOn(id.slice(5)) : viewOn(id);
const keyOf = id => LOOKS.includes(id) ? id : id.startsWith('feat:') ? featKey(id.slice(5)) : id.startsWith('tool:') ? toolKey(id.slice(5)) : modeKey(id);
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
  el.dataset.find = id;                                                // 6.0: Settings search jumps to this row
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

/* ---------- 6.0: the search box jumps to a row (it opens a folded group first and lets the row glow for a moment) ---------- */
let target = null;
export function jumpTo(id) { target = id; }
export function applyJump() {
  if (!target) return;
  const id = target; target = null;
  const el = document.querySelector('[data-find="' + CSS.escape(id) + '"]');
  if (!el) return;
  for (let d = el.closest('details'); d; d = d.parentElement && d.parentElement.closest('details')) d.open = true;
  el.scrollIntoView({ block: 'center', behavior: 'auto' });
  el.classList.add('found'); setTimeout(() => el.classList.remove('found'), 2400);
}
