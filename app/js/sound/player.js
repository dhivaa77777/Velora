/* Velora - js/sound/player.js: the one music player for the whole of Velora (laptop and phone). It writes songs with compose.js,
   renders their sounds with engine.js, and plays them through one master volume. Songs cross-fade; the NEXT song is prepared
   before the current one ends; each page (and each person) has its own genres, so the music changes as you move around.
   Nothing is downloaded or recorded: every note is made on this device. Off until the owner presses play. */
import { composeTrack } from './compose.js';
import { GENRES, GENRE_IDS, GROUPS, DEAL } from './genres.js';
import { hashStr, rng } from './theory.js';
import { prepare, makeRig } from './engine.js';
import { renderNote, SR } from './samples.js';
import { on } from '../core/lifecycle.js';

const KEY = 'velora.music.v2';
// 5.0.1: a phone (or a weak PC) gets a lighter mixing desk and a longer schedule-ahead, so a busy page (Swipe, Pulse, a big
// gallery loading) never makes the music stumble: notes are handed to the sound chip 4 s ahead instead of 2.6 s
const NAV = typeof navigator !== 'undefined' ? navigator : {};
export const LITE = (typeof location !== 'undefined' && location.protocol === 'https:') || (NAV.deviceMemory && NAV.deviceMemory <= 4) || (NAV.hardwareConcurrency && NAV.hardwareConcurrency <= 4);
const LOOK = LITE ? 4 : 2.6;                       // seconds of music scheduled ahead
const PUMP = LITE ? 200 : 120;                     // how often (ms) the next notes are handed over
const FADE = 3.2;                                  // cross-fade length (seconds)
const listeners = new Set();

export const st = {
  on: false,            // the owner wants music
  playing: false,       // sound is coming out
  loading: 0,           // 0..1 while a song is being made, 0 otherwise
  busy: false,
  track: null,          // the song on now
  next: null,           // the song prepared next
  vol: .7, muted: false,
  ctxId: 'gallery', ctxLabel: 'Gallery', genres: GROUPS.gallery.slice(),
  pinned: null,         // a genre the owner chose by hand (null = follow the page)
  elapsed: 0, length: 0,
  source: 'made',       // 'made' = songs written on this device; 'mine' = the owner's own songs from the PC (4.5.5)
  pref: null            // 5.0.1: what Play plays - 'mine', 'made', or null = My songs when there are some, else written music
};

/* ---------- saved choices (this device only) ---------- */
function load() {
  try { const o = JSON.parse(localStorage.getItem(KEY) || '{}'); if (typeof o.vol === 'number') st.vol = Math.max(0, Math.min(1, o.vol)); st.muted = !!o.muted; st.on = !!o.on; st.pinned = GENRES[o.pinned] ? o.pinned : null; st.pref = o.pref === 'mine' || o.pref === 'made' ? o.pref : null; } catch { /* first time */ }
}
function save() { try { localStorage.setItem(KEY, JSON.stringify({ vol: st.vol, muted: st.muted, on: st.on, pinned: st.pinned, pref: st.pref })); } catch { /* private mode */ } }
load();
const emit = () => listeners.forEach(f => { try { f(st); } catch { /* a listener must not stop the music */ } });
export const subscribe = f => { listeners.add(f); return () => listeners.delete(f); };

/* ---------- audio graph ---------- */
let ac = null, master = null, analyser = null, abuf = null;
function ensure() {
  if (ac) return true;
  const AC = window.AudioContext || window.webkitAudioContext;
  if (!AC) return false;
  // a phone plays at its own sound chip's rate (forcing 44.1 kHz on a 48 kHz phone made it convert every sample, live)
  try { ac = LITE ? new AC({ latencyHint: 'playback' }) : new AC({ latencyHint: 'playback', sampleRate: SR }); } catch { try { ac = new AC(); } catch { return false; } }
  master = ac.createGain(); master.gain.value = volGain();
  analyser = ac.createAnalyser(); analyser.fftSize = 1024; analyser.smoothingTimeConstant = .75; abuf = new Uint8Array(analyser.fftSize);
  master.connect(analyser); analyser.connect(ac.destination);
  return true;
}
const volGain = () => st.muted ? 0 : Math.pow(st.vol, 1.8) * 1.15;
function applyVolume() {
  if (master) master.gain.setTargetAtTime(volGain(), ac.currentTime, .05);
  if (el && !elNode) el.volume = st.muted ? 0 : Math.min(1, st.vol);       // a song from the PC playing directly (not through the master volume)
}

