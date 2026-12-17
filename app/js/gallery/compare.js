/* Velora - js/gallery/compare.js: COMPARE (4.5.5, phone and PC). Two photos of the same muse, one over the other with a slider: drag the line (or use the
   arrow keys on it) to reveal one or the other - to choose the better of two near-identical shots. "Keep left" / "Keep right" hearts the one you choose,
   "Another pair" brings two more. Contact Sheet photos are never used. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { S, isSheet, display, isFav, toggleFav, tierFor } from './lib.js';
import { attach } from '../core/images.js';
import { reduced, burst } from './fx.js';
import { toast } from '../core/ui.js';
import { shuffled, screenBottom } from './live.js';

/** Two photos of one muse whose shapes are alike (so the slider compares like with like). Pure - the tests use it. */
export function pickPair(muses, rnd = Math.random, last = null) {
  const rich = muses.filter(m => m.photos.length >= 2);
  if (!rich.length) return null;
  const ar = p => (p.w > 0 && p.h > 0 ? p.w / p.h : .75);
  /* 6.6: the partner is the photo whose shape is CLOSEST to the first one (it used to be the first one within 12 %, else just the next
     photo - so a portrait could meet a landscape and one side looked tiny). Same orientation is preferred over everything else. */
  const closest = (a, rest) => rest.slice().sort((p, q) => Math.abs(Math.log(ar(p) / ar(a))) - Math.abs(Math.log(ar(q) / ar(a))))[0];
  for (let tries = 0; tries < 12; tries++) {
    const m = rich[Math.floor(rnd() * rich.length)], ph = shuffled(m.photos, rnd), a = ph[0], b = closest(a, ph.slice(1));
    if (last && a.key === last[0].key && b.key === last[1].key) continue;
    return [a, b, m];
  }
  const m = rich[0]; return [m.photos[0], closest(m.photos[0], m.photos.slice(1)), m];
}

