/* Velora - js/core/dialogs.js (5.0 step 3b): ONE dialog system for the whole app, PC and phone.
   Every box (question, choice, typing, waiting for the Velora window, the keys list, the phone's password sheet) goes
   through show(): the same look, focus kept inside, Escape closes, focus goes back to where it was.
   PC: a box in the middle of the screen. Phone (or a narrow window): a sheet that rises from the bottom, big buttons at
   thumb height; swipe it down, tap outside or press the phone's Back to close it.
   A box that MUST be answered (waiting for the Velora window) has no handle and cannot be swiped or tapped away.
   Security: locking (lock-out of the gallery, the session ending, the page closing) or folders being locked (panic key,
   Lock all, auto-lock) closes EVERY open box at once and clears anything typed in it first.
   ui.js keeps exporting confirm(), trapFocus() and nativeAsk(), so no caller had to change. */
import { h, icon } from './dom.js';
import { on } from './lifecycle.js';
import { subscribe, folders } from './store.js';

const boxes = new Set();          // the boxes on screen now: { dlg, scrim, dismiss(reason) }
let watchers = 0, lockCloses = 0;
const FOCUSABLE = 'button, [href], input, select, textarea, [tabindex]:not([tabindex="-1"])';
const asSheet = () => matchMedia('(max-width: 760px)').matches;

/** Keeps Tab inside a box; Escape calls onEsc. Returns a function that gives focus back to where it was. */
export function trap(box, onEsc) {
  const before = document.activeElement;
  const focusables = () => [...box.querySelectorAll(FOCUSABLE)].filter(e => !e.disabled && e.offsetParent !== null);
  box.addEventListener('keydown', e => {
    if (e.key === 'Escape' && onEsc) { e.preventDefault(); e.stopPropagation(); onEsc(); }
    if (e.key !== 'Tab') return;
    const f = focusables(); if (!f.length) return;
    if (e.shiftKey && document.activeElement === f[0]) { e.preventDefault(); f[f.length - 1].focus(); }
    else if (!e.shiftKey && document.activeElement === f[f.length - 1]) { e.preventDefault(); f[0].focus(); }
  });
  return () => { if (before && before.focus && document.contains(before)) before.focus({ preventScroll: true }); };
}

/**
 * Puts a box on screen. dlg: the box's content element (gets the .dialog look).
 * opts: onDismiss(reason) - called for Escape / outside tap / swipe / Back / lock (reason 'lock'); default: just close
 *       mustAnswer - no handle, no Escape / swipe / outside tap / Back (a lock still closes it)
 *       focus - the element to focus first (default: the first button or field)
 * Returns { dlg, scrim, close() }.
 */
