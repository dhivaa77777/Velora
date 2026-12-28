/* Velora - js/gallery/cast.js: CAST TO LAPTOP (6.2). On a phone, the viewer gets a "Show on laptop" button; the photo you are looking at then opens big in the laptop's gallery window.
   Over the same hotspot only: the phone sends the 12-letter code of ONE photo (POST /api/cast, core/MuseDoor.Cast.cs); the laptop's gallery asks every 1.5 seconds what was sent last
   (GET /api/cast) and shows it. The door accepts only a photo of the open folder (never a Contact Sheet one), keeps the code in memory for 10 minutes at most, and never tells a phone
   what another phone cast. The picture itself comes through the ordinary gallery routes, which already need the laptop's session or a paired phone. Switch: Settings -> Gallery -> Effects. */
import { onPhone } from '../core/env.js';
import { h, icon } from '../core/dom.js';
import { get, post } from '../core/api.js';
import { toast } from '../core/ui.js';
import { featOn } from '../core/features.js';
import { S, tierFor, display } from './lib.js';
import { img } from './fx.js';
import { onLeave } from '../core/router.js';

const phone = () => onPhone();
export const castOn = () => featOn('cast');

/** The viewer's button on a phone. getPhoto() = the photo on screen now. null when the switch is off or this is the laptop. */
export function sendButton(getPhoto) {
  if (!castOn() || !phone()) return null;
  return h('button.vbtn', { type: 'button', 'aria-label': 'Show on laptop', title: 'Show on the laptop', onclick: async () => {
    const p = getPhoto(); if (!p) return;
    try { await post('/api/cast', { key: p.key }); toast('Sent to the laptop.'); if (navigator.vibrate) navigator.vibrate(10); }
    catch (e) { toast(e.status === 429 ? 'One moment...' : e.message, true); }
  } }, icon('cast'));
}

let over = null;
export function hideCast() { if (!over) return; const o = over; over = null; o.classList.remove('in'); setTimeout(() => o.remove(), 220); }
function showCast(p) {
  hideCast();
  const w = Math.min(innerWidth, 1800), cap = h('div.ca-cap', icon('cast'), h('span', 'From your phone - ' + display(p.muse)), h('button.btn.sm', { type: 'button', onclick: hideCast }, 'Close'));
  const el = h('div.ca-over', { role: 'dialog', 'aria-label': 'Photo from your phone', onclick: e => { if (!e.target.closest('.ca-cap')) hideCast(); } },
    h('div.ca-back', { style: { '--c': p.c || '#222' } }), img(tierFor(w), p, 'ca-img', true), cap);
  document.body.append(el); over = el; requestAnimationFrame(() => el.classList.add('in'));
}

/** On the laptop: ask what the phone cast, every 1.5 s while a gallery page is on screen. A cast from before this page opened is not shown. */
let polling = false;
export function receive() {
  if (phone() || !castOn() || polling) return;
  polling = true;
  let last = null, stopped = false, busy = false;
  const onKey = e => { if (e.key === 'Escape' && over) { e.stopImmediatePropagation(); hideCast(); } };
  addEventListener('keydown', onKey, true);
  const tick = async () => {
    if (stopped || busy || document.hidden) return; busy = true;
    try {
      const d = await get('/api/cast');
      if (last === null) last = d.n;                               // the first answer only sets the starting point
      else if (d.n > last) { last = d.n; const p = d.key && S.byKey.get(d.key); if (p) showCast(p); }
    } catch { /* the folder locked or the door is busy: the gallery page deals with that */ }
    busy = false;
  };
  const iv = setInterval(tick, 1500); tick();
  onLeave(() => { stopped = true; polling = false; clearInterval(iv); removeEventListener('keydown', onKey, true); hideCast(); });
}
