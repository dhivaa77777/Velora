/* Velora - js/gallery/pulse.js: PULSE (4.5.5, phone). Your photos as a live show cut to the beat - the beat-synced edit videos, but live and under your thumb.
     - the beat comes from the music that is playing (the low part of the sound, with an adaptive threshold); with no music (or silence) a quiet metronome
       at the song's tempo (or 100 bpm) keeps the show going, so it always moves
     - the energy of the music decides the cuts: calm = a long slow push-in and a cut every 8 beats, medium every 4, strong every 2 with the big effects
     - never the same effect twice in a row; eight effects (cut, punch, flash, whip, glitch, mirror, split, stutter)
     - touch: tap = an instant burst and the next photo, hold = slow motion, flick = a whip in that direction
     Plain transforms and opacity (Web Animations), one photo layer at a time + the next one ready; the screen stays awake while it plays.
     Contact Sheet photos are never used. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { display, tierFor } from './lib.js';
import { reduced, tint } from './fx.js';
import { pool, shuffled, screenBottom } from './live.js';
import { musicFor } from './music.js';
import { keepAwake } from './awake.js';
import * as P from '../sound/player.js';
import { want, attach } from '../core/images.js';

const EFFECTS = ['punch', 'flash', 'whip', 'glitch', 'mirror', 'split', 'stutter', 'cut'];
const BIG = ['flash', 'whip', 'glitch', 'mirror', 'split', 'stutter'];
const SMALL = ['punch', 'cut'];

/** Which effect next: never the one before; strong music = the big ones, calm = the small ones. Pure - the tests use it. */
export function chooseEffect(prev, energy, rnd = Math.random) {
  const set = (energy > .45 ? BIG : SMALL).filter(e => e !== prev);
  return set[Math.floor(rnd() * set.length)];
}
/** How many beats a photo stays: calm 8, medium 4, strong 2 (slow motion doubles it). */
export const beatsPerCut = (energy, slow) => (energy > .55 ? 2 : energy > .3 ? 4 : 8) * (slow ? 2 : 1);