export function page(root, _arg, ctx) {
  const muses = S.muses.filter(m => !isSheet(m));
  let pair = pickPair(muses), pos = 50, hearts = new Set();
  if (!pair) { root.append(h('div.card.empty', h('h2', 'Nothing to compare yet'), h('p', 'Compare needs a muse with at least two photos.'))); return; }
  const imgA = h('img.cp-img', { alt: 'Left photo', draggable: 'false', 'data-photo': '' }), imgB = h('img.cp-img', { alt: 'Right photo', draggable: 'false', 'data-photo': '' });
  const top = h('div.cp-top', imgA), line = h('div.cp-line', { role: 'slider', tabIndex: 0, 'aria-label': 'Slide to compare the two photos', 'aria-valuemin': '0', 'aria-valuemax': '100', 'aria-valuenow': '50' }, h('i'));
  const stage = h('div.lv-stage.cp-stage', imgB, top, line, h('span.cp-tag.l', 'Left'), h('span.cp-tag.r', 'Right'));
  const who = h('div.cp-who');
  const heartBtn = (side, label) => h('button.btn.sm.cp-keep', { type: 'button', onclick: async () => {
    const p = pair[side]; try { const now = await toggleFav(p); if (now) burst(side ? kr : kl, ['heartFill', 'sparkle']); toast(now ? 'Hearted the ' + label.toLowerCase() + ' one.' : 'Removed from favourites.'); if (now && navigator.vibrate) navigator.vibrate(10); sync(); } catch (e) { toast(e.message, true); } } }, icon('heart'), 'Keep ' + label.toLowerCase());
  const kl = heartBtn(0, 'Left'), kr = heartBtn(1, 'Right');
  const another = h('button.btn.sm', { type: 'button', onclick: () => { pair = pickPair(muses, Math.random, pair); load(); } }, icon('dice'), 'Another pair');
  const open = h('button.btn.sm.ghost', { type: 'button', onclick: () => ctx.open([pair[0], pair[1]], pos < 50 ? 1 : 0, null) }, 'Open');

  function setPos(v) { pos = Math.max(0, Math.min(100, v)); top.style.clipPath = 'inset(0 ' + (100 - pos) + '% 0 0)'; line.style.left = pos + '%'; line.setAttribute('aria-valuenow', String(Math.round(pos))); }
  function sync() { kl.firstChild.replaceWith(icon(isFav(pair[0]) ? 'heartFill' : 'heart')); kr.firstChild.replaceWith(icon(isFav(pair[1]) ? 'heartFill' : 'heart')); }
  function load() {
    fit();
    const t = tierFor(Math.max(stage.clientWidth, (stage.clientHeight || 0) * .75) || 390);
    attach(imgA, t, pair[0], { lazy: false }); attach(imgB, t, pair[1], { lazy: false });
    who.textContent = display(pair[2].name); setPos(50); sync();
    // 5.0.1: the new pair fades and settles in, the name too
    for (const el of [stage, who]) { el.classList.remove('in'); void el.offsetWidth; el.classList.add('in'); }
  }
  /** 5.0.1: once, the line glides a little right and left - showing that it moves - then rests in the middle */
  function peek() {
    if (reduced()) return;
    const t0 = performance.now(), D = 900;
    const step = t => { if (drag || !stage.isConnected) return; const k = Math.min(1, (t - t0) / D); setPos(50 + Math.sin(k * Math.PI * 2) * 14 * (1 - k)); if (k < 1) requestAnimationFrame(step); else setPos(50); };
    requestAnimationFrame(step);
  }
  // 5.0.1: the stage takes the photos' own shape (not the whole width with the photos small in the middle); on a wide screen
  // the name and buttons stand beside it, so the photos get the full height
  const side = h('div.cp-side', who, h('div.cp-acts', kl, kr), h('div.cp-acts', another, open),
    h('p.muted.small.pu-hint', 'Drag the line to compare.'));
  const body = h('div.cp-body', stage, side);
  root.append(h('div.cp-page', h('header.g-head', h('div', h('div.kicker', 'Compare'), h('h1', 'Which one is better?'))), body));
  let drag = false;
  const move = e => { const r = stage.getBoundingClientRect(); setPos((e.clientX - r.left) / r.width * 100); };
  stage.addEventListener('pointerdown', e => { drag = true; stage.setPointerCapture(e.pointerId); move(e); });
  stage.addEventListener('pointermove', e => { if (drag) move(e); });
  stage.addEventListener('pointerup', () => { drag = false; }); stage.addEventListener('pointercancel', () => { drag = false; });
  line.addEventListener('keydown', e => { if (e.key === 'ArrowLeft') { setPos(pos - 5); e.preventDefault(); } else if (e.key === 'ArrowRight') { setPos(pos + 5); e.preventDefault(); } });
  function fit() {
    const wide = innerWidth >= 900, room = body.clientWidth || innerWidth - 32;
    const t = body.getBoundingClientRect().top, bottom = screenBottom();
    const ar = pp => (pp && pp.w > 0 && pp.h > 0 ? pp.w / pp.h : .75), a = Math.max(.45, Math.min(2.2, Math.sqrt(ar(pair[0]) * ar(pair[1]))));
    /* 6.6: both photos fill the SAME frame at the same size (the frame has their middle shape). When the shapes are alike (within about 40 %)
       each photo is cropped a little to fill it - so neither looks smaller than the other; only a very different pair (a tall portrait against
       a wide landscape) is shown whole, with bars, rather than cutting a face off. */
    stage.classList.toggle('cp-fill', Math.abs(Math.log(ar(pair[0]) / ar(pair[1]))) <= .35);
    let H = Math.max(280, Math.floor(bottom - t - (wide ? 28 : 190))), W = Math.floor(H * a);
    const maxW = wide ? room - 300 : room;
    if (W > maxW) { W = maxW; H = Math.max(220, Math.floor(W / a)); }
    stage.style.width = W + 'px'; stage.style.height = H + 'px';
    body.classList.toggle('wide', wide);
  }
  const onRes = () => fit(); addEventListener('resize', onRes);
  fit(); load(); setTimeout(fit, 300); setTimeout(peek, 300);
  onLeave(() => removeEventListener('resize', onRes));
}
