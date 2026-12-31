/* Velora - js/gallery/viewer.js: the full-screen photo viewer. It shows the ORIGINAL file (full quality), flies in
   from its tile, slides the way you move, and every photo has its own address (refresh / back keep it).
   Keys: arrows, Space autoplay, L favourite, D save, I info, F full screen, + - zoom, 1-9 looks, Esc close.
   Touch: swipe left/right, swipe down to close, pinch or double-tap to zoom, drag a zoomed photo. */
import { attachExtras } from './extras.js';
import * as Shader from './shader.js';
import { effect } from '../core/features.js';
import { viewed } from './rediscover.js';
import { h, icon } from '../core/dom.js';
import { S, src, display, on } from './lib.js';
import { heart, flyFrom, tint, reduced } from './fx.js';
import { LOOKS, LOOK_FILTER, look, setLook, savePhoto } from './saveadd.js';
import { dateTime } from '../core/format.js';
import { toggleFull } from '../core/keys.js';   // in Velora's window: the window goes full screen
import { keepAwake } from './awake.js';
import { sendButton } from './cast.js';       // 6.2: "Show on laptop" (phone)          // 4.5.5: the screen stays on while the autoplay runs
import { savedFrom } from '../atelier/queue.js';   // 7.6.3: a painting made from this photo this session, if any

let open = null;          // the viewer on screen: { close, showKey }
export const isOpen = () => !!open;
export function close() { if (open) open.close(false); }   // the address already changed (back button)
export function showKey(key) { if (open) open.showKey(key); }

/**
 * open(list, k, fromEl, nav) - nav: { push(key), replace(key), back() } keeps the address in step (optional).
 */
