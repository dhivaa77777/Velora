/* Velora - js/gallery/stories.js: STORIES (made for the phone, works everywhere). A row of muse circles; tap one for
   full-screen stories of their photos (originals): tap right/left for next/previous, hold to pause, swipe down to close. */
import { h, icon } from '../core/dom.js';
import { museOrder, photosOf, src, display, on, ref } from './lib.js';
import { heart, tint } from './fx.js';

export function storiesRow() {
  return h('section.stories', { 'aria-label': 'Stories' }, museOrder().map((m, i) => {
    const p = photosOf(m)[0];
    return h('button.story', { type: 'button', style: { '--i': i % 12 }, onclick: () => { if (navigator.vibrate) navigator.vibrate(8); stories(m); } },
      h('span.ring', h('img', { src: src('t', p), alt: '', loading: i < 8 ? 'eager' : 'lazy', draggable: 'false', 'data-photo': '' })), h('small', display(m.name)));
  }));
}

export function stories(m) {
  const order = museOrder(); let mi = order.indexOf(m), list = [], k = 0, timer = null, held = false, t0 = 0, left = 0;
  const DUR = 4200;
  const bars = h('div.st-bars'), pic = h('img.st-img', { alt: '', draggable: 'false', 'data-photo': '' }), bg = h('img.st-bg', { alt: '', draggable: 'false', 'data-photo': '' });
  const who = h('a.st-who');
  const fav = heart(() => list[k], 'st-heart');
  const box = h('div.st-view', { role: 'dialog', 'aria-modal': 'true', 'aria-label': 'Stories' }, bg, pic, bars,
    h('div.st-top', who, h('button.st-x', { type: 'button', 'aria-label': 'Close', onclick: close }, icon('close'))), fav);
  function load(n) {
    m = order[(n + order.length) % order.length]; mi = order.indexOf(m);
    list = photosOf(m).slice(0, 10); k = 0;
    who.replaceChildren(h('span.ring.sm', h('img', { src: src('t', list[0]), alt: '', 'data-photo': '' })), h('b', display(m.name)));
    who.href = '#/gallery/muse/' + ref(m.name);
    who.onclick = () => close();
    bars.replaceChildren(...list.map(() => h('i', h('b'))));
    show();
  }
  function show() {
    const p = list[k]; clearTimeout(timer);
    pic.classList.remove('in'); pic.src = src('o', p); bg.src = src('t', p);
    pic.onload = () => pic.classList.add('in');
    tint(p); fav.sync();
    [...bars.children].forEach((b, i) => { const f = b.firstChild; f.style.transition = 'none'; f.style.width = i < k ? '100%' : '0'; });
    const cur = bars.children[k].firstChild; void cur.offsetWidth; cur.style.transition = `width ${DUR}ms linear`; cur.style.width = '100%';
    left = DUR; t0 = Date.now(); timer = setTimeout(next, DUR);
    const after = list[k + 1];
    if (after) pic.addEventListener('load', () => { new Image().src = src('o', after); }, { once: true });   // the next one after this one
  }
  const next = () => { if (k < list.length - 1) { k++; show(); } else load(mi + 1); };
  const prev = () => { if (k > 0) { k--; show(); } else load(mi - 1); };
  function pause() { if (held) return; held = true; clearTimeout(timer); left -= Date.now() - t0; const f = bars.children[k].firstChild; const w = getComputedStyle(f).width; f.style.transition = 'none'; f.style.width = w; }
  function resume() { if (!held) return; held = false; t0 = Date.now(); const f = bars.children[k].firstChild; void f.offsetWidth; f.style.transition = `width ${left}ms linear`; f.style.width = '100%'; timer = setTimeout(next, Math.max(200, left)); }
  let sx = 0, sy = 0, st = 0, moved = false;
  box.addEventListener('pointerdown', e => { if (e.target.closest('button, a')) return; sx = e.clientX; sy = e.clientY; st = Date.now(); moved = false; pause(); });
  box.addEventListener('pointermove', e => { if (!st) return; const dy = e.clientY - sy; if (dy > 10) { moved = true; box.style.transform = `translateY(${dy}px) scale(${Math.max(.85, 1 - dy / 1500)})`; box.style.opacity = Math.max(.4, 1 - dy / 600); } });
  box.addEventListener('pointerup', e => {
    if (!st) return; const dy = e.clientY - sy, quick = Date.now() - st < 250; st = 0;
    if (moved && dy > 110) { close(); return; }
    box.style.transform = ''; box.style.opacity = '';
    if (quick && !moved) { if (e.clientX < innerWidth * .33) prev(); else next(); } else resume();
  });
  function key(e) { if (e.key === 'Escape') close(); else if (e.key === 'ArrowRight') next(); else if (e.key === 'ArrowLeft') prev(); else return; e.preventDefault(); e.stopImmediatePropagation(); }
  function close() { clearTimeout(timer); removeEventListener('keydown', key, true); offLock(); fav.off(); box.classList.add('closing'); document.documentElement.classList.remove('noscroll'); setTimeout(() => box.remove(), 250); }
  const offLock = on(w => { if (w === 'locked') close(); });
  addEventListener('keydown', key, true);
  document.documentElement.classList.add('noscroll'); document.body.append(box);
  load(mi);
  box.querySelector('.st-x').focus();
}