export function show(dlg, { onDismiss = null, mustAnswer = false, focus = null } = {}) {
  dlg.classList.add('dialog');
  dlg.setAttribute('role', dlg.getAttribute('role') || 'dialog');
  dlg.setAttribute('aria-modal', 'true');
  if (!mustAnswer) dlg.prepend(h('div.grab', { 'aria-hidden': 'true' }));
  const scrim = h('div.scrim' + (mustAnswer ? '.must' : ''), { onpointerdown: e => { downOnScrim = e.target === scrim; },
    onclick: e => { if (e.target === scrim && downOnScrim && !mustAnswer) dismiss('outside'); } }, dlg);
  let downOnScrim = false, closed = false, watcher = null, unKeyboard = null;
  const entry = { dlg, scrim, dismiss: r => dismiss(r) };

  function close() {
    if (closed) return; closed = true;
    boxes.delete(entry);
    if (watcher) { try { watcher.destroy(); } catch { /* */ } watcher = null; watchers--; }
    if (unKeyboard) unKeyboard();
    scrim.remove();
    restore();
  }
  function dismiss(reason) {
    if (closed) return;
    if (reason === 'lock') {                                         // security: nothing typed stays on the page
      for (const i of dlg.querySelectorAll('input, textarea')) i.value = '';
      lockCloses++;
      try { if (onDismiss) onDismiss('lock'); } finally { close(); }
      return;
    }
    if (mustAnswer) return;
    if (onDismiss) onDismiss(reason); else close();
  }

  // the phone's Back button (and Escape) - a CloseWatcher closes the box without leaving the page
  const watch = () => {
    if (!('CloseWatcher' in window) || closed) return;
    try {
      watcher = new window.CloseWatcher(); watchers++;
      watcher.onclose = () => { watcher = null; watchers--; if (closed) return; if (mustAnswer) watch(); else dismiss('back'); };
    } catch { watcher = null; }
  };

  // swipe the sheet down to close it (phone / narrow window only; never a box that must be answered)
  if (!mustAnswer) {
    dlg.addEventListener('pointerdown', e => {
      if (!asSheet() || e.button > 0) return;
      const fromTop = e.clientY - dlg.getBoundingClientRect().top;
      if (e.target.closest('button, a, input, select, textarea, label, [role=switch]') && fromTop > 40) return;
      if (dlg.scrollTop > 0 && fromTop > 40) return;               // a long sheet scrolls first
      const y0 = e.clientY; let dy = 0;
      dlg.style.transition = 'none';
      const move = ev => { dy = Math.max(0, ev.clientY - y0); dlg.style.transform = dy ? 'translateY(' + dy + 'px)' : ''; };
      const up = () => {
        dlg.removeEventListener('pointermove', move); dlg.removeEventListener('pointerup', up); dlg.removeEventListener('pointercancel', up);
        dlg.style.transition = '';
        if (dy > Math.min(110, dlg.offsetHeight * .28)) dismiss('swipe'); else dlg.style.transform = '';
      };
      try { dlg.setPointerCapture(e.pointerId); } catch { /* */ }
      dlg.addEventListener('pointermove', move); dlg.addEventListener('pointerup', up); dlg.addEventListener('pointercancel', up);
    });
  }

  document.body.append(scrim);
  boxes.add(entry);
  const restore = trap(dlg, mustAnswer ? null : () => dismiss('escape'));
  // a short sheet does not scroll: the whole sheet can be dragged; a long one only by its handle (the rest scrolls)
  if (dlg.scrollHeight <= dlg.clientHeight + 1) dlg.classList.add('drag-all');
  watch();
  // 5.2.2: the phone keyboard. The page asks the browser to shrink when it opens (index.html interactive-widget);
  // where a browser ignores that, the box is lifted by the part of the screen the keyboard covers, so the field stays in view.
  unKeyboard = followKeyboard(scrim, dlg);
  const first = focus || dlg.querySelector('input:not([type=hidden]), .actions .btn.primary, .actions .btn.danger, button, [href]');
  if (first) first.focus({ preventScroll: true }); else { dlg.tabIndex = -1; dlg.focus({ preventScroll: true }); }
  return { dlg, scrim, close };
}

let uid = 0;
const ids = () => 'dlg-' + (++uid);

/** confirm({ title, text, ok, cancel, danger }) -> Promise<boolean> (the same as 4.x). */
/* 6.0 (WP-30): twoStep: true - the red button stays off for two seconds with a countdown, so a hurried tap can never remove or sign out by accident. */
export function confirm({ title, text, ok = 'OK', cancel = 'Cancel', danger = false, twoStep = false }) {
  return new Promise(resolve => {
    const t = ids();
    let box;
    const done = v => { box.close(); resolve(v); };
    const okBtn = h('button.btn' + (danger ? '.danger' : '.primary'), { type: 'button', onclick: () => done(true) }, ok);
    const dlg = h('div', { 'aria-labelledby': t },
      h('h2', { id: t }, title), text ? h('p.muted', text) : null,
      h('div.actions', h('button.btn.ghost', { type: 'button', onclick: () => done(false) }, cancel), okBtn));
    if (twoStep) {
      let left = 2; okBtn.disabled = true; okBtn.textContent = ok + ' (' + left + ')';
      const tm = setInterval(() => { left--; if (left <= 0) { clearInterval(tm); okBtn.disabled = false; okBtn.textContent = ok; } else okBtn.textContent = ok + ' (' + left + ')'; }, 1000);
      const stop = () => clearInterval(tm); okBtn.addEventListener('click', stop); dlg.addEventListener('remove', stop);
    }
    box = show(dlg, { onDismiss: () => done(false), focus: okBtn });
  });
}

