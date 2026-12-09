/* Velora - js/gallery/wall.js: THE WALL. A living mosaic of every muse; one tile at a time turns over in 3D to a new photo. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, allPhotos, photosOf, reshuffle, display, ref } from './lib.js';
import { want, attach } from '../core/images.js';
import { tint, pick, count, burst, reduced } from './fx.js';

export function page(root, _arg, ctx) {
  const all = allPhotos();
  if (!all.length) return;
  let k = 0, paused = false;
  const cols = Math.max(3, Math.round(Math.min(innerWidth - 260, 1400) / 180)), rows = Math.max(3, Math.ceil((innerHeight - 200) / 210)), n = cols * rows;
  const grid = h('div.wall-grid', { style: { gridTemplateColumns: 'repeat(' + cols + ', 1fr)' } });
  const tiles = [];
  for (let i = 0; i < n; i++) {
    const tile = { p: all[k++ % all.length] };
    tile.face = h('img', { alt: '', draggable: 'false', decoding: 'async' });
    tile.face.onload = () => tile.face.classList.add('in');
    attach(tile.face, 't', tile.p, { lazy: false });
    tile.label = h('span', { title: 'Open this person' + String.fromCharCode(8217) + 's page' }, display(tile.p.muse));
    tile.el = h('button.wt', { type: 'button', style: { '--i': i % 14 }, 'aria-label': 'Open a photo of ' + display(tile.p.muse),
      onclick: e => { const m = S.byName.get(tile.p.muse);
        if (e.target === tile.label && m) { location.hash = '#/gallery/muse/' + ref(m.name); return; }   // 5.1: the name opens her page (all photos, Memory book)
        const l = photosOf(m); ctx.open(l, l.indexOf(tile.p), tile.el); } }, tile.face, tile.label);
    tiles.push(tile); grid.append(tile.el);
  }
  ctx.list = all;
  /* 5.0.1: a tile turns only when its new photo is already in memory AND decoded. Before, the half-turned tile set its <img> to
     the photo's web address again - every reply says no-store, so the browser fetched it a second time and the tile hung,
     edge-on, for up to 2 s. Now the photo comes once through the Image Hub (a blob: address in memory), is decoded off-screen,
     and the turn swaps to that very same picture instantly. A tile still turning is never picked again. */
  let gone = false;
  async function swap() {
    if (paused || document.hidden || document.querySelector('.viewer') || reduced()) return;
    const free = tiles.filter(t => !t.busy);
    if (!free.length) return;
    const tile = pick(free), p = all[k++ % all.length];
    tile.busy = true;
    try {
      const url = await want('t', p, { lane: 'next' });
      const pre = new Image(); pre.src = url;
      try { await pre.decode(); } catch { /* shown anyway */ }
      if (gone || paused || document.hidden) return;
      tile.el.classList.add('flip');
      await wait(260);
      if (gone) return;
      attach(tile.face, 't', p, { lazy: false });                       // in memory now: set at once
      tile.p = p; tile.label.textContent = display(p.muse); tile.el.setAttribute('aria-label', 'Open a photo of ' + display(p.muse));
      await wait(300);
      tile.el.classList.remove('flip');
    } catch { tile.el.classList.remove('flip'); /* locked, or that photo could not come: the next swap tries another */ }
    finally { tile.busy = false; }
  }
  const wait = ms => new Promise(r => setTimeout(r, ms));
  const pauseBtn = h('button.btn.sm', { type: 'button', onclick: () => { paused = !paused; pauseBtn.replaceChildren(icon(paused ? 'playFill' : 'pause'), paused ? 'Play' : 'Pause'); } }, icon('pause'), 'Pause');
  root.append(h('section.wall', h('div.bar-tools', h('h1', 'The Wall'), h('p.muted.small', count(all.length) + ' photos from ' + count(S.muses.length) + ' muses'),
    h('span.spacer'), pauseBtn, h('button.btn.sm', { type: 'button', onclick: e => { burst(e); reshuffle(); } }, icon('dice'), 'Shuffle')), grid));
  tint(all[0]);
  const t = setInterval(swap, 1100);
  onLeave(() => { gone = true; clearInterval(t); });
}
