/* Velora - js/sound/analyser.js (6.4): the SONG ANALYSER. It listens to the songs the owner keeps on this PC ("My songs", chosen in Settings > My songs)
   and writes down what it heard - the tempo, every beat, the loud and quiet parts, the key, and how the song feels (tender / steady / driving).
   The Beat reel then cuts to those exact beats and starts at the real chorus, without listening again. Plain maths on the decoded sound (gallery/beats.js
   finds the beat; this file adds the key and the feel); no library, nothing leaves the PC. Only the laptop's own window analyses and saves: the result is
   a few numbers per song, kept by Velora next to the folders list (a phone can read them, never write). A song that changes (new size) is heard again.
   The pure functions (chroma / keyOf / feelOf / describe) are exported so tests/ui/songs.mjs can feed them a synthetic song. */
import { analyse, HOP } from '../gallery/beats.js';

const NAMES = ['C', 'C#', 'D', 'D#', 'E', 'F', 'F#', 'G', 'G#', 'A', 'A#', 'B'];
const MAJOR = [6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88];     // Krumhansl-Kessler key profiles
const MINOR = [6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17];
export const MAX_BYTES = 40 * 1024 * 1024;                                                    // a longer file is not decoded whole (memory)

/** Strength of each of the 12 notes (C, C#, ...) over the song: the sound is sampled in short windows and each note C2-B5 measured (Goertzel). */
export function chroma(mono, rate, windows = 40) {
  const step = Math.max(1, Math.round(rate / 11025)), r = rate / step, W = 4096, n = Math.floor(mono.length / step);
  const out = new Float64Array(12);
  if (n < W * 2) return out;
  const coef = []; for (let m = 36; m < 84; m++) coef.push([m % 12, 2 * Math.cos(2 * Math.PI * (440 * Math.pow(2, (m - 69) / 12)) / r)]);
  const hann = new Float32Array(W); for (let i = 0; i < W; i++) hann[i] = .5 - .5 * Math.cos(2 * Math.PI * i / W);
  const buf = new Float32Array(W);
  for (let k = 0; k < windows; k++) {
    const at = Math.floor((n - W) * (k + .5) / windows);
    let e = 0;
    for (let i = 0; i < W; i++) { let s = 0; const b = (at + i) * step; for (let j = 0; j < step; j++) s += mono[b + j] || 0; buf[i] = s / step * hann[i]; e += buf[i] * buf[i]; }
    if (e / W < 1e-7) continue;                                     // silence says nothing about the key
    for (const [pc, c] of coef) {
      let s1 = 0, s2 = 0;
      for (let i = 0; i < W; i++) { const s0 = buf[i] + c * s1 - s2; s2 = s1; s1 = s0; }
      out[pc] += Math.sqrt(Math.max(0, s1 * s1 + s2 * s2 - c * s1 * s2)) / Math.sqrt(e * W);   // loudness-free: a quiet song counts like a loud one
    }
  }
  return out;
}

/** The key that fits the 12 note strengths best. { key: 'A minor', fit: 0..1 (how clearly one key stands out), tone: 0..1 (how much of the sound sits on a few notes) } */
export function keyOf(ch) {
  const tot = ch.reduce((a, b) => a + b, 0);
  if (!(tot > 0)) return { key: '', fit: 0, tone: 0 };
  const corr = (a, b) => { const ma = a.reduce((x, y) => x + y, 0) / 12, mb = b.reduce((x, y) => x + y, 0) / 12; let s = 0, x = 0, y = 0; for (let i = 0; i < 12; i++) { s += (a[i] - ma) * (b[i] - mb); x += (a[i] - ma) ** 2; y += (b[i] - mb) ** 2; } return x && y ? s / Math.sqrt(x * y) : 0; };
  let best = { c: -2, key: '' };
  for (let t = 0; t < 12; t++) {
    const rot = i => ch[(i + t) % 12];                              // the note strengths seen from tonic t
    const a = Array.from({ length: 12 }, (_, i) => rot(i));
    const cM = corr(a, MAJOR), cm = corr(a, MINOR);
    if (cM > best.c) best = { c: cM, key: NAMES[t] + ' major' };
    if (cm > best.c) best = { c: cm, key: NAMES[t] + ' minor' };
  }
  const sorted = Array.from(ch).sort((a, b) => b - a), top = (sorted[0] + sorted[1] + sorted[2] + sorted[3]) / tot;     // share of the four strongest notes (a chord alone: ~1; noise: ~.33)
  return { key: best.key, fit: Math.max(0, Math.min(1, best.c)), tone: Math.max(0, Math.min(1, (top - .33) / .67)) };
}

/** How the song feels: 'driving' (fast and punchy), 'tender' (slow, soft or a few clear notes - a piano ballad), or 'steady'. A hint for the Beat reel's pace. */
export function feelOf(bpm, punch, tone) {
  if (bpm >= 112 && punch >= .22) return 'driving';
  if (bpm <= 92 || (tone >= .8 && punch < .2)) return 'tender';
  return 'steady';
}

const num = (x, d = 3) => Number.isFinite(x) ? +x.toFixed(d) : 0;