/* ---------- which song next ---------- */
const personGenres = name => { const h = hashStr(name || ''); return [DEAL[h % DEAL.length], DEAL[(h + 5) % DEAL.length], DEAL[(h + 11) % DEAL.length]].filter((g, i, a) => a.indexOf(g) === i); };
export const genreOfPerson = name => personGenres(name)[0];
let counter = 0, lastGenre = null, history = [], future = [];
function pickDescriptor() {
  if (future.length) return future.pop();
  let list = st.pinned ? [st.pinned] : st.genres;
  const r = rng((hashStr(st.ctxId) + (++counter) * 7919 + Date.now()) >>> 0);
  let g = list[Math.floor(r() * list.length)];
  if (list.length > 1 && g === lastGenre) g = list[(list.indexOf(g) + 1 + Math.floor(r() * (list.length - 1))) % list.length];
  // a person's songs always differ from each other, but the same person + number gives the same song
  const seed = st.ctxId.startsWith('person:') ? (hashStr(st.ctxId) + counter * 104729) >>> 0 : (Math.floor(r() * 4e9) >>> 0);
  return { genre: g, seed };
}
const make = d => composeTrack(d.genre, d.seed, d.opts);

/* ---------- playing ---------- */
let cur = null, nxt = null, timer = null, token = 0;
// cur / nxt: { track, rig, t0 (ctx time of beat 0), i (next event index), desc }

function startTrack(track, desc, fade) {
  const rig = makeRig(ac, track, { lite: LITE });
  rig.out.connect(master);
  const now = ac.currentTime, t0 = now + .12;
  rig.out.gain.setValueAtTime(0, now); rig.out.gain.linearRampToValueAtTime(1, now + Math.max(.05, fade));
  const run = { track, rig, t0, i: 0, desc, spb: rig.spb };
  return run;
}
function fadeOut(run, secs) {
  if (!run) return;
  const now = ac.currentTime;
  try { run.rig.out.gain.cancelScheduledValues(now); run.rig.out.gain.setValueAtTime(run.rig.out.gain.value, now); run.rig.out.gain.linearRampToValueAtTime(0, now + secs); } catch { /* */ }
  setTimeout(() => run.rig.dispose(), (secs + 4.5) * 1000);        // lets the last tails ring
}
function pump() {
  if (!ac || ac.state !== 'running') return;
  const now = ac.currentTime;
  for (const run of [cur, nxt]) {
    if (!run) continue;
    const ev = run.track.events, horizon = (now + LOOK - run.t0) / run.spb;
    while (run.i < ev.length && ev[run.i].b <= horizon) {
      const e = ev[run.i++];
      if (run.t0 + e.b * run.spb < now - .05) continue;                // too late (the tab was asleep): skip, do not burst
      try { run.rig.schedule(e, run.t0); } catch { /* one bad note must not stop the song */ }
    }
  }
  if (cur) {
    const len = cur.track.lengthBeats * cur.spb, el = now - cur.t0;
    st.elapsed = Math.max(0, el); st.length = len;
    if (!nxt && !st.busy && len - el < 26) preloadNext();
    if (nxt && len - el < FADE + .4) crossfade();
    if (!nxt && len - el < -1) { st.playing = false; playNext(true); }   // (should not happen) - never leave silence
  }
}
async function preloadNext() {
  st.busy = true;
  const my = token, d = pickDescriptor();
  try {
    const tr = make(d);
    await prepare(tr, null, cur ? undefined : undefined);
    if (my !== token || !ac) { return; }
    st.next = tr; st.nextDesc = d; st.preparedFor = my;
    nxt = { track: tr, desc: d, ready: true };
  } finally { st.busy = false; emit(); }
}
function crossfade() {
  if (!nxt || !nxt.ready) return;
  const nx = startTrack(nxt.track, nxt.desc, FADE);
  history.push(cur.desc); if (history.length > 20) history.shift();
  fadeOut(cur, FADE);
  // begin the new song as the old one ends
  nx.t0 = Math.max(ac.currentTime + .1, cur.t0 + cur.track.lengthBeats * cur.spb - FADE * .6);
  cur = nx; nxt = null; st.next = null; lastGenre = cur.track.genre; st.track = cur.track; st.elapsed = 0; emit();
}

