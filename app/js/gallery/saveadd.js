/* Velora - js/gallery/saveadd.js: the two ways photos cross the folder's wall - both through Velora's own windows.
     SAVE  the folder is open, so this page receives the original file at once (4.2: no PIN, no question)
     ADD   photos are written into the muse's folder and join the gallery (4.2: nothing is held or questioned)
   And the LOOKS: colour styles on screen only (the photo itself is never changed; "save with the look" makes a copy). */
import { h } from '../core/dom.js';
import { post, get } from '../core/api.js';
import { toast } from '../core/ui.js';
import { S, enc, src } from './lib.js';
import { burst } from './fx.js';
import { busyWhile, context2d } from '../core/gpu.js';           // 5.1: the GPU support engine

export const LOOKS = [['none', 'Original'], ['vivid', 'Vivid'], ['film', 'Film'], ['noir', 'Noir'], ['glow', 'Glow'], ['dream', 'Dream'], ['cool', 'Cool'], ['warm', 'Warm'], ['fade', 'Fade']];
export const LOOK_FILTER = {
  vivid: 'saturate(1.45) contrast(1.08)', film: 'sepia(.25) contrast(1.1) saturate(.85) brightness(1.02) hue-rotate(-8deg)', noir: 'grayscale(1) contrast(1.25) brightness(.95)',
  glow: 'brightness(1.12) contrast(.95) saturate(1.2)', dream: 'saturate(1.3) brightness(1.08) contrast(.88) hue-rotate(12deg)', cool: 'saturate(.95) hue-rotate(14deg) brightness(1.03) contrast(1.05)',
  warm: 'sepia(.18) saturate(1.25) hue-rotate(-12deg) brightness(1.04)', fade: 'contrast(.82) brightness(1.1) saturate(.8)'
};
export const look = () => sessionStorage.getItem('velora.look') || 'none';
export const setLook = v => { try { sessionStorage.setItem('velora.look', v); } catch { } };

function note(text) {
  const n = h('div.wait-note', { role: 'status' }, h('span.spin'), h('span', text));
  document.body.append(n);
  return () => n.remove();
}

function download(url, name) {
  const a = h('a', { href: url, download: name });
  document.body.append(a); a.click(); a.remove();
}

/* ---------- SAVE ---------- */
let saving = false;
// 5.1: a graphics switch waits while a photo is being saved or added (core/gpu.js busyWhile)
export function savePhoto(p, withLook) { return busyWhile(savePhotoNow(p, withLook)); }
async function savePhotoNow(p, withLook) {
  if (saving || !S.lib || !S.lib.canSave) return;
  saving = true;
  const done = note('Saving…');
  try {
    const d = await post('/api/save', { id: p.key });
    if (!d.ok) { toast('Not saved.'); return; }
    const lk = look();
    if (!withLook || !LOOK_FILTER[lk]) { download(d.file, d.name); toast('Saved to your Downloads.'); burst(null); return; }
    // with the look: draw the original at full size with the same colours, then hand over that copy
    const im = new Image();
    im.onload = () => {
      const c = document.createElement('canvas'); c.width = im.naturalWidth; c.height = im.naturalHeight;
      // 5.1: the look is drawn by the graphics chip when one draws (6.0 WP-50: the code below was swallowed by this comment)
      const x = context2d(c, { readBack: true });
      x.filter = LOOK_FILTER[lk]; x.drawImage(im, 0, 0);
      c.toBlob(b => {
        const u = URL.createObjectURL(b);
        download(u, d.name.replace(/\.[^.]+$/, '') + ' (' + lk + ').jpg');
        setTimeout(() => URL.revokeObjectURL(u), 4000);
        toast('Saved to your Downloads.'); burst(null);
      }, 'image/jpeg', .95);
    };
    im.src = src('o', p);
  } catch (e) { toast(e.message, true); }
  finally { done(); saving = false; }
}

/* ---------- ADD ---------- */
let tray = null, watching = null;
const PHOTO = /\.(jpe?g|jfif|png|gif|bmp|webp|tiff?|heic|heif)$/i;
export function addPhotos(muse, files) { return busyWhile(addPhotosNow(muse, files)); }
async function addPhotosNow(muse, files) {
  files = [...(files || [])].filter(f => /^image\//.test(f.type) || PHOTO.test(f.name));
  if (!files.length) { toast('Only photos can be added.', true); return; }
  if (!tray) { tray = h('div.add-tray', { role: 'status', 'aria-live': 'polite' }); document.body.append(tray); }
  toast('Adding ' + files.length + (files.length === 1 ? ' photo…' : ' photos…'));
  for (const f of files) {
    const row = h('div.add-row', h('b', f.name), h('span.muted', 'sending…'));
    tray.append(row);
    try {
      const r = await fetch('/api/add?muse=' + enc(muse.name) + '&name=' + enc(f.name), { method: 'POST', credentials: 'same-origin', headers: { 'X-Velora': '1' }, body: f });
      const d = await r.json().catch(() => ({}));
      if (!r.ok) throw new Error(d.error || 'Not added.');
      row.dataset.name = d.name; row.lastChild.textContent = 'adding…';
    } catch (e) { row.lastChild.textContent = e.message; row.classList.add('bad'); }
  }
  watch();
}

function watch() {
  if (watching) return;
  watching = setInterval(async () => {
    if (S.locked) { clearInterval(watching); watching = null; return; }
    let d; try { d = await get('/api/added'); } catch { return; }
    let open = 0;
    for (const it of d.items) {
      const row = tray && [...tray.querySelectorAll('.add-row')].find(r => r.dataset.name === it.name);
      if (it.state === 'sent' || it.state === 'waiting') open++;
      if (!row || row.dataset.state === it.state) continue;
      row.dataset.state = it.state;
      row.lastChild.textContent = it.state === 'in' ? 'added' : it.state === 'rejected' ? 'not added (refused)' : 'adding…';
      row.classList.toggle('good', it.state === 'in'); row.classList.toggle('bad', it.state === 'rejected');
    }
    if (!open) {
      clearInterval(watching); watching = null;
      setTimeout(() => { if (tray && !watching) { tray.classList.add('out'); setTimeout(() => { if (tray && !watching) { tray.remove(); tray = null; } }, 400); } }, 6000);
    }
  }, 1200);
}

/** Lets photos be dropped anywhere on the page into this muse. Returns a function that stops it. */
export function dropInto(muse) {
  const hint = h('div.drop-hint', h('div', h('div.drop-ring'), h('b', 'Drop to add to ' + muse.name), h('p.muted', 'They are added straight into this muse')));
  const isFiles = e => [...(e.dataTransfer.types || [])].includes('Files');
  const over = e => { if (!S.lib || !S.lib.canAdd || !isFiles(e)) return; e.preventDefault(); if (!hint.isConnected) document.body.append(hint); };
  const out = e => { if (e.target === hint || !e.relatedTarget) hint.remove(); };
  const drop = e => { if (!S.lib || !S.lib.canAdd || !isFiles(e)) return; e.preventDefault(); hint.remove(); addPhotos(muse, e.dataTransfer.files); };
  addEventListener('dragover', over); addEventListener('dragleave', out); addEventListener('drop', drop);
  return () => { removeEventListener('dragover', over); removeEventListener('dragleave', out); removeEventListener('drop', drop); hint.remove(); };
}