export function openViewer(list, k, fromEl, nav) {
  if (!list || !list.length) return;
  if (open) open.close(false);
  const box = h('div.viewer', { role: 'dialog', 'aria-modal': 'true', 'aria-label': 'Photo viewer', 'data-look': look() });
  const bg = h('img.v-bg', { alt: '', draggable: 'false', 'data-photo': '' }), pic = h('img.v-img', { alt: '', draggable: 'false', 'data-photo': '' }), stage = h('div.v-stage', pic);
  const strip = h('div.v-strip'), counter = h('span.v-count'), infoBox = h('div.v-info');
  let z = 1, px = 0, py = 0, drag = null, x0 = null, y0 = null, auto = null, awake = null, dir = 0, first = true;
  const fromRect = fromEl && fromEl.getBoundingClientRect ? fromEl.getBoundingClientRect() : null;
  const fav = heart(() => list[k], 'v-heart');
  const ex = attachExtras(box, stage, pic, () => list[k]);          // 6.0: marks + full-detail zoom (each behind its Settings switch)
  const before = document.activeElement;

  const apply = () => { pic.style.transform = `translate(${px}px,${py}px) scale(${z})`; box.classList.toggle('zoomed', z > 1); ex.zoom(z, px, py); };
  const resetZoom = () => { z = 1; px = py = 0; apply(); };
  function zoomAt(nz, cx, cy) {
    nz = Math.max(1, Math.min(6, nz));
    const r = stage.getBoundingClientRect(), ox = cx - (r.left + r.width / 2), oy = cy - (r.top + r.height / 2);
    px = ox - (ox - px) * nz / z; py = oy - (oy - py) * nz / z; z = nz;
    if (z === 1) px = py = 0;
    apply();
  }
  function show(n, fromNav) {
    dir = n > k ? 1 : n < k ? -1 : 0;
    k = (n + list.length) % list.length;
    const p = list[k];
    resetZoom(); tint(p);
    const prev = dir && !first && effect('shader') > 0 ? Shader.grab(pic) : null;       // 6.0: the photo leaving, kept as a texture
    bg.src = src('t', p);
    pic.src = src('o', p);                                  // the original file, byte for byte
    pic.alt = display(p.muse) + ', photo ' + (k + 1) + ' of ' + list.length;
    const next = list[(k + 1) % list.length];
    pic.onload = () => {
      if (next && list[k] === p) new Image().src = src('o', next);   // then the next one, ready for a swipe
      if (first) { first = false; if (effect('expand') > 0 || !fromRect) flyFrom(pic, fromRect); return; }
      if (prev) { const kind = effect('shader') > 1 ? Shader.KINDS[Math.floor(Math.random() * 3)] : 0; pic.style.opacity = '0'; Shader.run(stage, prev, pic, kind).then(() => { pic.style.opacity = ''; }); return; }
      if (dir && pic.animate && !reduced()) pic.animate([{ transform: `translateX(${dir * 70}px) scale(.96)`, opacity: 0 }, { transform: 'none', opacity: 1 }], { duration: 380, easing: 'cubic-bezier(.2,.8,.2,1)' });
    };
    counter.replaceChildren(h('b', display(p.muse)), ' · ' + (k + 1) + ' / ' + list.length);
    const painted = savedFrom(p.key);
    infoBox.replaceChildren(h('b', display(p.muse)), h('span', 'Photo ' + (k + 1) + ' of ' + list.length), h('span', p.w + ' × ' + p.h + ' px · ' + (p.h >= p.w ? 'portrait' : 'landscape')),
      p.t ? h('span', 'Taken ' + dateTime(p.t)) : null, h('span.muted', 'Shown in its original quality'),
      painted ? h('a.v-painted', { href: '#/atelier' }, icon('atelier'), 'Painted this session - open it in Atelier') : null);
    fav.sync(); drawStrip(); ex.sync(); viewed(p);
    if (nav && !fromNav) nav.replace(p.key);
  }
  function drawStrip() {
    const from = Math.max(0, Math.min(k - 7, list.length - 15)), to = Math.min(list.length, from + 15);
    strip.replaceChildren(...list.slice(from, to).map((p, i) => {
      const j = from + i;
      return h('button.v-th' + (j === k ? '.on' : ''), { type: 'button', 'aria-label': 'Photo ' + (j + 1), 'aria-current': j === k ? 'true' : null, onclick: e => { e.stopPropagation(); show(j); } },
        h('img', { src: src('t', p), alt: '', loading: 'lazy', draggable: 'false', 'data-photo': '' }));
    }));
  }
  const lookRow = h('div.v-looks', { role: 'group', 'aria-label': 'Looks' }, LOOKS.map(([v, label], i) =>
    h('button.look', { type: 'button', 'data-v': v, title: label + ' (' + (i + 1) + ')', onclick: () => chooseLook(v) }, label)));
  function chooseLook(v) { setLook(v); box.dataset.look = v; for (const b of lookRow.children) b.classList.toggle('on', b.dataset.v === v); }
  const playBtn = h('button.vbtn', { type: 'button', title: 'Autoplay (Space)', 'aria-label': 'Autoplay' }, icon('playFill'));
  function play() {
    if (auto) { clearInterval(auto); auto = null; if (awake) { awake(); awake = null; } playBtn.replaceChildren(icon('playFill')); return; }
    auto = setInterval(() => show(k + 1), 4000); awake = keepAwake(); playBtn.replaceChildren(icon('pause'));
  }
  playBtn.onclick = play;
  function saveMenu() {
    const old = box.querySelector('.save-menu'); if (old) { old.remove(); return; }
    const p = list[k], lk = look();
    const menu = h('div.save-menu', { role: 'dialog', 'aria-label': 'Save' },
      h('p.muted', 'Saves the original to your Downloads'),
      h('button.btn.primary', { type: 'button', onclick: () => { menu.remove(); savePhoto(p, false); } }, 'Original file'),
      LOOK_FILTER[lk] ? h('button.btn', { type: 'button', onclick: () => { menu.remove(); savePhoto(p, true); } }, 'With the ' + lk + ' look') : null,
      h('button.btn.ghost', { type: 'button', onclick: () => menu.remove() }, 'Cancel'));
    box.append(menu);
    menu.querySelector('button').focus();
  }
  const fullscreen = () => { if (window.chrome && window.chrome.webview) { toggleFull(); return; } try { if (document.fullscreenElement) document.exitFullscreen(); else box.requestFullscreen(); } catch { } };
  function key(e) {
    const c = e.key;
    /* 6.6: typing in a field of the Marks panel (the corrected date, a tag) must not be taken as a viewer shortcut: the digits of a date
       switched the Look and the letters f, i, l, d did other things, so the date box could not be filled in */
    if (c !== 'Escape' && c !== 'Tab' && e.target && /^(input|textarea|select)$/i.test(e.target.tagName || '')) return;
    if (c === 'Escape') { if (document.fullscreenElement) return; if (box.querySelector('.save-menu')) box.querySelector('.save-menu').remove(); else if (z > 1) resetZoom(); else doClose(true); }
    else if (c === 'ArrowRight') show(k + 1); else if (c === 'ArrowLeft') show(k - 1);
    else if (c === ' ' && e.target.tagName !== 'BUTTON') play(); else if (c === 'f' || c === 'F') fullscreen(); else if (c === 'i' || c === 'I') box.classList.toggle('show-info');
    else if (c === 'l' || c === 'L') fav.click();
    else if (c === '+' || c === '=') { const r = stage.getBoundingClientRect(); zoomAt(z * 1.5, r.left + r.width / 2, r.top + r.height / 2); }
    else if (c === '-') { const r = stage.getBoundingClientRect(); zoomAt(z / 1.5, r.left + r.width / 2, r.top + r.height / 2); }
    else if (c >= '1' && c <= '9') chooseLook(LOOKS[+c - 1][0]);
    else if ((c === 'd' || c === 'D') && S.lib && S.lib.canSave) saveMenu();
    else if (c === 'Tab') { trapTab(e); return; }
    else return;
    e.preventDefault(); e.stopImmediatePropagation();
  }
  function trapTab(e) {
    const f = [...box.querySelectorAll('button')].filter(b => b.offsetParent);
    if (!f.length) return;
    if (e.shiftKey && document.activeElement === f[0]) { e.preventDefault(); f[f.length - 1].focus(); }
    else if (!e.shiftKey && document.activeElement === f[f.length - 1]) { e.preventDefault(); f[0].focus(); }
  }
  function doClose(viaUser) {
    if (!open) return;
    open = null;
    clearInterval(auto); if (awake) { awake(); awake = null; } removeEventListener('keydown', key, true); offLock(); fav.off(); ex.off();
    if (document.fullscreenElement) try { document.exitFullscreen(); } catch { }
    document.documentElement.classList.remove('noscroll');
    if (!reduced() && box.isConnected) { box.classList.add('closing'); setTimeout(() => box.remove(), 220); } else box.remove();
    if (viaUser && nav) nav.back();
    if (before && before.focus && before.isConnected) before.focus({ preventScroll: true });
  }

  // zoom + gestures
  stage.addEventListener('dblclick', e => { if (z > 1) resetZoom(); else zoomAt(2.5, e.clientX, e.clientY); });
  stage.addEventListener('wheel', e => { e.preventDefault(); zoomAt(z * (e.deltaY < 0 ? 1.18 : 1 / 1.18), e.clientX, e.clientY); }, { passive: false });
  const pts = {}; let pinch = null, lastTap = 0;
  const count = () => Object.keys(pts).length;
  const span = () => { const p = Object.values(pts); return { d: Math.hypot(p[0].x - p[1].x, p[0].y - p[1].y), x: (p[0].x + p[1].x) / 2, y: (p[0].y + p[1].y) / 2 }; };
  stage.addEventListener('pointerdown', e => {
    pts[e.pointerId] = { x: e.clientX, y: e.clientY };
    try { stage.setPointerCapture(e.pointerId); } catch { }
    if (count() === 2) { pinch = { d: span().d, z }; drag = null; x0 = y0 = null; return; }
    if (z > 1) { drag = { dx: e.clientX - px, dy: e.clientY - py, sx: e.clientX, sy: e.clientY }; } else { x0 = e.clientX; y0 = e.clientY; }
  });
  const doubleTap = e => { const now = Date.now(); if (now - lastTap < 300) { if (z > 1) resetZoom(); else zoomAt(2.5, e.clientX, e.clientY); lastTap = 0; return true; } lastTap = now; return false; };
  stage.addEventListener('pointermove', e => {
    if (!pts[e.pointerId]) return;
    pts[e.pointerId] = { x: e.clientX, y: e.clientY };
    if (pinch && count() === 2) { const s = span(); zoomAt(pinch.z * s.d / Math.max(1, pinch.d), s.x, s.y); return; }
    if (drag) { px = e.clientX - drag.dx; py = e.clientY - drag.dy; apply(); return; }
    if (y0 != null && e.pointerType !== 'mouse') {
      const dy = e.clientY - y0;
      if (dy > 0 && Math.abs(dy) > Math.abs(e.clientX - x0)) { pic.style.transform = `translateY(${dy}px) scale(${Math.max(.8, 1 - dy / 1200)})`; box.style.background = `rgba(4,3,8,${Math.max(.3, .95 - dy / 500)})`; }
    }
  });
  stage.addEventListener('pointerup', e => {
    delete pts[e.pointerId];
    if (pinch) { if (count() < 2) pinch = null; return; }
    if (drag) { const still = Math.abs(e.clientX - drag.sx) < 8 && Math.abs(e.clientY - drag.sy) < 8; drag = null; if (still && e.pointerType !== 'mouse') doubleTap(e); return; }
    if (x0 == null) return;
    const dx = e.clientX - x0, dy = e.clientY - y0; x0 = y0 = null;
    if (e.pointerType !== 'mouse' && dy > 120 && dy > Math.abs(dx)) { doClose(true); return; }
    pic.style.transform = ''; box.style.background = '';
    if (Math.abs(dx) > 50 && Math.abs(dx) > Math.abs(dy)) { show(k + (dx < 0 ? 1 : -1)); if (navigator.vibrate) navigator.vibrate(6); return; }
    if (e.pointerType !== 'mouse') { doubleTap(e); return; }
    if (e.target === stage) doClose(true);
  });
  stage.addEventListener('pointercancel', e => { delete pts[e.pointerId]; pinch = null; drag = null; x0 = y0 = null; pic.style.transform = ''; box.style.background = ''; });
  bg.addEventListener('click', () => doClose(true));

  const btn = (label, title, fn, text) => h('button.vbtn', { type: 'button', 'aria-label': label, title, onclick: fn }, text);
  box.append(bg, stage, infoBox, lookRow,
    h('div.v-bottom', strip, h('div.v-bar', counter, h('span.spacer'),
      btn('Previous photo', 'Previous (←)', () => show(k - 1), icon('back')), btn('Next photo', 'Next (→)', () => show(k + 1), icon('chevron')),
      playBtn, fav, sendButton(() => list[k]),
      S.lib && S.lib.canSave ? btn('Save', 'Save the original (D)', saveMenu, icon('download')) : null,
      ex.toggle,
      btn('Photo info', 'Info (I)', () => box.classList.toggle('show-info'), icon('info')),
      btn('Full screen', 'Full screen (F)', fullscreen, icon('fullscreen')),
      h('button.vbtn.close', { type: 'button', 'aria-label': 'Close', title: 'Close (Esc)', onclick: () => doClose(true) }, icon('close')))));
  chooseLook(look());
  addEventListener('keydown', key, true);
  const offLock = on(w => { if (w === 'locked') doClose(false); });
  document.documentElement.classList.add('noscroll');
  document.body.append(box);
  open = { close: doClose, showKey: key2 => { const i = list.findIndex(p => p.key === key2); if (i >= 0 && i !== k) show(i, true); } };
  k = (k + list.length) % list.length;
  if (nav) nav.push(list[k].key);
  show(k, true);
  box.querySelector('.close').focus({ preventScroll: true });
}