/** make and start a song now (cross-fading from what is playing) */
export async function playNext(auto, backDesc) {
  stopMine();                                                          // another written song: the songs from the PC stop
  if (!ensure()) return false;
  const my = ++token;
  try { await ac.resume(); } catch { /* */ }
  const d = backDesc || pickDescriptor();
  st.on = true; st.loading = .01; st.busy = true; emit(); save();
  let tr;
  try {
    tr = make(d);
    await prepare(tr, p => { if (my === token) { st.loading = Math.max(.01, p * .98); emit(); } });
  } catch (e) { st.loading = 0; st.busy = false; emit(); return false; }
  if (my !== token) return false;
  const old = cur;
  if (old) { history.push(old.desc); if (history.length > 20) history.shift(); fadeOut(old, auto ? FADE : 1.4); }
  if (nxt && !nxt.ready) nxt = null; else if (nxt) nxt = null;
  cur = startTrack(tr, d, old ? 1.6 : .9);
  lastGenre = tr.genre; st.track = tr; st.next = null; st.loading = 0; st.busy = false; st.playing = true; st.elapsed = 0; st.length = tr.lengthBeats * cur.spb;
  clearInterval(timer); timer = setInterval(pump, PUMP); pump();
  emit();
  return true;
}

export async function play() {
  if (st.source === 'mine' && el && el.getAttribute('src')) {
    st.on = true; save();
    if (ac && ac.state === 'suspended') { try { await ac.resume(); } catch { /* */ } }
    try { await el.play(); } catch { /* the browser wants a tap */ }
    st.playing = !el.paused; emit(); return st.playing;
  }
  // 5.0.1: Play plays the owner's own songs (a music folder on this PC) when there are some, unless "Written here" was chosen
  if (st.pref !== 'made' && !cur) {
    audioEl(); ensure();                                                  // made inside the tap, so the browser lets them play
    await loadMine();
    if (mine.list.length) return playMine();
  }
  if (!ensure()) return false;
  try { await ac.resume(); } catch { /* */ }
  if (ac.state !== 'running') { st.on = true; emit(); return false; }
  st.on = true; save();
  if (cur) { st.playing = true; applyVolume(); emit(); return true; }
  return playNext(false);
}
export async function pause() {
  if (st.source === 'mine') { if (el) el.pause(); st.on = false; st.playing = false; save(); emit(); return; }
  st.on = false; st.playing = false; save();
  if (ac) { try { await ac.suspend(); } catch { /* */ } }
  emit();
}
export const toggle = () => (st.playing ? pause() : play());
export function skip() { return st.source === 'mine' ? nextMine(false) : playNext(false); }
export function back() { if (st.source === 'mine') return backMine(); const d = history.pop(); if (!d) return skip(); if (cur) future.push(cur.desc); return playNext(false, d); }
export function setVolume(v) { st.vol = Math.max(0, Math.min(1, v)); if (st.muted && v > 0) st.muted = false; applyVolume(); save(); emit(); }
export function setMuted(m) { st.muted = !!m; applyVolume(); save(); emit(); }
export const isOn = () => st.playing;

/** Page / person context. Playing music changes to the new page's kind of music (a hand-picked genre is kept). */
let ctxTimer = null;
export function setContext(id, label, genres) {
  if (st.ctxId === id) return;
  st.ctxId = id; st.ctxLabel = label; st.genres = genres.slice(); counter = 0; future = [];
  clearTimeout(ctxTimer);
  if (st.pinned) { emit(); return; }
  // a short pause so quick page flips do not thrash; and if a song is still being written when the page changes, wait for it
  // and then change (before 4.5.1 that page change was lost, and the old kind of music kept playing)
  const change = () => {
    if (st.busy) { ctxTimer = setTimeout(change, 400); return; }
    if (!st.pinned && cur && st.playing && !st.genres.includes(cur.track.genre)) playNext(false);
  };
  if ((cur && st.playing && !genres.includes(cur.track.genre)) || st.busy) ctxTimer = setTimeout(change, 700);
  else if (nxt) { nxt = null; st.next = null; }
  emit();
}
export function pin(genre) {
  const wasMine = st.source === 'mine';
  stopMine();
  st.pref = 'made';
  st.pinned = genre && GENRES[genre] ? genre : null; save(); future = []; nxt = null; st.next = null;
  if (st.on || st.playing || wasMine) playNext(false); else emit();
}
export function playPiece(index) {
  st.pref = 'made'; save();
  const d = { genre: 'classic', seed: (Math.random() * 4e9) >>> 0, opts: { piece: index } };
  return playNext(false, d);
}

