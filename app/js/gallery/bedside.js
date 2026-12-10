/* Velora - js/gallery/bedside.js: BEDSIDE FRAME (6.2, phone). The phone becomes a quiet photo frame while it charges: one photo at a time, a slow cross-fade every 12 seconds,
   a small clock that drifts a few pixels now and then (so no part of the screen burns in), a dimmer that follows the hour (or the slider), and a sleep timer that fades the
   frame to black and lets the screen sleep again. It keeps the screen on while it runs (gallery/awake.js) and stops by itself when the timer ends or you leave.
   Photos are favourites when there are enough, else everyone's (never the Contact Sheet). Nothing is stored except your last choices on this phone. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { isFav, display, tierFor } from './lib.js';
import { img } from './fx.js';
import { pool, seeded, dayNumber, shuffled } from './live.js';
import { keepAwake } from './awake.js';

export const EVERY = 12000;
const KEY = 'velora.bedside.';
const store = { get: (k, d) => { try { const v = localStorage.getItem(KEY + k); return v == null ? d : v; } catch { return d; } }, set: (k, v) => { try { localStorage.setItem(KEY + k, String(v)); } catch { /* not saved */ } } };

/** How bright the frame is at this hour when the dimmer is on Auto: full by day, soft in the evening, dim at night (0.18 .. 1). Pure. */
export function autoDim(hour) { return hour >= 7 && hour < 19 ? 1 : hour >= 19 && hour < 22 ? .6 : hour >= 22 || hour < 5 ? .18 : .4; }
/** The order the frame shows photos in: favourites first when there are at least 8, else everyone; the day is the seed. Pure. */
export function frameOrder(photos, day, isLoved = () => false) { const f = photos.filter(isLoved), src = f.length >= 8 ? f : photos; return shuffled(src, seeded(day ^ 0xbed)); }

export function page(root, _arg, ctx) {
  const all = pool();
  if (all.length < 2) { root.append(h('div.card.empty', h('h2', 'No photos yet'), h('p', 'The Bedside frame needs photos in the open folder.'))); ctx.list = []; return; }
  ctx.list = [];
  const order = frameOrder(all, dayNumber(), isFav);
  let k = -1, front = null, timer = 0, clockT = 0, hideT = 0, sleepAt = 0, sleepT = 0, release = null, asleep = false, dimMode = store.get('dim', 'auto'), mins = +store.get('sleep', 30) || 0;
  const stage = h('div.bd-stage'), layers = h('div.bd-layers'), clock = h('div.bd-clock'), cap = h('div.bd-cap'), shade = h('div.bd-shade'), ui = h('div.bd-ui'), note = h('p.bd-note');
  const fmt = new Intl.DateTimeFormat(undefined, { hour: '2-digit', minute: '2-digit' }), dfmt = new Intl.DateTimeFormat(undefined, { weekday: 'long', day: 'numeric', month: 'long' });

  function dim() { const v = dimMode === 'auto' ? autoDim(new Date().getHours()) : +dimMode; shade.style.opacity = String(1 - v); }
  function tickClock() {
    const d = new Date(); clock.replaceChildren(h('b', fmt.format(d)), h('span', dfmt.format(d)));
    if (!asleep) { const dx = Math.round((Math.random() - .5) * 16), dy = Math.round((Math.random() - .5) * 16); clock.style.transform = 'translate(' + dx + 'px,' + dy + 'px)'; }   // a few pixels, now and then
    dim();
  }
  function nextPhoto() {
    if (asleep) return;
    k = (k + 1) % order.length; const p = order[k], w = stage.clientWidth || 360;
    const el = h('div.bd-photo', { style: { '--c': p.c || '#333' } }, img('t', p, 'bd-back', true), img(tierFor(Math.max(w, stage.clientHeight || 600)), p, 'bd-img', true));
    layers.append(el); requestAnimationFrame(() => el.classList.add('in'));
    cap.textContent = display(p.muse);
    const old = front; front = el; if (old) setTimeout(() => old.remove(), 2600);
    import('../core/images.js').then(m => m.prefetch([order[(k + 1) % order.length]], 'g', { lane: 'next', max: 1 }));
  }
  function showUi() { stage.classList.add('ui'); clearTimeout(hideT); hideT = setTimeout(() => stage.classList.remove('ui'), 4500); }
  function setSleep(m) {
    mins = m; store.set('sleep', m); clearTimeout(sleepT); sleepAt = m ? Date.now() + m * 60000 : 0;
    if (m) sleepT = setTimeout(sleepNow, m * 60000);
    for (const b of ui.querySelectorAll('[data-sleep]')) b.setAttribute('aria-pressed', String(+b.dataset.sleep === m));
  }
  function sleepNow() {
    asleep = true; stage.classList.add('asleep'); clearInterval(timer); if (release) { release(); release = null; }       // the screen may sleep again
  }
  function wake() { if (!asleep) return; asleep = false; stage.classList.remove('asleep'); release = keepAwake(); timer = setInterval(nextPhoto, EVERY); nextPhoto(); setSleep(mins); }
  const chip = (attr, val, text, cur, on) => h('button.mo-chip', { type: 'button', ['data-' + attr]: val, 'aria-pressed': String(String(val) === String(cur)), onclick: e => { on(val); for (const b of e.currentTarget.parentNode.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); } }, text);
  ui.append(
    h('div.bd-row', h('span', 'Sleep timer'), h('div.bd-chips', [[0, 'Off'], [15, '15 min'], [30, '30 min'], [60, '1 hour']].map(([m, t]) => { const b = chip('sleep', m, t, mins, v => setSleep(+v)); return b; }))),
    h('div.bd-row', h('span', 'Brightness'), h('div.bd-chips', [['auto', 'By the hour'], ['1', 'Bright'], ['.6', 'Soft'], ['.25', 'Dim']].map(([m, t]) => chip('dim', m, t, dimMode, v => { dimMode = v; store.set('dim', v); dim(); })))),
    note, h('a.btn.sm', { href: '#/gallery' }, icon('close'), 'Leave the frame'));
  stage.append(layers, shade, clock, cap, ui, h('div.bd-hint', 'Tap to show the settings'));
  stage.addEventListener('click', e => { if (e.target.closest('.bd-ui')) return; if (asleep) { wake(); showUi(); return; } showUi(); });
  const fit = () => { stage.style.height = Math.max(420, innerHeight - Math.max(0, stage.getBoundingClientRect().top) - 4) + 'px'; };
  root.append(h('div.bd-page', stage)); fit(); addEventListener('resize', fit);
  if (navigator.getBattery) navigator.getBattery().then(b => { const s = () => { note.textContent = b.charging ? 'Charging - good place to leave it.' : 'Not charging: a frame that stays on uses the battery.'; }; s(); b.addEventListener('chargingchange', s); }).catch(() => { /* no battery information */ });
  release = keepAwake(); nextPhoto(); tickClock(); timer = setInterval(nextPhoto, EVERY); clockT = setInterval(tickClock, 30000); setSleep(mins); showUi();
  onLeave(() => { clearInterval(timer); clearInterval(clockT); clearTimeout(sleepT); clearTimeout(hideT); removeEventListener('resize', fit); if (release) release(); });
}
