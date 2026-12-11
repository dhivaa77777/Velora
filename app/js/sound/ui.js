/* Velora - js/sound/ui.js: the music dock (a small round button that becomes a player bar while music is on) and its panel:
   what is playing, volume, skip, "follow the page" or a genre of your own, and the classical pieces. One dock for the whole app. */
import { h, icon } from '../core/dom.js';
import * as P from './player.js';
import { GENRES, GENRE_IDS } from './genres.js';
import { PIECES } from './songs.js';
import { isPhone } from '../core/store.js';
import { toolOn } from '../gallery/modes.js';   // 4.5.5: "Music button steps aside" is a switch in Settings

const HUE = { lofi: 28, synthwave: 300, ambient: 200, house: 262, pop: 330, folk: 90, jazz: 40, cinematic: 220, classic: 50, bossa: 160, trap: 280, dnb: 180, dub: 130, dream: 310, chip: 120, latin: 10, mine: 330 };
export const hueOf = g => HUE[g] == null ? 260 : HUE[g];
const mmss = s => { s = Math.max(0, Math.floor(s)); return Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0'); };

let dock = null;
export function mountDock(parent) {
  if (dock) return dock;
  const st = P.st;
  const cover = h('span.md-cover', h('i'), h('i'), h('i'), h('i'));
  const title = h('b.md-title', 'Music'), sub = h('span.md-sub', 'Press play');
  const playBtn = h('button.md-play', { type: 'button', 'aria-label': 'Play music', onclick: e => { e.stopPropagation(); P.toggle(); } });
  const nextBtn = h('button.md-mini', { type: 'button', 'aria-label': 'Next song', title: 'Next song', onclick: e => { e.stopPropagation(); P.skip(); } }, icon('next'));
  const bar = h('div.md-prog', h('i'));
  const open = h('button.md-open', { type: 'button', 'aria-label': 'Music', 'aria-expanded': 'false', onclick: () => toggle() }, cover, h('span.md-text', title, sub));
  const root = h('div.music-dock', { 'data-state': 'off' }, bar, open, playBtn, nextBtn);
  let panel = null;
  const close = () => { if (panel) { panel.remove(); panel = null; open.setAttribute('aria-expanded', 'false'); removeEventListener('keydown', esc, true); removeEventListener('pointerdown', away, true); } };
  const esc = e => { if (e.key === 'Escape') { close(); open.focus(); e.stopPropagation(); } };
  const away = e => { if (panel && !panel.contains(e.target) && !root.contains(e.target)) close(); };
  function toggle() {
    if (panel) { close(); return; }
    panel = buildPanel(close); root.append(panel); open.setAttribute('aria-expanded', 'true');
    addEventListener('keydown', esc, true); addEventListener('pointerdown', away, true);
    const f = panel.querySelector('button, input'); if (f) f.focus({ preventScroll: true });
  }
  function sync() {
    const t = st.track, on = st.playing, gen = t ? t.genre : null;
    root.dataset.state = st.loading ? 'loading' : on ? 'on' : t ? 'paused' : 'off';
    root.style.setProperty('--md-h', gen ? hueOf(gen) : 262);
    playBtn.replaceChildren(icon(on ? 'pause' : 'playFill')); playBtn.setAttribute('aria-label', on ? 'Pause music' : 'Play music');
    title.textContent = t ? t.title : 'Music';
    sub.textContent = st.loading ? (t && t.mine ? 'Loading the song…' : 'Writing a song…') : t ? (t.mine ? (t.by || 'My songs') : GENRES[t.genre].name + ' · ' + t.key) : P.sourceNow() === 'mine' ? 'Press play · My songs' : 'Press play';
    nextBtn.hidden = !t;
    bar.firstChild.style.width = st.length ? Math.min(100, st.elapsed / st.length * 100) + '%' : '0';
    if (panel) refreshPanel(panel);
  }
  P.subscribe(sync); sync();
  setInterval(() => { if (P.st.playing) { bar.firstChild.style.width = Math.min(100, P.st.elapsed / (P.st.length || 1) * 100) + '%'; const pp = root.querySelector('.mp-time'); if (pp) pp.textContent = mmss(P.st.elapsed) + ' / ' + mmss(P.st.length); } }, 500);
  // the little bars on the cover dance with the sound
  const vis = new Float32Array(4), kids = [...cover.children];
  (function loop() { if (P.st.playing && !document.hidden) { P.bars(vis); kids.forEach((k, i) => k.style.transform = 'scaleY(' + (.18 + Math.min(1, vis[i] * 1.5) * .82).toFixed(2) + ')'); } requestAnimationFrame(loop); })();
  parent.append(root); dock = root;
  // 4.5.5 (phone width): scrolling down slides the dock out of the way, scrolling up (or touching its edge) brings it back; never while the panel is open
  let lastY = scrollY;
  addEventListener('scroll', e => {
    if (e.target !== document) return;
    const y = scrollY, d = y - lastY;
    if (panel || innerWidth > 760 || !toolOn('tuck')) { root.classList.remove('tuck'); lastY = y; return; }
    if (d > 10 && y > 120) { root.classList.add('tuck'); lastY = y; } else if (d < -10 || y < 60) { root.classList.remove('tuck'); lastY = y; }
  }, { passive: true, capture: true });
  root.addEventListener('click', e => { if (root.classList.contains('tuck')) { root.classList.remove('tuck'); e.stopPropagation(); e.preventDefault(); } }, true);
  addEventListener('keydown', e => {                                   // M anywhere (not while typing, not in the photo viewer which has its own keys)
    if ((e.key === 'm' || e.key === 'M') && !e.ctrlKey && !e.altKey && !e.metaKey && !/INPUT|SELECT|TEXTAREA/.test(e.target.tagName) && !document.querySelector('.viewer')) { P.toggle(); e.preventDefault(); }
  });
  return root;
}

function buildPanel(close) {
  const p = h('div.music-panel', { role: 'dialog', 'aria-label': 'Music' });
  p.append(
    h('div.mp-head', h('b', 'Music'), h('button.md-mini', { type: 'button', 'aria-label': 'Close', onclick: close }, icon('close'))),
    h('div.mp-now'),
    h('div.mp-ctl'),
    h('div.mp-src', { role: 'group', 'aria-label': 'What Play plays' }),
    h('label.mp-vol', h('span', icon('music')), h('input', { type: 'range', min: '0', max: '100', value: String(Math.round(P.st.vol * 100)), 'aria-label': 'Volume', oninput: e => P.setVolume(+e.target.value / 100) })),
    h('h3.mp-h.mp-mine-h'),
    h('div.mp-songs'),
    h('h3.mp-h', 'Kind of music'),
    h('div.mp-follow'),
    h('div.mp-genres'),
    h('h3.mp-h', 'Classical pieces'),
    h('div.mp-pieces', PIECES.map((pc, i) => h('button.mp-chip', { type: 'button', onclick: () => P.playPiece(i) }, pc.title, h('small', pc.by)))),
    h('p.mp-note', 'Every song is written and played on this device the moment you press play - nothing is downloaded, nothing leaves this PC or phone.'));
  refreshPanel(p);
  P.loadMine(!P.mine.list.length);                                           // the songs on the PC (the panel fills in when they arrive); asks again while there are none
  return p;
}
function refreshPanel(p) {
  const st = P.st, t = st.track;
  p.querySelector('.mp-now').replaceChildren(
    h('div.md-art', { style: { '--md-h': t ? hueOf(t.genre) : 262 } }, icon('music')),
    h('div', h('b', t ? t.title : 'Nothing playing'), h('span.muted', t ? (t.mine ? (t.by ? t.by + ' · ' : '') + 'My songs' : (t.by ? t.by + ' · ' : '') + GENRES[t.genre].name + ' · ' + t.bpm + ' bpm · ' + t.key) : 'Press play'), h('span.mp-time', t ? mmss(st.elapsed) + ' / ' + mmss(st.length) : '')));
  p.querySelector('.mp-ctl').replaceChildren(
    h('button.md-mini', { type: 'button', 'aria-label': 'Previous song', onclick: () => P.back() }, icon('back')),
    h('button.md-play', { type: 'button', 'aria-label': st.playing ? 'Pause' : 'Play', onclick: () => P.toggle() }, icon(st.playing ? 'pause' : 'playFill')),
    h('button.md-mini', { type: 'button', 'aria-label': 'Next song', onclick: () => P.skip() }, icon('next')),
    h('button.md-mini', { type: 'button', 'aria-pressed': String(st.muted), 'aria-label': 'Mute', title: 'Mute', onclick: () => P.setMuted(!st.muted) }, icon(st.muted ? 'musicOff' : 'music')));
  // 4.5.5: My songs - the songs on the PC (shown only when there are some, or while they are being looked for)
  const m = P.mine, head = p.querySelector('.mp-mine-h'), box = p.querySelector('.mp-songs');
  // 5.0.1: what Play plays - your own songs or music written here (only when there are songs to choose)
  const src = p.querySelector('.mp-src'), now = P.sourceNow();
  src.hidden = !m.list.length;
  src.replaceChildren(...(m.list.length ? [
    h('button.mp-seg' + (now === 'mine' ? '.on' : ''), { type: 'button', 'aria-pressed': String(now === 'mine'), onclick: () => P.setSource('mine') }, icon('music'), 'My songs'),
    h('button.mp-seg' + (now === 'made' ? '.on' : ''), { type: 'button', 'aria-pressed': String(now === 'made'), onclick: () => P.setSource('made') }, 'Written here')] : []));
  // 5.0.1: a music folder that could not be used says why (before, the section simply vanished and the songs seemed lost)
  const why = (m.problems || []).map(x => String(x).replace(/^.*[\\/]([^\\/]+) - /, '$1 - '));
  const bare = m.loaded && !m.list.length && !m.error && !why.length;                       // 6.4: on the PC an empty list tells where to add songs; a phone cannot choose folders
  head.hidden = box.hidden = bare && isPhone();
  head.textContent = m.list.length ? 'My songs · ' + m.list.length : 'My songs';
  if (!m.loaded) box.replaceChildren(h('p.mp-note', 'Looking for your songs…'));
  else if (bare) box.replaceChildren(h('p.mp-note', 'Add your own songs: choose a folder in Settings, then My songs.'), h('a.mp-chip', { href: '#/settings/songs' }, 'Choose a songs folder'));
  else if (m.error && !m.list.length) box.replaceChildren(h('p.mp-note', m.error));
  else if (!m.list.length && why.length) box.replaceChildren(h('p.mp-note', 'No songs found. ' + why.join(' · ')), h('button.mp-chip', { type: 'button', onclick: () => P.loadMine(true) }, 'Look again'));
  else {
    const keep = box.querySelector('.mp-list'), top = keep ? keep.scrollTop : 0;
    // 5.0.1: the rows slide in one after another only when the list first appears (not on every update of the panel)
    const rows = h('div.mp-list' + (keep ? '' : '.fresh'), m.list.map((t, i) => h('button.mp-song' + (st.source === 'mine' && m.idx === i ? '.on' : ''), { type: 'button', style: { '--i': Math.min(i, 14) }, 'aria-label': t.title + (t.artist ? ' - ' + t.artist : ''), 'aria-current': String(st.source === 'mine' && m.idx === i), onclick: () => P.playMine(i) },
      h('b', t.title), h('small', t.artist))));
    box.replaceChildren(
      h('div.mp-songbar',
        h('button.mp-chip.on', { type: 'button', onclick: () => P.playMine() }, icon('playFill'), 'Play all'),
        h('button.mp-chip' + (m.shuffle ? '.on' : ''), { type: 'button', 'aria-pressed': String(m.shuffle), onclick: () => P.setShuffle(!m.shuffle) }, 'Shuffle')),
      rows);
    rows.scrollTop = top;
    const cur = rows.querySelector('.on'); if (cur && !keep) cur.scrollIntoView({ block: 'nearest' });
  }
  p.querySelector('.mp-follow').replaceChildren(
    h('button.mp-chip' + (st.pinned ? '' : '.on'), { type: 'button', 'aria-pressed': String(!st.pinned), onclick: () => P.pin(null) }, 'Follow the page', h('small', st.ctxLabel ? st.ctxLabel + ': ' + st.genres.map(g => GENRES[g].name).join(', ') : '')));
  p.querySelector('.mp-genres').replaceChildren(...GENRE_IDS.map(g => h('button.mp-chip' + (st.pinned === g ? '.on' : ''), { type: 'button', style: { '--md-h': hueOf(g) }, 'aria-pressed': String(st.pinned === g), title: GENRES[g].blurb, onclick: () => P.pin(g) }, GENRES[g].name)));
}

/** a button for a page that has music (the slideshow, Orbit, Swipe) - the same player as the dock */
export function pageButton(cls) {
  const b = h('button' + (cls ? '.' + cls : ''), { type: 'button', onclick: () => P.toggle() });
  const sync = () => { b.setAttribute('aria-pressed', String(P.st.playing)); b.setAttribute('aria-label', 'Music'); b.title = P.st.playing ? 'Music on (M)' : 'Music off (M)'; b.replaceChildren(icon(P.st.playing ? 'music' : 'musicOff')); };
  const off = P.subscribe(sync); sync();
  return { button: b, off };
}
