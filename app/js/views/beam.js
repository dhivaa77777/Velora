/* Velora - views/beam.js (6.3): BEAM. Send any file between the phone and the laptop over the hotspot.
   One page for both devices:
     laptop  switch state, the Inbox, "Send files to a phone", the transfers (live), program files held aside, the history.
     phone   "Send files to the laptop" (any file, many at once), what the laptop offers, the transfers (live), the link check.
   Everything shown comes from the laptop's own status (core/beam.js polls it quickly while something moves). The page
   updates its cards in place, so a button is never replaced under a finger. Nothing about a file is kept in this page.
   6.5: a transfer that is finished leaves the live list at once - on the laptop it lands in the History, on the phone in a
   compact "Finished" list - and a short message says so. The laptop page takes files by drag and drop too (Velora's own
   window hands over the real paths; the same checks as "Choose files" apply). */
import { h, icon } from '../core/dom.js';
import { isPhone } from '../core/store.js';
import { get } from '../core/api.js';
import { toast, confirm, nativeAsk } from '../core/ui.js';
import { choose, show } from '../core/dialogs.js';
import { onLeave } from '../core/router.js';
import * as B from '../core/beam.js';

const hidden = new Set(JSON.parse(sessionStorage.getItem('velora.beamHidden') || '[]'));   // finished cards the phone dismissed (this visit only)
const hide = id => { hidden.add(id); try { sessionStorage.setItem('velora.beamHidden', JSON.stringify([...hidden].slice(-50))); } catch { } };

/** "just now", "5 min ago", "Today 14:20", "12 Dec 14:20" */
function ago(ms) {
  if (!(ms > 0)) return '';
  const d = Date.now() - ms, t = new Date(ms);
  if (d < 45000) return 'just now';
  if (d < 3600000) return Math.max(1, Math.round(d / 60000)) + ' min ago';
  const hm = t.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
  return t.toDateString() === new Date().toDateString() ? 'Today ' + hm : t.toLocaleDateString([], { day: 'numeric', month: 'short' }) + ' ' + hm;
}
const finishedNow = b => b.state === 'done' || (b.dir === 'down' && b.filesTotal > 0 && b.filesDone >= b.filesTotal && ['interrupted', 'ready', 'paused'].includes(b.state));
const names = b => { const n = (b.files || []).filter(f => f.state === 'done' || f.state === 'held').map(f => f.name); return n.length ? n.slice(0, 2).join(', ') + (n.length > 2 ? ' and ' + (n.length - 2) + ' more' : '') : ''; };

