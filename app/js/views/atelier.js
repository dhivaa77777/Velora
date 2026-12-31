/* Velora - views/atelier.js (7.2.0, owner): ATELIER - an artist draws one of your photos in front of you: pencil first, then colour.
   Its own place in the side bar, below Gallery. On the laptop only with a graphics card of its own (about 4 GB or more); on a
   paired phone (7.6.0) it paints with the phone's own chip. The laptop says so in its first answer; without it there is no entry and
   no page. The engine behind it: core/AtelierEngine.cs and
   js/atelier/ (plan.js looks and plans, draw.js draws, styles.js holds the paint styles).
     #/atelier                        every person: one photo and the name (no slideshow)
     #/atelier/muse/<person>          that person's photos
     #/atelier/draw/<person>/<photo>  the drawing
     #/atelier/queue                  the queued videos, made one after another (atelier/queue.js says in which stages)
   The photos are the gallery's (the same open folder, the same Settings > Gallery folders ticks); when the folder locks, everything goes. */
import { h, icon, mark, clear } from '../core/dom.js';
import { folders, state, subscribe, isPhone } from '../core/store.js';
import { onLeave, redraw } from '../core/router.js';
import { toast, confirm } from '../core/ui.js';
import { S, load, on, lockDown, reset, ref, photosOf, museOrder, isSheet, display } from '../gallery/lib.js';
import { img, reveal, count } from '../gallery/fx.js';
import { columns } from '../gallery/columns.js';
import { forget as forgetPeople } from '../gallery/people.js';
import { STYLES, styleOf } from '../atelier/styles.js';
import { plan as planQuick, quickPaint } from '../atelier/plan.js';
import { open as openFolder } from './vault.js';
import { read as readAgents } from '../core/agents.js';
import * as Queue from '../atelier/queue.js';
import { whereToSave, store } from '../atelier/where.js';
import * as Choices from '../atelier/choices.js';
import { level, stepDown } from '../atelier/device.js';
import { keepAwake } from '../gallery/awake.js';

export const live = false;
export const keepsScroll = false;

/** May this window show Atelier at all? (The laptop's answer.) */
export const allowed = () => !!(state.hello && state.hello.atelier);
const tap = () => (isPhone() ? 'Tap' : 'Click');

const LENGTHS = Choices.LENGTHS;
let length = 75, style = 'natural', lightAngle = 315;        // what Settings → Atelier holds (atelier/choices.js)
let colourOn = false, adaptOn = false;                       // the Colour and Adapting agents' switches
let queueOn = false;                                         // the Atelier queue agent's switch (asked when Atelier is entered)

