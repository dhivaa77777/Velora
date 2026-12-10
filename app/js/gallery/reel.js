/* Velora - js/gallery/reel.js: SLIDESHOW of one muse, everyone (*) or your favourites (♥, only the address) - the
   original files, full screen, now in three STYLES (4.3):
     Cinema    one photo, whole, in its own shape, with the slow moves (fade, zoom, slide, rise, swing)
     Polaroid  a framed photo that drops onto the blurred backdrop, a little crooked, her name written on the frame
     Duo       two photos together, side by side (stacked on a tall screen), each in its own shape
   and MUSIC (M): made live in this page, its key follows the photo's colour; nothing is downloaded.
   Fast / Normal / Slow; Space pauses; arrows move; L favourite; F full screen; Esc closes. */
import { h, icon } from '../core/dom.js';
import { onLeave, go } from '../core/router.js';
import { S, allPhotos, favPhotos, photosOf, shuffle, display, enc, src, on, ref } from './lib.js';
import { heart, tint, pick } from './fx.js';
import { look } from './saveadd.js';
import { musicFor } from './music.js';
import { toast } from '../core/ui.js';
import { toggleFull } from '../core/keys.js';   // in Velora's window: the window goes full screen
import { keepAwake } from './awake.js';          // 4.5.5: the screen stays on while the reel plays

const STYLES = [['cinema', 'Cinema', 'film'], ['polaroid', 'Polaroid', 'layers'], ['duo', 'Duo', 'gallery']];