/** 5.0.1: what Play plays - 'mine' (the songs from the PC) or 'made' (written on this device). Switches at once while music is on. */
export function setSource(s) {
  st.pref = s === 'mine' ? 'mine' : 'made'; save();
  if (st.pref === 'mine' && st.source !== 'mine') { if (st.playing || st.on) return playMine(); emit(); return; }
  if (st.pref === 'made' && st.source === 'mine') { const was = st.playing; stopMine(); if (was) return playNext(false); emit(); return; }
  emit();
}
/** The source Play would use now ('mine' only when there are songs). */
export const sourceNow = () => st.source === 'mine' ? 'mine' : st.pref === 'made' || (mine.loaded && !mine.list.length) ? 'made' : cur ? 'made' : st.pref === 'mine' || mine.list.length ? 'mine' : 'made';

/* ---------- My songs (4.5.5): the songs kept on the owner's PC (a music folder such as D:\Music\Pop), played by this same player ----------
   The PC lists them (/api/v1/music/library) and streams one at a time (/api/v1/music/file/ID, with Range). Nothing is copied to the phone.
   They go through the same master volume as the written music when the browser allows it; otherwise the audio element plays directly. */
export const mine = { loaded: false, loading: false, list: [], folders: [], problems: [], idx: -1, shuffle: true, error: '' };
let unsureTries = 0;
let el = null, elNode = null, order = [], pos = -1, failed = 0;

export async function loadMine(force) {
  if (mine.loading || (mine.loaded && !force)) return mine;
  mine.loading = true; emit();
  try {
    const r = await fetch('/api/v1/music/library', { cache: 'no-store' });
    if (!r.ok) throw new Error('HTTP ' + r.status);
    const j = await r.json();
    mine.list = Array.isArray(j.tracks) ? j.tracks : []; mine.folders = j.folders || []; mine.problems = j.problems || []; mine.error = '';
  } catch { mine.list = []; mine.error = 'The songs could not be loaded.'; }
  mine.loaded = true; mine.loading = false; emit();
  // 5.0.3: right after Velora starts it cannot yet tell which folders are protected, so it lists no songs for a moment - ask again
  // by itself a few times (3 s apart) instead of leaving the list empty until the panel is opened again
  if (!mine.list.length && mine.problems.some(p => /could not check the protected folders/.test(p)) && unsureTries < 5) { unsureTries++; setTimeout(() => loadMine(true), 3000); }
  else if (mine.list.length) unsureTries = 0;
  return mine;
}

function audioEl() {
  if (el) return el;
  el = new Audio(); el.preload = 'auto';
  el.addEventListener('ended', () => { if (st.source === 'mine') nextMine(true); });
  el.addEventListener('timeupdate', () => { if (st.source === 'mine') st.elapsed = el.currentTime; });
  el.addEventListener('loadedmetadata', () => { if (st.source === 'mine') { st.length = isFinite(el.duration) ? el.duration : 0; emit(); } });
  el.addEventListener('playing', () => { if (st.source === 'mine') { failed = 0; st.playing = true; st.on = true; emit(); } });
  el.addEventListener('pause', () => { if (st.source === 'mine' && !el.ended && st.playing) { st.playing = false; emit(); } });
  el.addEventListener('error', () => {
    if (st.source !== 'mine' || !el.getAttribute('src')) return;
    mine.error = 'That song could not be played.'; st.playing = false; emit();
    if (++failed < 3) nextMine(true); else failed = 0;                       // a few bad files in a row: stop, do not loop forever
  });
  if ('mediaSession' in navigator) {
    const ms = navigator.mediaSession;
    try {
      ms.setActionHandler('play', () => play()); ms.setActionHandler('pause', () => pause());
      ms.setActionHandler('nexttrack', () => skip()); ms.setActionHandler('previoustrack', () => back());
    } catch { /* not every browser has every action */ }
  }
  return el;
}

function makeOrder(first) {
  const n = mine.list.length, all = Array.from({ length: n }, (_, i) => i);
  if (mine.shuffle) {
    for (let i = n - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [all[i], all[j]] = [all[j], all[i]]; }
    if (first != null) { all.splice(all.indexOf(first), 1); all.unshift(first); }
    order = all; pos = 0;
  } else { order = all; pos = first != null ? first : 0; }
}

/* 5.0.1: a song is brought over WHOLE into this page's memory before it starts (and the next one while this one plays), so a busy
   hotspot - or photos loading at the same time - can never make it stop and start. Memory only (a blob: address, like the photos):
   never written to the phone's storage, at most three songs at once (two on a phone), all dropped when the session ends or the window closes. */
