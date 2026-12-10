/* Velora - js/core/beam-banner.js (6.3): what every page shows while a Beam transfer is running.
   A thin bar under the top: "File transfer running - 41.2% - 12.6 MB/s" with a Pause transfer button, on the phone AND on the laptop
   (this is the way out if a transfer ever seems stuck: pausing frees the phone's gallery at once). It also keeps
   <html data-beam="on|off"> (the Beam tab itself is always there so it can be found), and pauses the music while a transfer runs.
   It reads the short "beam" summary every status carries; it asks for the details only while something is running. */
import { h, icon } from './dom.js';
import { subscribe, state, isPhone } from './store.js';
import * as B from './beam.js';

let bar, text, stopWatch = null, wasRunning = false;

export function running() { return !!(state.status && state.status.beam && state.status.beam.running); }

function draw() {
  const s = state.status, bm = s && s.beam;
  document.documentElement.dataset.beam = bm && bm.on ? 'on' : 'off';
  const on = running();
  if (on && !wasRunning) { import('../sound/player.js').then(p => { try { p.pause(); } catch { /* nothing was playing */ } }).catch(() => { }); }
  wasRunning = on;
  bar.hidden = !on;
  if (on && !stopWatch) stopWatch = B.watch(detail);
  if (!on && stopWatch) { stopWatch(); stopWatch = null; }
}

function detail(s) {
  if (!s) return;
  const b = (s.batches || []).find(x => x.state === 'running');
  if (!b) return;
  bar.dataset.batch = b.id;
  text.textContent = (isPhone() ? 'File transfer running - the gallery waits.' : 'File transfer running.') + ' ' + B.pct(b.bytes, b.total).toFixed(1) + '%' + (b.speed > 0 ? ' · ' + B.speed(b.speed) : '') + (b.filesTotal > 1 ? ' · file ' + Math.min(b.filesTotal, b.filesDone + 1) + ' of ' + b.filesTotal : '');
}

/** Puts the bar into the shell (once). */
export function mount(parent, before) {
  bar = h('div.bm-banner', { role: 'status', 'aria-live': 'polite', hidden: true },
    icon('wifi'), text = h('span.bm-banner-t', 'File transfer running.'),
    h('button.btn.sm.bm-banner-pause', { type: 'button', onclick: async () => { const r = await B.pause(); if (!r.ok) return; bar.hidden = true; } }, icon('pause'), 'Pause transfer'),
    h('a.btn.ghost.sm', { href: '#/beam' }, 'View'));
  parent.insertBefore(bar, before || null);
  subscribe(draw); draw();
}
