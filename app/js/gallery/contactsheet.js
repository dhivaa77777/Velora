/* Velora - js/gallery/contactsheet.js (7.6.3): DARKROOM CONTACT SHEETS. Lays a muse's (or every) photos out as a numbered
   grid on a light table, the way a darkroom contact sheet shows a whole roll at a glance - then saves it as one picture
   (a Canvas, drawn on this PC/phone; nothing is sent anywhere). A photo tool (Settings -> Gallery -> Photo tools). */
import { h, icon } from '../core/dom.js';
import { museOrder, photosOf, isSheet, display } from './lib.js';
import { want } from '../core/images.js';
import { toast } from '../core/ui.js';

const MAX = 240;                       // a sheet beyond this is slow to build and too small to read anyway
const CELL = 220, GAP = 18, PAD = 28, LABEL = 22;

/** The sheet's own size for n photos at `cols` per row (rows, pixel width/height). Pure - tests/ui/tools.mjs checks it. */
export function layout(n, cols) {
  const rows = Math.ceil(n / cols);
  const w = PAD * 2 + cols * CELL + (cols - 1) * GAP;
  const ht = PAD * 2 + rows * (CELL + LABEL) + (rows - 1) * GAP;
  return { cols, rows, w, h: ht };
}

/** Draws one sheet onto a canvas. onStep(done, total) after each photo. Returns null if `signal` aborted first. */
async function render(list, cols, onStep, signal) {
  const L = layout(list.length, cols);
  const cv = document.createElement('canvas'); cv.width = L.w; cv.height = L.h;
  const g = cv.getContext('2d');
  g.fillStyle = '#e9e6df'; g.fillRect(0, 0, L.w, L.h);                        // the light table
  for (let i = 0; i < list.length; i++) {
    if (signal.aborted) return null;
    const p = list[i], col = i % cols, row = (i / cols) | 0;
    const x = PAD + col * (CELL + GAP), y = PAD + row * (CELL + LABEL + GAP);
    g.fillStyle = '#fff'; g.fillRect(x, y, CELL, CELL);
    g.strokeStyle = '#00000022'; g.strokeRect(x + .5, y + .5, CELL - 1, CELL - 1);
    try {
      const url = await want('t', p, { lane: 'now', signal });
      if (url && !signal.aborted) {
        const img = await new Promise((res, rej) => { const im = new Image(); im.onload = () => res(im); im.onerror = rej; im.src = url; });
        const k = Math.min((CELL - 8) / img.naturalWidth, (CELL - 8) / img.naturalHeight), dw = img.naturalWidth * k, dh = img.naturalHeight * k;
        g.drawImage(img, x + (CELL - dw) / 2, y + (CELL - dh) / 2, dw, dh);
      }
    } catch { /* that one frame stays blank, like a damaged negative */ }
    g.fillStyle = '#6b6559'; g.font = '13px sans-serif'; g.textAlign = 'center';
    g.fillText(String(i + 1), x + CELL / 2, y + CELL + 16);
    if (onStep) onStep(i + 1, list.length);
  }
  return signal.aborted ? null : cv;
}

export function page(root, _arg, ctx) {
  ctx.list = [];
  const muses = museOrder().filter(m => !isSheet(m) && m.photos.length);
  let who = '', cols = 6, ac = null;

  const whoSel = h('select.select', { 'aria-label': 'Whose photos', onchange: e => { who = e.target.value; } },
    h('option', { value: '' }, 'Everyone'), muses.map(m => h('option', { value: m.name }, display(m.name))));
  const colsSeg = h('div.seg', { role: 'group', 'aria-label': 'Photos per row' }, [4, 6, 8].map(n => h('button', {
    type: 'button', 'aria-pressed': String(n === cols), onclick: e => { cols = n; for (const b of colsSeg.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); }
  }, String(n))));
  const go = h('button.btn.primary', { type: 'button', onclick: build }, icon('grid'), 'Build the sheet');
  const info = h('p.muted.small.cs-info');
  const previewBox = h('div.cs-preview');
  const form = h('div.cs-form', h('label.small.muted', 'Whose photos'), whoSel, h('label.small.muted', 'Per row'), colsSeg, go);

  if (!muses.length) {
    root.append(h('section.g-head', h('div', h('h1', 'Contact Sheets'))), h('section.card.empty', h('p', 'Nothing to lay out yet.')));
    return;
  }
  root.append(h('section.g-head', h('div', h('div.kicker', 'Photo tools'), h('h1', 'Contact Sheets'),
    h('p.muted', 'Lays photos out as a numbered grid, like a darkroom contact sheet, and saves it as one picture. Made on this device; nothing is sent anywhere.'))),
    h('section.card.cs-card', form, info, previewBox));

  async function build() {
    if (ac) ac.abort();
    const mine = ac = new AbortController();
    const all = who ? photosOf(muses.find(m => m.name === who)) : muses.flatMap(m => photosOf(m));
    if (!all.length) { toast('Nothing to lay out.', true); return; }
    const capped = all.length > MAX, list = capped ? all.slice(0, MAX) : all;
    go.disabled = true;
    info.textContent = 'Laying out photo 1 of ' + list.length + '…';
    previewBox.replaceChildren();
    const cv = await render(list, cols, (d, t) => { if (ac === mine) info.textContent = 'Laying out photo ' + d + ' of ' + t + '…'; }, mine.signal);
    if (ac !== mine) return;                 // a later build (or a changed choice) has taken over
    go.disabled = false;
    if (!cv) return;                          // aborted
    info.textContent = (capped ? 'First ' + list.length.toLocaleString() + ' of ' + all.length.toLocaleString() : list.length.toLocaleString()) + (list.length === 1 ? ' photo' : ' photos') + (capped ? ' (the rest did not fit on one sheet)' : '');
    const blob = await new Promise(res => cv.toBlob(res, 'image/png'));
    if (!blob) { toast('Could not make the picture.', true); return; }
    const url = URL.createObjectURL(blob);
    const name = 'Contact sheet - ' + (who || 'everyone') + '.png';
    previewBox.replaceChildren(h('img.cs-img', { src: url, alt: 'The contact sheet' }), h('div.row', { style: { marginTop: '10px' } },
      h('a.btn.primary', { href: url, download: name }, icon('download'), 'Save as a picture')));
  }
}