export function page(root, _arg, ctx) {
  const list = shuffled(pool());
  if (list.length < 2) { root.append(h('div.card.empty', h('h2', 'Pulse needs a few photos'), h('p', 'Open a folder with at least two photos.'))); return; }
  const mu = musicFor('ctl');
  const release = keepAwake();
  /* 5.0.1: the stage is a tall rectangle that fills the phone down to the music bar - no empty band below it. Every photo is
     shown WHOLE (faces never cut off) over a soft blurred copy of itself; a photo with nearly the stage's own shape fills it. The
     long instruction line is gone: one short tip inside the stage, which fades. Photos come once through the Image Hub (before,
     each was downloaded twice: once to get it ready and once to show it). */
  const stage = h('div.lv-stage.pu-stage', { role: 'img', 'aria-label': 'Photos cutting to the beat. Tap for a burst, hold for slow motion, flick to whip.' });
  const layer = () => h('div.pu-layer', h('img.pu-bg', { alt: '', draggable: 'false' }), h('img.pu-img', { alt: '', draggable: 'false' }));
  const A = layer(), B = layer(), flash = h('div.pu-flash'), split = h('div.pu-split', h('i'), h('i'));
  const fxName = h('span.pu-fx', { hidden: true }, '-'), bpmEl = h('span.pu-bpm', { hidden: true }, '');
  const open = h('button.btn.sm.pu-open', { type: 'button', 'aria-label': 'Open this photo', onclick: e => { e.stopPropagation(); ctx.open(list, idx, null); } }, icon('film'), 'Open');
  const bar = h('div.pu-bar', mu.button, bpmEl, fxName, open);
  const who = h('div.pu-who');
  const tip = h('div.pu-tip');
  stage.append(A, B, split, flash, tip, who, bar);
  root.append(h('div.pu-page',
    h('header.g-head', h('div', h('div.kicker', 'Pulse'), h('h1', 'Photos on the beat'))),
    stage));
  let tipT = 0;
  const setTip = () => {
    clearTimeout(tipT);
    tip.textContent = P.st.playing ? 'Tap = burst · hold = slow · flick = whip' : 'Press ♪ - the photos follow the music';
    tip.classList.remove('gone');
    if (P.st.playing) tipT = setTimeout(() => tip.classList.add('gone'), 5000);
  };
  let wasPlaying = null;
  const offMusic = P.subscribe(s => { if (s.playing !== wasPlaying) { wasPlaying = s.playing; setTip(); } });
  wasPlaying = P.st.playing; setTip();

  let idx = -1, front = A, back = B, lastEffect = '', n = 0, avg = 0, lastBeat = 0, lastOnset = 0, kick = 0, slow = false, energy = .3, raf = 0, dead = false;
  const vis = new Float32Array(8);
  const bpm = () => (P.st.track && P.st.track.bpm) || 100;
  const sizeTier = () => tierFor(Math.max(stage.clientWidth, stage.clientHeight * .7) || 390);
  const preload = i => { const p = list[(i + list.length) % list.length]; want(sizeTier(), p, { lane: 'next' }).catch(() => { }); };

  function setPhoto(lay, i) {
    const p = list[(i + list.length * 4) % list.length], im = lay.querySelector('.pu-img'), bg = lay.querySelector('.pu-bg'), t = sizeTier();
    attach(im, t, p, { lazy: false }); attach(bg, t, p, { lazy: false });
    // nearly the stage's shape: fill it (top kept, where faces are); otherwise the whole photo over its blurred copy
    const ar = p.w > 0 && p.h > 0 ? p.w / p.h : .75, sar = (stage.clientWidth || 1) / (stage.clientHeight || 1);
    lay.classList.toggle('fill', Math.abs(ar - sar) < .14);
    lay.style.setProperty('--c', p.c || '#222');
    return p;
  }
  // the stage reaches down to the music bar (or the tab bar), measured again when the window changes
  function fit() {
    const top = stage.getBoundingClientRect().top + (document.scrollingElement ? document.scrollingElement.scrollTop : scrollY);
    const dock = document.querySelector('.music-dock:not(.tuck)');
    let bottom = screenBottom();
    if (dock) { const d = dock.getBoundingClientRect(); if (d.top < bottom && d.top > top + 200) bottom = d.top; }
    stage.style.height = Math.max(360, Math.floor(bottom - top - 12)) + 'px';
  }
  const onRes = () => fit(); addEventListener('resize', onRes);
  fit(); setTimeout(fit, 400);
  function show(i, effect, dir) {
    const old = front; [front, back] = [back, front];
    idx = (i + list.length * 4) % list.length;
    const p = setPhoto(front, idx); tint(p);
    if (who.textContent !== display(p.muse)) { who.textContent = display(p.muse); who.classList.remove('in'); void who.offsetWidth; who.classList.add('in'); }   // 5.0.1: a new name rises in
    front.style.zIndex = 2; old.style.zIndex = 1;
    animate(effect, front, old, dir || (Math.random() < .5 ? 1 : -1));
    preload(idx + 1);
    fxName.textContent = effect;
  }
  function animate(effect, inn, out, dir) {
    const mo = !reduced(), ease = 'cubic-bezier(.2,.8,.2,1)';
    inn.getAnimations().forEach(a => a.cancel()); out.getAnimations().forEach(a => a.cancel());
    inn.style.opacity = 1; out.style.opacity = 0;
    if (!mo || !inn.animate) return;
    const go = (el, kf, d, e = ease) => el.animate(kf, { duration: d, easing: e, fill: 'none' });
    const fl = (a = .85, d = 220) => flash.animate([{ opacity: a }, { opacity: 0 }], { duration: d, easing: 'ease-out' });
    switch (effect) {
      case 'punch': go(inn, [{ transform: 'scale(1.16)' }, { transform: 'scale(1)' }], 260); break;
      case 'flash': fl(); go(inn, [{ transform: 'scale(1.1)', filter: 'brightness(2)' }, { transform: 'scale(1)', filter: 'brightness(1)' }], 300); break;
      case 'whip': out.style.opacity = 1; go(out, [{ transform: 'translateX(0)', filter: 'blur(0)' }, { transform: 'translateX(' + -dir * 70 + '%)', filter: 'blur(14px)' }], 240); go(inn, [{ transform: 'translateX(' + dir * 70 + '%)', filter: 'blur(14px)' }, { transform: 'translateX(0)', filter: 'blur(0)' }], 240); setTimeout(() => { if (!dead) out.style.opacity = 0; }, 240); break;
      case 'glitch': go(inn, [{ transform: 'translateX(-14px)', filter: 'hue-rotate(90deg) saturate(3)' }, { transform: 'translateX(12px)', filter: 'hue-rotate(-70deg) saturate(2.4)' }, { transform: 'translateX(-5px)', filter: 'hue-rotate(40deg)' }, { transform: 'none', filter: 'none' }], 240, 'steps(4, end)'); break;
      case 'mirror': go(inn, [{ transform: 'scaleX(-1) scale(1.08)' }, { transform: 'scaleX(1) scale(1)' }], 320); break;
      case 'split': split.style.setProperty('--u', 'url(' + inn.querySelector('.pu-img').src + ')'); split.animate([{ opacity: 1 }, { opacity: 1, offset: .8 }, { opacity: 0 }], { duration: 360 }); go(inn, [{ opacity: 0 }, { opacity: 0, offset: .8 }, { opacity: 1 }], 360, 'linear'); break;
      case 'stutter': go(inn, [{ opacity: 1 }, { opacity: 0 }, { opacity: 1 }, { opacity: 0 }, { opacity: 1 }], 260, 'steps(1, end)'); fl(.35, 260); break;
      default: break;                                                          // cut
    }
  }
  function cut(forced, dir) { show(idx + 1, forced || chooseEffect(lastEffect, energy), dir); lastEffect = fxName.textContent; }

  function beat(t) {
    lastBeat = t; n++; kick = 1;
    const lv = P.st.playing ? P.level() : .35; energy = energy * .85 + lv * .15;
    if (n % beatsPerCut(energy, slow) === 0) cut();
    else if (energy > .45 && n % 2 === 0 && !reduced() && front.animate) front.animate([{ transform: 'scale(1.045)' }, { transform: 'scale(1)' }], { duration: 160, easing: 'ease-out' });
    bpmEl.textContent = Math.round(bpm()) + ' bpm';
  }
  function frame(t) {
    if (dead) return;
    raf = requestAnimationFrame(frame);
    if (document.hidden) return;
    P.bars(vis);
    const low = (vis[0] + vis[1] + vis[2]) / 3; avg = avg * .94 + low * .06;
    if (P.st.playing && low > avg * 1.35 + .06 && t - lastBeat > 230) { lastOnset = t; beat(t); }
    else if ((!P.st.playing || t - lastOnset > 1400) && t - lastBeat > 60000 / bpm()) beat(t);   // no usable beat: the metronome
    kick *= .9; stage.style.setProperty('--kick', kick.toFixed(3));
  }

  // touch: tap = burst, hold = slow motion, flick = whip
  let down = null, holdT = 0;
  stage.addEventListener('pointerdown', e => {
    if (e.target.closest('button, a, .pu-bar')) return;
    down = { x: e.clientX, y: e.clientY, t: performance.now() };
    holdT = setTimeout(() => { slow = true; stage.classList.add('slow'); if (navigator.vibrate) navigator.vibrate(8); }, 380);
  });
  const end = e => {
    clearTimeout(holdT);
    if (!down) return;
    const dx = e.clientX - down.x, dy = e.clientY - down.y, was = slow; down = null;
    if (was) { slow = false; stage.classList.remove('slow'); return; }
    if (Math.abs(dx) > 50 && Math.abs(dx) > Math.abs(dy)) { cut('whip', dx < 0 ? 1 : -1); if (navigator.vibrate) navigator.vibrate(6); }
    else if (Math.abs(dx) < 12 && Math.abs(dy) < 12) { cut(chooseEffect(lastEffect, 1)); if (navigator.vibrate) navigator.vibrate(10); }
  };
  stage.addEventListener('pointerup', end);
  stage.addEventListener('pointercancel', () => { clearTimeout(holdT); down = null; slow = false; stage.classList.remove('slow'); });

  show(0, 'cut');
  raf = requestAnimationFrame(frame);
  onLeave(() => { dead = true; cancelAnimationFrame(raf); clearTimeout(holdT); clearTimeout(tipT); offMusic(); removeEventListener('resize', onRes); release(); mu.leave(); });
}
