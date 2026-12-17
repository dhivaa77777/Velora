/* Velora - js/gallery/extras.js (6.0): what the viewer adds for the new functions - stars, colour label, pick / reject, tags, tuck away,
   a corrected date, and the full-detail zoom. Each part is behind its Settings switch (core/features.js); with every switch off
   attachExtras() adds nothing and the viewer is exactly the 5.2.3 viewer. Nothing here changes a photo: marks go to the folder's
   .velora\marks.txt through marks.js, and the zoomed detail is a memory-only picture (core/images.js region()). */
import { h, icon } from '../core/dom.js';
import { featOn, effect } from '../core/features.js';
import { region, dropRegions } from '../core/images.js';
import { input, toast } from '../core/ui.js';
import * as K from './marks.js';
import { addDialog } from './boards.js';

export function attachExtras(box, stage, pic, getPhoto) {
  const wantMarks = featOn('marks'), wantTags = featOn('tags'), wantShelf = featOn('shelf'), wantZoom = featOn('exact'), wantBoards = featOn('boards');
  const wantLive = effect('livelook') > 0;
  if (!wantMarks && !wantTags && !wantShelf && !wantZoom && !wantLive && !wantBoards) return { sync() { }, zoom() { }, off() { }, toggle: null };
  /* 6.3.3 (owner: "organize properly, show it on a side"): the marks are a SIDE PANEL, grouped (Rate, Flag, Sort, On the photo, Hide and date),
     not one crowded bar over the photo. On a wide screen it sits at the right and is open; on a phone it is a sheet above the buttons and
     starts closed. The Marks button in the bottom bar opens and closes it (the choice is remembered on this device). */
  const panel = h('div.v-extras.v-side', { role: 'group', 'aria-label': 'Marks and tools' });
  const SIDE = 'velora.viewer.side';
  let isOpen = (() => { try { const v = localStorage.getItem(SIDE); if (v === '0') return false; if (v === '1') return true; } catch { /* private mode */ } return window.innerWidth >= 1000; })();
  const toggle = h('button.vbtn.v-marks-btn', { type: 'button', 'aria-label': 'Marks and tools', title: 'Marks and tools: stars, colours, pick, tags, boards, date', onclick: () => setOpen(!isOpen, true) }, icon('star'));
  /* 6.6: the X only HIDES the panel (nothing is switched off or lost): a small "Marks" tab stays on the edge of the photo, one click brings it back */
  const tab = h('button.v-side-tab', { type: 'button', 'aria-label': 'Show Marks and tools', title: 'Show Marks and tools', onclick: () => setOpen(true, true) }, icon('star'), h('span', 'Marks'));
  function setOpen(on, save) {
    isOpen = !!on; box.classList.toggle('side-open', isOpen); toggle.setAttribute('aria-pressed', String(isOpen)); tab.hidden = isOpen;
    if (save) { try { localStorage.setItem(SIDE, isOpen ? '1' : '0'); } catch { /* private mode */ } }
    setTimeout(() => { try { pins(); } catch { /* closed */ } }, 60);
  }
  const tagBox = h('span.v-tags');
  let mode = '';
  const pinLayer = h('div.v-pins', { 'aria-hidden': 'false' });
  /* where the picture sits inside the stage when it is not zoomed (object-fit: contain), as fractions of the stage */
  const where = () => {
    const sr = stage.getBoundingClientRect(), w = pic.offsetWidth, hh = pic.offsetHeight, nw = pic.naturalWidth, nh = pic.naturalHeight;
    if (!sr.width || !nw) return null;
    const k = Math.min(w / nw, hh / nh), dw = nw * k, dh = nh * k;
    return { sr, left: (sr.width - dw) / 2, top: (sr.height - dh) / 2, dw, dh };
  };
  function pins() {
    pinLayer.replaceChildren();
    const p = getPhoto(), at = where();
    if (!p || !at || !wantZoom || !K.markable(p) || box.classList.contains('zoomed')) return;
    for (const n of K.pinsOf(p)) pinLayer.append(h('button.v-pin', { type: 'button', title: n.text + ' (tap to remove)', style: { left: (at.left + n.x * at.dw) + 'px', top: (at.top + n.y * at.dh) + 'px' },
      onclick: ev => { ev.stopPropagation(); K.setMark(p, 'n', n.raw, false).then(() => { draw(); }, e => toast(e.message, true)); } }, icon('pin')));
  }
  stage.addEventListener('click', async e => {
    if (!mode || box.classList.contains('zoomed')) return;
    const p = getPhoto(), at = where(); if (!p || !at || !K.markable(p)) { mode = ''; return; }
    const x = (e.clientX - at.sr.left - at.left) / at.dw, y = (e.clientY - at.sr.top - at.top) / at.dh;
    if (x < 0 || x > 1 || y < 0 || y > 1) return;
    e.stopPropagation(); e.preventDefault();
    const m = mode; mode = '';
    try {
      if (m === 'focus') await K.setMark(p, 'c', x.toFixed(3) + ',' + y.toFixed(3), true);
      else { const t = await input({ title: 'Label this pin', text: 'A few words (no line breaks).', ok: 'Pin' }); if (t && t.trim()) await K.setMark(p, 'n', x.toFixed(3) + '|' + y.toFixed(3) + '|' + t.trim().replace(/[\t\r\n|]/g, ' ').slice(0, 40), true); }
    } catch (err) { toast(err && err.message ? err.message : 'It could not be saved.', true); }
    draw();
  }, true);
  const draw = () => {
    const p = getPhoto();
    panel.replaceChildren();
    if (!p || !K.markable(p)) { panel.append(h('p.v-none', 'A Contact Sheet photo takes no marks.')); return; }   // a Contact Sheet photo takes no mark
    let row = null;
    const sec = (title, hint) => { row = h('div.v-row'); panel.append(h('section.v-sec', h('h4', title, hint ? h('small', ' ' + hint) : null), row)); };
    panel.append(h('header.v-side-head', h('b', 'Marks and tools'), h('button.vbtn.sm.v-side-x', { type: 'button', 'aria-label': 'Hide this panel', title: 'Hide this panel (the Marks tab or the star button brings it back)', onclick: e => { e.stopPropagation(); setOpen(false, true); } }, icon('close'))));
    const fail = e => toast(e && e.message ? e.message : 'The mark could not be saved.', true);
    if (wantMarks) {
      sec('Rate', 'stars and a colour');
      const r = K.rating(p);
      row.append(h('span.v-stars', [1, 2, 3, 4, 5].map(n => h('button.vbtn.sm', { type: 'button', 'aria-label': n + (n === 1 ? ' star' : ' stars'), 'aria-pressed': String(r >= n), title: n + ' star' + (n > 1 ? 's' : ''),
        onclick: () => K.setMark(p, 'r', String(n), r !== n).then(draw, fail) }, icon(r >= n ? 'starFill' : 'star')))));
      const lb = K.label(p);
      row.append(h('span.v-labels', K.LABELS.map(([name, col]) => h('button.v-dot', { type: 'button', style: { background: col }, 'aria-label': name + ' label', 'aria-pressed': String(lb === name), title: name,
        onclick: () => K.setMark(p, 'l', name, lb !== name).then(draw, fail) }))));
      sec('Flag', 'keep or skip');
      const fl = K.flag(p);
      row.append(h('button.vbtn.sm', { type: 'button', 'aria-pressed': String(fl === 'pick'), title: 'Pick', onclick: () => K.setMark(p, 'f', 'pick', fl !== 'pick').then(draw, fail) }, icon('flag'), ' Pick'),
        h('button.vbtn.sm', { type: 'button', 'aria-pressed': String(fl === 'reject'), title: 'Reject (hides nothing)', onclick: () => K.setMark(p, 'f', 'reject', fl !== 'reject').then(draw, fail) }, 'Reject'));
    }
    if (wantTags || wantBoards) sec('Sort', 'tags and boards');
    if (wantTags) {
      tagBox.replaceChildren(...K.tagsOf(p).map(t => h('button.v-tag', { type: 'button', title: 'Remove tag', onclick: () => K.setMark(p, 't', t, false).then(draw, fail) }, t + ' ×')));
      row.append(tagBox, h('button.vbtn.sm', { type: 'button', onclick: async () => { const t = await input({ title: 'Add a tag', text: 'One short word or phrase.', ok: 'Add' }); if (t && t.trim()) K.setMark(p, 't', t.trim().slice(0, 32), true).then(draw, fail); } }, icon('tag'), ' Tag'));
    }
    if (wantBoards) {
      const on = K.boardsOf(p);
      row.append(h('button.vbtn.sm', { type: 'button', title: on.length ? 'On: ' + on.join(', ') : 'Add this photo to a board (your own collection)', 'aria-pressed': String(on.length > 0), onclick: () => addDialog([p]).then(ok => { if (ok) draw(); }) }, icon('basket'), on.length ? ' Boards ' + on.length : ' Boards'));
    }
    if (featOn('focus') || wantZoom) sec('On the photo', 'tap the photo after pressing');
    if (featOn('focus')) {
      const f = K.focusOf(p);
      row.append(h('button.vbtn.sm', { type: 'button', title: 'Choose the spot square and round tiles keep in view', 'aria-pressed': String(mode === 'focus'), onclick: () => { mode = mode === 'focus' ? '' : 'focus'; toast(mode ? 'Tap the photo where the main subject is.' : 'Cancelled.'); draw(); } }, icon('crop'), f ? ' Focus set' : ' Focus'));
      if (f) row.append(h('button.vbtn.sm', { type: 'button', title: 'Forget the chosen spot', onclick: () => K.setMark(p, 'c', '', false).then(draw, fail) }, 'Clear'));
    }
    if (wantZoom) row.append(h('button.vbtn.sm', { type: 'button', title: 'Put a labelled pin on the photo', 'aria-pressed': String(mode === 'pin'), onclick: () => { mode = mode === 'pin' ? '' : 'pin'; toast(mode ? 'Tap the photo where the pin goes.' : 'Cancelled.'); draw(); } }, icon('pin'), ' Pin'));
    pins();
    if (wantShelf) {
      sec('Hide and date');
      row.append(h('button.vbtn.sm', { type: 'button', title: 'Hide this photo from the pages (it is never deleted)', onclick: () => K.setMark(p, 'h', '1', !K.isTucked(p)).then(draw, fail) }, icon('eyeOff'), K.isTucked(p) ? ' Bring back' : ' Tuck away'));
      const di = h('input.v-date', { type: 'date', 'aria-label': 'Corrected date', value: K.hasDateFix(p) ? new Date(K.dateOf(p)).toISOString().slice(0, 10) : '' });
      di.addEventListener('change', () => { const ms = Date.parse(di.value); if (ms) K.setMark(p, 'd', String(Math.floor(ms / 1000)), true).then(draw, fail); else K.setMark(p, 'd', '', false).then(draw, fail); });
      row.append(h('label.v-datel', 'Date ', di));
    }
  };
  box.append(panel, tab); stage.append(pinLayer); setOpen(isOpen);
  /* Live Looks (WP-73): three sliders over the photo - vignette, grain, bloom. View only: nothing is saved, nothing changes the file;
     CSS draws them (v6.css), so they work with or without a graphics chip. */
  let live = null;
  if (wantLive) {
    const slider = (name, label, key) => { const i = h('input', { type: 'range', min: '0', max: '100', value: '0', 'aria-label': label }); i.addEventListener('input', () => box.style.setProperty(key, String(i.value / 100))); return h('label.v-lv', label, i); };
    stage.append(h('i.v-vig', { 'aria-hidden': 'true' }), h('i.v-grain', { 'aria-hidden': 'true' }), h('i.v-bloom', { 'aria-hidden': 'true' }));
    live = h('details.v-live', h('summary', 'Live look'), slider('vig', 'Vignette', '--vig'), slider('grain', 'Grain', '--grain'), slider('bloom', 'Bloom', '--lglow'),
      h('button.btn.sm.ghost', { type: 'button', onclick: e => { for (const i of live.querySelectorAll('input')) { i.value = '0'; i.dispatchEvent(new Event('input')); } } }, 'Reset'));
    box.append(live);
  }
  /* the zoomed-in part at full detail, shown over the picture a moment after the zoom stops moving */
  let ov = null, timer = 0, ctl = null;
  const clearOv = () => { if (ov) { ov.remove(); ov = null; } };
  function zoom(z, px, py) {
    clearTimeout(timer); if (ctl) { ctl.abort(); ctl = null; }
    clearOv();
    if (!wantZoom || z < 2) return;
    timer = setTimeout(async () => {
      const p = getPhoto(), sr = stage.getBoundingClientRect(), w = pic.offsetWidth, hh = pic.offsetHeight;
      if (!p || !w || !hh || !sr.width) return;
      const dw = w * z, dh = hh * z, left = sr.width / 2 + px - dw / 2, top = sr.height / 2 + py - dh / 2;
      const x0 = Math.max(0, left), x1 = Math.min(sr.width, left + dw), y0 = Math.max(0, top), y1 = Math.min(sr.height, top + dh);
      if (x1 - x0 < 20 || y1 - y0 < 20) return;
      const dpr = window.devicePixelRatio || 1;
      ctl = new AbortController();
      const url = await region(p, { x: (x0 - left) / dw, y: (y0 - top) / dh, w: (x1 - x0) / dw, h: (y1 - y0) / dh }, Math.round(Math.max(x1 - x0, y1 - y0) * dpr), ctl.signal);
      if (!url) return;
      clearOv();
      ov = h('img.v-region', { alt: '', draggable: 'false', src: url, style: { position: 'absolute', left: x0 + 'px', top: y0 + 'px', width: (x1 - x0) + 'px', height: (y1 - y0) + 'px', pointerEvents: 'none' } });
      stage.append(ov);
    }, 260);
  }
  return { toggle, sync: draw, zoom: (z, px, py) => { zoom(z, px, py); pins(); }, off() { pinLayer.remove(); if (live) live.remove(); for (const s of ['--vig', '--grain', '--lglow']) box.style.removeProperty(s); clearTimeout(timer); if (ctl) ctl.abort(); clearOv(); dropRegions(); panel.remove(); tab.remove(); } };
}