export function render() {
  const phone = isPhone();
  const state = { s: null, cards: new Map(), history: null };
  const off = h('section.card.bm-off', { hidden: true });
  const hero = h('section.card.bm-hero');
  const net = h('p.small.muted.bm-net');
  const offers = h('div.bm-offers');
  const lineBox = h('div.bm-line', { hidden: true });
  const list = h('div.bm-list');
  const heldBox = h('section.card.bm-held', { hidden: true });
  const histBox = h('section.card.bm-history', { hidden: true });
  const speedBox = h('section.card.bm-speed', { hidden: !phone });
  const doneBox = h('section.card.bm-finished', { hidden: true });
  const empty = h('div.bm-empty', icon('beam'), h('b', 'Nothing is moving'), h('span.muted', phone ? 'Choose files above, or tap Accept when the laptop offers you some. Finished transfers are listed below.' : 'Drop files above to send them to a phone, or let a phone send you some. Finished transfers go to the History below.'));
  const seen = new Map();                                // batch id -> the state this page saw last (to say "finished" once)
  let firstLook = true;

  /* ----- phone: choosing files to send ----- */
  // 7.6.3: inside the Android app, VeloraApp.lastPickId() names the system picker choice just made - read it here, synchronously,
  // before anything else can happen, so "Remove from this phone" later can find the very same files again (see removeFromPhone).
  const input = h('input', { type: 'file', multiple: '', hidden: true, 'aria-label': 'Choose files to send to the laptop', onchange: () => {
    const f = [...input.files]; input.value = '';
    const pickId = window.VeloraApp && window.VeloraApp.lastPickId ? window.VeloraApp.lastPickId() : 0;
    if (f.length) sendFlow(f, pickId);
  } });
  const again = h('input', { type: 'file', multiple: '', hidden: true, 'aria-label': 'Choose the same files again', onchange: () => { const f = [...again.files]; again.value = ''; if (f.length && again.pendingBatch) continueWith(again.pendingBatch, f); } });
  // 7.6.3 (Preserve Subfolders): a real browser's own folder picker (webkitdirectory) keeps each file's place inside the
  // folder (its webkitRelativePath - see core/beam.js's relOf), which the laptop tries to recreate in its Inbox. Inside the
  // wrapped Android app the file chooser is always its own flat, one-file-at-a-time picker (see MainActivity's onShowFileChooser)
  // and never reports a relative path, so this is offered only in an ordinary browser (window.VeloraApp is never there).
  const folderInput = h('input', { type: 'file', webkitdirectory: true, multiple: '', hidden: true, 'aria-label': 'Choose a folder to send to the laptop', onchange: () => {
    const f = [...folderInput.files]; folderInput.value = '';
    if (f.length) sendFlow(f);
  } });

  /** 7.6.3: a short text note, sent like a tiny file. Resolves the typed text, or null if cancelled. */
  function composeNote() {
    return new Promise(resolve => {
      let box;
      const done = v => { box.close(); resolve(v); };
      const field = h('textarea.bm-notefield', { rows: '5', maxlength: '2000', placeholder: 'Type a quick note…', 'aria-label': 'Quick note text', autocomplete: 'off', spellcheck: 'true' });
      const form = h('form', { onsubmit: e => { e.preventDefault(); const v = field.value.trim(); if (v) done(v); else field.focus(); } },
        h('h2', 'Send a quick note'), h('p.muted', 'A short text note, sent to the laptop the same way as a file - no app needed to open it there.'),
        h('div', { style: { marginTop: '14px' } }, field),
        h('div.actions', h('button.btn.ghost', { type: 'button', onclick: () => done(null) }, 'Cancel'), h('button.btn.primary', { type: 'submit' }, 'Send')));
      box = show(h('div', { 'aria-label': 'Send a quick note' }, form), { onDismiss: () => done(null), focus: field });
    });
  }
  async function sendNote() {
    const text = await composeNote();
    if (text) sendFlow([B.noteFile(text)]);
  }

  async function sendFlow(files, pickId = 0) {
    const total = files.reduce((a, f) => a + f.size, 0);
    toast('Asking the laptop… (' + files.length + (files.length === 1 ? ' file, ' : ' files, ') + B.size(total) + ')');
    const p = await B.prepare(files, pickId);
    if (!p.ok) { toast(p.error, true); return; }
    poll();
    const b = await B.answer(p.batch.id);
    if (!b) { toast('The laptop did not answer.', true); return; }
    if (b.state === 'refused') { toast(b.msg || 'The laptop said no.', true); poll(); return; }
    if (b.state === 'cancelled' || b.state === 'failed') { toast(b.msg || 'The transfer ended.', true); poll(); return; }
    let skip = [];
    const dups = b.files.filter(f => f.dup);
    if (dups.length) {
      const v = await choose({ title: dups.length === 1 ? 'This file is already on the laptop' : dups.length + ' files are already on the laptop',
        text: dups.slice(0, 4).map(f => f.name).join(', ') + (dups.length > 4 ? ' and ' + (dups.length - 4) + ' more' : '') + ' - same name and size as a file in the Inbox.',
        options: [{ value: 'skip', label: 'Skip them', hint: 'Send only what is not there yet', icon: 'check' }, { value: 'keep', label: 'Keep both', hint: 'Send them again; the new copy gets a number, like “name (2)”', icon: 'plus' }],
        cancel: 'Cancel everything' });
      if (!v) { await B.cancel(b.id); poll(); return; }
      if (v === 'skip') skip = dups.map(f => f.i);
    }
    const r = await B.start(b.id, skip);
    if (!r.ok) toast(r.error, true);
    poll();
  }
  /** 7.6.3: waits for Android's own 'velora-trashed' answer to a trash(pickId, …) call (or gives up after 30s: never hangs the button). */
  function trashAnswer(pickId) {
    return new Promise(resolve => {
      const onE = e => { if (e.detail && e.detail.pickId === pickId) done(!!e.detail.ok); };
      const done = ok => { clearTimeout(timer); removeEventListener('velora-trashed', onE); resolve(ok); };
      const timer = setTimeout(() => done(false), 30000);
      addEventListener('velora-trashed', onE);
    });
  }
  /** "Remove from this phone" (Safe delete-from-phone after verified transfer, 7.6.3): only the files Velora itself verified as
   *  safely arrived (state 'done', never a note) are offered, and only when Android's own confirmation can ask for it
   *  (window.VeloraApp.canTrash()) - there is no silent way to do this instead; an older Android simply never offers it. */
  async function removeFromPhone(b) {
    const pickId = B.pickIdOf(b.id);
    const idx = b.files.filter(f => f.state === 'done' && !f.note).map(f => f.i);
    if (!pickId || !idx.length) return;
    window.VeloraApp.trash(pickId, idx.join(','));
    const ok = await trashAnswer(pickId);
    toast(ok ? 'Removed from this phone.' : 'Not removed from this phone.', !ok);
  }
  async function continueWith(b, files) {
    const r = B.adopt(b, files);
    if (!r.ok) { toast(r.error, true); return; }
    await B.resume(b.id);
    poll();
  }

  /* ----- laptop: choosing files to send ----- */
  async function pick() {
    const a = await nativeAsk('beam-pick', null, 'Choose the files to send');
    if (a.state === 'allowed') { toast('Offered to the phone. Open Beam on the phone and tap Accept.'); poll(); }
    else if (a.state === 'error') toast(a.message || 'Those files could not be offered.', true);
  }
  /** 6.5: files dropped on the page. Velora's own window reads their real paths (the page never sees them) and offers them. */
  const wv = !phone && window.chrome && window.chrome.webview;
  let dragDepth = 0, asking = false;
  const hasFiles = e => e.dataTransfer && [...(e.dataTransfer.types || [])].includes('Files');
  const dragState = on => { page.classList.toggle('bm-dragging', on); };
  function onDrag(e) { if (phone || !hasFiles(e)) return; e.preventDefault(); e.dataTransfer.dropEffect = 'copy'; if (e.type === 'dragenter') { dragDepth++; dragState(true); } }
  function onLeaveDrag(e) { if (phone || !hasFiles(e)) return; dragDepth = Math.max(0, dragDepth - 1); if (!dragDepth) dragState(false); }
  function onDrop(e) {
    if (phone || !hasFiles(e)) return;
    e.preventDefault(); dragDepth = 0; dragState(false);
    const files = [...(e.dataTransfer.files || [])];
    if (!files.length) return;
    if (!state.s || !state.s.enabled) { toast('Switch Beam on first (Set up Beam).', true); return; }
    if (!wv || !wv.postMessageWithAdditionalObjects) { toast('Dropping works in the Velora window. Use “Choose files to send…” here.', true); return; }
    if (asking) { toast('One moment - the last files are still being offered.'); return; }
    asking = true; page.classList.add('bm-asking');
    try { wv.postMessageWithAdditionalObjects({ beamdrop: 1 }, files); }
    catch { asking = false; page.classList.remove('bm-asking'); toast('Those files could not be read. Use “Choose files to send…”.', true); }
  }
  function onHostMessage(e) {
    const d = e && e.data; if (!d || !d.beamdrop) return;
    asking = false; page.classList.remove('bm-asking');
    if (d.beamdrop.state === 'allowed') { toast(d.beamdrop.message ? 'Offered to the phone (' + d.beamdrop.message + '). Open Beam on the phone and tap Accept.' : 'Offered to the phone. Open Beam on the phone and tap Accept.'); poll(); }
    else toast(d.beamdrop.message || 'Those files could not be offered.', true);
  }
  /** Laptop, Beam off: choose the Inbox (a Velora window) if there is none, then switch Beam on. */
  async function setup() {
    const s = state.s || await B.status();
    if (!s.inbox) { const a = await nativeAsk('beam-inbox', null, 'Choose the Beam Inbox'); if (a.state !== 'allowed') return; }
    const r = await B.send('settings', { on: '1' });
    if (!r.ok) { toast(r.data.error || 'Beam could not be switched on.', true); return; }
    toast('Beam is on.'); poll();
  }
  async function openInbox() { const a = await nativeAsk('beam-open', null, 'Opening the Inbox'); if (a.state === 'error') toast(a.message, true); }

  /* ----- one card per transfer, updated in place ----- */
  function cardFor(b) {
    const title = h('b.bm-title'), sub = h('span.muted.small.bm-sub'), stateLine = h('div.bm-state'), bar = h('div.bm-bar', { role: 'progressbar', 'aria-valuemin': '0', 'aria-valuemax': '100' }, h('i'));
    const pctEl = h('span.bm-pct'), badge = h('span.bm-badge', icon((phone ? b.dir === 'up' : b.dir !== 'up') ? 'export' : 'download'));
    const nums = h('div.bm-nums'), more = h('div.bm-more.small.muted'), warn = h('div.bm-warn', { role: 'alert' }), files = h('div.bm-files'), actions = h('div.bm-actions');
    const el = h('article.card.bm-card', { 'data-batch': b.id }, h('div.bm-head', badge, h('div.bm-ht', title, sub), pctEl), stateLine, bar, nums, more, warn, files, actions);
    const rows = new Map();
    let key = '';
    return { el, update(b) {
      const up = b.dir === 'up';
      const who = b.device || (phone ? 'the laptop' : 'a phone');
      title.textContent = phone ? (up ? 'To the laptop' : 'From the laptop') : (up ? 'From ' + who : 'To ' + who);
      sub.textContent = b.filesTotal + (b.filesTotal === 1 ? ' file · ' : ' files · ') + B.size(b.total);
      const note = B.note(b.id), prob = B.problem(b.id);
      let st = B.STATE_TEXT[b.state] || b.state;
      if (b.state === 'asking') st = phone ? 'Waiting for you to say yes on the laptop' : 'Waiting for your answer in the Velora window';
      if (b.state === 'ready' && b.dir === 'down') st = phone ? 'Starting the download…' : 'The phone accepted - starting…';
      if (b.state === 'queued') st = phone ? 'Waiting for your turn' + (b.after ? ' - after ' + b.after : '') : 'Waiting - starts after ' + (b.after || 'the transfer that is moving');
      if (b.state === 'offered') st = phone ? 'The laptop wants to send you ' + b.filesTotal + (b.filesTotal === 1 ? ' file' : ' files') : 'Offered - waiting for the phone to accept';
      stateLine.textContent = st + (b.msg && b.state !== 'asking' ? ' - ' + b.msg : '') + (note ? ' - ' + note : '');
      stateLine.dataset.state = b.state;
      const p = B.pct(b.bytes, b.total);
      bar.firstChild.style.width = p + '%'; bar.setAttribute('aria-valuenow', String(Math.round(p)));
      const nothing = b.filesTotal === 0 && b.state === 'done';
      if (nothing) stateLine.textContent = 'Nothing to send - everything was already on the laptop.';
      bar.hidden = nothing || ['asking', 'refused', 'offered'].includes(b.state) || (b.state === 'queued' && !(b.bytes > 0));
      nums.textContent = bar.hidden ? '' : B.progress(b.bytes, b.total);
      pctEl.textContent = bar.hidden || !(b.total > 0) ? '' : Math.floor(p) + '%';
      const bits = [];
      if (b.state === 'running') { if (b.speed > 0) bits.push(B.speed(b.speed)); const l = B.left(b.eta); if (l) bits.push(l); }
      if (b.state === 'queued' && b.pos > 0) bits.push(b.pos === 1 ? 'next in line' : 'number ' + b.pos + ' in line');
      if (b.filesTotal > 1 && !['done', 'refused', 'asking', 'offered'].includes(b.state)) bits.push('file ' + Math.min(b.filesTotal, b.filesDone + 1) + ' of ' + b.filesTotal);
      if (b.state === 'done') bits.push(b.filesTotal + (b.filesTotal === 1 ? ' file' : ' files') + ' · ' + B.size(b.total));
      more.textContent = nothing ? '' : bits.join(' · ');
      warn.textContent = prob; warn.hidden = !prob;
      // the files: always the one moving now; the rest folded in a list when there are several
      const shown = b.files.filter(f => b.files.length <= 6 || f.i === b.cur || f.state === 'failed' || f.state === 'held' || f.dup);
      const seen = new Set();
      for (const f of shown) {
        seen.add(f.i);
        let r = rows.get(f.i);
        if (!r) { r = { el: h('div.bm-file', h('span.bm-fn'), h('span.bm-fs'), h('div.bm-fbar', h('i')), h('p.bm-notetext.small', { hidden: true })) }; rows.set(f.i, r); files.append(r.el); }
        const cur = f.have + (f.state === 'sending' || f.state === 'pending' ? f.live : 0);
        r.el.dataset.state = f.state;
        r.el.firstChild.textContent = f.name + (f.dup && f.state !== 'done' ? ' (already there)' : '');
        const sb = r.el.children[1];
        sb.textContent = f.state === 'done' ? (f.saved && f.saved !== f.name ? 'saved as ' + f.saved : B.size(f.size)) + (f.folder ? ' · in ' + f.folder : '') : f.state === 'held' ? 'held on the laptop - needs its owner’s OK'
          : f.state === 'failed' ? (f.err || 'did not arrive') : f.state === 'skipped' ? 'skipped'
          : f.state === 'verifying' ? 'checking the disk copy… ' + B.pct(f.checked || 0, f.size).toFixed(0) + '%' : cur > 0 ? B.progress(cur, f.size) : B.size(f.size);
        const fb = r.el.children[2]; fb.hidden = !['sending', 'pending', 'verifying'].includes(f.state) || f.size < 1;
        fb.firstChild.style.width = B.pct(f.state === 'verifying' ? (f.checked || 0) : cur, f.size) + '%';
        // 7.6.3: a Quick Note shows its own text inline on the laptop, instead of making the owner open the file
        const noteBox = r.el.children[3];
        if (!phone && f.note && f.state === 'done') {
          noteBox.hidden = false;
          const fetchKey = b.id + ':' + f.i;
          if (r.noteFetched !== fetchKey) {
            r.noteFetched = fetchKey;
            noteBox.textContent = 'Loading the note…';
            B.noteText(b.id, f.i).then(d => { if (r.noteFetched === fetchKey) noteBox.textContent = (d && typeof d.text === 'string') ? d.text : ''; })
              .catch(() => { if (r.noteFetched === fetchKey) noteBox.textContent = 'Could not load the note.'; });
          }
        } else noteBox.hidden = true;
      }
      for (const [i, r] of rows) if (!seen.has(i)) { r.el.remove(); rows.delete(i); }
      files.hidden = !shown.length || ['asking', 'refused'].includes(b.state);
      // buttons: rebuilt only when what they can do changes
      const driving = B.driving(b.id);
      const k = [b.state, b.dir, driving, phone, b.files.some(f => f.state === 'held'), b.state === 'queued' && b.pos > 1].join('|');
      if (k !== key) { key = k; actions.replaceChildren(...buttonsFor(b, driving)); }
    } };
  }

  function buttonsFor(b, driving) {
    const out = [];
    const pause = () => h('button.btn.sm', { type: 'button', 'data-act': 'pause', onclick: async () => { await B.pause(b.id); poll(); } }, icon('pause'), 'Pause transfer');
    const go = () => h('button.btn.primary.sm', { type: 'button', 'data-act': 'resume', onclick: async () => {
      if (phone && b.dir === 'down') { const r = B.receive(b, null, true); poll(); const x = await r; if (!x.ok) toast(x.error, true); poll(); return; }     // the browser saves the rest (in this batch's turn)
      await B.resume(b.id); poll();
    } }, icon('play'), 'Continue');
    const cancel = (label) => h('button.btn.ghost.sm', { type: 'button', 'data-act': 'cancel', onclick: async () => {
      if (!await confirm({ title: 'Cancel this transfer?', text: b.dir === 'up' ? 'What already arrived is thrown away on the laptop. Files that are complete stay.' : 'Nothing already saved on the phone is removed.', ok: 'Cancel transfer', cancel: 'Keep going', danger: true })) return;
      await B.cancel(b.id); B.letGo(b.id); poll();
    } }, label || 'Cancel');
    const finished = ['done', 'cancelled', 'failed', 'refused'].includes(b.state);
    if (b.state === 'running') out.push(pause(), cancel());
    else if (b.state === 'queued') {
      // 6.8: it waits for the lane. The laptop may move it up ("Run next"); the phone that is not driving it (page reloaded) picks the files again to go on.
      if (phone && b.dir === 'up' && !driving) out.push(h('button.btn.primary.sm', { type: 'button', 'data-act': 'again', onclick: () => { again.pendingBatch = b; again.click(); } }, icon('plus'), 'Choose the same files to continue'));
      if (!phone && b.pos > 1) out.push(h('button.btn.primary.sm', { type: 'button', 'data-act': 'run-next', onclick: async () => { const r = await B.send('run-next', { b: b.id }); if (!r.ok) toast(r.data.error || 'Could not move it up.', true); poll(); } }, icon('next'), 'Run next'));
      out.push(cancel());
    }
    else if (b.state === 'paused' || b.state === 'interrupted') {
      if (phone && b.dir === 'up' && !driving) out.push(h('button.btn.primary.sm', { type: 'button', 'data-act': 'again', onclick: () => { again.pendingBatch = b; again.click(); } }, icon('plus'), 'Choose the same files to continue'));
      else out.push(go());
      out.push(cancel());
    }
    else if (b.state === 'ready' && phone) out.push(h('button.btn.primary.sm', { type: 'button', 'data-act': 'start', onclick: async () => { const r = await B.start(b.id, b.files.filter(f => f.dup).map(f => f.i)); if (!r.ok) toast(r.error, true); poll(); } }, icon('next'), 'Start sending'), cancel());
    else if (b.state === 'asking') out.push(cancel());
    else if (b.state === 'offered' && phone) out.push(h('button.btn.primary.sm', { type: 'button', 'data-act': 'accept', onclick: async () => { const r = await B.receive(b); if (!r.ok) toast(r.error, true); poll(); } }, icon('download'), 'Accept - save to Downloads'),
      h('button.btn.ghost.sm', { type: 'button', onclick: () => { hide(b.id); poll(true); } }, 'Not now'));
    else if (b.state === 'offered') out.push(cancel('Withdraw the offer'));
    else if (finished) {
      // 7.6.3: a laptop that just received real files can jump straight to where they landed, instead of using the always-visible "Open the Inbox" button
      // (which always opens the Inbox's own root). Gallery/Atelier only ever show photos from a locked folder, and Beam's Inbox can never be one
      // (core/Agent.Velora.cs sets Beam.ProtectedPaths = Music.ProtectedPaths), so there is no real photo to jump to there - opening the exact folder
      // the files were sorted into is the honest version of this upgrade.
      if (!phone && b.dir === 'up' && b.state === 'done') {
        const landed = b.files.find(f => f.state === 'done' && !f.note);
        if (landed) out.push(h('button.btn.ghost.sm', { type: 'button', 'data-act': 'open-folder', onclick: async () => {
          const a = await nativeAsk('beam-open', null, 'Opening the folder', { sub: landed.folder || '' });
          if (a.state === 'error') toast(a.message, true);
        } }, icon('folder'), landed.folder ? 'Open “' + landed.folder + '”' : 'Open the Inbox'));
      }
      // 7.6.3 (Safe "delete from phone after verified transfer"): only inside the Android app, only once Velora itself has
      // verified the files arrived whole, and only with Android's own confirmation - see removeFromPhone above.
      if (phone && b.dir === 'up' && b.state === 'done' && B.pickIdOf(b.id) && window.VeloraApp && window.VeloraApp.canTrash && window.VeloraApp.canTrash())
        out.push(h('button.btn.ghost.sm', { type: 'button', 'data-act': 'trash', onclick: () => removeFromPhone(b) }, icon('trash'), 'Remove from this phone'));
      out.push(h('button.btn.ghost.sm', { type: 'button', 'data-act': 'clear', onclick: async () => { if (phone) hide(b.id); else await B.send('forget', { b: b.id }); B.letGo(b.id); poll(true); } }, icon('close'), phone ? 'Hide' : 'Clear'));
    }
    return out;
  }

  /* ----- the parts that change with the status ----- */
  function drawTop(s) {
    const on = s && s.enabled;
    off.hidden = !s || on;
    if (s && !on) off.replaceChildren(h('h2', 'Beam is off'), h('p.muted', phone ? 'Beam is switched off on the laptop. Switch it on there: Velora → Settings → Beam.'
      : 'Beam sends any file between a paired phone and this laptop over the phone’s hotspot, with no internet and no cable. Switch it on, choose an Inbox folder, and phones you paired can send files here (you are asked every time).'),
      phone ? null : h('div.row', { style: { gap: '10px', flexWrap: 'wrap', marginTop: '10px' } },
        h('button.btn.primary.bm-setup', { type: 'button', onclick: setup }, icon('beam'), 'Set up Beam'),
        h('a.btn.ghost', { href: '#/settings/beam' }, icon('settings'), 'Beam settings')));
    hero.hidden = !on;
    if (!on) return;
    if (!hero.dataset.built) {
      hero.dataset.built = '1';
      if (phone) hero.append(h('h2', 'Send files to the laptop'), h('p.muted', 'Any file - photos, videos, zips, a 10 GB movie. The laptop asks its owner once, then everything goes straight into its Inbox, checked byte by byte.'),
        h('div.row', { style: { gap: '10px', flexWrap: 'wrap' } }, h('button.btn.primary.bm-send', { type: 'button', onclick: () => input.click() }, icon('export'), 'Choose files to send'),
          window.VeloraApp ? null : h('button.btn.ghost', { type: 'button', onclick: () => folderInput.click(), title: 'Keeps the folder’s own subfolders in the laptop’s Inbox' }, icon('folder'), 'Choose a folder to send'),
          h('button.btn.ghost.bm-note', { type: 'button', onclick: sendNote }, icon('note'), 'Send a quick note'),
          h('button.btn.ghost', { type: 'button', onclick: runSpeed }, icon('wifi'), 'Check link speed')), input, again, folderInput);
      else hero.append(h('h2', 'Send files to a phone'),
        h('div.bm-drop', { tabindex: '0', role: 'button', 'aria-label': 'Drop files here to send them to your phone, or press Enter to choose files', onclick: pick,
          onkeydown: e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); pick(); } } },
          h('span.bm-drop-ico', icon('export')), h('b', 'Drop files here'), h('span.muted', 'or click to choose files - any kind, any size')),
        h('div.row.bm-hero-row', h('button.btn.primary.bm-send', { type: 'button', onclick: pick }, icon('export'), 'Choose files to send…'),
          h('button.btn.bm-open', { type: 'button', onclick: openInbox }, icon('folder'), 'Open the Inbox'),
          h('a.btn.ghost', { href: '#/settings/beam' }, icon('settings'), 'Beam settings')),
        h('p.small.muted.bm-inbox'));
    }
    if (!phone) hero.querySelector('.bm-inbox').textContent = 'Files from phones are saved in the Inbox: ' + (s.inbox || '(not chosen yet)') + (s.gentle ? ' · Gentle mode is on (speed is capped).' : '');
    // 6.8: a phone is shown the Wi-Fi of the adapter ITS link uses; the laptop lists every connected adapter
    const many = !phone && (s.wifis || []).length > 1;
    const slow = many ? s.wifis.some(w => w.band === '2.4 GHz') : (s.wifi && s.wifi.band === '2.4 GHz');
    net.textContent = (many ? 'This laptop’s Wi-Fi: ' + s.wifis.map(w => w.adapter + ' - ' + B.bandText(w)).join('; ') + '.' : s.wifi ? (phone ? 'The laptop’s Wi-Fi on your link: ' : 'This laptop’s Wi-Fi: ') + B.bandText(s.wifi) + '.' : '')
      + (slow ? ' 2.4 GHz is slower - switch the phone’s hotspot to 5 GHz for big files.' : '');
  }

  function announce(all) {
    for (const b of all) {
      const was = seen.get(b.id), now = finishedNow(b) ? 'done' : b.state;
      seen.set(b.id, now);
      if (firstLook || now !== 'done' || was === 'done' || !was) continue;       // only a transfer this page saw going, and only once
      const n = b.filesDone, files = n + (n === 1 ? ' file' : ' files'), who = b.device || (phone ? 'the laptop' : 'the phone');
      const text = phone ? (b.dir === 'up' ? 'Sent ' + files + ' to the laptop' : 'Received ' + files + ' - saved in Downloads')
        : (b.dir === 'up' ? 'Received ' + files + ' from ' + who + ' - saved in the Inbox' : 'Sent ' + files + ' to ' + who);
      toast(text + ' (' + B.size(b.total) + ') ✓');
    }
    firstLook = false;
  }

  /** The phone's compact list of what is finished (the laptop shows them in its History instead). */
  function drawDone(list) {
    doneBox.hidden = !list.length;
    if (!list.length) { doneBox.replaceChildren(); return; }
    const key = list.map(b => b.id + b.state + b.filesDone).join();
    if (doneBox.dataset.key === key) { for (const t of doneBox.querySelectorAll('[data-at]')) t.textContent = ago(+t.dataset.at); return; }
    doneBox.dataset.key = key;
    doneBox.replaceChildren(h('div.bm-histhead', h('h2', 'Finished'), h('button.btn.ghost.sm', { type: 'button', onclick: () => { for (const b of list) hide(b.id); poll(); } }, icon('close'), 'Clear')),
      h('div.bm-hist', list.slice(0, 30).map(b => {
        const up = b.dir === 'up', nothing = b.filesTotal === 0;
        return h('div.bm-histrow.bm-donerow', { 'data-batch': b.id },
          h('span.bm-badge.sm', icon(up ? 'export' : 'download')),
          h('div.bm-hmain', h('span.bm-hn', nothing ? 'Nothing new - everything was already on the laptop' : (names(b) || (b.filesDone + ' files'))),
            h('span.muted.small', (up ? 'Sent to the laptop' : 'Received from the laptop') + (nothing ? '' : ' · ' + B.size(b.total)))),
          h('span.pill.locked', 'Done'),
          h('span.muted.small', { 'data-at': String(b.finished || b.created) }, ago(b.finished || b.created)));
      })));
  }

  function drawList(s) {
    const all = (s.batches || []).filter(b => !(phone && hidden.has(b.id)));
    announce(all);
    const fin = all.filter(finishedNow);
    const bs = all.filter(b => !finishedNow(b));
    if (phone) drawDone(fin.sort((a, b) => (b.finished || b.created) - (a.finished || a.created)));
    const offered = phone ? bs.filter(b => b.dir === 'down' && b.state === 'offered') : [];
    const rest = bs.filter(b => !offered.includes(b));
    for (const [id, c] of state.cards) if (!bs.some(b => b.id === id)) { c.el.remove(); state.cards.delete(id); }
    for (const b of bs) {
      let c = state.cards.get(b.id);
      if (!c) { c = cardFor(b); state.cards.set(b.id, c); }
      const host = offered.includes(b) ? offers : list;
      if (c.el.parentNode !== host) host.append(c.el);
      c.update(b);
    }
    // 6.8: the one that moves first, then the waiting ones in their order of turn, then the rest newest first (the status lists them that way)
    const rank = b => b.state === 'running' ? 0 : b.state === 'queued' ? 1 : 2;
    rest.sort((x, y) => rank(x) - rank(y) || (rank(x) === 1 ? x.pos - y.pos : 0));
    drawLine(rest);
    // cards are only moved when the order really differs
    const want = rest.map(b => b.id), have = [...list.children].map(e => e.dataset.batch);
    if (want.join() !== have.join()) for (const id of want) list.append(state.cards.get(id).el);
    empty.hidden = bs.length > 0 || (phone && fin.length > 0) || (!phone && (state.history && (state.history.items || []).length > 0));
  }

  /** The laptop's strip "In line": who moves now and who comes next (shown when something waits). */
  function drawLine(bs) {
    const act = bs.filter(b => b.state === 'running' || b.state === 'queued');
    const show = !phone && act.some(b => b.state === 'queued');
    lineBox.hidden = !show;
    if (!show) { lineBox.replaceChildren(); return; }
    const nm = b => (b.device || 'a phone') + ' (' + b.filesTotal + (b.filesTotal === 1 ? ' file' : ' files') + ')';
    lineBox.replaceChildren(h('b', 'One transfer at a time'),
      ...act.map((b, i) => h('span.bm-chip' + (b.state === 'running' ? '.now' : ''), { 'data-batch': b.id }, (b.state === 'running' ? 'Moving now: ' : b.pos + '. ') + nm(b))));
  }

  function drawHeld(s) {
    const held = s.held || [];
    heldBox.hidden = !held.length;
    if (!held.length) return;
    heldBox.replaceChildren(h('h2', 'Program files held aside'),
      h('p.muted.small', 'These look like programs or scripts. Beam keeps them in a separate folder (“Held by Velora”) and does NOT put them in the Inbox until you say so. Release one only if you know exactly what it is.'),
      ...held.map(f => h('div.bm-heldrow', h('div', h('b', f.name), h('span.muted.small', ' ' + B.size(f.size))),
        h('div.row', { style: { gap: '8px' } },
          h('button.btn.sm', { type: 'button', 'data-release': f.name, onclick: async () => {
            if (!await confirm({ title: 'Release “' + f.name + '”?', text: 'It will be moved into the Inbox. Do not open it unless you trust where it came from.', ok: 'Release', danger: true, twoStep: true })) return;
            const r = await B.send('release', { name: f.name }); if (!r.ok) toast(r.data.error || 'Could not release it.', true); else toast('Moved to the Inbox.'); poll(true);
          } }, 'Release'),
          h('button.btn.ghost.sm', { type: 'button', 'data-discard': f.name, onclick: async () => {
            if (!await confirm({ title: 'Delete “' + f.name + '”?', text: 'It is deleted from this laptop.', ok: 'Delete', danger: true })) return;
            const r = await B.send('discard', { name: f.name }); if (!r.ok) toast(r.data.error || 'Could not delete it.', true); poll(true);
          } }, icon('trash'), 'Delete')))));
  }

  let histKey = '';
  async function drawHistory(s) {
    if (phone) return;
    const done = (s.batches || []).filter(b => ['done', 'failed', 'cancelled'].includes(b.state)).length;
    const k = done + ':' + (s.batches || []).length + ':' + (s.batches || []).filter(finishedNow).length;
    if (k === histKey && state.history) return;
    histKey = k;
    let d; try { d = await get('/api/v1/beam/history'); } catch { return; }
    state.history = d;
    const items = d.items || [];
    histBox.hidden = !items.length;
    if (!items.length) return;
    histBox.replaceChildren(h('div.bm-histhead', h('h2', 'History'), h('button.btn.ghost.sm', { type: 'button', onclick: async () => { await B.send('clear-history'); histKey = ''; state.history = null; poll(true); } }, icon('trash'), 'Clear history')),
      h('p.muted.small', 'Everything that finished, newest first. This list stays on this laptop; the activity log only ever records counts, never names.'),
      h('div.bm-hist', items.slice(0, 40).map(i => h('div.bm-histrow' + (Date.now() - i.at < 20000 ? '.bm-new' : ''), { 'data-result': i.result },
        h('span.bm-badge.sm', icon(i.dir === 'up' ? 'download' : 'export')),
        h('div.bm-hmain', h('span.bm-hn', i.name), h('span.muted.small', (i.dir === 'up' ? 'Received from ' : 'Sent to ') + i.device + ' · ' + B.size(i.size) + (i.speed > 0 ? ' · ' + B.speed(i.speed) : ''))),
        h('span.pill' + (i.result === 'done' ? '.locked' : '.out'), i.result === 'done' ? 'Done' : i.result === 'held' ? 'Held' : i.result === 'cancelled' ? 'Cancelled' : 'Failed'),
        h('span.muted.small', { 'data-at': String(i.at) }, ago(i.at))))));
    empty.hidden = true;
  }

  async function runSpeed() {
    speedBox.hidden = false;
    speedBox.replaceChildren(h('h2', 'Link speed'), h('p.muted', 'Measuring…'));
    try {
      const r = await B.speedCheck(t => speedBox.replaceChildren(h('h2', 'Link speed'), h('p.muted', t)));
      speedBox.replaceChildren(h('h2', 'Link speed'),
        h('div.bm-speedgrid', h('div', h('small', 'Laptop → phone'), h('b', r.down.toFixed(1) + ' MB/s')), h('div', h('small', 'Phone → laptop'), h('b', r.up.toFixed(1) + ' MB/s'))),
        h('p.muted.small', 'A real transfer is a little slower than this check. Nothing was saved anywhere. If it is low, switch the phone’s hotspot to 5 GHz and keep the phone close to the laptop.'));
    } catch (e) { speedBox.replaceChildren(h('h2', 'Link speed'), h('p.muted', e.message || 'The check did not work.')); }
  }

  /* ----- polling ----- */
  let stop = () => { }, setInterval_ = 0;
  function apply(s, err) {
    if (!s) { if (err && err.status === 401) return; return; }
    state.s = s;
    drawTop(s); if (s.enabled) { drawList(s); drawHeld(s); drawHistory(s); }
    else { list.replaceChildren(); offers.replaceChildren(); lineBox.replaceChildren(); lineBox.hidden = true; state.cards.clear(); heldBox.hidden = true; histBox.hidden = true; empty.hidden = true; }
  }
  function poll() { stop(); stop = B.watch(apply); }
  poll();
  setInterval_ = setInterval(() => { for (const t of page.querySelectorAll('[data-at]')) t.textContent = ago(+t.dataset.at); }, 30000);
  if (wv) wv.addEventListener('message', onHostMessage);
  onLeave(() => { stop(); clearInterval(setInterval_); if (wv) wv.removeEventListener('message', onHostMessage); });

  const page = h('div.page.bm-page',
    { ondragenter: onDrag, ondragover: onDrag, ondragleave: onLeaveDrag, ondrop: onDrop },
    h('header.page-head', h('div', h('div.kicker', 'Beam'), h('h1', 'Beam'),
      h('p.sub', phone ? 'Send any file to the laptop, or take files the laptop sends you - over your own hotspot, no internet.' : 'Send any file between a paired phone and this laptop - over the phone’s hotspot, no internet, no cable.'))),
    off, hero, net, offers, lineBox, list, doneBox, empty, speedBox, heldBox, histBox,
    phone ? null : h('div.bm-dropveil', { 'aria-hidden': 'true' }, icon('export'), h('b', 'Drop to send to your phone')));
  return page;
}
