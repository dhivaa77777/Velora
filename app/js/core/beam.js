/* Velora - js/core/beam.js (6.3): BEAM, sending any file between the phone and the laptop over the hotspot.
   This module is the phone's side of the protocol (the laptop's side is core/Beam*.cs) plus the numbers every page shows.
   Sending (phone -> laptop):  prepare (names + sizes) -> the laptop asks its owner ONCE -> start -> parts of 8 MB, each with its own
   SHA-256, one after the other -> the laptop checks the whole file and only then gives it its real name. A cut hotspot is
   retried by itself and continues from the byte the laptop has (it is asked every time), so nothing is sent twice.
   Receiving (laptop -> phone): the laptop offers files; the phone accepts, and the browser's own download manager saves them
   to Downloads (with Range, so a cut download resumes). Nothing here keeps a file name anywhere but on the screen. */
import { get } from './api.js';
import { h } from './dom.js';

const HEAD = { 'X-Velora': '1', 'X-Muse': '1' };
export const MB = 1048576, GB = 1073741824;

/* ---------- the words and numbers ---------- */
const group = n => Math.round(n).toLocaleString('en-US');
/** 1,240 MB / 9.4 GB / 312 KB - the size of one thing. */
export function size(n) {
  if (!(n >= 0)) return '';
  if (n >= 10 * GB) return (n / GB).toFixed(1).replace(/\.0$/, '') + ' GB';
  if (n >= GB) return (n / GB).toFixed(2).replace(/0$/, '') + ' GB';
  if (n >= MB) return group(n / MB) + ' MB';
  if (n >= 1024) return group(n / 1024) + ' KB';
  return n + ' B';
}
export const pct = (done, total) => total > 0 ? Math.min(100, Math.floor(done * 1000 / total) / 10) : (done > 0 ? 100 : 0);
/** "1,240 MB of 9,800 MB - 12.6%" - both numbers in the unit of the bigger one, so they can be compared at a glance. */
export function progress(done, total) {
  const unit = total >= MB ? MB : total >= 1024 ? 1024 : 1, name = unit === MB ? ' MB' : unit === 1024 ? ' KB' : ' B';
  return group(done / unit) + ' of ' + group(total / unit) + name + ' - ' + pct(done, total).toFixed(1) + '%';
}
export const speed = bps => bps > 0 ? (bps / MB >= 10 ? (bps / MB).toFixed(0) : (bps / MB).toFixed(1)) + ' MB/s' : '';
export function left(sec) {
  if (!(sec >= 0)) return '';
  if (sec < 10) return 'a few seconds left';
  if (sec < 60) return 'about ' + Math.round(sec / 5) * 5 + ' seconds left';
  if (sec < 3600) return 'about ' + Math.round(sec / 60) + ' min left';
  return 'about ' + Math.floor(sec / 3600) + ' h ' + Math.round((sec % 3600) / 60) + ' min left';
}
export const bandText = w => !w ? '' : (w.band ? w.band : '') + (w.rate ? ' · link ' + w.rate + ' Mbps' : '') + (w.signal ? ' · signal ' + w.signal + '%' : '');
export const STATE_TEXT = { asking: 'Waiting for the laptop’s answer', ready: 'Allowed - ready', queued: 'Waiting for its turn', running: 'Sending', paused: 'Paused', interrupted: 'Connection lost - continues by itself', done: 'Done', cancelled: 'Cancelled', refused: 'The laptop said no', failed: 'Did not finish', offered: 'Offered by the laptop' };

/* ---------- talking to Velora ---------- */
export async function status() { return get('/api/v1/beam/status'); }
export async function batch(id) { return get('/api/v1/beam/batch?b=' + encodeURIComponent(id)); }
/** 7.6.3: the text of a Quick Note already placed in the Inbox (laptop only). Throws (ApiError) on anything but 200. */
export async function noteText(id, i) { return get('/api/v1/beam/note?b=' + encodeURIComponent(id) + '&f=' + i); }

