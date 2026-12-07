/* Velora - js/gallery/deck.js: SWIPE - one photo at a time as a card, made for the phone (mouse and keys work too).
     swipe RIGHT or flick = love it (the card flies INTO the heart button)    LEFT = next
     UP (or a tap) = open the ORIGINAL in the viewer                          Undo = the last card comes back
   4.3: every card has its photo's own shape and a slight fan-like tilt behind it; the page glows with a blurred copy of
   the photo on top; the photos you loved this time collect in a tray; the deck leans as you tilt the phone; music (M)
   follows the photo's colour. Cards show a copy sized for the screen; the viewer always shows the original file.
   Nothing leaves this device. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, noSheets, allPhotos, photosOf, favPhotos, isFav, toggleFav, display, tierFor, src } from './lib.js';
import { reduced, count, tint, burst } from './fx.js';
import { musicFor } from './music.js';
import { toast } from '../core/ui.js';
import { prefetch, attach } from '../core/images.js';

// only after a real touch / click on the page (before that the browser refuses and logs a warning)
export const buzz = ms => { try { if (navigator.vibrate && (!navigator.userActivation || navigator.userActivation.hasBeenActive)) navigator.vibrate(ms); } catch { } };
const clamp = v => Math.max(0, Math.min(1, v));

export function page(root, arg, ctx) {
  const m = arg && arg !== '♥' ? S.byName.get(arg) : null;
  const list = arg === '♥' ? favPhotos() : m ? photosOf(m) : noSheets(allPhotos());
  ctx.list = list;
  if (!list.length) { root.append(h('section.card.empty', h('h2', 'No photos here yet'), h('p', h('a.btn', { href: '#/gallery' }, 'Back to the gallery')))); return; }

  let k = 0, loved = 0, busy = false;
  const past = [];
  const tier = tierFor(Math.min(innerWidth - 32, 560));
  const tilt = h('div.deck-tilt');
  const stage = h('div.deck-stage', tilt);
  const counter = h('span.muted.small'), tray = h('div.deck-tray', { 'aria-label': 'Photos you loved this time' });
  const amb = h('img.deck-amb', { alt: '', draggable: 'false', 'data-photo': '' });
  const mu = musicFor('ctl');

  /** The card has the photo's OWN shape, as large as fits the stage (never every card the same box). */
  function box(p) {
    const W = stage.clientWidth, H = stage.clientHeight;
    if (!W || !H) return {};
    const ar = p.w > 0 && p.h > 0 ? p.w / p.h : .75;
    const w = W / H > ar ? H * ar : W, hh = W / H > ar ? H : W / ar;
    return { left: (W - w) / 2 + 'px', top: (H - hh) / 2 + 'px', width: w + 'px', height: hh + 'px', right: 'auto', bottom: 'auto' };
  }
  const lean = p => ((p.key.charCodeAt(0) + p.key.charCodeAt(1)) % 7 - 3) * .9;        // a steady little tilt per photo

  function card(p, depth) {
    const img = h('img', { alt: '', draggable: 'false', decoding: 'async' });
    if (tier === 'o') { img.setAttribute('data-photo', ''); img.src = src(tier, p); } else attach(img, tier, p, { lazy: false });
    return h('div.deck-card', { style: { '--d': depth, '--tilt': lean(p) + 'deg', background: p.c || '', ...box(p) }, 'data-key': p.key },
      img,
      h('div.deck-lab', h('b', display(p.muse)), isFav(p) ? h('i.lab-heart', icon('heartFill')) : null),
      h('i.deck-stamp.love', icon('heartFill'), 'LOVE'), h('i.deck-stamp.skip', icon('close'), 'NEXT'), h('i.deck-stamp.open', icon('expand'), 'OPEN'));
  }

  /* 5.0.1: the cards that stay (the two behind the one that went) are KEPT and only move up - before, every swipe built all three
     again, so the phone fetched and decoded the same photos once more each time and Swipe got slower the longer you swiped. */
  let fitted = '', afterT = 0;
  function draw() {
    const keep = new Map([...tilt.querySelectorAll('.deck-card')].filter(c => !c.classList.contains('gone')).map(c => [c.dataset.key, c]));
    const size = stage.clientWidth + 'x' + stage.clientHeight, refit = size !== fitted; fitted = size;
    const cards = [2, 1, 0].map(d => {
      const p = list[k + d]; if (!p) return null;
      let c = keep.get(p.key);
      if (c) { keep.delete(p.key); c.style.setProperty('--d', d); c.style.transform = ''; c.style.transition = ''; c.style.opacity = ''; c.classList.remove('drag'); for (const v of ['--love', '--skip', '--open']) c.style.removeProperty(v); if (refit) Object.assign(c.style, box(p)); }
      else c = card(p, d);
      return c;
    }).filter(Boolean);
    for (const c of keep.values()) c.remove();
    // put them in order (the top card last) without rebuilding the ones already there
    cards.forEach((c, i) => { if (tilt.children[i] !== c) tilt.insertBefore(c, tilt.children[i] || null); });
    while (tilt.children.length > cards.length) tilt.lastElementChild.remove();
    counter.replaceChildren(count(Math.min(k + 1, list.length)) + ' / ' + count(list.length));
    if (loved) counter.append(' · ', icon('heartFill'), ' ' + loved + ' this time');
    undoBtn.disabled = !past.length;
    const top = tilt.lastElementChild;
    if (top) {
      if (!top.__bound) { top.__bound = true; bind(top); }
      // 5.0.1: the page colour (which makes the phone re-check every element) and the glow photo change AFTER the card has
      // settled, never while it moves - and only for the card that is still on top by then (quick swipes skip the ones between)
      clearTimeout(afterT); const kk = k;
      afterT = setTimeout(() => { if (kk !== k || !list[k]) return; tint(list[k]); attach(amb, 't', list[k], { lazy: false }); amb.classList.add('on'); }, 260);
    }
    else { amb.classList.remove('on'); tilt.append(h('div.deck-end', h('h2', 'That was every photo'), h('p.muted', loved ? loved + (loved === 1 ? ' new favourite.' : ' new favourites.') : 'Swipe right next time to keep the ones you love.'),
      h('button.btn.primary', { type: 'button', onclick: () => { k = 0; past.length = 0; draw(); } }, icon('undo'), 'Start again'))); }
    // the next cards are ready before they show (5.0: through the Image Hub, so each is fetched once and kept in memory)
    const ahead = list.slice(k + 3, k + 6);
    if (tier === 'o') for (const p of ahead) new Image().src = src(tier, p); else prefetch(ahead, tier, { max: 3 });
    prefetch(list.slice(k + 1, k + 3), 't', { max: 2 });                     // the glow behind the next cards
  }

  function fly(el, dx, dy, then) {
    busy = true;
    const done = () => { busy = false; then(); };
    if (reduced()) { done(); return; }
    el.classList.remove('drag');
    el.style.transition = 'transform .2s cubic-bezier(.3,.6,.4,1), opacity .2s';
    el.style.transform = 'translate(' + dx * innerWidth * .9 + 'px,' + dy * innerHeight + 'px) rotate(' + dx * 18 + 'deg)';
    el.style.opacity = '0';
    setTimeout(done, 170);
  }
  /** Loving: the card shrinks INTO the heart button, which pulses and sparkles. */
  function flyToHeart(el, then) {
    busy = true;
    const done = () => { busy = false; pulse(loveBtn); burst(loveBtn, ['heartFill', 'sparkle']); then(); };
    if (reduced()) { done(); return; }
    const t = loveBtn.getBoundingClientRect(), p = el.parentElement.getBoundingClientRect();
    const dx = t.left + t.width / 2 - (p.left + el.offsetLeft + el.offsetWidth / 2), dy = t.top + t.height / 2 - (p.top + el.offsetTop + el.offsetHeight / 2);
    el.classList.remove('drag');
    el.style.transition = 'transform .3s cubic-bezier(.45,0,.7,.35), opacity .3s';
    el.style.transform = 'translate(' + dx + 'px,' + dy + 'px) scale(.08) rotate(24deg)';
    el.style.opacity = '.15';
    setTimeout(done, 270);
  }

  const next = () => { past.push(k); k++; draw(); };
  // the card moves at once; the favourite is saved in the background
  function love(el) {
    if (busy || k >= list.length) return;
    const p = list[k];
    buzz(18);
    if (!isFav(p)) { loved++; trayAdd(p); toggleFav(p).catch(e => { loved--; toast(e.message, true); }); }
    flyToHeart(el || tilt.lastElementChild, next);
  }
  const pulse = b => { b.classList.remove('hit'); void b.offsetWidth; b.classList.add('hit'); };
  function trayAdd(p) {
    tray.prepend(h('span.deck-chip', { title: display(p.muse) }, h('img', { src: src('t', p), alt: '', draggable: 'false', 'data-photo': '' })));
    while (tray.children.length > 7) tray.lastChild.remove();
  }
  function skip(el) { if (busy || k >= list.length) return; buzz(8); fly(el || tilt.lastElementChild, -1, 0, next); }
  function open(el) { if (k >= list.length) return; buzz(6); ctx.open(list, k, el || tilt.lastElementChild); }
  function undo() { if (busy || !past.length) return; k = past.pop(); buzz([6, 40, 6]); draw(); }

  function bind(el) {
    let s = null;
    el.addEventListener('pointerdown', e => { if (busy) return; s = { x: e.clientX, y: e.clientY, t: performance.now(), id: e.pointerId, vx: 0, lx: e.clientX, lt: performance.now() }; try { el.setPointerCapture(e.pointerId); } catch { } el.classList.add('drag'); });
    // 5.0.1: the finger is followed once per screen frame (a phone sends more moves than it draws frames; each one restyled the card)
    let raf = 0, mx = 0, my = 0;
    const paint = () => {
      raf = 0; if (!s) return;
      const dx = mx - s.x, dy = my - s.y;
      el.style.transform = 'translate3d(' + dx + 'px,' + dy + 'px,0) rotate(' + dx / 18 + 'deg)';
      el.style.setProperty('--love', clamp(dx / 110).toFixed(2)); el.style.setProperty('--skip', clamp(-dx / 110).toFixed(2)); el.style.setProperty('--open', (clamp(-dy / 110) * (Math.abs(dx) < 80 ? 1 : 0)).toFixed(2));
    };
    el.addEventListener('pointermove', e => {
      if (!s || e.pointerId !== s.id) return;
      const now = performance.now();
      if (now > s.lt) { s.vx = (e.clientX - s.lx) / (now - s.lt); s.lx = e.clientX; s.lt = now; }   // px per ms, for a flick
      mx = e.clientX; my = e.clientY;
      if (!raf) raf = requestAnimationFrame(paint);
    });
    const up = e => {
      if (!s || e.pointerId !== s.id) return;
      const dx = e.clientX - s.x, dy = e.clientY - s.y, quick = performance.now() - s.t < 300 && Math.hypot(dx, dy) < 8;
      const flick = Math.abs(s.vx) > .6 && Math.abs(dx) > 30 ? Math.sign(s.vx) : 0;   // a quick flick is enough
      s = null;
      if (dx > 90 || flick > 0) love(el);
      else if (dx < -90 || flick < 0) skip(el);
      else if (dy < -110 && Math.abs(dx) < 80) { snap(el); open(el); }
      else { snap(el); if (quick && e.type === 'pointerup') open(el); }
    };
    el.addEventListener('pointerup', up); el.addEventListener('pointercancel', up);
  }
  function snap(el) { el.classList.remove('drag'); el.style.transform = ''; for (const v of ['--love', '--skip', '--open']) el.style.removeProperty(v); }

  // keys (laptop): right = love, left = next, up = open, Backspace / Z = undo
  const key = e => {
    if (document.querySelector('.viewer, .scrim') || e.ctrlKey || e.altKey || e.metaKey) return;
    if (e.key === 'ArrowRight') love(); else if (e.key === 'ArrowLeft') skip(); else if (e.key === 'ArrowUp') open();
    else if (e.key === 'Backspace' || e.key === 'z' || e.key === 'Z') undo(); else return;
    e.preventDefault();
  };
  addEventListener('keydown', key);

  // phone: the deck leans as you tilt the phone (motion switched off = no leaning)
  // 5.0.1: at most once per frame, and only when the lean really changed (the sensor fires constantly, even with the phone still)
  let leanRaf = 0, ly = 0, lx = 0, wantY = 0, wantX = 0;
  const leanTo = e => {
    if (reduced() || e.gamma == null) return;
    wantY = Math.max(-14, Math.min(14, e.gamma * .45)); wantX = Math.max(-10, Math.min(10, -((e.beta || 45) - 45) * .25));
    if (leanRaf || (Math.abs(wantY - ly) < .4 && Math.abs(wantX - lx) < .4)) return;
    leanRaf = requestAnimationFrame(() => { leanRaf = 0; ly = wantY; lx = wantX; tilt.style.setProperty('--ty', ly.toFixed(1) + 'deg'); tilt.style.setProperty('--tx', lx.toFixed(1) + 'deg'); });
  };
  addEventListener('deviceorientation', leanTo);
  let rz = 0;
  const resize = () => { clearTimeout(rz); rz = setTimeout(() => { if (!busy) draw(); }, 150); };   // cards keep fitting
  addEventListener('resize', resize);
  onLeave(() => { removeEventListener('keydown', key); removeEventListener('deviceorientation', leanTo); removeEventListener('resize', resize); clearTimeout(rz); clearTimeout(afterT); cancelAnimationFrame(leanRaf); mu.leave(); });

  const btn = (cls, label, glyph, fn) => h('button.deck-btn.' + cls, { type: 'button', 'aria-label': label, title: label, onclick: () => fn() }, icon(glyph));
  const undoBtn = btn('undo', 'Undo (Backspace)', 'undo', undo), loveBtn = btn('love', 'Love it (→)', 'heartFill', love);
  root.append(h('section.deck',
    amb,
    h('header.g-head.deck-head', h('div', h('div.kicker', m ? display(m.name) : arg === '♥' ? 'Favourites' : S.lib.folder), h('h1', 'Swipe'),
      h('p.muted.small.deck-hint', icon('heartFill'), ' love  ·  ', icon('close'), ' next  ·  ', icon('expand'), ' open  ·  ', icon('undo'), ' undo')), mu.button),
    stage,
    h('div.deck-acts', undoBtn, btn('skip', 'Next (←)', 'close', skip), loveBtn, btn('open', 'Open the original (↑)', 'expand', open)),
    tray,
    h('p.deck-count', counter)));
  draw();
}
