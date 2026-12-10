/* Velora - views/settings/safety.js (6.0, WP-04 / WP-09): the safety cards of Settings.
     checkCard()   "Check vault" (verify only, after the Open password, in Velora's own window) and "Inspect" (no password, no secrets)
     doctorCard()  "Velora Doctor": facts about Velora and this PC with no file or folder names - and "Copy report"
     trustCard()   "What protects you": the protections in plain words, and where every 6.0 function keeps its data
     exportRow()   a summary of Velora's settings written to a file YOU choose (no passwords, no file names)
   Nothing here changes a folder. Passwords are only ever typed into Velora's own windows. */
import { h, icon } from '../../core/dom.js';
import { folders, host, state } from '../../core/store.js';
import { nativeAsk, toast } from '../../core/ui.js';
import { show } from '../../core/dialogs.js';
import { get } from '../../core/api.js';
import { FEATURES, GROUPS } from '../../core/features.js';
import { row } from './shared.js';

const mark = s => s === 'ok' ? '✓' : s === 'warn' ? '!' : '✕';
const lines = list => h('ul.ck-list', list.map(x => h('li.ck-' + x.s, h('span.ck-mark', { 'aria-hidden': 'true' }, mark(x.s)), h('span', x.t))));

function report(title, list, extra) {
  const box = show(h('div.ck-box', { 'aria-labelledby': 'ck-t' }, h('h2#ck-t', title), lines(list),
    h('div.actions', extra || null, h('button.btn.primary', { type: 'button', onclick: () => box.close() }, 'Close'))), {});
  return box;
}

/** Check vault (per folder, verify only) and Inspect (no password). */
export function checkCard(list = folders()) {
  const card = h('section.card.ck-card');
  if (!list.length) { card.append(row('Check vault', 'No folder is protected yet.', h('span.muted', ''), 'check')); return card; }
  for (const f of list.filter(x => x.state !== 'missing')) {
    const inspect = () => report('Inspect: ' + f.name, [
      { s: 'ok', t: 'Format: Velora vault 1 (items moved into a hidden, access-closed folder). It is the format every earlier Velora used.' },
      { s: 'ok', t: 'State now: ' + (f.state === 'open' ? 'open' : 'locked') + '.' },
      { s: f.hardened ? 'ok' : 'warn', t: f.hardened ? 'Hardened lock: on (every file also closed to everyone while locked).' : 'Hardened lock: off.' },
      { s: f.encrypted ? 'ok' : 'warn', t: f.encrypted ? 'Files are encrypted while locked (AES-256).' : 'Files are not encrypted while locked: the lock keeps people out, but a different PC could read the disk.' },
      { s: f.recovery ? 'ok' : 'warn', t: f.recovery ? (f.recoveryCode ? 'Recovery by a one-time code.' : 'Recovery is on.') : 'Recovery is off.' },
      { s: 'ok', t: f.autoLock < 0 ? 'Auto-lock: the default time.' : f.autoLock === 0 ? 'Auto-lock: never by inactivity.' : 'Auto-lock: after ' + f.autoLock + ' minute' + (f.autoLock === 1 ? '' : 's') + '.' },
      { s: f.wrongSinceOpened ? 'warn' : 'ok', t: f.wrongSinceOpened ? f.wrongSinceOpened + ' wrong password attempt(s) since it was last opened.' : 'No wrong password attempts since it was last opened.' }]);
    const check = async () => {
      if (f.state === 'open') { toast('Lock the folder first, then check its vault.'); return; }
      const a = await nativeAsk('check', f.id, 'Check vault');
      if (a.state === 'allowed' && a.data) { let d; try { d = typeof a.data === 'string' ? JSON.parse(a.data) : a.data; } catch { d = null; } if (d) report('Vault check: ' + f.name, d.lines.map(x => ({ s: x.s, t: x.t }))); }
    };
    card.append(row(f.name, f.state === 'open' ? 'Open now. Lock it to check its vault.' : 'Verify only: reads the vault, changes and deletes nothing.',
      h('div.row', h('button.btn.sm', { type: 'button', onclick: check }, icon('shield'), 'Check vault'), h('button.btn.sm.ghost', { type: 'button', onclick: inspect }, 'Inspect')), f.id === list[0].id ? 'check' : null));
  }
  return card;
}