/** A POST that never throws on a refusal: { ok, code, data }. A broken connection is code 0. */
export async function send(path, params, body, signal) {
  const q = params ? '?' + new URLSearchParams(params).toString() : '';
  try {
    const r = await fetch('/api/v1/beam/' + path + q, { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: body && typeof body === 'string' ? Object.assign({ 'Content-Type': 'text/plain; charset=utf-8' }, HEAD) : HEAD, body: body || undefined, signal });
    let data = null; try { data = await r.json(); } catch { data = null; }
    return { ok: r.ok, code: r.status, data: data || {} };
  } catch (e) { return { ok: false, code: 0, data: {}, error: e }; }
}
const sleep = ms => new Promise(r => setTimeout(r, ms));

/** Calls fn(status) now and then (quickly while something moves) until stop() is called. */
export function watch(fn) {
  let off = false, timer = 0;
  const tick = async () => {
    if (off) return;
    let fast = false;
    try { const s = await status(); if (off) return; fn(s); fast = s.running || (s.batches || []).some(b => b.state === 'asking' || b.state === 'running' || b.state === 'queued' || b.state === 'verifying'); }
    catch (e) { if (!off) fn(null, e); }
    if (!off) timer = setTimeout(tick, fast ? 600 : 2500);
  };
  tick();
  return () => { off = true; clearTimeout(timer); };
}

/* ---------- sending: the phone drives the transfer ---------- */
const drives = new Map();                               // batch id -> { files: File[], stop, note, ... } for batches started on THIS page
export const driving = id => drives.has(id);
export const note = id => (drives.get(id) || {}).note || '';
export const problem = id => (drives.get(id) || {}).problem || '';

const hex = buf => [...new Uint8Array(buf)].map(b => b.toString(16).padStart(2, '0')).join('');

/* 7.6.3 (Accept-Prompt Thumbnail Preview): a small square JPEG of the first few photos, sent alongside the listing so the
   laptop's "Allow these files?" question can show what is actually coming, not just names and sizes. Capped the same way
   the laptop caps it (BeamEngine.MaxThumbs, MaxThumbBytes) - this is a nicety for the question, never a reason a transfer
   is refused, so any failure here is swallowed and the listing just goes out without one. */