/** Everything about one decoded song, as the small object Velora keeps. */
export function describe(channels, rate) {
  const res = analyse(channels, rate);
  const n = channels[0].length, mono = new Float32Array(n);
  for (const ch of channels) for (let i = 0; i < n; i++) mono[i] += ch[i] / channels.length;
  const k = keyOf(chroma(mono, rate));
  const beats = res.beats.slice(0, 2400).map(b => num(b, 3));
  return { v: 1, bpm: res.bpm, strength: num(res.strength, 3), tone: num(k.tone, 2), fit: num(k.fit, 2), key: k.key, feel: feelOf(res.bpm, res.strength, k.tone), dur: num(res.duration, 2), loud: num(res.loud, 3), beats, sec: res.sec.slice(0, 600).map(v => num(v, 2)) };
}

/** What the Beat reel needs, rebuilt from a kept result (the same shape gallery/beats.js analyse() returns). */
export function fromKept(o) {
  if (!o || !Array.isArray(o.beats) || o.beats.length < 4 || !Array.isArray(o.sec)) return null;
  return { bpm: o.bpm, strength: o.strength, beats: o.beats, duration: o.dur, sec: o.sec, loud: o.loud, feel: o.feel, key: o.key, kept: true,
    cuts: every => cutsFrom(o.beats, o.sec, every) };
}
function cutsFrom(beats, sec, every = 2, len = 4) {                 // the same rule as beats.js cutPlan (rarer in quiet parts, denser in loud)
  const out = []; let next = 0;
  for (let i = 0; i < beats.length; i++) {
    if (i < next) continue;
    const e = sec[Math.min(sec.length - 1, Math.floor(beats[i] / len))] ?? 1;
    const step = e < .6 ? Math.min(8, every * 2) : e > 1.3 ? Math.max(1, Math.ceil(every / 2)) : every;
    out.push(beats[i]); next = i + step;
  }
  return out;
}

/* ------------------------------------------------------------------ the kept results (asked from the laptop) */
export const kept = new Map();                                     // song id -> result
let loaded = false;
export async function loadKept(force) {
  if (loaded && !force) return kept;
  try {
    const r = await fetch('/api/v1/music/analysis', { cache: 'no-store', credentials: 'same-origin' });
    if (r.ok) { const j = await r.json(); kept.clear(); for (const id of Object.keys(j)) kept.set(id, j[id]); loaded = true; }
  } catch { /* the songs simply count as not heard yet */ }
  return kept;
}

/* ------------------------------------------------------------------ the listening job (one at a time, in the laptop's window) */
export const job = { running: false, done: 0, total: 0, name: '', failed: [], note: '', stop: false };
const listeners = new Set();
export const onJob = fn => { listeners.add(fn); return () => listeners.delete(fn); };
const tell = () => listeners.forEach(f => { try { f(job); } catch { /* a closed page */ } });

/** Listen to one song and keep the result. Throws a short plain message when it cannot. */
export async function listen(t) {
  if (t.size > MAX_BYTES) throw new Error('too big to listen to (over 40 MB)');
  const r = await fetch('/api/v1/music/file/' + encodeURIComponent(t.id), { cache: 'no-store', credentials: 'same-origin' });
  if (r.status === 423) throw Object.assign(new Error('a file transfer is running'), { wait: true });
  if (!r.ok) throw new Error('could not be read');
  const ab = await r.arrayBuffer();
  const AC = window.AudioContext || window.webkitAudioContext;
  if (!AC) throw new Error('this window cannot decode sound');
  const ac = new AC();
  let buf; try { buf = await ac.decodeAudioData(ab); } catch { throw new Error('is not a sound Velora can read'); } finally { ac.close().catch(() => { }); }
  if (buf.duration < 8) throw new Error('is too short to find a beat');
  await new Promise(x => setTimeout(x, 0));
  const out = describe(Array.from({ length: Math.min(2, buf.numberOfChannels) }, (_, i) => buf.getChannelData(i)), buf.sampleRate);
  const p = await fetch('/api/v1/music/analysis/' + encodeURIComponent(t.id), { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', 'X-Velora': '1', 'X-Muse': '1' }, body: JSON.stringify(out) });
  if (!p.ok) { let m = 'could not be saved'; try { m = (await p.json()).error || m; } catch { } throw new Error(m); }
  out.sz = t.size; kept.set(t.id, out);
  return out;
}

/** Listen to every song that has no result yet (or all, with force). Safe to call twice: a running job is not started again. */
export async function listenAll(tracks, force = false) {
  if (job.running) return job;
  await loadKept(true);
  const todo = tracks.filter(t => force || !kept.has(t.id));
  Object.assign(job, { running: true, done: 0, total: todo.length, name: '', failed: [], note: '', stop: false }); tell();
  for (const t of todo) {
    if (job.stop) break;
    job.name = (t.artist ? t.artist + ' - ' : '') + t.title; tell();
    try { await listen(t); }
    catch (e) { if (e && e.wait) { job.note = 'Paused: a file transfer is running. Try again after it.'; break; } job.failed.push(job.name + ' ' + ((e && e.message) || 'could not be heard')); }
    job.done++; tell();
    await new Promise(x => setTimeout(x, 30));                     // the window stays smooth between songs
  }
  job.running = false; job.name = ''; if (job.stop) job.note = 'Stopped.'; tell();
  return job;
}
export const stopListening = () => { job.stop = true; };
export { HOP };