const songs = new Map();                                                   // id -> { url, p, size, ctl }
// 5.0.3 (review problem 4): a phone keeps at most 2 songs (the one playing + the next) of at most 25 MB each (about 50 MB);
// before it was up to 4 of 60 MB (about 240 MB), enough for a phone to reload the page. A bigger file simply streams.
const SONG_MAX = LITE ? 25e6 : 60e6, SONG_KEEP = LITE ? 2 : 3;
// 5.0.3 (review problem 5): a song waits at most this long for its whole file; after that it streams at once (as before 5.0.1)
const SONG_WAIT = 4000;
function dropSong(id, s) {
  if (s.ctl) { try { s.ctl.abort(); } catch { /* */ } }
  if (s.url) URL.revokeObjectURL(s.url);
  songs.delete(id);
}
function forgetSongs(keepIds) {
  for (const [id, s] of [...songs]) {
    if (keepIds && keepIds.includes(id)) continue;
    if (s.url && el && el.getAttribute('src') === s.url) continue;
    dropSong(id, s);
  }
}
function songUrl(t) {
  let s = songs.get(t.id);
  if (!s) {
    s = { url: null, size: 0, p: null, ctl: typeof AbortController === 'function' ? new AbortController() : null };
    s.p = (async () => {
      try {
        if (t.size && t.size > SONG_MAX) return null;
        const r = await fetch('/api/v1/music/file/' + encodeURIComponent(t.id), { cache: 'no-store', credentials: 'same-origin', signal: s.ctl ? s.ctl.signal : undefined });
        if (!r.ok) throw new Error('HTTP ' + r.status);
        const b = await r.blob();
        if (songs.get(t.id) !== s) return null;                            // forgotten while it came
        s.ctl = null; s.size = b.size; s.url = URL.createObjectURL(b); return s.url;
      } catch {
        // 5.0.3: a failed whole download is forgotten, so the next time this song is played it is tried again (before, it only streamed)
        if (songs.get(t.id) === s) songs.delete(t.id);
        return null;
      }
    })();
    songs.set(t.id, s);
  }
  return s.p;
}
function keepSongs(ids) { if (songs.size > SONG_KEEP) forgetSongs(ids); }
/** The whole song if it arrives within SONG_WAIT, else null (it then streams); a download that ran out of time is stopped. */
async function songUrlInTime(t) {
  let timer = 0;
  const late = new Promise(ok => { timer = setTimeout(() => ok('late'), SONG_WAIT); });
  const got = await Promise.race([songUrl(t), late]);
  clearTimeout(timer);
  if (got !== 'late') return got;
  const s = songs.get(t.id); if (s && !s.url) dropSong(t.id, s);            // never download the same song twice at once on a hotspot
  return null;
}
function prefetchNextSong() {
  if (!order.length || st.source !== 'mine') return;
  const n = mine.list[order[(pos + 1) % order.length]], c = mine.list[mine.idx];
  if (!n || !c) return;
  keepSongs([c.id, n.id]);
  songUrl(n);
}
let mineTok = 0;

async function startMine(idx) {
  const t = mine.list[idx];
  if (!t) return false;
  const my = ++mineTok;
  if (st.source !== 'mine') stopMade();
  st.source = 'mine'; st.pref = 'mine'; mine.idx = idx; mine.error = '';
  const a = audioEl();
  if (ensure()) {                                                          // through the master volume (and the little dancing bars) when the browser lets us
    try { await ac.resume(); } catch { /* */ }
    if (ac.state === 'running' && !elNode) { try { elNode = ac.createMediaElementSource(a); elNode.connect(master); } catch { /* the element plays directly */ } }
  }
  applyVolume();
  st.on = true; st.track = { title: t.title, by: t.artist, genre: 'mine', mine: true, bpm: 0, key: '' };
  st.elapsed = 0; st.length = 0; st.busy = false; st.playing = false;
  if ('mediaSession' in navigator && window.MediaMetadata) { try { navigator.mediaSession.metadata = new MediaMetadata({ title: t.title, artist: t.artist || 'My songs' }); } catch { /* */ } }
  try { a.pause(); } catch { /* */ }
  const ready = songs.get(t.id);
  st.loading = ready && ready.url ? 0 : .01; save(); emit();
  const url = await songUrlInTime(t);
  if (my !== mineTok || st.source !== 'mine') return false;                // another song was chosen meanwhile
  st.loading = 0;
  a.src = url || '/api/v1/music/file/' + encodeURIComponent(t.id);         // could not be brought over whole: it streams, as before
  keepSongs([t.id]);
  emit();
  try { await a.play(); } catch { mine.error = 'Press play to start.'; emit(); return false; }
  prefetchNextSong();
  return true;
}