export function page(root, name, ctx) {
  const list = name === 'basket' ? (window.__veloraBasket || []).slice() : name === '*' ? allPhotos() : name === '♥' ? favPhotos() : S.byName.get(name) ? photosOf(S.byName.get(name)) : null;
  const back = name === 'basket' ? '#/gallery' : name === '*' ? '#/gallery' : name === '♥' ? '#/gallery/favs' : '#/gallery/muse/' + (S.byName.get(name) ? ref(S.byName.get(name).name) : enc(name));
  if (!list || !list.length) { toast(name === '♥' ? 'No favourites yet.' : 'Nothing to play.'); setTimeout(() => go('#/gallery'), 0); return; }
  const order = shuffle(list);
  ctx.list = order;
  const awake = keepAwake();
  let k = 0, paused = false, timer = null, dur = +(sessionStorage.getItem('velora.reelSpeed') || 5000), front = 0, scene = null;
  let style = sessionStorage.getItem('velora.reelStyle') || 'cinema';
  if (!STYLES.some(s => s[0] === style)) style = 'cinema';
  const fx = ['fade', 'zoom', 'slide', 'rise', 'swing'];
  const bgA = h('img.bg', { alt: '', draggable: 'false', 'data-photo': '' }), bgB = h('img.bg', { alt: '', draggable: 'false', 'data-photo': '' });
  const prog = h('div.prog'), title = h('b'), label = h('span.muted');
  const mu = musicFor('vbtn');
  const vb = (text, ic, fn) => h('button.vbtn', { type: 'button', 'aria-label': text, title: text, onclick: fn }, icon(ic));
  const pauseBtn = vb('Pause (Space)', 'pause', toggle);
  const speed = h('select.select', { 'aria-label': 'Speed' }, [[3000, 'Fast'], [5000, 'Normal'], [8000, 'Slow']].map(([v, t]) => h('option', { value: v }, t)));
  speed.value = String(dur);
  speed.addEventListener('change', () => { dur = +speed.value; try { sessionStorage.setItem('velora.reelSpeed', dur); } catch { } show(k); });
  const chips = h('div.r-styles', { role: 'group', 'aria-label': 'Style' }, STYLES.map(([v, t, ic]) =>
    h('button.vbtn.chip', { type: 'button', 'data-v': v, 'aria-pressed': String(v === style), title: t, onclick: () => setStyle(v) }, icon(ic), h('span', t))));
  const fav = heart(() => order[k], 'sm');
  const box = h('div.reel', { 'data-look': look(), role: 'region', 'aria-label': 'Slideshow' }, bgA, bgB, prog,
    h('div.r-bar', h('h1.sr', 'Slideshow'), h('div.r-title', title, label), h('span.spacer'), chips, speed, mu.button, fav, pauseBtn,
      vb('Next (→)', 'next', () => show(k + step())), vb('Full screen (F)', 'fullscreen', fullscreen),
      h('a.vbtn', { href: back, 'aria-label': 'Close (Esc)', title: 'Close (Esc)' }, icon('close'))));
  const step = () => style === 'duo' ? 2 : 1;

  function setStyle(v) {
    style = v; try { sessionStorage.setItem('velora.reelStyle', v); } catch { }
    for (const b of chips.children) b.setAttribute('aria-pressed', String(b.dataset.v === v));
    show(k);
  }

  /** One slide: its own element, fading in over the old one (which fades out and goes). */
  function build(p, q) {
    const im = ph => h('img.sl', { alt: display(ph.muse), draggable: 'false', 'data-photo': '', src: src('o', ph) });
    const first = im(p);
    let el;
    if (style === 'polaroid') el = h('figure.scene.pol', { style: { '--rot': (Math.random() * 6 - 3).toFixed(1) + 'deg' } }, h('div.pol-card', first, h('figcaption', display(p.muse))));
    else if (style === 'duo') el = h('div.scene.duo', first, q && q !== p ? im(q) : null);
    else el = h('div.scene.cine', { 'data-fx': pick(fx) }, first);
    return { el, first };
  }

  function show(n) {
    k = (n + order.length) % order.length;
    const p = order[k], q = style === 'duo' ? order[(k + 1) % order.length] : null;
    const bg = front ? bgA : bgB, obg = front ? bgB : bgA;
    front = 1 - front;
    const old = scene;
    scene = build(p, q);
    box.insertBefore(scene.el, prog);
    const mine = scene;
    // (a forced layout makes the starting state count, so no animation frame is needed - those do not run in a hidden window)
    const reveal = () => { if (scene !== mine) return; void mine.el.offsetWidth; mine.el.classList.add('on'); if (old) { old.el.classList.remove('on'); setTimeout(() => old.el.remove(), 1400); } };
    if (mine.first.complete && mine.first.naturalWidth) reveal(); else { mine.first.onload = reveal; mine.first.onerror = reveal; }
    bg.src = src('t', p); bg.classList.add('on'); obg.classList.remove('on');
    title.textContent = display(p.muse); label.textContent = (k + 1) + ' / ' + order.length; tint(p); mu.mood(p.c); fav.sync();
    title.classList.remove('in'); void title.offsetWidth; title.classList.add('in');
    mine.first.addEventListener('load', () => { for (let i = 1; i <= step(); i++) new Image().src = src('o', order[(k + step() + i - 1) % order.length]); }, { once: true });   // the next ones only after this one arrived
    clearTimeout(timer); prog.style.transition = 'none'; prog.style.width = '0';
    if (!paused) {
      requestAnimationFrame(() => requestAnimationFrame(() => { prog.style.transition = `width ${dur}ms linear`; prog.style.width = '100%'; }));
      timer = setTimeout(() => show(k + step()), dur);
    }
  }
  function toggle() { paused = !paused; pauseBtn.replaceChildren(icon(paused ? 'playFill' : 'pause')); pauseBtn.title = pauseBtn.ariaLabel = paused ? 'Play (Space)' : 'Pause (Space)'; show(k); }
  function fullscreen() { if (window.chrome && window.chrome.webview) { toggleFull(); return; } try { if (document.fullscreenElement) document.exitFullscreen(); else box.requestFullscreen(); } catch { } }
  function key(e) {
    if (e.target.tagName === 'SELECT' || document.querySelector('.viewer')) return;
    if (e.key === ' ') toggle(); else if (e.key === 'ArrowRight') show(k + step()); else if (e.key === 'ArrowLeft') show(k - step());
    else if (e.key === 'f' || e.key === 'F') fullscreen(); else if (e.key === 'l' || e.key === 'L') fav.click();
    else if (e.key === 'Escape') { if (!document.fullscreenElement) go(back); else return; } else return;
    e.preventDefault(); e.stopImmediatePropagation();
  }
  addEventListener('keydown', key, true);
  document.documentElement.classList.add('noscroll');
  const off = on(w => { if (w === 'locked') box.remove(); });
  onLeave(() => { awake(); clearTimeout(timer); removeEventListener('keydown', key, true); off(); fav.off(); mu.leave(); document.documentElement.classList.remove('noscroll'); if (document.fullscreenElement) try { document.exitFullscreen(); } catch { } box.remove(); });
  document.body.append(box);
  root.append(h('p.sr', 'Slideshow playing'));
  show(0);
  pauseBtn.focus();
}
