/* Velora - js/gallery/beatreel.js (6.1): BEAT REEL. Pick some photos (Favourites, a Board, your picked photos or everything) and one of YOUR songs from
   My songs: Velora listens to the whole song first (gallery/beats.js finds the tempo and every beat from the sound alone), then plays the song while the
   photos change EXACTLY on the beat - slower in the quiet parts, faster in the loud ones. It is a live show: nothing is exported or saved, the song
   is only held in memory while it plays, and the photos come through the Image Hub like everywhere else. (Pulse, on the phone, reacts to the music
   as it plays; this one has read the song in advance, so a cut never arrives late.)
   What makes it a show and not a slideshow:  the photo never has black bars (a soft copy of itself fills the sides), every beat - not only the cuts -
   breathes through the screen, the loud parts hit harder, the pictures change with fourteen looks (6.6: Auto, which fits the look and the pace to the song, Mixed, hard hits and soft flowing ones),
   you can start at the loudest part of the song, pause, seek on the bar, skip a photo, change the volume, and the controls fade away in full screen.
   Keys: Space pause / play · F full screen · M mute · → next photo · ← back 10 s.   Behind the Settings switch "Beat reel". Contact Sheet photos are never shown. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { want } from '../core/images.js';
import { allPhotos, favPhotos } from './lib.js';
import { toast } from '../core/ui.js';
import * as P from '../sound/player.js';
import { keepAwake } from './awake.js';
import * as K from './marks.js';
import { analyse } from './beats.js';
import * as An from '../sound/analyser.js';
import { prefs } from '../core/ui.js';
import { basket } from './filters.js';
import { reduced, count } from './fx.js';
import { shuffled } from './live.js';
import { takeWanted } from './boards.js';

/* 6.6: the looks, grouped. The five that were here (Mixed, Punch, Whip, Flash, Clean cut) are unchanged; added: "Auto" (the reel chooses the look
   for each change from the song's tempo, feel and loudness - the new default) and eight more, hard hits and soft, flowing ones, so slow songs,
   fast songs, rap and long songs each have looks that fit them. */