/**
 * choose({ title, text, options: [{ value, label, hint, icon, danger }], cancel }) -> Promise<value | null>
 * A list of choices (a sheet of big rows on the phone).
 */
export function choose({ title, text, options, cancel = 'Cancel' }) {
  return new Promise(resolve => {
    const t = ids();
    let box;
    const done = v => { box.close(); resolve(v); };
    const dlg = h('div.choose', { 'aria-labelledby': t },
      h('h2', { id: t }, title), text ? h('p.muted', text) : null,
      h('div.opts', { role: 'group', 'aria-labelledby': t }, options.map(o =>
        h('button.opt' + (o.danger ? '.danger' : ''), { type: 'button', 'data-value': String(o.value), onclick: () => done(o.value) },
          o.icon ? icon(o.icon) : null, h('span', h('b', o.label), o.hint ? h('small', o.hint) : null), icon('chevron', 'go')))),
      h('div.actions', h('button.btn.ghost', { type: 'button', onclick: () => done(null) }, cancel)));
    box = show(dlg, { onDismiss: () => done(null), focus: dlg.querySelector('.opt') });
  });
}

/** input({ title, text, label, value, ok, max }) -> Promise<string | null> (null = cancelled; the text is trimmed). */
export function input({ title, text, label, value = '', ok = 'Save', cancel = 'Cancel', max = 60 }) {
  return new Promise(resolve => {
    const t = ids();
    let box;
    const field = h('input', { type: 'text', value, maxlength: String(max), 'aria-label': label || title, autocomplete: 'off', spellcheck: 'false', enterkeyhint: 'done' });
    const done = v => { box.close(); resolve(v); };
    const form = h('form', { onsubmit: e => { e.preventDefault(); const v = field.value.trim(); if (v) done(v); else field.focus(); } },
      h('h2', { id: t }, title), text ? h('p.muted', text) : null,
      h('div.field', { style: { marginTop: '14px' } }, field),
      h('div.actions', h('button.btn.ghost', { type: 'button', onclick: () => done(null) }, cancel), h('button.btn.primary', { type: 'submit' }, ok)));
    box = show(h('div', { 'aria-labelledby': t }, form), { onDismiss: () => done(null), focus: field });
    field.select();
  });
}

/** Closes every open box (and clears what was typed in it). */
export function closeAll(reason = 'lock') { for (const b of [...boxes]) b.dismiss(reason); }

/** For tests and diagnostics: how many boxes are open, closed by a lock, and Back-button watchers in use. */
function followKeyboard(scrim, dlg) {
  const vv = window.visualViewport;
  if (!vv) return null;
  const fit = () => {
    const covered = Math.max(0, Math.round(window.innerHeight - vv.height - vv.offsetTop));
    scrim.style.bottom = covered > 40 ? covered + 'px' : '';
    dlg.style.maxHeight = covered > 40 ? Math.round(vv.height * .94) + 'px' : '';
    const f = document.activeElement;
    if (covered > 40 && f && dlg.contains(f) && f.matches('input, textarea')) f.scrollIntoView({ block: 'center' });
  };
  vv.addEventListener('resize', fit); vv.addEventListener('scroll', fit);
  return () => { vv.removeEventListener('resize', fit); vv.removeEventListener('scroll', fit); };
}

export function stats() { return { open: boxes.size, lockCloses, watchers, sheet: asSheet() }; }

// security: a lock closes every box at once
for (const n of ['locked', 'session-ended', 'shutdown']) on(n, () => closeAll('lock'));
// ... and so does a folder being locked (panic key, Lock all, auto-lock), on the PC and on the phone
let openBefore = -1;
subscribe(() => {
  const n = folders().filter(f => f.state === 'open').length;
  if (openBefore > 0 && n < openBefore && boxes.size) closeAll('lock');
  openBefore = n;
});