/** Velora Doctor. */
export function doctorCard() {
  const run = async () => {
    let d;
    try { d = await get('/api/v1/doctor'); } catch { toast('The Doctor could not look just now.', true); return; }
    const text = 'Velora Doctor, ' + d.at + '\n' + d.facts.map(x => '[' + x.s + '] ' + x.t).join('\n');
    report('Velora Doctor', d.facts, h('button.btn', { type: 'button', onclick: async () => { try { await navigator.clipboard.writeText(text); toast('Report copied. It has no file or folder names.'); } catch { toast('Could not copy.', true); } } }, 'Copy report'));
  };
  return h('section.card', row('Velora Doctor', 'A quick look at Velora and this PC: helper, disk space, cloud-sync folders, installed files. The report has no file or folder names.', h('button.btn.sm', { type: 'button', onclick: run }, icon('check'), 'Run the Doctor'), 'doctor'));
}

/** "What protects you" - plain words, plus where every 6.0 function keeps its data. */
export function trustCard() {
  const stores = FEATURES.filter(f => f[6] && f[6].indexOf('nothing') !== 0).map(f => h('li', h('b', f[1]), ' - ', f[6] + '.'));
  const d = h('details.gfx-fold.trust', { 'data-find': 'trust' }, h('summary', 'What protects you'),
    h('p.small', 'Your folder is protected by one password. Locking moves everything into a hidden folder that only Velora’s guard can open; with encryption on, the files are also AES-256 encrypted with a key that only your password (or your recovery code) can unwrap.'),
    h('ul.trust-list',
      h('li', 'Passwords are checked with 600,000 stretching rounds and typed only in Velora’s own windows, never in a web page.'),
      h('li', 'Nothing leaves this PC except to your paired phone over the phone’s own hotspot. No account, no cloud, no tracking.'),
      h('li', 'Photos reach the phone only into memory; locking wipes them. Your originals are never changed or deleted.'),
      h('li', 'The folder locks by itself when you are away, when Windows locks, and on the panic key.'),
      h('li', 'Every extra in this version is a switch in Settings and can be turned off; with it off, Velora behaves as before.')),
    h('p.small.muted', 'What each switch keeps, and where:'),
    h('ul.trust-list', stores),
    h('p.small.muted', 'Everything above is kept in the folder’s own hidden .velora folder (locked with it) or on this device. Removing protection removes .velora; your photos are never touched.'));
  return h('section.card', d);
}