export function render([sub]) {
  if (!allowed()) { location.replace('#/gallery'); return h('div.page'); }
  const [what = '', who = '', key = ''] = String(sub || '').replace(/^\//, '').split('/');
  const openId = state.status && state.status.gallery;
  onLeave(subscribe(() => {
    const now = (state.status && state.status.gallery) || null;
    if (now === (openId || null)) return;
    if (openId && !now && S.lib && !S.locked) lockDown('folder-closed');
    else redraw();
  }));
  if (!openId) return chooser();
  import('../atelier/draw.js').catch(() => {});             // stage two: you are in Atelier, so the engine is fetched and stands by
  style = Choices.paint(); length = Choices.length(); lightAngle = Choices.lightAngle();
  // a phone follows the laptop's agent switches (they come with the first answer); the laptop's window reads them
  const agentsOn = isPhone() ? Promise.resolve(state.hello.atAgents || []) : readAgents().then(d => d.agents.filter(a => a.on).map(a => a.id));
  const asked = agentsOn.then(on => { queueOn = on.includes('atelier'); colourOn = on.includes('colour'); adaptOn = on.includes('adapt'); if (!queueOn) Queue.empty(); }).catch(() => { queueOn = colourOn = adaptOn = false; });

  const root = h('div.page.atelier');
  let easel = null;
  const stop = () => { if (easel) { easel.close(); easel = null; } };
  const fill = async () => {
    try {
      if (S.lib && S.forId !== openId) { reset(); forgetPeople(); }
      if (!S.lib || S.locked) {
        clear(root).append(h('div.g-loading', mark('open'), h('p.muted', 'Opening the atelier…'), h('p.small.muted.g-count')));
        await load(n => { const c = root.querySelector('.g-count'); if (c) c.textContent = n.toLocaleString() + ' photos read'; });
        S.forId = openId;
      }
      await asked;
      if (!root.isConnected) return;
      clear(root);
      const m = who ? S.byName.get(who) : null;
      if (what === 'queue' && (queueOn || Queue.ready.length)) { easel = queuePage(root); return; }
      if (what === 'draw' && m) {
        const p = S.byKey.get(key);
        if (p) { easel = drawing(root, m, p); return; }
      }
      if (what === 'muse' && m) return photosPage(root, m);
      peoplePage(root);
    } catch (e) {
      if (e.status === 401) { lockDown('page-401'); return; }
      clear(root).append(h('div.card.empty', h('h2', 'Atelier could not open'), h('p', e.message)));
    }
  };
  Promise.resolve().then(fill);
  const off = on(w => { if (w === 'locked') { stop(); toast('The folder locked - Atelier closed.'); redraw(); } });
  onLeave(() => { off(); stop(); });
  return root;
}

const head = (title, sub, back) => h('header.page-head', h('div',
  back ? h('a.btn.ghost.sm.at-back', { href: back[0] }, icon('back'), back[1]) : h('div.kicker', 'Atelier'),
  h('h1', title), sub ? h('p.sub', sub) : null));

/** Nothing open yet: the folders, as in the gallery. */
function chooser() {
  const list = folders().filter(f => f.state !== 'missing' && f.inGallery !== false);
  return h('div.page.atelier',
    head('Atelier', 'An artist draws your photo in front of you, pencil first and then colour. Open a folder to choose one.'),
    list.length ? h('div.folders', list.map(f => h('div.card.fcard',
      h('div.top', h('div.glyph', mark(f.state === 'open' ? 'open' : 'locked')), h('h3', f.name)),
      h('div.acts', h('button.btn.sm.primary', { type: 'button', onclick: () => openFolder(f, '#/atelier') }, icon('atelier'), f.state === 'open' ? 'Show' : 'Open')))))
      : h('div.card.empty', h('h2', 'Nothing to show yet'), h('p', 'Protect a folder first, or choose it in Settings → Gallery folders.')));
}

/** Every person: one photo and the name, like the Muses - no slideshow above them. */
function peoplePage(root) {
  const people = museOrder().filter(m => !isSheet(m) && photosOf(m).length);
  const grid = h('div.mgrid', people.map((m, i) => {
    const ps = photosOf(m);
    return h('a.muse.rv', { href: '#/atelier/muse/' + ref(m.name), style: { '--i': i % 12, '--glow': ps[0].c || 'var(--lilac)' } },
      img('m', ps[0], '', i < 8), h('div.lab', h('b', display(m.name)), h('small', count(ps.length) + (ps.length === 1 ? ' photo' : ' photos'))));
  }));
  root.append(head('Atelier', 'Choose a person, then a photo to be drawn.'), ...[queueBar()].filter(Boolean), people.length ? grid : h('div.card.empty', h('h2', 'No photos here yet')));
  reveal(grid);
}

/** What is waiting, and the two things to do about it. Nothing when the queue is empty. */
function queueBar(changed) {
  const n = Queue.waiting.length, held = Queue.unsaved();
  if ((!queueOn && !held) || (!n && !held && !changed)) return null;
  const choice = (label, options, now, pick) => h('div.seg', { role: 'group', 'aria-label': label }, options.map(([v, t]) =>
    h('button', { type: 'button', 'data-v': v, 'aria-pressed': String(v === now), onclick: e => { pick(v); for (const b of e.currentTarget.parentNode.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); } }, t)));
  return h('div.card.at-queuebar', h('b', n ? n + (n === 1 ? ' video' : ' videos') + ' waiting' : held ? held + (held === 1 ? ' video' : ' videos') + ' made, not saved' : tap() + ' the photos you want as videos'),
    h('span.spacer'),
    held && !n ? h('a.btn.sm.primary', { href: '#/atelier/queue', 'data-at': 'choose' }, 'Choose what to save') : null,
    n ? h('a.btn.sm.primary', { href: '#/atelier/queue', 'data-at': 'make' }, icon('play'), 'Make the videos') : null,
    n ? h('button.btn.sm', { type: 'button', 'data-at': 'clear', onclick: () => { Queue.empty(); if (changed) changed(); else redraw(); } }, 'Clear') : null,
    h('div.at-queuechoice',                                        // one style and one length for everything that is waiting
      choice('Paint style', STYLES.map(x => [x.id, x.name]), style, v => { style = v; for (const q of Queue.waiting) q.style = v; })));   // videos have one pace; the style brings its music
}

function photosPage(root, m) {
  const ps = photosOf(m);
  const wall = columns(h('section.masonry')), sentinel = h('div.sentinel');
  let shown = 0, io = null, picking = false;
  const bar = h('div');
  const paint = a => { const on = Queue.has(a.dataset.key); a.classList.toggle('picked', on); if (picking) a.setAttribute('aria-pressed', String(on)); else a.removeAttribute('aria-pressed'); };
  const sync = () => { clear(bar); const b = picking || Queue.waiting.length ? queueBar(sync) : null; if (b) bar.append(b); for (const a of wall.children) paint(a); };
  const more = () => {
    for (const p of ps.slice(shown, shown + 40)) {
      const a = h('a.gm.rv.at-pick', { href: '#/atelier/draw/' + ref(m.name) + '/' + p.key, style: { aspectRatio: p.w + ' / ' + p.h, background: p.c || '' }, 'aria-label': 'Draw this photo', 'data-key': p.key,
        onclick: e => {
          if (!picking) return;
          e.preventDefault();
          if (Queue.has(p.key)) Queue.drop(p.key); else Queue.add({ who: m.name, key: p.key, style });
          sync();
        } }, img('g', p));
      wall.append(a); paint(a);
    }
    shown += 40; reveal(wall);
    if (io) { io.unobserve(sentinel); if (shown < ps.length) io.observe(sentinel); }
  };
  const pickB = h('button.btn.sm', { type: 'button', 'data-at': 'several', 'aria-pressed': 'false', onclick: () => {
    picking = !picking; pickB.setAttribute('aria-pressed', String(picking)); pickB.textContent = picking ? 'Done choosing' : 'Make several videos'; sync();
  } }, 'Make several videos');
  root.append(head(display(m.name), tap() + ' a photo and the drawing starts.', ['#/atelier', 'All people']), queueOn ? h('div.at-several', pickB) : '', bar, wall, sentinel);
  more(); sync();
  if (shown < ps.length) { io = new IntersectionObserver(es => { if (es.some(e => e.isIntersecting)) more(); }, { rootMargin: '600px' }); io.observe(sentinel); onLeave(() => io.disconnect()); }
}

/** The videos the queue has made, shown when all of them are finished: tick the ones you want (or all), then Save once. */
function madeList() {
  const box = h('div.at-made'), urls = new Map();
  let busy = false;
  const free = () => { for (const u of urls.values()) URL.revokeObjectURL(u); urls.clear(); };
  const left = () => Queue.ready.filter(v => !v.saved);
  const chosen = () => left().filter(v => v.pick);
  const save = async () => {
    if (busy || !chosen().length) return;
    busy = true;
    const where = await whereToSave(chosen().map(v => v.key));
    if (!where) { busy = false; show(); return; }
    show();
    let done = 0, sent = 0;
    for (const v of chosen()) {
      try {
        const got = await store(v.who, v.style, v.blob, where);
        if (got.sure) { v.saved = got.name; v.said = got.said; done++; }
        else { v.sent = got.name; v.pick = false; sent++; }          // the browser does not say whether it kept it: it can be sent again
      } catch (e) { toast(e.message, true); break; }
    }
    busy = false; show();
    if (done) toast(done === 1 ? 'Video saved.' : done + ' videos saved.');
    else if (sent) toast('Sent to this phone. Check its Downloads.');
  };
  const row = v => {
    if (!urls.has(v)) urls.set(v, URL.createObjectURL(v.blob));
    const name = display(v.who) + ' · ' + styleOf(v.style).name;
    const source = v.key && S.byKey.get(v.key);                 // the photo this was painted from, if it is still in this open folder
    return h('div.at-one',
      h('input', { type: 'checkbox', 'data-at': 'pick', checked: !!(v.pick || v.saved), disabled: !!(v.saved || busy), 'aria-label': 'Save ' + name, onchange: e => { v.pick = e.target.checked; tally(); } }),
      h('video', { src: urls.get(v), poster: v.still || null, controls: true, preload: 'metadata', playsInline: true }),   // the finished painting, not the blank first frame
      h('div.at-onewhat', h('b', name), v.saved ? h('small.muted', 'Saved as “' + v.saved + '” ' + v.said)
        : v.sent ? h('small.muted', 'Sent to this phone’s Downloads as “' + v.sent + '”. Check it is there; you can send it again.') : null,
        source ? h('a.small', { href: '#/gallery/muse/' + ref(v.who) + '/@' + v.key }, 'Open the photo it was painted from →') : null));
  };
  let all = null, saveB = null;
  const tally = () => {                                            // the two controls follow the ticks
    const n = chosen().length, m = left().length;
    if (all) { all.checked = n > 0 && n === m; all.indeterminate = n > 0 && n < m; }
    if (saveB) { saveB.disabled = !n || busy; clear(saveB).append(icon('download'), busy ? 'Saving…' : n ? 'Save ' + n + (n === 1 ? ' video' : ' videos') : 'Save'); }
  };
  async function discard() {                                       // minutes of drawing: never on one tap
    const n = Queue.unsaved();
    if (n && !await confirm({ title: n === 1 ? 'Discard this video?' : 'Discard these ' + n + ' videos?', text: 'Not saved anywhere. Making a video again takes the whole drawing once more.', ok: 'Discard', cancel: 'Keep', danger: true })) return;
    Queue.ready.length = 0; show();
  }
  function show() {
    free(); clear(box); all = saveB = null;
    if (!Queue.ready.length) return;
    if (left().length) {
      all = h('input', { type: 'checkbox', 'data-at': 'all', disabled: busy, onchange: e => { for (const v of left()) v.pick = e.target.checked; show(); } });
      saveB = h('button.btn.sm.primary', { type: 'button', 'data-at': 'keep', onclick: save });
    }
    box.append(h('div.card', h('h2.section-title', left().length ? 'Choose what to save' : 'Saved'),
      h('p.small.muted', 'Nothing is saved until you press Save, and you choose where. Videos not saved are lost when the folder they came from locks, or Velora closes.'),
      h('div.at-pickbar', all ? h('label', all, 'Select all') : null, h('span.spacer'), saveB,
        h('button.btn.sm', { type: 'button', 'data-at': 'drop', disabled: busy, onclick: discard }, left().length ? 'Discard the rest' : 'Clear the list')),
      Queue.ready.map(row)));
    tally();
  }
  return { box, show, close: free };
}

/** Stage three: the queued videos, one after another, each drawn in front of you as usual. None is saved by itself. */
function queuePage(root) {
  const stage = h('div'), before = style, held = madeList();
  let easel = null, made = 0, failed = 0, closed = false, timer = 0;
  const total = () => made + failed + Queue.waiting.length;
  root.append(head('Atelier queue', 'One video after another. When all are done, you choose which to save.', ['#/atelier', 'All people']), stage, held.box);
  const next = () => {
    if (closed) return;
    if (easel) { easel.close(); easel = null; }
    clear(stage);
    const item = Queue.waiting[0];
    if (!item) {
      if (!made && !Queue.ready.length) stage.append(h('div.card.empty', h('h2', 'Nothing is waiting'), h('p', failed ? failed + ' could not be made.' : 'Choose a person, press “Make several videos” and ' + tap().toLowerCase() + ' the photos.')));
      else if (made) stage.append(h('p.muted', made + (made === 1 ? ' video made.' : ' videos made.') + (failed ? ' ' + failed + ' could not be made.' : '')));
      held.show();                                                  // the choosing comes now, when the last one is finished
      return;
    }
    const m = S.byName.get(item.who), p = S.byKey.get(item.key);
    if (!m || !p) { Queue.drop(item.key); return next(); }
    style = item.style;
    easel = drawing(stage, m, p, { title: 'Video ' + (made + failed + 1) + ' of ' + total(), finished: video => {
      if (closed) return;
      Queue.drop(item.key); if (video) { made++; Queue.ready.push({ who: item.who, key: item.key, style: video.style, blob: video.blob, still: video.still, saved: '', said: '', sent: '', pick: false, from: (state.status && state.status.gallery) || '' }); } else failed++;
      timer = setTimeout(next, 600);
    } });
  };
  next();
  return { close() { closed = true; clearTimeout(timer); if (easel) easel.close(); easel = null; held.close(); style = before; } };
}

/** The photo's shape: the size of the sheet (long side 1600, even numbers, for the video) and a copy the engine looks at (about 1100);
 *  less on a phone that cannot carry that (atelier/device.js).
 *  The original; the large copy when the browser cannot read it. */
async function picture(p) {
  let bmp = null;
  for (const size of ['o', 'm']) {
    try { const r = await fetch('/' + size + '/' + p.key, { credentials: 'same-origin' }); if (r.ok) { bmp = await createImageBitmap(await r.blob()); break; } } catch { /* try the next */ }
  }
  if (!bmp) throw new Error('This photo could not be read.');
  const long = Math.max(bmp.width, bmp.height), even = v => Math.max(2, Math.round(v / 2) * 2), size = level();
  const k = Math.min(size.sheet / long, 2), j = Math.min(size.look / long, 1.6);
  const sheet = { width: even(bmp.width * k), height: even(bmp.height * k) };
  const c = document.createElement('canvas'); c.width = even(bmp.width * j); c.height = even(bmp.height * j);
  const x = c.getContext('2d', { willReadFrequently: true }); x.imageSmoothingQuality = 'high'; x.drawImage(bmp, 0, 0, c.width, c.height);
  // a larger grey copy for the picture reader, so the small faces of a crowd can still be found in it
  const s = Math.min(size.seek / long, 1.6), big = document.createElement('canvas'); big.width = even(bmp.width * s); big.height = even(bmp.height * s);
  const y = big.getContext('2d', { willReadFrequently: true }); y.imageSmoothingQuality = 'high'; y.drawImage(bmp, 0, 0, big.width, big.height);
  const rgba = y.getImageData(0, 0, big.width, big.height).data, grey = new Uint8Array(big.width * big.height);
  for (let i = 0; i < grey.length; i++) grey[i] = (rgba[i * 4] * 77 + rgba[i * 4 + 1] * 150 + rgba[i * 4 + 2] * 29) >> 8;
  bmp.close();
  return { sheet, data: x.getImageData(0, 0, c.width, c.height), seek: { grey, width: big.width, height: big.height, down: c.width / big.width } };
}

/** THE PICTURE READER (7.5.0, owner): where are the faces in this photo? Windows' own face finder on this PC is asked, with a grey
 *  copy that is not kept. [[x, y, width, height]], or null when it cannot look - the photo is then painted as a whole. */
async function findFaces({ grey, width, height, down }) {
  try {
    const r = await fetch('/api/atelier/faces?w=' + width + '&h=' + height, { method: 'POST', credentials: 'same-origin', headers: { 'X-Velora': '1' }, body: grey });
    const d = await r.json();
    return r.ok && Array.isArray(d.faces) ? d.faces.map(f => f.map(v => Math.round(v * down))) : null;
  } catch { return null; }
}
const reading = faces => faces === null ? 'Picture reader: faces cannot be looked for on ' + (isPhone() ? 'the laptop' : 'this PC') + ', so the photo is painted as a whole.'
  : !faces.length ? 'Picture reader: no face found. Painted as a scene, finer wherever there is detail.'
  : 'Picture reader: ' + (faces.length === 1 ? 'one face' : faces.length >= 8 ? 'a crowd, ' + faces.length + ' faces' : faces.length + ' faces') + ' found. Faces and fine detail get a fine brush.';

/** 7.6.3 ("Finish It Yourself"): "#aabbcc" (a swatch, or <input type="color">'s own value) as the [r,g,b] 0..1 triple handPaint wants. */
const hexToRgb = hex => { const n = parseInt(String(hex).replace('#', ''), 16) || 0; return [((n >> 16) & 255) / 255, ((n >> 8) & 255) / 255, (n & 255) / 255]; };

/** A card's long name, short: "ANGLE (NVIDIA, NVIDIA GeForce RTX 2050 (0x25A9) Direct3D11 …)" is "NVIDIA GeForce RTX 2050". */
const chipName = full => { const m = /ANGLE \([^,]*, (.*?)(?: \(0x[0-9A-Fa-f]+\))?(?: Direct3D| OpenGL| Vulkan|,)/.exec(full); return (m ? m[1] : full).trim(); };
const BUILT_IN = /intel.*(uhd|iris|hd graphics)|radeon(\(tm\))? graphics|basic render|swiftshader/i;

/** Which kind of video this window can make: MP4 where it can (plays everywhere), else WebM. */
const videoType = (sound = true) => (sound
  ? ['video/mp4;codecs=avc1.640032,mp4a.40.2', 'video/mp4;codecs=avc1.42E01F,mp4a.40.2', 'video/mp4', 'video/webm;codecs=vp9,opus', 'video/webm']
  : ['video/mp4;codecs=avc1.640032', 'video/mp4;codecs=avc1.42E01E', 'video/mp4', 'video/webm;codecs=vp9', 'video/webm'])
  .find(t => window.MediaRecorder && MediaRecorder.isTypeSupported(t)) || '';
/* A saved video has one pace, whatever speed you watch at. (A test may ask for a shorter one.) */
const videoSeconds = () => Number(window.atelierVideoSeconds) || LENGTHS[1][1];
const quiet = Choices.quiet;

function drawing(root, m, p, queued) {
  const list = photosOf(m), at = list.findIndex(x => x.key === p.key);
  const link = i => '#/atelier/draw/' + ref(m.name) + '/' + list[(i + list.length) % list.length].key;
  const sheet = h('div.at-sheet');
  const stageName = h('b', 'Preparing the canvas…'), bar = h('i'), note = h('p.small.muted.at-note'), chip = h('p.small.muted.at-chip'), reader = h('p.small.muted.at-reader'), colours = h('p.small.muted.at-colours');
  const playB = h('button.btn.sm.primary', { type: 'button', disabled: true, 'data-at': 'play' }, icon('pause'), 'Pause');
  const againB = h('button.btn.sm', { type: 'button', disabled: true, 'data-at': 'again' }, icon('undo'), 'Start again');
  const skipB = h('button.btn.sm', { type: 'button', disabled: true, 'data-at': 'skip' }, icon('next'), 'Finish now');
  const saveB = h('button.btn.sm', { type: 'button', disabled: true, 'data-at': 'save' }, icon('download'), 'Save video');
  const pictureB = h('button.btn.sm', { type: 'button', disabled: true, 'data-at': 'picture', onclick: () => savePicture() }, icon('download'), 'Save a picture…');
  /* 7.6.3 ("Finish It Yourself"): once the hand has finished, the owner may paint or erase over the picture themselves, with
     the mouse or a finger - the very same brush the style itself paints with (draw.js's handPaint). Never on a queued video
     (nothing there to touch up by hand) and never while still drawing (there would be nothing finished yet to touch up). */
  const finishB = h('button.btn.sm', { type: 'button', disabled: true, 'aria-pressed': 'false', 'data-at': 'finish', onclick: () => setFinish(!finishOn) }, icon('atelier'), 'Finish it yourself');
  let finishOn = false, handMade = false, finishErase = false, finishColor = [.12, .12, .14], finishSize = 16, lastPt = null;
  const toolSeg = h('div.seg', { role: 'group', 'aria-label': 'Paint or erase' },
    h('button', { type: 'button', 'aria-pressed': 'true', onclick: e => { finishErase = false; for (const b of toolSeg.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); } }, 'Paint'),
    h('button', { type: 'button', 'aria-pressed': 'false', onclick: e => { finishErase = true; for (const b of toolSeg.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); } }, 'Erase'));
  const sizeInput = h('input', { type: 'range', min: '4', max: '60', step: '1', value: String(finishSize), 'aria-label': 'Brush size', oninput: e => { finishSize = +e.target.value; } });
  const swatchRow = h('div.at-finish-swatches', { role: 'group', 'aria-label': 'A colour to paint with' });
  const customColour = h('input', { type: 'color', value: '#1f1f24', 'aria-label': 'Choose any colour to paint with', oninput: e => {
    finishColor = hexToRgb(e.target.value); for (const b of swatchRow.children) b.setAttribute('aria-pressed', 'false');
  } });
  const startOverB = h('button.btn.sm.ghost', { type: 'button', onclick: () => { hand.handReset(); handMade = false; lockForFinish(); } }, icon('undo'), 'Start over');
  const doneB = h('button.btn.sm.primary', { type: 'button', onclick: () => setFinish(false) }, icon('check'), 'Done');
  const finishPanel = h('div.at-finish', { hidden: true },
    h('p.small.muted', (isPhone() ? 'Drag your finger' : 'Drag the mouse') + ' over the picture to paint or erase, in the colour and size below.'),
    h('div.at-finish-row', toolSeg, h('label.small.muted', { style: { display: 'flex', alignItems: 'center', gap: '6px' } }, 'Size', sizeInput)),
    h('div.at-finish-row', swatchRow, customColour),
    h('div.at-finish-row', startOverB, h('span.spacer'), doneB));
  /* 7.6.3: the picture's shape and quality - remembered like the paint style and the pace (atelier/choices.js). */
  const segOf = (label, opts, get, set) => {
    const seg = h('div.seg.at-picopt', { role: 'group', 'aria-label': label }, opts.map(([v, text]) => h('button', { type: 'button', 'data-v': v, 'aria-pressed': String(v === get()), onclick: () => {
      set(v); for (const b of seg.children) b.setAttribute('aria-pressed', String(b.dataset.v === v));
    } }, text)));
    return seg;
  };
  const aspectSeg = segOf('Picture shape', [['normal', 'Normal'], ['vertical', '9:16']], Choices.picAspect, Choices.setPicAspect);
  const qualitySeg = segOf('Picture quality', [['normal', 'Normal'], ['4k', '4K']], Choices.picQuality, Choices.setPicQuality);
  /* 7.6.3: the Time-Lapse Scrubber - drag anywhere in the drawing's progress. It pauses while you drag (seek() is exact but not
     animated) and goes back to playing, if it was, the moment you let go. onFrame (in make()) keeps it in step during normal play. */
  let scrubbing = false, scrubWasPlaying = false;
  const scrub = h('input.at-scrub', { type: 'range', min: '0', max: '1000', step: '1', value: '0', disabled: true, 'aria-label': 'Scrub through the drawing',
    oninput: () => {
      if (!hand) return;
      if (!scrubbing) { scrubbing = true; scrubWasPlaying = hand.running; if (hand.running) { hand.pause(); label(); } }
      hand.seek(+scrub.value / 1000);
      bar.style.width = (hand.fraction * 100).toFixed(1) + '%';
    },
    onchange: () => {
      scrubbing = false;
      if (hand && scrubWasPlaying && !hand.finished) { hand.play(); label(); }
    } });
  const speeds = h('div.seg', { role: 'group', 'aria-label': 'How long the drawing takes' }, LENGTHS.map(([name, s]) => h('button', { type: 'button', 'data-s': s, 'aria-pressed': String(s === length), onclick: () => {
    length = s; Choices.setLength(s); for (const b of speeds.children) b.setAttribute('aria-pressed', String(+b.dataset.s === s));
    if (taped && !taped.whole) taped.mixed = true;                  // this tape changed pace half way: Save draws it again
    if (!hand) return;
    hand.speed(s);
    score(s).then(ok => { if (ok && hand.running) tune.play(hand.fraction * s); });
  } }, name)));
  const soundB = h('button.btn.sm', { type: 'button', 'data-at': 'sound', title: 'The music while you watch. A saved video always has it.', onclick: () => {
    const off = !quiet(); Choices.setQuiet(off);
    if (tune) tune.quiet(off); soundLabel(off);
  } });
  const soundLabel = off => { soundB.textContent = off ? '♪ Music off' : '♪ Music on'; soundB.setAttribute('aria-pressed', String(!off)); };
  soundLabel(quiet());
  const about = x => x.note + ' Music: ' + x.music + '.';
  const styleNote = h('span.small.muted', about(styleOf(style)));
  // 7.6.3: oil and impressionist paint "thick", so the card shades it as if lit from one side; this picks the side
  const hasRelief = id => !!(styleOf(id).look && styleOf(id).look.relief > 0);
  const lightBox = h('div.at-light', { hidden: !hasRelief(style) },
    h('label.small.muted', { for: 'at-light-r' }, 'Light direction'),
    h('input#at-light-r', { type: 'range', min: '0', max: '359', step: '1', value: String(lightAngle), 'aria-label': 'Where the light falls from on thick paint', oninput: e => {
      lightAngle = +e.target.value; Choices.setLightAngle(lightAngle);
      if (hand) hand.lightAngle(lightAngle);
    } }));
  const styles = h('div.seg.at-styles', { role: 'group', 'aria-label': 'Paint style' }, STYLES.map(x => h('button', { type: 'button', 'data-style': x.id, 'aria-pressed': String(x.id === style), onclick: () => {
    if (style === x.id) return;
    style = x.id; Choices.setPaint(x.id); styleNote.textContent = about(x);
    for (const b of styles.children) b.setAttribute('aria-pressed', String(b.dataset.style === x.id));
    for (const b of previews.children) b.setAttribute('aria-pressed', String(b.dataset.style === x.id));
    lightBox.hidden = !hasRelief(x.id);
    make(true);
  } }, x.name)));
  /* 7.6.3: Paper stock - any style's sheet, not just how it starts out. "Natural" leaves it to the style itself (Charcoal &
     white chalk's own toned paper, every other style's usual cream); any other choice overrides every style the same way. */
  const paperSeg = segOf('Paper', Choices.PAPERS, Choices.paper, v => { Choices.setPaper(v); make(true); });
  /* 7.6.3 (Style Comparison Preview Strip): a small, quick look at this same photo in every style, before spending the real time on
     one. Never on the queue page (the style there is already chosen) and never a reason the real drawing could fail - see buildPreviews. */
  const previews = h('div.at-previews', { role: 'group', 'aria-label': 'Compare this photo in every style', hidden: !!queued });
  if (queued)                                                     // in the queue only Pause: the rest is already chosen
    root.append(h('h2.section-title', queued.title + ' · ' + display(m.name) + ' · ' + styleOf(style).name), sheet,
      h('div.at-progress', stageName, h('div.at-track', bar)), h('div.at-tools', playB, soundB), note, reader, colours, chip);
  else root.append(head(display(m.name), null, ['#/atelier/muse/' + ref(m.name), 'Photos']),
    h('div.at-style', styles, styleNote, lightBox, paperSeg), previews, sheet,
    h('div.at-progress', stageName, h('div.at-track', bar), scrub),
    h('div.at-tools', playB, againB, skipB, speeds, soundB, saveB, finishB, h('span.spacer'),
      list.length > 1 ? h('a.btn.ghost.sm', { href: link(at - 1) }, icon('back'), 'Previous') : null,
      list.length > 1 ? h('a.btn.ghost.sm', { href: link(at + 1) }, 'Next', icon('next')) : null),
    finishPanel,
    h('div.at-picrow', aspectSeg, qualitySeg, pictureB),
    note, reader, colours, chip);

  let canvas = null, hand = null, closed = false, taped = null, saving = false, dest = null, shot = null, worker = null, studio = null, painted = null, job = 0, latestPlan = null;
  let music = null, tune = null, scoreKey = '', piece = null, turn = 0;
  let lit = null;                                                   // a phone's screen stays on while the hand is at work
  const screen = on => { if (!isPhone()) return; if (on && !lit) lit = keepAwake(); else if (!on && lit) { lit(); lit = null; } };
  const pace = () => saving ? videoSeconds() : length;
  const speedsOff = off => { for (const b of speeds.children) b.disabled = off; };
  /* The music of this picture in this style, written for a drawing of this many seconds (the last two ring on the finished picture). */
  const score = seconds => {
    const key = style + ':' + seconds;
    if (key !== scoreKey) {
      scoreKey = key;
      piece = music.compose(style, parseInt(p.key.slice(0, 8), 16), seconds + 2.4, { sketch: style === 'pencil' ? .5 : .46 })
        .catch(() => null)                                          // no music is not a reason for no drawing
        .then(made => { if (closed || key !== scoreKey) return false; tune.load(made); return true; });
    }
    return piece;
  };
  /* 7.6.3 ("Finish It Yourself"): a pointer drag over the canvas, while finishOn, paints or erases there - converted from the
     page's own pixels (getBoundingClientRect) to the canvas' own backing pixels (canvas.width/height), since .at-canvas is
     shown smaller or larger than that on most windows (see app/css/atelier.css). Locking playB/scrub/saveB (lockForFinish)
     the moment a real stroke is made keeps "Watch again", the scrubber, and a fresh video save from silently throwing a
     touch-up away - every one of them redraws the plan from nothing, which never includes a stroke made by hand. */
  const toCanvasPt = e => { const r = canvas.getBoundingClientRect(); return [(e.clientX - r.left) * canvas.width / r.width, (e.clientY - r.top) * canvas.height / r.height]; };
  const stroke = (e, dot) => {
    if (!finishOn || !hand) return;
    const pt = toCanvasPt(e), from = dot ? pt : (lastPt || pt);
    hand.handPaint(from[0], from[1], pt[0], pt[1], { erase: finishErase, color: finishColor, width: finishSize });
    lastPt = pt;
    if (!handMade) { handMade = true; lockForFinish(); }
  };
  const wireFinish = c => {
    c.addEventListener('pointerdown', e => { if (!finishOn) return; e.preventDefault(); c.setPointerCapture(e.pointerId); lastPt = null; stroke(e, true); });
    c.addEventListener('pointermove', e => { if (!finishOn || e.buttons === 0) return; stroke(e, false); });
    const stop = () => { lastPt = null; };
    c.addEventListener('pointerup', stop); c.addEventListener('pointercancel', stop); c.addEventListener('pointerleave', stop);
  };
  const lockForFinish = () => {
    playB.disabled = handMade; scrub.disabled = handMade; saveB.disabled = handMade || !videoType();
    saveB.title = handMade ? 'Your own touch-ups would be lost if the video were drawn again - “Start over”, or save a picture instead.' : '';
    for (const b of qualitySeg.children) b.disabled = handMade;      // a picture with touch-ups is saved at the size you painted it, not replanned at a chosen quality
  };
  const buildSwatches = () => {
    clear(swatchRow);
    for (const hexC of (latestPlan && latestPlan.swatches) || []) swatchRow.append(h('button.at-finish-swatch', { type: 'button', style: { background: hexC }, 'aria-label': 'Paint with ' + hexC, 'aria-pressed': 'false', onclick: e => {
      finishColor = hexToRgb(hexC); for (const b of swatchRow.children) b.setAttribute('aria-pressed', String(b === e.currentTarget));
    } }));
  };
  function setFinish(on) {
    finishOn = on; finishPanel.hidden = !on; sheet.classList.toggle('at-painting', on);
    finishB.setAttribute('aria-pressed', String(on));
    if (on) buildSwatches();
  }
  const fresh = () => {                                             // a new sheet: a canvas the card has let go of cannot be used again
    canvas = h('canvas.at-canvas', { width: shot ? shot.sheet.width : 3, height: shot ? shot.sheet.height : 2, 'aria-label': 'A drawing of ' + display(m.name), role: 'img' });
    wireFinish(canvas);
    clear(sheet).append(canvas);
  };

  /* 7.6.3 (Style Comparison Preview Strip): one quick look per style, side by side, before the real drawing picks one. The photo is
     shrunk right down first (about 150px) so plan() - the same engine, just fed a tiny copy - finishes in well under a second a
     style; quickPaint (plan.js) then lays the strokes flat, no paper texture, onto a small canvas. Never blocks the real drawing,
     and a style that fails to plan just shows no preview rather than stopping the strip. */
  let previewJob = 0;
  async function buildPreviews() {
    const mine = ++previewJob;
    clear(previews).append(h('span.small.muted', 'Comparing styles…'));
    const long = Math.max(shot.data.width, shot.data.height), k = Math.min(1, 150 / long);
    const w = Math.max(2, Math.round(shot.data.width * k)), hgt = Math.max(2, Math.round(shot.data.height * k));
    const full = document.createElement('canvas'); full.width = shot.data.width; full.height = shot.data.height;
    full.getContext('2d').putImageData(shot.data, 0, 0);
    const small = document.createElement('canvas'); small.width = w; small.height = hgt;
    const sx = small.getContext('2d', { willReadFrequently: true }); sx.imageSmoothingQuality = 'high'; sx.drawImage(full, 0, 0, w, hgt);
    const img = sx.getImageData(0, 0, w, hgt);
    const cells = STYLES.map(x => {
      const cv = h('canvas.at-preview-cv', { width: String(w), height: String(hgt) });
      return h('button.at-preview', { type: 'button', 'aria-pressed': String(x.id === style), 'data-style': x.id,
        'aria-label': 'Use the ' + x.name + ' style', onclick: () => { const b = styles.querySelector('[data-style="' + x.id + '"]'); if (b) b.click(); } },
        cv, h('span.small', x.name));
    });
    if (closed || mine !== previewJob) return;
    clear(previews).append(...cells);
    const frame = () => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
    for (let i = 0; i < STYLES.length; i++) {
      await frame();                                               // plan() is not split into steps like the worker's real one - give the page a frame between each
      if (closed || mine !== previewJob) return;
      try {
        const result = await planQuick(img, { style: STYLES[i], faces: null });
        if (closed || mine !== previewJob || !result) continue;
        quickPaint(cells[i].firstChild.getContext('2d'), result);
      } catch { /* a preview is a nicety - its own failure is never a reason to interrupt the strip or the real drawing */ }
    }
  }

  /* A small picture of the finished painting, for the list of made videos. Taken right after the chip has drawn it. */
  const still = () => {
    try {
      const k = Math.min(1, 480 / Math.max(canvas.width, canvas.height)), c = document.createElement('canvas');
      c.width = Math.max(2, Math.round(canvas.width * k)); c.height = Math.max(2, Math.round(canvas.height * k));
      c.getContext('2d').drawImage(canvas, 0, 0, c.width, c.height);
      return c.toDataURL('image/jpeg', .82);
    } catch { return ''; }
  };

  /* 7.6.3: Save a picture - a still of the painting, not a video, downloaded straight to this device (like the Contact Sheet
     photo tool, never through "where to save" - a still is not kept or protected the way a video is). Drawn fresh on its own
     canvas at the chosen quality (4K: a much bigger file, not more real detail - the strokes are only ever as fine as the plan
     itself) with studio().skip(), so the live canvas on screen is never disturbed. 9:16 frames the whole painting, uncropped,
     on more of the same paper colour, for Stories/Reels-shaped sharing. */
  async function savePicture() {
    if (!latestPlan || !studio) return;
    pictureB.disabled = true;
    note.textContent = 'Preparing the picture…';
    try {
      const quality = Choices.picQuality(), vertical = Choices.picAspect() === 'vertical';
      let painting, pw, ph;
      if (handMade && canvas) {
        // 7.6.3 ("Finish It Yourself"): the picture as it really is, touch-ups included - a fresh replan from latestPlan would
        // only ever hold the automatic drawing. again() redraws the live canvas one more time, synchronously, right before it
        // is read, so the picture is never an old frame the browser has since cleared behind the scenes.
        hand.again(); painting = canvas; pw = canvas.width; ph = canvas.height;
      } else {
        const longSide = quality === '4k' ? 3840 : Math.max(shot.sheet.width, shot.sheet.height);
        const k2 = longSide / Math.max(latestPlan.w, latestPlan.h);
        pw = Math.max(2, Math.round(latestPlan.w * k2)); ph = Math.max(2, Math.round(latestPlan.h * k2));
        const paperTone = Choices.paperOf(Choices.paper());
        painting = document.createElement('canvas'); painting.width = pw; painting.height = ph;
        const h2 = studio(painting, latestPlan, { seconds: 1, lightAngle, paper: paperTone });
        try { h2.skip(); } finally { h2.destroy(); }
      }
      let out = painting;
      if (vertical) {
        const [fw, fh] = quality === '4k' ? [2160, 3840] : [1080, 1920];
        const paper = paperTone || (styleOf(style).look && styleOf(style).look.paper) || [.973, .962, .938];        // the frame's padding matches the paper actually used - Paper stock's choice, else the style's own (Charcoal & white chalk: toned paper)
        out = document.createElement('canvas'); out.width = fw; out.height = fh;
        const fx = out.getContext('2d'); fx.fillStyle = 'rgb(' + paper.map(v => Math.round(v * 255)).join(',') + ')'; fx.fillRect(0, 0, fw, fh);
        const kk = Math.min(fw / pw, fh / ph), dw = Math.round(pw * kk), dh = Math.round(ph * kk);
        fx.imageSmoothingQuality = 'high'; fx.drawImage(painting, (fw - dw) / 2, (fh - dh) / 2, dw, dh);
      }
      const blob = await new Promise(r => out.toBlob(r, 'image/png'));
      if (!blob) throw new Error('The picture could not be made.');
      const safe = display(m.name).replace(/[^\w\- ]+/g, '').trim() || 'photo';
      const url = URL.createObjectURL(blob), a = h('a', { href: url, download: safe + ' - ' + styleOf(style).name + '.png', style: { display: 'none' } });
      document.body.append(a); a.click(); a.remove();
      setTimeout(() => URL.revokeObjectURL(url), 30000);
      note.textContent = 'Picture saved (' + out.width + '\u00d7' + out.height + 'px).';
      toast('Picture saved.');
    } catch (e) { note.textContent = e.message; toast(e.message, true); }
    pictureB.disabled = false;
  }

  /* The drawing and its music are taped from the first stroke. Save keeps that tape when you watched at the video's own pace;
     after a skip or another speed it draws once more, at that pace. */
  const tape = {
    start(sound) {
      tape.drop();
      const type = videoType(sound); if (!type) return;
      const seconds = pace(), bits = Math.min(10e6, Math.floor(68e6 * 8 / (seconds + 3)) - 192000);   // never more than the laptop accepts
      const stream = canvas.captureStream(30); if (sound) stream.addTrack(tune.track());
      const rec = new MediaRecorder(stream, { mimeType: type, videoBitsPerSecond: bits, audioBitsPerSecond: 192000 });
      const parts = [];
      rec.ondataavailable = e => { if (e.data.size) parts.push(e.data); };
      taped = { rec, parts, type, style, seconds, sound, mixed: false, whole: false, blob: null };
      rec.start(1000);
    },
    drop() { if (taped && taped.rec.state !== 'inactive') { taped.rec.onstop = null; taped.rec.stop(); } taped = null; },
    end() {                                                        // the finished picture stays on the tape for two seconds
      const t = taped; if (!t || t.rec.state === 'inactive') return;
      t.whole = true;
      let n = 0; const hold = setInterval(() => { if (hand && !closed) { hand.again(); if (n === 19) t.still = still(); } if (++n < 20) return; clearInterval(hold);
        if (taped !== t || t.rec.state === 'inactive') return;
        t.rec.onstop = () => { t.blob = new Blob(t.parts, { type: t.type.split(';')[0] }); if (saving) keep(); else saveB.disabled = false; };
        t.rec.stop(); }, 100);
    }
  };

  async function keep() {
    const t = taped; if (!t || !t.blob) return;
    saving = false; saveB.disabled = true;
    if (queued) { queued.finished({ style: t.style, blob: t.blob, still: t.still }); return; }          // the queue only holds it: you say what is saved
    note.textContent = 'Saving the video…';
    try {
      const got = await store(m.name, t.style, t.blob, dest);
      note.textContent = got.sure ? 'Saved as “' + got.name + '” ' + got.said + '.' : 'Sent ' + got.said.replace(' (not protected)', '') + ' as “' + got.name + '” (not protected). Check it is there.';
      toast(got.sure ? 'Video saved.' : 'Sent to this phone.');
    } catch (e) { note.textContent = e.message; toast(e.message, true); }
    saveB.disabled = false; speedsOff(false);
    if (hand && hand.finished) hand.speed(length);
  }

  const label = () => { const running = hand.running; clear(playB).append(icon(running ? 'pause' : 'play'), hand.finished ? 'Watch again' : running ? 'Pause' : 'Play'); };
  const run = async () => {
    const mine = job, the = hand, round = ++turn;
    saveB.disabled = true; speedsOff(saving);
    tape.drop(); tune.stop(); the.pause(); the.speed(pace());
    const [ok, sound] = await Promise.all([score(pace()), tune.ready()]);
    if (!ok || closed || mine !== job || round !== turn || the !== hand) return;
    tape.start(sound); the.restart(); tune.play(0); screen(true); label(); hold();
  };

  const halt = () => { hand.pause(); tune.pause(); if (taped && taped.rec.state === 'recording') taped.rec.pause(); screen(false); label(); };
  const resume = () => { hand.play(); tune.play(hand.fraction * pace()); if (taped && taped.rec.state === 'paused') taped.rec.resume(); screen(true); label(); };
  playB.onclick = () => {
    if (hand.finished) return run();
    held = '';
    if (hand.running) halt(); else resume();
  };

  /* It waits by itself while the window is out of sight (nothing would be drawn, the video would stand still) and, in the queue,
     while the laptop is on battery (a phone: below 20 % and not charging). It goes on by itself; a pause you pressed stays. */
  let held = '', battery = null;
  const hold = () => {
    if (!hand || closed || hand.finished) return;
    const low = battery && !battery.charging && (!isPhone() || battery.level <= .2);
    const why = document.hidden ? 'hidden' : queued && low ? 'battery' : '';
    if (why && hand.running) { held = why; halt(); }
    else if (!why && held) { held = ''; resume(); }
    if (held === 'battery') stageName.textContent = 'Waiting for the charger';
  };
  document.addEventListener('visibilitychange', hold);
  if (queued && navigator.getBattery) navigator.getBattery().then(b => { if (closed) return; battery = b; b.addEventListener('chargingchange', hold); b.addEventListener('levelchange', hold); hold(); }).catch(() => {});
  againB.onclick = run;
  skipB.onclick = () => { turn++; tape.drop(); tune.stop(); saving = false; speedsOff(false); note.textContent = ''; hand.skip(); screen(false); saveB.disabled = !videoType(); label(); };
  saveB.onclick = async () => {
    const chosen = await whereToSave([p.key]);
    if (!chosen || closed) return;
    dest = chosen;
    const t = taped;
    if (t && t.blob && t.whole && t.sound && !t.mixed && t.seconds === videoSeconds()) return keep();
    saving = true; note.textContent = 'Drawing it once more for the video, with its music. It is saved at the end.'; run();
  };

  /* What the Adapting agent decided for this picture, and the colours the Colour agent chose. Nothing to pick: it is told. */
  const showColours = (adapted, list) => {
    clear(colours);
    if (adapted) colours.append(h('span', 'Adapted to this picture: ' + adapted.words.join(' · ')));
    if (list) colours.append(h('span', 'Paints in this painting:'), h('span.at-dots', list.map(c => h('i', { style: { background: c }, title: c }))));
  };

  /* Planning happens on its own thread; the newest request wins. */
  const think = (mine, check) => new Promise((done, fail) => {
    if (worker) worker.terminate();
    worker = new Worker('/app/js/atelier/worker.js', { type: 'module' });
    worker.onerror = () => fail(new Error('The drawing could not be planned.'));
    worker.onmessage = e => {
      if (mine !== job) return;
      if (e.data.error) fail(new Error(e.data.error));
      else if (e.data.plan) { worker.terminate(); worker = null; done(e.data.plan); }
      else bar.style.width = (e.data.step * 100).toFixed(0) + '%';
    };
    worker.postMessage({ image: shot.data, seed: parseInt(p.key.slice(0, 8), 16), style, faces: shot.faces, colouring: colourOn, adapting: adaptOn, check });
  });

  /** Plans and draws in the chosen style. Changing the style after the pencil is done goes straight to the colour. */
  async function make(restyle = false) {
    const mine = ++job;
    const from = restyle && hand && hand.fraction > hand.pencilEnd - .001 && style !== 'pencil' ? hand : null;
    tape.drop(); if (tune) tune.stop(); screen(false); scoreKey = ''; saving = false; speedsOff(false); note.textContent = '';
    for (const b of [playB, againB, skipB, saveB, pictureB, finishB]) b.disabled = true;
    setFinish(false); handMade = false;
    scrub.disabled = true; scrub.value = '0';
    if (hand) hand.pause();
    stageName.textContent = 'Preparing the canvas…'; bar.style.width = '0%';
    try {
      if (!studio) [{ studio, painted }, music] = await Promise.all([import('../atelier/draw.js'), import('../atelier/music.js')]);
      const freshPhoto = !shot;
      if (!shot) shot = await picture(p);
      if (closed || mine !== job) return;
      if (freshPhoto && !queued) buildPreviews();                 // fire-and-forget: a slow or failed preview is never a reason to hold up the real drawing
      if (!tune) { tune = music.speaker(); tune.quiet(quiet()); }
      score(queued ? videoSeconds() : length);                        // written while the drawing is being planned
      if (shot.faces === undefined) { stageName.textContent = 'Reading the picture…'; shot.faces = await findFaces(shot.seek); }
      if (closed || mine !== job) return;
      reader.textContent = reading(shot.faces);
      if (!canvas) fresh();
      let strokes = await think(mine);
      if (closed || mine !== job) return;
      if (strokes.look) {                                             // the self-check: paint it unseen, compare with the photo, touch up
        stageName.textContent = 'Checking the colours against the photo…';
        const seen = painted(strokes);
        strokes = await think(mine, { made: strokes, seen });
        if (closed || mine !== job) return;
      }
      showColours(strokes.adapted, strokes.swatches);
      latestPlan = strokes;                                          // kept for Save a picture (savePicture): the plan survives even after the hand finishes
      if (hand) { hand.destroy(); hand = null; fresh(); }
      hand = studio(canvas, strokes, {
        seconds: length,
        lightAngle,
        paper: Choices.paperOf(Choices.paper()),
        onFrame: (f, name) => {
          bar.style.width = (f * 100).toFixed(1) + '%'; stageName.textContent = f >= 1 ? 'Finished' : name;
          if (!scrubbing) scrub.value = String(Math.round(f * 1000));     // 7.6.3: the scrubber tracks normal play too, just not while it is itself being dragged
          if (hand && hand.running && tune.playing && Math.abs(tune.at() - f * pace()) > 1.5) tune.play(f * pace());   // a slow moment: the music waits for the hand
        },
        onDone: () => { screen(false); label(); tape.end(); finishB.disabled = false; },
        onLost: () => {
          screen(false);
          if (!stepDown()) { stageName.textContent = 'The graphics ' + (isPhone() ? 'chip' : 'card') + ' stopped the drawing. Open the photo again.'; return; }
          hand = null; canvas = null; shot = null; make();             // a phone that could not carry it: once more, lighter
        }
      });
      for (const b of [playB, againB, skipB, pictureB]) b.disabled = false;
      scrub.disabled = false;
      const name = chipName(hand.chip);
      chip.textContent = !name ? '' : isPhone() ? 'Painting on this phone\u2019s own chip (' + name + ').' : BUILT_IN.test(name) ? 'Drawing on the built-in chip (' + name + '). To use your graphics card: Settings → This window → Graphics.' : 'Drawing on your ' + name + '.';
      canvas.atelier = hand;                                        // (tests look at single moments through this)
      if (queued) {
        if (!videoType()) { note.textContent = 'This window cannot record a video, so the queue stays where it is.'; return; }
        saving = true;
      }
      if (from) {                                                   // another style after the pencil: straight to its colour and its music
        const the = hand; the.seek(the.pencilEnd); saveB.disabled = !videoType();
        if (await score(length) && !closed && mine === job) { the.play(); tune.play(the.pencilEnd * length); screen(true); label(); }
      } else await run();
    } catch (e) { if (!closed && mine === job) { stageName.textContent = 'It could not be drawn.'; note.textContent = e.message; if (queued) queued.finished(false); } }
  }
  make();

  return { close() { closed = true; job++; screen(false); document.removeEventListener('visibilitychange', hold); if (battery) { battery.removeEventListener('chargingchange', hold); battery.removeEventListener('levelchange', hold); }
    tape.drop(); if (tune) tune.close(); if (worker) worker.terminate(); if (hand) hand.destroy(); hand = null; } };
}