const LOOK_GROUPS = [
  ['Fits the song', [['auto', 'Auto - fits the song'], ['mixed', 'Mixed']]],
  ['Hard hits', [['punch', 'Punch'], ['whip', 'Whip'], ['flash', 'Flash'], ['shake', 'Shake'], ['tilt', 'Tilt'], ['cut', 'Clean cut']]],
  ['Soft and flowing', [['fade', 'Soft fade'], ['drift', 'Drift'], ['blur', 'Blur in'], ['wipe', 'Wipe'], ['zoom', 'Zoom out'], ['slide', 'Slide up']]]
];
const MIX = ['punch', 'whip', 'flash', 'cut'];
/* what Auto chooses from: quiet parts are soft, loud parts hit, fast songs whip and flash, slow ones drift */
const POOLS = { soft: ['fade', 'drift', 'blur', 'wipe'], flow: ['drift', 'zoom', 'slide', 'fade', 'blur', 'wipe'], beat: ['punch', 'slide', 'zoom', 'tilt', 'wipe', 'whip'], hard: ['punch', 'shake', 'whip', 'flash', 'tilt'], fast: ['whip', 'flash', 'shake', 'punch', 'tilt', 'zoom'] };
/** How many beats between photos (1, 2 or 4) so that a change lasts a fitting time for the song: quick for a driving song, long for a tender one, a little calmer for a very long song. */
export function paceFor(a) {
  const per = 60 / Math.max(60, Math.min(200, (a && a.bpm) || 110)), feel = (a && a.feel) || 'steady';
  const aim = (feel === 'driving' ? .65 : feel === 'tender' ? 2.4 : 1.3) * ((a && a.duration) > 360 ? 1.3 : 1);
  return [1, 2, 4].reduce((b, v) => (Math.abs(v * per - aim) < Math.abs(b * per - aim) ? v : b), 2);
}
/** The set of looks Auto picks from, for a song and the loudness (1 = usual) at this moment. */
export function poolFor(a, e) {
  const bpm = (a && a.bpm) || 110, feel = (a && a.feel) || 'steady';
  if (e < .6) return POOLS.soft;
  if (feel === 'tender') return e > 1.3 ? POOLS.beat : POOLS.flow;
  if (feel === 'driving' || bpm >= 132) return e < .85 ? POOLS.beat : POOLS.fast;
  return e > 1.3 ? POOLS.hard : POOLS.beat;
}
const heard = new Map();                                     // track id -> analysis (kept for this visit)
const clock = s => { s = Math.max(0, Math.floor(s || 0)); return Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0'); };

export function page(root, _arg, ctx) {
  ctx.list = [];
  let stop = false, el = null, url = '', raf = 0, release = null, run = 0, paused = false, an = null, cuts = [], ci = 0, bi = 0, list = [], k = 0, ready = [], me = 0, idle = 0, vol = P.st && P.st.vol != null ? P.st.vol : .8;
  const status = h('p.muted.small', 'Choose your photos and a song, then press Play.');
  const mkLayer = () => { const bg = h('img.bg', { alt: '', draggable: 'false' }), fg = h('img.fg', { alt: '', draggable: 'false' }); return { box: h('div.br-layer', bg, fg), bg, fg }; };
  const L = [mkLayer(), mkLayer()]; let top = 0;
  const flash = h('i.br-flash'), beat = h('i.br-beat'), dot = h('i.br-dot'), prog = h('div.br-prog', { role: 'slider', tabindex: '0', 'aria-label': 'Song position', 'aria-valuemin': '0', 'aria-valuemax': '100', 'aria-valuenow': '0' }, h('i')), clockEl = h('span.br-clock', '0:00');
  const title = h('div.br-title'), bpmEl = h('span.br-bpm');
  const hud = h('div.br-hud', dot, bpmEl, prog, clockEl);
  const loading = h('div.br-loading', h('i'), h('span', 'Listening to the song…'));
  const stage = h('div.br-stage', { 'aria-label': 'Beat reel', tabindex: '0' }, L[0].box, L[1].box, beat, flash, title, hud, loading, h('div.br-hint', icon('music'), h('b', 'Your photos will move to the beat here'), h('span', 'Press Play, then F for full screen.')));

  const mk = (label, node) => h('label', h('span.small.muted', label), node);
  const sel = (aria, opts, val) => h('select', { 'aria-label': aria }, opts.map(([v, t]) => h('option', { value: v, selected: v === val || null }, t)));
  const from = h('select', { 'aria-label': 'Photos' }), song = h('select', { 'aria-label': 'Song' });
  let pace = 2, lastLook = '', rot = 0, fadeFrom = 0, holdT = 0, beatSec = .5;
  const power = sel('How often the photo changes', [['auto', 'Auto - fits the song'], ['4', 'Calm - every 4 beats'], ['2', 'Medium - every 2 beats'], ['1', 'Strong - every beat']], 'auto');
  const look = h('select', { 'aria-label': 'Look of the changes' }, LOOK_GROUPS.map(([g, opts]) => h('optgroup', { label: g }, opts.map(([v, t]) => h('option', { value: v, selected: v === 'auto' || null }, t)))));
  const where = sel('Where to start', [['start', 'From the beginning'], ['loud', 'At the loudest part']], 'start');
  const volume = h('input', { type: 'range', min: '0', max: '1', step: '0.02', value: String(vol), 'aria-label': 'Volume', oninput: e => { vol = +e.target.value; if (el) el.volume = vol; } });
  const sources = () => {
    const out = [['fav', 'Favourites'], ...K.allBoards().map(([n, c]) => ['b:' + n, 'Board: ' + n + ' (' + c + ')'])];
    if (basket.size()) out.push(['basket', 'The ' + basket.size() + ' picked photos']);
    out.push(['all', 'Every photo']);
    return out;
  };
  from.replaceChildren(...sources().map(([v, t]) => h('option', { value: v }, t)));
  const w = takeWanted(); if (w && [...from.options].some(o => o.value === w)) from.value = w;
  const photosFor = v => { const l = v === 'fav' ? favPhotos() : v === 'basket' ? basket.photos() : v === 'all' ? allPhotos() : K.boardPhotos(v.slice(2)); return l.filter(K.markable); };

  const go = h('button.btn.primary', { type: 'button', onclick: () => { if (!run) start(); else if (paused) resume(); else pauseIt(); } }, icon('play'), 'Play');
  const stopBtn = h('button.btn.ghost', { type: 'button', hidden: true, onclick: () => end('Stopped.') }, 'Stop');
  const next = h('button.btn.ghost', { type: 'button', hidden: true, title: 'Next photo now', onclick: () => skipNow() }, 'Next photo');
  const full = h('button.btn.ghost', { type: 'button', title: 'Full screen (F)', hidden: !document.documentElement.requestFullscreen, onclick: () => fs() }, icon('fullscreen'), 'Full screen');         // an iPhone has no full screen for a page: no button
  root.append(h('header.g-head', h('div', h('div.kicker', 'Photo tools'), h('h1', 'Beat reel'), h('p.muted', 'Your photos change exactly on the beat of one of your own songs. Nothing is saved or exported.'))),
    h('section.card.br-card', h('div.br-pick', mk('Photos', from), mk('Song', song), mk('Pace', power), mk('Look', look), mk('Start', where), mk('Volume', volume)), h('div.row.br-btns', go, stopBtn, next, full), status), stage);

  (async () => {
    const m = await P.loadMine().catch(() => null);
    if (stop) return;
    const l = (m && m.list) || [];
    if (!l.length) { song.replaceChildren(h('option', { value: '' }, 'No songs yet')); go.disabled = true; status.textContent = 'No songs found. Add a music folder in Settings → Music, then come back.'; return; }
    song.replaceChildren(...l.map((t, i) => h('option', { value: String(i) }, t.title || t.name || ('Song ' + (i + 1)))));
  })();

  function fs() { if (document.fullscreenElement) document.exitFullscreen(); else if (stage.requestFullscreen) stage.requestFullscreen().catch(() => { }); }
  const wake = () => { stage.classList.add('awake'); clearTimeout(idle); idle = setTimeout(() => stage.classList.remove('awake'), 2600); };
  stage.addEventListener('pointermove', wake); stage.addEventListener('pointerdown', wake);

  async function readSong(t) {
    if (heard.has(t.id)) return heard.get(t.id);
    const r = await fetch('/api/v1/music/file/' + encodeURIComponent(t.id), { cache: 'no-store', credentials: 'same-origin' });
    if (!r.ok) throw new Error('The song could not be read.');
    const blob = await r.blob();
    // 6.4: a song the analyser already heard (Settings > My songs) is not listened to again - its beats, loud part and feel are kept
    if ((prefs().songs_analyse || 'on') === 'on') {
      await An.loadKept();
      let k = An.fromKept(An.kept.get(t.id));
      if (!k) { try { k = An.fromKept(await An.listen(t)); } catch { k = null; } }
      if (k) { const out = { ...k, blob }; heard.set(t.id, out); return out; }
    }
    const ab = await blob.arrayBuffer();
    const ac = new (window.AudioContext || window.webkitAudioContext)();
    let buf; try { buf = await ac.decodeAudioData(ab); } finally { ac.close().catch(() => { }); }
    await new Promise(r2 => setTimeout(r2, 0));
    const res = analyse(Array.from({ length: Math.min(2, buf.numberOfChannels) }, (_, i) => buf.getChannelData(i)), buf.sampleRate);
    const out = { ...res, blob }; heard.set(t.id, out);
    return out;
  }

  const fetchMore = async () => { while (ready.length < 3 && !stop && me === run && list.length) { const p = list[k++ % list.length]; try { const u = await want('g', p, { lane: 'now' }); if (u && me === run) ready.push(u); } catch { break; } } };
  const lower = (arr, t) => { let lo = 0, hi = arr.length; while (lo < hi) { const m = (lo + hi) >> 1; if (arr[m] < t) lo = m + 1; else hi = m; } return lo; };

  async function start() {
    list = shuffled(photosFor(from.value));
    if (list.length < 3) { toast('Pick at least 3 photos: add some to Favourites or a Board first.', true); return; }
    const t = ((P.mine && P.mine.list) || [])[+song.value];
    if (!t) return;
    me = ++run; go.disabled = true; stage.classList.add('reading'); status.textContent = 'Listening to the song to find its beat…';
    try { an = await readSong(t); } catch (e) { run = 0; go.disabled = false; stage.classList.remove('reading'); status.textContent = (e && e.message) || 'The song could not be read.'; return; }
    stage.classList.remove('reading');
    if (stop || me !== run) return;
    try { if (P.st.playing) await P.pause(); } catch { }
    /* 6.6: "Auto" pace works out from the tempo, the feel AND the length of the song how many beats a photo stays (a 70 bpm ballad and a
       170 bpm dance track both get changes that last a fitting time; a very long song is a little calmer). A pace the owner chose is kept. */
    pace = power.value === 'auto' ? paceFor(an) : +power.value; lastLook = ''; rot = 0; fadeFrom = 0;
    cuts = an.cuts(pace);
    if (!cuts.length) { run = 0; go.disabled = false; status.textContent = 'No beat found in this song. Try another one.'; return; }
    url = URL.createObjectURL(an.blob); el = new Audio(url); el.preload = 'auto'; el.volume = vol;
    const from0 = where.value === 'loud' ? an.loud : 0;
    release = keepAwake(); paused = false; k = 0; ready = [];
    stage.classList.add('on'); wake();
    go.disabled = false; go.replaceChildren(icon('pause'), 'Pause'); stopBtn.hidden = false; next.hidden = false;
    bpmEl.textContent = an.bpm + ' bpm' + (an.key ? ' · ' + an.key : '');
    status.textContent = an.bpm + ' beats a minute · ' + count(cuts.length) + ' changes of photo · ' + count(list.length) + ' photos' + (from0 ? ' · starting at ' + clock(from0) : '');
    title.textContent = t.title || t.name || ''; title.classList.remove('show'); void title.offsetWidth; title.classList.add('show');
    await fetchMore();
    if (stop || me !== run) return;
    place(ready.shift() || '', 'cut'); fetchMore();
    el.currentTime = from0; ci = lower(cuts, from0 + .05); bi = lower(an.beats, from0 + .02); fadeFrom = from0; beatSec = 60 / Math.max(60, Math.min(200, an.bpm || 110));
    el.volume = 0;                                         // the song fades in (and out at the end) instead of starting and stopping with a jolt
    try { await el.play(); } catch { end('The browser would not start the song. Press Play again.'); return; }
    el.onended = () => end('The song ended. Press Play to run it again.');
    const my = me;
    const tick = () => {
      if (stop || my !== run || !el) return;
      const now = el.currentTime;
      el.volume = Math.max(0, Math.min(1, vol * Math.min(Math.max(0, now - fadeFrom) / 1.2, an.duration ? Math.max(0, an.duration - now) / 3 : 1, 1)));
      if (!paused) {
        while (bi < an.beats.length && an.beats[bi] <= now + .02) { if (an.beats[bi] >= now - .2) pulse(an.beats[bi], bi); bi++; }
        while (ci < cuts.length && cuts[ci] <= now + .03) {
          if (cuts[ci] >= now - .25) { const u = ready.shift(); if (u) { const lk = pickLook(ci, now); place(u, lk, energyAt(now)); fetchMore(); } }
          ci++;
        }
      }
      const f = an.duration ? Math.min(1, now / an.duration) : 0;
      prog.firstChild.style.width = (f * 100).toFixed(2) + '%'; prog.setAttribute('aria-valuenow', String(Math.round(f * 100))); clockEl.textContent = clock(now) + ' / ' + clock(an.duration);
      raf = requestAnimationFrame(tick);
    };
    raf = requestAnimationFrame(tick);
  }

  const energyAt = tm => (an && an.sec ? Math.min(2, an.sec[Math.min(an.sec.length - 1, Math.floor(tm / 4))] ?? 1) : 1);
  /** The look for the change at `now`. Auto never repeats the look just used and walks through the set it picked, so a long song does not feel the same. */
  const pickLook = (i, now) => {
    if (reduced()) return 'cut';
    const v = look.value;
    if (v === 'mixed') return MIX[(i + (now | 0)) % MIX.length];
    if (v !== 'auto') return v;
    const pool = poolFor(an, energyAt(now));
    let pick = pool[rot++ % pool.length]; if (pick === lastLook) pick = pool[rot++ % pool.length];
    lastLook = pick; return pick;
  };
  /** Every beat breathes: a soft glow and the dot - harder in the loud parts. The first beat of every bar of four swells a little more. */
  function pulse(tm, idx = 1) {
    if (reduced() || !an) return;
    const bar = idx % 4 === 0, e = energyAt(tm), a = (.1 + .16 * Math.min(1.6, e) / 1.6) * (bar ? 1.5 : 1);
    beat.animate([{ opacity: a }, { opacity: 0 }], { duration: bar ? 520 : 380, easing: 'ease-out' });
    dot.animate([{ transform: 'scale(' + (bar ? 2.4 : 1.9) + ')', opacity: 1 }, { transform: 'scale(1)', opacity: .55 }], { duration: 260, easing: 'ease-out' });
  }
  function pauseIt() { if (!el || paused) return; paused = true; el.pause(); go.replaceChildren(icon('play'), 'Resume'); status.textContent = 'Paused.'; }
  function resume() { if (!el || !paused) return; el.play().then(() => { paused = false; go.replaceChildren(icon('pause'), 'Pause'); status.textContent = an.bpm + ' beats a minute'; }).catch(() => { }); }
  function skipNow() { const u = ready.shift(); if (u) { place(u, reduced() ? 'cut' : 'punch'); fetchMore(); } }
  function seek(f) { if (!el || !an) return; const tm = Math.max(0, Math.min(an.duration - .3, f * an.duration)); el.currentTime = tm; fadeFrom = tm - .6; ci = lower(cuts, tm + .05); bi = lower(an.beats, tm + .02); }
  prog.addEventListener('pointerdown', e => { const b = prog.getBoundingClientRect(); seek((e.clientX - b.left) / b.width); });
  prog.addEventListener('keydown', e => { if (!el || !an) return; if (e.key === 'ArrowRight') { e.preventDefault(); seek((el.currentTime + 10) / an.duration); } else if (e.key === 'ArrowLeft') { e.preventDefault(); seek((el.currentTime - 10) / an.duration); } });

  /** Puts the next photo on the hidden layer (sharp on top of a soft copy of itself that fills the sides), then brings it in with its look. */
  function place(u, how, e = 1) {
    if (!u) return;
    const inc = L[1 - top], out = L[top];
    inc.fg.src = u; inc.bg.src = u; inc.box.style.zIndex = '2'; out.box.style.zIndex = '1';
    const rm = reduced();
    for (const a of [...inc.box.getAnimations({ subtree: true }), ...out.box.getAnimations({ subtree: true })]) a.cancel();
    inc.box.style.opacity = '1';
    /* 6.6: eight more looks; the harder ones hit harder in loud parts (e: 1 = the song's usual loudness) and every change is kept shorter than a beat,
       so a fast song never has one look still running when the next photo arrives */
    const w = Math.max(.7, Math.min(1.5, e)), ms = (lo, hi, k) => Math.round(Math.max(lo, Math.min(hi, beatSec * 1000 * k)));
    let hold = 280;
    if (!rm) {
      if (how === 'punch') inc.box.animate([{ transform: 'scale(' + (1.08 + .08 * w) + ')' }, { transform: 'scale(1)' }], { duration: 280, easing: 'cubic-bezier(.2,.8,.2,1)' });
      else if (how === 'whip') { inc.box.animate([{ transform: 'translateX(9%)', opacity: .2 }, { transform: 'none', opacity: 1 }], { duration: 220, easing: 'ease-out' }); out.box.animate([{ transform: 'none' }, { transform: 'translateX(-9%)' }], { duration: 220, easing: 'ease-in' }); }
      else if (how === 'flash') flash.animate([{ opacity: .9 }, { opacity: 0 }], { duration: 200 });
      else if (how === 'shake') { const s = 1.2 * w; inc.box.animate([{ transform: 'translate(' + (-2.4 * s) + '%, 0) scale(1.07)' }, { transform: 'translate(' + (2 * s) + '%, ' + (-.8 * s) + '%) scale(1.05)' }, { transform: 'translate(' + (-1.2 * s) + '%, ' + (.8 * s) + '%) scale(1.03)' }, { transform: 'translate(' + (.6 * s) + '%, 0) scale(1.01)' }, { transform: 'none' }], { duration: 300, easing: 'ease-out' }); }
      else if (how === 'tilt') inc.box.animate([{ transform: 'rotate(' + (-3 - 2 * w) + 'deg) scale(1.16)', opacity: .5 }, { transform: 'none', opacity: 1 }], { duration: 320, easing: 'cubic-bezier(.2,.8,.2,1)' });
      else if (how === 'fade') { const d = hold = ms(380, 900, 1.4); inc.box.animate([{ opacity: 0 }, { opacity: 1 }], { duration: d, easing: 'ease-in-out' }); }
      else if (how === 'drift') { const d = hold = ms(500, 1000, 1.6); inc.box.animate([{ opacity: 0 }, { opacity: 1 }], { duration: d, easing: 'ease-in-out' }); }
      else if (how === 'blur') { const d = hold = ms(350, 700, 1.2); inc.box.animate([{ filter: 'blur(22px)', opacity: .25 }, { filter: 'blur(0)', opacity: 1 }], { duration: d, easing: 'ease-out' }); }
      else if (how === 'wipe') { const d = hold = ms(300, 600, 1); inc.box.animate([{ clipPath: 'inset(0 100% 0 0)' }, { clipPath: 'inset(0 0 0 0)' }], { duration: d, easing: 'cubic-bezier(.65,0,.25,1)' }); }
      else if (how === 'zoom') { const d = hold = ms(300, 600, 1); inc.box.animate([{ transform: 'scale(.86)', opacity: .2 }, { transform: 'none', opacity: 1 }], { duration: d, easing: 'cubic-bezier(.2,.8,.2,1)' }); out.box.animate([{ transform: 'none', opacity: 1 }, { transform: 'scale(1.14)', opacity: 0 }], { duration: d, easing: 'ease-in' }); }
      else if (how === 'slide') { const d = hold = ms(280, 560, .9); inc.box.animate([{ transform: 'translateY(14%)', opacity: .2 }, { transform: 'none', opacity: 1 }], { duration: d, easing: 'cubic-bezier(.2,.8,.2,1)' }); out.box.animate([{ transform: 'none' }, { transform: 'translateY(-14%)' }], { duration: d, easing: 'ease-in' }); }
      inc.fg.animate(how === 'drift' ? [{ transform: 'scale(1.02) translateX(1.6%)' }, { transform: 'scale(1.15) translateX(-1.6%)' }] : [{ transform: 'scale(1)' }, { transform: 'scale(1.06)' }], { duration: how === 'drift' ? 8000 : 5000, easing: 'linear', fill: 'forwards' });
    }
    top = 1 - top;
    clearTimeout(holdT);                                            // a new change must never be hidden by the previous one's timer
    holdT = setTimeout(() => { if (L[1 - top]) L[1 - top].box.style.opacity = '0'; }, hold + 20);
  }

  function end(msg) {
    run = 0; cancelAnimationFrame(raf); clearTimeout(idle); clearTimeout(holdT);
    if (el) { try { el.pause(); } catch { } el.onended = null; el = null; }
    if (url) { URL.revokeObjectURL(url); url = ''; }
    if (release) { release(); release = null; }
    paused = false; ready = [];
    stage.classList.remove('on', 'reading', 'awake'); go.disabled = false; go.replaceChildren(icon('play'), 'Play'); stopBtn.hidden = true; next.hidden = true; if (msg) status.textContent = msg;
    prog.firstChild.style.width = '0%';
  }
  const key = e => {
    if (/input|select|textarea/i.test((e.target && e.target.tagName) || '') || e.ctrlKey || e.metaKey || e.altKey) return;
    if (e.key === ' ' && (document.activeElement === stage || document.fullscreenElement)) { e.preventDefault(); go.click(); }
    else if (e.key === 'f' || e.key === 'F') { if (run || document.activeElement === stage) { e.preventDefault(); fs(); } }
    else if (e.key === 'm' || e.key === 'M') { if (el) { el.muted = !el.muted; toast(el.muted ? 'Sound off.' : 'Sound on.'); } }
    else if (e.key === 'ArrowRight' && run && document.activeElement !== prog) { e.preventDefault(); skipNow(); }
    else if (e.key === 'ArrowLeft' && run && el && document.activeElement !== prog) { e.preventDefault(); seek((el.currentTime - 10) / an.duration); }
  };
  addEventListener('keydown', key);
  onLeave(() => { stop = true; removeEventListener('keydown', key); if (document.fullscreenElement) document.exitFullscreen().catch(() => { }); end(''); });
}