/** A summary of Velora's settings written to a file the person chooses (nothing is sent anywhere). */
export function exportRow() {
  const go = () => {
    const hs = host(), data = {
      about: 'Velora settings summary (no passwords, no file names)', made: new Date().toISOString(), version: state.hello && state.hello.version,
      folders: folders().map(f => ({ state: f.state, hardened: f.hardened, encrypted: f.encrypted, hidden: f.hidden, recovery: f.recovery, autoLockMinutes: f.autoLock, inGallery: f.inGallery })),
      protect: hs.protect || {}, phoneDoor: !!hs.phone, battery: hs.rest ? { has: !!hs.rest.battery } : null,
      groups: Object.fromEntries(Object.entries(GROUPS).map(([k, g]) => [k, g.title]))
    };
    const u = URL.createObjectURL(new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' }));
    const a = h('a', { href: u, download: 'velora-summary.json' }); document.body.append(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(u), 4000);
    toast('Summary saved to your Downloads. It has no passwords or names.');
  };
  return row('Save a summary', 'Writes how Velora is set up (counts and switches only - no passwords, no names) to a file you keep.', h('button.btn.sm', { type: 'button', onclick: go }, icon('export'), 'Save summary'), 'export');
}

/** 6.0 (WP-61): "This window" - a timed test of how smoothly this window draws, and what the speed layer has done. Numbers only. */
export function windowCard() {
  const card = h('section.card.win-card');
  const out = h('div.small.muted', 'Not tested yet. The test takes about a second and draws a moving picture.');
  const note = h('div.small.muted');
  const refresh = async () => {
    const sp = await import('../../core/speed.js');
    const r = sp.report();
    note.textContent = (r.fellBack ? 'Velora switched this window to CPU drawing: ' + r.fellBack + '. ' : '') + (r.lost ? 'The graphics context was lost ' + r.lost + ' time' + (r.lost === 1 ? '' : 's') + '. ' : '')
      + (r.battery ? 'Battery ' + r.battery.level + '%' + (r.battery.charging ? ' (charging)' : '') + '. ' : '') + (r.pages.length ? 'Pages easing off: ' + r.pages.map(p => p.page + ' ×' + p.scale).join(', ') + '.' : '');
  };
  const run = async btn => {
    btn.disabled = true; out.textContent = 'Testing…';
    try {
      const sp = await import('../../core/speed.js');
      const r = await sp.timedProbe();
      out.textContent = r.verdict === 'unknown' ? 'Could not test: ' + r.how + '.'
        : r.verdict === 'none' ? 'Nothing in this window can draw.'
        : (r.verdict === 'smooth' ? 'Smooth' : r.verdict === 'ok' ? 'Fine' : 'Slow') + ' · ' + r.fps + ' frames a second (' + r.ms + ' ms a frame) ' + r.how + '.';
      await refresh();
    } catch { out.textContent = 'The test could not run.'; }
    btn.disabled = false;
  };
  const btn = h('button.btn.sm', { type: 'button', onclick: () => run(btn) }, 'Test this window');
  card.append(row('This window', 'How smoothly this window draws now. Nothing is stored or sent.', btn, 'window speed graphics'), h('div.sub-row', out, note));
  refresh();
  return card;
}

/** 6.0: "Forget what I viewed" - clears the "day last viewed" marks the Rediscover shelf uses (nothing else, no photo is touched). */
export function forgetRow() {
  const btn = h('button.btn.sm', { type: 'button', onclick: async () => {
    btn.disabled = true;
    try { const k = await import('../../gallery/marks.js'); await k.forgetSeen(); toast('What you viewed was forgotten.'); } catch (e) { toast(e.message || 'Open a gallery folder first.', true); }
    btn.disabled = false;
  } }, 'Forget');
  return row('Forget what I viewed', 'Clears the list the Rediscover shelf uses. Your photos and marks are not touched. Needs a gallery folder to be open.', btn, 'forget viewed rediscover history');
}

/** 6.0 (WP-35): "Speed report" - numbers about how this window is doing, made here and shown here (nothing is sent). */
export function speedCard() {
  const out = h('pre.small.muted.speed-out', { style: { whiteSpace: 'pre-wrap', margin: '8px 0 0' } }, 'Press “Make report”.');
  const make = async btn => {
    btn.disabled = true;
    try {
      const [sp, im, rs, gp] = await Promise.all([import('../../core/speed.js'), import('../../core/images.js'), import('../../core/resources.js'), import('../../core/gpu.js')]);
      const r = sp.report(), s = im.stats(), b = rs.budget();
      const L = [
        'Graphics: ' + r.tier + (r.gpuUsed === false ? ' (CPU drawing)' : '') + (r.probe ? ' · test ' + r.probe.verdict + ' ' + r.probe.fps + ' fps' : ' · not tested'),
        'Effects level: ' + b.level + ' · downloads at once: ' + b.fetch + ' · photo memory: ' + s.mb + ' of ' + s.capMB + ' MB',
        'Photos: ' + s.fetched + ' downloaded, ' + s.hits + ' reused, ' + s.dropped + ' dropped before loading, ' + s.failed + ' failed',
        'Link: ' + (b.link || 'ok') + ' · ' + (b.weak ? 'modest device' : 'normal device') + (r.fellBack ? ' · switched to CPU: ' + r.fellBack : ''),
        'Describe: ' + gp.describe()
      ];
      out.textContent = L.join('\n');
      out.dataset.text = L.join('\n');
    } catch { out.textContent = 'The report could not be made.'; }
    btn.disabled = false;
  };
  const btn = h('button.btn.sm', { type: 'button', onclick: () => make(btn) }, 'Make report');
  const copy = h('button.btn.sm.ghost', { type: 'button', onclick: async () => { try { await navigator.clipboard.writeText(out.dataset.text || out.textContent); toast('Copied.'); } catch { toast('It could not be copied here.', true); } } }, 'Copy');
  return h('section.card.speed-card', row('Speed report', 'Numbers only (no names, no addresses). Made here, shown here.', h('span.row', { style: { gap: '8px' } }, btn, copy), 'speed report performance'), out);
}