/** Play the songs from the PC: one the owner chose (an index of mine.list), or - with nothing given - all of them, shuffled or in order. */
export async function playMine(i) {
  await loadMine();
  if (!mine.list.length) return false;
  makeOrder(typeof i === 'number' ? i : null);
  return startMine(order[pos]);
}
export async function nextMine(auto) {
  if (!mine.list.length) return false;
  if (!order.length || order.length !== mine.list.length) makeOrder(mine.idx >= 0 ? mine.idx : null);
  pos++;
  if (pos >= order.length) { if (mine.shuffle) makeOrder(null); else pos = 0; }
  return startMine(order[pos]);
}
export async function backMine() {
  if (el && el.currentTime > 3) { el.currentTime = 0; return true; }       // like any player: first back = the start of this song
  if (!order.length) return false;
  pos = (pos - 1 + order.length) % order.length;
  return startMine(order[pos]);
}
export function setShuffle(on) { mine.shuffle = !!on; if (mine.idx >= 0) makeOrder(mine.idx); emit(); }

/** Stop the songs from the PC (another kind of music was chosen). */
function stopMine() {
  if (st.source !== 'mine') return;
  mineTok++;
  if (el) { try { el.pause(); } catch { /* */ } el.removeAttribute('src'); try { el.load(); } catch { /* */ } }
  forgetSongs();
  st.source = 'made'; mine.idx = -1; st.playing = false; st.track = null; st.elapsed = 0; st.length = 0; st.loading = 0;
}
// the session ended / the window closes: the songs held in memory go too
for (const n of ['session-ended', 'shutdown']) on(n, () => { if (st.source === 'mine') { stopMine(); emit(); } else forgetSongs(); });

/** Silence the written music at once (the songs from the PC are starting). */
function stopMade() {
  token++; clearInterval(timer); timer = null; clearTimeout(ctxTimer);
  const old = cur; cur = null; nxt = null;
  if (old) fadeOut(old, .35);
  st.busy = false; st.loading = 0; st.next = null; st.playing = false;
}

/* ---------- reading the sound (for glows and the visualiser) ---------- */
export function level() {
  if (!analyser || !st.playing) return 0;
  analyser.getByteTimeDomainData(abuf);
  let s = 0; for (let i = 0; i < abuf.length; i++) { const v = (abuf[i] - 128) / 128; s += v * v; }
  return Math.min(1, Math.sqrt(s / abuf.length) * 5.5);
}
export function bars(out) {
  if (!analyser || !st.playing) { out.fill(0); return out; }
  const f = new Uint8Array(analyser.frequencyBinCount); analyser.getByteFrequencyData(f);
  const n = out.length;
  for (let i = 0; i < n; i++) {                                   // log-spaced bands
    const a = Math.floor(Math.pow(i / n, 1.8) * f.length * .55) + 1, b = Math.floor(Math.pow((i + 1) / n, 1.8) * f.length * .55) + 2;
    let m = 0; for (let k = a; k < b && k < f.length; k++) if (f[k] > m) m = f[k];
    out[i] = m / 255;
  }
  return out;
}

/* ---------- small sounds (love, unlock, lock) - only while the music is on ---------- */
const EAR = { page: [[84, 0], [91, .05]], love: [[79, 0], [86, .09]], unlock: [[67, 0], [71, .08], [74, .16], [79, .24]], lock: [[79, 0], [74, .09], [67, .18]] };
const earCache = {};
export function earcon(name) {
  if (!ac || !st.playing || st.muted || !EAR[name]) return;
  const t = ac.currentTime + .02;
  for (const [m, dt] of EAR[name]) {
    const k = 'b' + m; let a = earCache[k];
    if (!a) { const f = renderNote('bell', m); a = ac.createBuffer(1, f.length, SR); a.copyToChannel(f, 0); earCache[k] = a; }
    const s = ac.createBufferSource(), g = ac.createGain(); s.buffer = a; g.gain.value = .22; s.connect(g); g.connect(master); s.start(t + dt);
  }
}

addEventListener('visibilitychange', () => { if (!document.hidden && st.on && ac && ac.state === 'suspended' && st.playing) ac.resume().catch(() => { }); });
