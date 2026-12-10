/* Velora - js/gallery/room.js (6.0, WP-84): the GALLERY ROOM. A walk down a hall whose walls carry your favourites (or random photos
   when there are none), drawn by the page's own CSS 3D - no library, no files, nothing downloaded. Arrow keys / wheel / drag to walk,
   click a frame to open it. Off until switched on ("Gallery Room"); it obeys the Animation level (Off shows a still hall).
   Decision recorded: plain CSS 3D is enough, so three.js is NOT needed. Contact Sheet photos never hang here (allPhotos). */
import { h } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { allPhotos, favPhotos, tierFor, src } from './lib.js';
import { effect } from '../core/features.js';

const STEP = 360;                                 // distance between two frames along the hall, in px

export function page(root, _arg, ctx) {
  const favs = favPhotos(), pool = (favs.length >= 6 ? favs : favs.concat(allPhotos().filter(p => !favs.includes(p)))).slice(0, 24);
  ctx.list = pool;
  if (!pool.length) { root.append(h('section.card.empty', h('h2', 'Nothing to hang yet'))); return; }
  const tier = tierFor(300);
  const hall = h('div.rm-hall'), room = h('div.rm-room', hall), len = Math.ceil(pool.length / 2) * STEP + STEP;
  hall.style.setProperty('--len', len + 'px');
  pool.forEach((p, i) => {
    const side = i % 2 ? 'r' : 'l', z = -Math.floor(i / 2) * STEP - STEP * .6;
    const f = h('button.rm-frame.' + side, { type: 'button', style: { '--z': z + 'px', aspectRatio: Math.max(.6, Math.min(1.6, p.w / p.h)) }, 'aria-label': 'Open photo ' + (i + 1), onclick: () => ctx.open(pool, i, f) },
      h('img', { src: src(tier, p), alt: '', draggable: 'false', 'data-photo': '' }));
    hall.append(f);
  });
  let pos = 0, goal = 0, raf = 0;
  const still = effect('room') === 0 && true;
  const apply = () => { hall.style.transform = 'translateZ(' + pos + 'px)'; };
  const step = () => { raf = 0; pos += (goal - pos) * (still ? 1 : .12); apply(); if (Math.abs(goal - pos) > .5) raf = requestAnimationFrame(step); };
  const walk = d => { goal = Math.max(0, Math.min(len - STEP, goal + d)); if (!raf) raf = requestAnimationFrame(step); };
  const key = e => { if (e.key === 'ArrowUp' || e.key === 'w') walk(STEP / 2); else if (e.key === 'ArrowDown' || e.key === 's') walk(-STEP / 2); else return; e.preventDefault(); };
  const wheel = e => { e.preventDefault(); walk(-e.deltaY); };
  let dragY = null;
  room.addEventListener('pointerdown', e => { dragY = e.clientY; });
  room.addEventListener('pointermove', e => { if (dragY != null) { walk((e.clientY - dragY) * 2); dragY = e.clientY; } });
  addEventListener('pointerup', () => { dragY = null; });
  addEventListener('keydown', key); room.addEventListener('wheel', wheel, { passive: false });
  onLeave(() => { removeEventListener('keydown', key); if (raf) cancelAnimationFrame(raf); });
  root.append(h('header.g-head', h('div', h('div.kicker', 'Gallery'), h('h1', 'Gallery Room'), h('p.muted', 'Walk with the arrow keys, the wheel or by dragging. Click a frame to open it.'))), room,
    h('div.row', h('button.btn', { type: 'button', onclick: () => walk(STEP / 2) }, 'Walk forward'), h('button.btn.ghost', { type: 'button', onclick: () => walk(-STEP / 2) }, 'Back')));
}