const MAX_THUMBS = 3, THUMB_PX = 96, THUMB_BUDGET = 12000;
async function thumbOf(f) {
  if (!f.type || !f.type.startsWith('image/')) return '';
  try {
    const bmp = await createImageBitmap(f, { resizeWidth: THUMB_PX, resizeHeight: THUMB_PX, resizeQuality: 'medium' });
    const cv = document.createElement('canvas'); cv.width = bmp.width; cv.height = bmp.height;
    cv.getContext('2d').drawImage(bmp, 0, 0);
    if (bmp.close) bmp.close();
    const blob = await new Promise(res => cv.toBlob(res, 'image/jpeg', 0.55));
    if (!blob || !blob.size || blob.size > THUMB_BUDGET) return '';
    const bytes = new Uint8Array(await blob.arrayBuffer());
    let bin = ''; for (let i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
    return btoa(bin);
  } catch { return ''; }
}
/** Pure enough to test without a real image: a non-image file (or one with no .type) always skips the thumbnail step. tests/ui/tools.mjs checks it. */
/** 7.6.3 (Preserve Subfolders): the folder a file picked with a folder (webkitRelativePath: "Trip/Day 1/photo.jpg") was
 *  inside of ("Trip/Day 1") - '' for an ordinary, loose file. The laptop decides for itself whether this can be trusted. */
const relOf = f => { const p = f.webkitRelativePath || ''; const i = p.lastIndexOf('/'); return i > 0 ? p.slice(0, i) : ''; };

export async function listing(files) {
  let left2 = MAX_THUMBS;
  const lines = await Promise.all([...files].map(async f => {
    let line = f.size + '\t' + Math.round(f.lastModified || 0) + '\t' + encodeURIComponent(f.name || 'file');
    if (f.veloraNote) return line + '\tnote';
    let thumb = '';
    if (left2 > 0) { const t = await thumbOf(f); if (t) { left2--; thumb = t; } }
    const rel = relOf(f);
    if (rel) return line + '\t\t' + thumb + '\t' + encodeURIComponent(rel);
    return thumb ? line + '\t\t' + thumb : line;
  }));
  return lines.join('\n') + '\n';
}

/** 7.6.3: a short text note, wrapped as a File so it goes through the exact same send pipeline as a real file (see sendFlow in views/beam.js). */
export function noteFile(text) {
  const f = new File([new Blob([text], { type: 'text/plain' })], 'Quick note.txt', { type: 'text/plain', lastModified: Date.now() });
  f.veloraNote = true;
  return f;
}

/** Asks the laptop (it shows ONE question for all the files). Resolves { ok, batch } or { ok:false, error }.
 *  pickId (7.6.3): the Android app's id for the system file-picker choice these files came from (0 = not the app, or
 *  a note/retry with no picker choice behind it) - kept only so "Remove from this phone" can find the same files again. */
export async function prepare(files, pickId = 0) {
  if (!files || !files.length) return { ok: false, error: 'No files were chosen.' };
  const r = await send('prepare', null, await listing(files));
  if (!r.ok) return { ok: false, error: r.data.error || (r.code === 0 ? 'The laptop could not be reached.' : 'The laptop refused (' + r.code + ').'), off: !!r.data.off };
  drives.set(r.data.id, { files: [...files], stop: false, note: '', problem: '', pickId: pickId || 0 });
  return { ok: true, batch: r.data };
}
/** 7.6.3: the Android picker id behind a batch's files, or 0 if there is none (a browser, a note, or an adopted retry). */
export const pickIdOf = id => (drives.get(id) || {}).pickId || 0;

/** Waits for the owner's answer on the laptop. Resolves the batch when it is no longer "asking". */
export async function answer(id, onTick) {
  for (let i = 0; i < 3000; i++) {
    let b; try { b = await batch(id); } catch (e) { if (e.status === 404) return null; await sleep(1500); continue; }
    if (onTick) onTick(b);
    if (b.state !== 'asking') return b;
    await sleep(700);
  }
  return null;
}

/** Starts a batch the laptop allowed; skip = indexes of files already on the laptop that are not to be sent again. */
export async function start(id, skip) {
  const r = await send('start', { b: id, skip: (skip || []).join(',') });
  if (!r.ok) return { ok: false, error: r.data.error || 'Could not start (' + r.code + ').' };
  drive(id);
  return { ok: true };
}

/** After a reload: the files are chosen again and matched to the unfinished batch by size and name. */
export function adopt(b, files) {
  const used = new Set(), mine = [];
  for (const f of b.files) {
    if (f.state === 'done' || f.state === 'held' || f.state === 'skipped') { mine[f.i] = null; continue; }
    const same = [...files].filter(x => x.size === f.size && !used.has(x));
    const pick = same.find(x => safe(x.name) === f.name) || same[0];
    if (!pick) return { ok: false, error: 'Choose the same files again (one of them was not found: ' + f.name + ').' };
    used.add(pick); mine[f.i] = pick;
  }
  drives.set(b.id, { files: mine, stop: false, note: '', problem: '' });
  drive(b.id);
  return { ok: true };
}
const safe = n => String(n).replace(/[\\/:*?"<>|]/g, '_');

let lock = null, lockers = 0;
async function wake(on) {
  try {
    if (on) { lockers++; if (!lock && navigator.wakeLock) { lock = await navigator.wakeLock.request('screen'); lock.addEventListener('release', () => { lock = null; }); } }
    else { lockers = Math.max(0, lockers - 1); if (!lockers && lock) { await lock.release(); lock = null; } }
  } catch { /* a phone may refuse (battery saver): the transfer goes on */ }
}
document.addEventListener('visibilitychange', () => { if (!document.hidden && lockers > 0 && !lock) { lockers--; wake(true); } });   // the lock is lost when the page is hidden: take it again

async function chunkOf(file, off, n) {
  const buf = await file.slice(off, off + n).arrayBuffer();
  if (buf.byteLength !== n) throw new Error('changed');
  const dig = await crypto.subtle.digest('SHA-256', buf);
  return { buf, dig };
}

async function drive(id) {
  const d = drives.get(id); if (!d) return;
  await wake(true);
  let net = 0, bad = 0, sums = {};                       // sums[file] = digests of the parts sent in this run, in order (for the whole-file check)
  const say = t => { d.note = t; };
  try {
    while (!d.stop) {
      let b;
      try { b = await batch(id); net = 0; say(''); }
      catch (e) {
        if (e.status === 404 || e.status === 401) { d.problem = 'This transfer is no longer on the laptop.'; break; }
        if (e.status === 403) { d.problem = e.message; break; }
        say('Reconnecting to the laptop…'); await sleep(Math.min(8000, 800 * 2 ** Math.min(net++, 4))); continue;
      }
      if (['done', 'cancelled', 'failed', 'refused'].includes(b.state)) break;
      if (b.state === 'paused') { say(b.msg || 'Paused.'); await sleep(900); continue; }
      if (b.state === 'interrupted') { const r = await send('resume', { b: id }); if (!r.ok && r.code !== 0) { d.problem = r.data.error || 'Could not continue.'; break; } if (r.code === 0) await sleep(1500); continue; }
      if (b.state !== 'running') { await sleep(700); continue; }
      const f = b.files.find(x => (x.state === 'pending' || x.state === 'sending') && x.have < x.size && x.size > 0);
      if (!f) { await sleep(500); continue; }          // everything is in; the laptop is checking the last files
      const file = d.files[f.i];
      if (!file || file.size !== f.size) { d.problem = '“' + f.name + '” changed on this phone, so it was stopped.'; await send('cancel', { b: id }); break; }
      const n = Math.min(b.chunk, f.size - f.have);
      let part;
      try { part = await chunkOf(file, f.have, n); }
      catch { d.problem = '“' + f.name + '” could not be read from this phone any more (moved, changed or deleted).'; await send('cancel', { b: id }); break; }
      if (f.have === 0) sums[f.i] = [];
      const mine = sums[f.i], last = f.have + n >= f.size;
      let all = '';
      if (mine && mine.length * b.chunk === f.have) { mine.push(new Uint8Array(part.dig)); if (last) { const cat = new Uint8Array(mine.length * 32); mine.forEach((x, k) => cat.set(x, k * 32)); all = hex(await crypto.subtle.digest('SHA-256', cat)); } }
      else sums[f.i] = null;                              // continued from the middle: the laptop has the earlier parts' checksums
      const p = { b: id, f: f.i, o: f.have, n, h: hex(part.dig) }; if (all) p.all = all;
      let r;
      try {
        const x = await fetch('/api/v1/beam/chunk?' + new URLSearchParams(p).toString(), { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: Object.assign({ 'Content-Type': 'application/octet-stream' }, HEAD), body: part.buf });
        let data = null; try { data = await x.json(); } catch { data = null; }
        r = { ok: x.ok, code: x.status, data: data || {} };
      } catch { r = { ok: false, code: 0, data: {} }; }
      part = null;
      if (r.ok) { bad = 0; net = 0; say(''); continue; }
      if (r.code === 0) { say('Reconnecting to the laptop…'); await sleep(Math.min(8000, 800 * 2 ** Math.min(net++, 4))); continue; }
      if (r.code === 422) { if (++bad > 6) { d.problem = 'Parts keep arriving damaged - the connection is poor. Try again closer to the laptop.'; await send('pause', { b: id }); break; } continue; }
      if (r.code === 409) { await sleep(r.data.paused || (r.data.state === 'paused') ? 900 : 250); continue; }       // wrong place / paused / one part at a time: ask again
      if (r.code === 507) { say(r.data.error || 'The laptop’s drive is full.'); await sleep(1500); continue; }
      if (r.code === 429) { await sleep(1500); continue; }
      d.problem = r.data.error || 'The laptop refused a part (' + r.code + ').'; break;
    }
  } finally { await wake(false); d.done = true; }
}

/** Stops driving (the page is going away for good); the laptop keeps what it has and the phone can continue later. */
export function letGo(id) { const d = drives.get(id); if (d) d.stop = true; drives.delete(id); }

/* ---------- pause / resume / cancel (either side) ---------- */
export const pause = id => send('pause', id ? { b: id } : null);
export const resume = id => send('resume', { b: id });
export const cancel = id => send('cancel', { b: id });

/* ---------- receiving: the laptop's offer, saved by the browser's download manager ---------- */
const receiving = new Set();                            // batches this page is already downloading (a second tap does not start a second loop)
/** 6.8: after Accept (or Continue) the laptop gives the batch its TURN (one transfer at a time): wait until the status says go. Resolves the status, or null when the batch ended, was paused or was lost. */
async function waitTurn(id, onNote) {
  for (let t = 0; t < 100000; t++) {
    let s; try { s = await batch(id); } catch (e) { if (e.status === 404) return null; await sleep(1500); continue; }
    if (onNote) onNote(s);
    if (s.state === 'queued') { await sleep(1000); continue; }
    if (['cancelled', 'done', 'failed', 'refused', 'paused', 'interrupted'].includes(s.state)) return null;
    return s;                                           // running (or ready: one transfer at a time is switched off)
  }
  return null;
}
/** Takes the laptop's offer (or, with <again>, continues one that was paused or lost) and lets the browser save every file - one file at a time, and only in this batch's turn. */
export async function receive(b, onNote, again) {
  if (receiving.has(b.id)) return { ok: true };
  receiving.add(b.id);
  try { return await receiveNow(b, onNote, again); } finally { receiving.delete(b.id); }
}
async function receiveNow(b, onNote, again) {
  const a = await send(again ? 'resume' : 'accept', { b: b.id });
  if (!a.ok) return { ok: false, error: a.data.error || (again ? 'Could not continue.' : 'Could not take the offer.') };
  const turn = await waitTurn(b.id, onNote);
  if (!turn) return { ok: true };
  for (const f of (turn.files || b.files)) {
    if (f.state === 'done' || f.state === 'failed') continue;
    const link = h('a', { href: '/api/v1/beam/get?b=' + encodeURIComponent(b.id) + '&f=' + f.i, download: f.name, style: { display: 'none' } });
    document.body.append(link); link.click(); setTimeout(() => link.remove(), 1000);
    for (let t = 0; t < 100000; t++) {                  // one file at a time: the hotspot is not shared between two downloads
      await sleep(700);
      let s; try { s = await batch(b.id); } catch (e) { if (e.status === 404) return { ok: true }; continue; }
      if (onNote) onNote(s);
      if (['cancelled', 'done', 'failed', 'paused', 'interrupted'].includes(s.state)) return { ok: true };       // stopped: "Continue" (which comes back through here) goes on from the byte it has
      const fi = s.files.find(x => x.i === f.i);
      if (!fi || fi.state === 'done' || fi.state === 'failed') break;
    }
  }
  return { ok: true };
}

/* ---------- the link speed check (Devices): numbers only, nothing is stored anywhere ---------- */
export async function speedCheck(onStep) {
  const t0 = performance.now();
  onStep && onStep('Measuring the way from the laptop…');
  const dr = await fetch('/api/v1/beam/speed/down?n=8', { credentials: 'same-origin', cache: 'no-store' });
  if (!dr.ok) { let d = {}; try { d = await dr.json(); } catch { } throw new Error(d.error || 'The check could not start.'); }
  const down = (await dr.arrayBuffer()).byteLength / MB / ((performance.now() - t0) / 1000);
  onStep && onStep('Measuring the way to the laptop…');
  const body = new Uint8Array(4 * MB); crypto.getRandomValues(body.subarray(0, 65536));
  const t2 = performance.now();
  const up = await fetch('/api/v1/beam/speed/up', { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: Object.assign({ 'Content-Type': 'application/octet-stream' }, HEAD), body });
  if (!up.ok) throw new Error('The upload check failed.');
  const upMBs = 4 / ((performance.now() - t2) / 1000);
  const rep = await send('speed/result', { down: down.toFixed(2), up: upMBs.toFixed(2) });
  return { down, up: upMBs, ok: rep.ok };
}
