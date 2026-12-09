/* Velora - views/gallery.js: the gallery's door and its pages.
     #/gallery                      home: spotlight, numbers, stories (phone), every muse
     #/gallery/muse/<name>          one muse          #/gallery/feed      full-screen feed
     #/gallery/timeline             by month          #/gallery/wall      living mosaic
     #/gallery/orbit                3D sphere (only when switched on in Settings)   #/gallery/favs      favourites
     #/gallery/canvas               the endless canvas (Windows)
     #/gallery/book[/<person>]      5.1: the Memory book - everyone's random memories, or one person's (PC and phone)
     (look-alikes: hidden)          #/gallery/reel/<name | * | ♥>   slideshow  (♥ is only the address of "favourites")
   Any page + "/@<photo>" = that photo open in the viewer (refresh, back and forward keep it).
   Nothing open: choose a folder to open (its Open password is asked in Velora's own window). */
import { h, icon, mark, clear } from '../core/dom.js';
import { folders, state, subscribe, isPhone } from '../core/store.js';
import { onLeave, redraw } from '../core/router.js';
import { toast } from '../core/ui.js';
import { S, load, on, lockDown, reset, ref } from '../gallery/lib.js';
import { openViewer, isOpen, close as closeViewer, showKey } from '../gallery/viewer.js';
import { open as openFolder } from './vault.js';
import { setupCard } from '../core/install.js';
import { glance } from '../core/glance.js';
import { viewOn } from '../gallery/modes.js';
import { installSelect } from '../gallery/select.js';   // 4.5.5: press and hold a photo to pick several

export const live = false;
export const keepsScroll = false;

// 4.3: Look-alikes is hidden (owner's wish) - alike.js stays in the source, but no menu, no link, and an old address
// opens the gallery home instead.
const PAGES = { home: 'home', muse: 'muse', feed: 'feed', timeline: 'timeline', wall: 'wall', orbit: 'orbit', canvas: 'canvas', spectrum: 'spectrum', favs: 'favs', reel: 'reel', deck: 'deck',
  moments: 'moments', pulse: 'pulse', tunnel: 'tunnel', bubbles: 'bubbles', sky: 'sky', compare: 'compare', book: 'book' };
const SUBNAV = [['', 'Muses', 'gallery'], ['/moments', 'Moments', 'moments'], ['/deck', 'Swipe', 'layers'], ['/feed', 'Feed', 'film'], ['/pulse', 'Pulse', 'pulse'], ['/tunnel', 'Tunnel', 'tunnel'], ['/bubbles', 'Bubbles', 'bubbles'], ['/sky', 'Sky', 'sky'],
  ['/timeline', 'Timeline', 'activity'], ['/wall', 'Wall', 'dice'], ['/canvas', 'Canvas', 'canvas'], ['/spectrum', 'Spectrum', 'spectrum'], ['/orbit', 'Orbit', 'orbit'], ['/compare', 'Compare', 'compare'], ['/book', 'Book', 'book'], ['/favs', 'Favourites', 'heart']];
installSelect();

let ctx = null;            // the page on screen: { base, list, key }

const pageOk = k => !!PAGES[k] && viewOn(k);                                  // every way to look at the gallery is a switch in Settings (gallery/modes.js)
const subnavItems = () => SUBNAV.filter(([href]) => viewOn(href.slice(1)));

function parse(sub) {
  const s = sub || '';
  const at = s.lastIndexOf('/@');
  const base = at >= 0 ? s.slice(0, at) : s, key = at >= 0 ? s.slice(at + 2) : null;
  const parts = base.replace(/^\//, '').split('/');
  return { base, key: key && /^[0-9a-f]{12}$/.test(key) ? key : null, page: pageOk(parts[0]) ? parts[0] : 'home', arg: parts.length > 1 ? decodeURIComponent(parts.slice(1).join('/')) : '' };
}

/** The address changed while the gallery is on screen: open / move / close the viewer without redrawing the page. */
export function handles(hash) {
  const m = /^#\/gallery(\/.*)?$/.exec(hash);
  if (!m || !ctx) return false;
  const r = parse(m[1]);
  if (r.base !== ctx.base) return false;
  if (r.key) { if (isOpen()) showKey(r.key); else openKey(r.key); }
  else if (isOpen()) closeViewer();
  return true;
}

/** Keeps the address in step with the viewer. fromAddress: it was opened BY the address (refresh / forward), which is
    already there - so nothing is added, and closing replaces it instead of going back. */
function nav(base, fromAddress) {
  const baseHash = '#/gallery' + base;
  let pushed = false;
  return {
    push: key => { if (fromAddress) return; history.pushState(null, '', baseHash + '/@' + key); pushed = true; },
    replace: key => history.replaceState(null, '', baseHash + '/@' + key),
    back: () => { if (pushed) { pushed = false; history.back(); } else history.replaceState(null, '', baseHash); }
  };
}

function openKey(key) {
  if (!ctx || !ctx.list) return;
  const i = ctx.list.findIndex(p => p.key === key);
  if (i >= 0) openViewer(ctx.list, i, document.querySelector('[data-key="' + key + '"]'), nav(ctx.base, true));
  else history.replaceState(null, '', '#/gallery' + ctx.base);
}

export function render([sub]) {
  const r = parse(sub);
  const openId = state.status && state.status.gallery;
  // the gallery is not a "live" view (it keeps its place), but it follows WHICH folder is open
  // 5.0: when the open folder is no longer served (locked on the laptop, auto-lock, lock-all) every photo leaves at
  // once - the Image Hub's memory too - instead of waiting for the next 5 s ping to be refused
  const unsub = subscribe(() => {
    const now = (state.status && state.status.gallery) || null;
    if (now === (openId || null)) return;
    if (openId && !now && S.lib && !S.locked) lockDown('folder-closed');   // its 'locked' notice redraws the page
    else redraw();
  });
  onLeave(unsub);
  // 5.0: on a phone the gallery's front page is its dashboard - a glance line on top (see core/glance.js)
  const front = location.protocol === 'https:' && (!openId || r.page === 'home') ? glance() : null;
  if (front) onLeave(front.stop);
  if (!openId) { ctx = null; return chooser(front); }
  ctx = { base: r.base, list: null, key: r.key, page: r.page };
  const root = h('div.page.gallery');
  const fill = async () => {
    try {
      if (S.lib && S.forId !== openId) reset();                       // a different folder is open now
      if (!S.lib || S.locked) {
        clear(root).append(h('div.g-loading', mark('open'), h('p.muted', 'Opening the gallery…'), h('p.small.muted.g-count')));
        await load(n => { const c = root.querySelector('.g-count'); if (c) c.textContent = n.toLocaleString() + ' photos read'; });
        S.forId = openId;
      }
      if (!root.isConnected) return;
      clear(root);
      if (front) root.append(front.el);                               // 5.0: the phone's glance line (laptop reachable, folders open)
      if (r.page !== 'reel' && r.page !== 'feed') root.append(subnav(r));
      const mod = await import('../gallery/' + r.page + '.js');
      if (!root.isConnected) return;
      mod.page(root, r.arg, {
        set list(l) { ctx.list = l; },
        open: (list, k, el) => { ctx.list = list; openViewer(list, k, el, nav(r.base)); }
      });
      if (r.key) openKey(r.key);
    } catch (e) {
      if (e.status === 401) { lockDown('page-401'); return; }
      clear(root).append(h('div.card.empty', h('h2', 'The gallery could not open'), h('p', e.message)));
    }
  };
  Promise.resolve().then(fill);                                    // after the router has put the page on screen
  const off = on((what, info) => {
    if (what === 'locked') { toast('The folder locked - the gallery closed.'); redraw(); }
    else if (what === 'change') {
      // Velora (gap 35): while it prepares photos the library is saved every 60 photos; that is NOT a change of the
      // photos, so the page is never rebuilt for it (it used to jump back to the top every few seconds). Only the
      // "Preparing photos" line is updated in place. Photos really added or removed still redraw the page.
      const w = root.querySelector('.g-warm'), wm = S.lib && S.lib.warm;
      if (w && wm) { if (wm[0] >= wm[1]) w.remove(); else w.textContent = 'Preparing photos for instant browsing: ' + wm[0].toLocaleString() + ' of ' + wm[1].toLocaleString() + ' (only the first visit)'; }
      if (!info.added && !info.removed) return;
      toast(info.added && info.removed ? info.added + ' added, ' + info.removed + ' removed' : info.added ? (info.added === 1 ? '1 new photo' : info.added + ' new photos') : (info.removed === 1 ? '1 photo removed' : info.removed + ' photos removed'));
      if (!isOpen() && r.page !== 'reel' && r.page !== 'orbit' && r.page !== 'feed') redraw();
    } else if (what === 'shuffle') redraw();
  });
  onLeave(() => { off(); if (isOpen()) closeViewer(); });
  return root;
}

function subnav(r) {
  const cur = r.page === 'home' || r.page === 'muse' ? '' : '/' + r.page;
  const nav = h('nav.g-nav', { 'aria-label': 'Gallery' },
    subnavItems().map(([p, label, ic]) => h('a.g-tab', { href: '#/gallery' + p, 'aria-current': p === cur ? 'page' : null }, icon(ic), label)),
    h('button.g-tab', { type: 'button', title: 'Surprise: a random muse (S)', onclick: surprise }, icon('sparkle'), 'Surprise'),
    h('a.g-tab.play', { href: '#/gallery/reel/*' }, icon('playFill'), 'Play all'));
  // 4.5.5: on a phone the tabs are wider than the screen - a soft fade shows where more wait, and the tab of this page starts in view
  const hint = () => { nav.classList.toggle('more-r', nav.scrollLeft + nav.clientWidth < nav.scrollWidth - 4); nav.classList.toggle('more-l', nav.scrollLeft > 4); };
  nav.addEventListener('scroll', hint, { passive: true });
  requestAnimationFrame(() => { const c = nav.querySelector('[aria-current="page"]'); if (c && nav.scrollWidth > nav.clientWidth) nav.scrollLeft = Math.max(0, c.offsetLeft - 28); hint(); });
  return nav;
}

/** Muse's "Surprise": a random muse. */
function surprise() {
  if (!S.muses.length) return;
  const m = S.muses[Math.floor(Math.random() * S.muses.length)];
  toast(m.name);
  location.hash = '#/gallery/muse/' + ref(m.name);
}

function chooser(front) {
  // 5.1.1: a folder whose pictures were kept out of the gallery (protect step 3 / Settings > Gallery folders) is not offered
  const all = folders().filter(f => f.state !== 'missing'), list = all.filter(f => f.inGallery !== false), hidden = all.length - list.length;
  const phone = location.protocol === 'https:';
  return h('div.page',
    front ? front.el : null,
    h('header.page-head', h('div', h('div.kicker', 'Gallery'), h('h1', 'Gallery'), h('p.sub', 'Open a folder to see its photos - always in their original quality.'))),
    phone ? setupCard(false) : null,
    phone && !list.length ? h('div.card.empty', h('h2', 'No folder shared with this phone'), h('p', 'On the laptop: Velora → Devices → Folders on phones. Only the folders you switch on there appear here.')) : null,
    list.length ? h('div.folders', list.map(f => h('div.card.fcard',
      h('div.top', h('div.glyph', mark(f.state === 'open' ? 'open' : 'locked')), h('h3', f.name)),
      h('div.acts', h('button.btn.sm.primary', { type: 'button', onclick: () => openFolder(f) }, icon('gallery'), f.state === 'open' ? 'Show' : 'Open')))))
      : h('div.card.empty', h('h2', 'Nothing to show yet'), h('p', hidden ? 'Your protected folders are kept out of the gallery. Change this in Settings → Gallery folders' + (phone ? ' on the laptop.' : '.') : 'Protect a folder first.')),
    list.length && hidden && !phone ? h('p.muted.small', { style: { marginTop: '14px' } }, (hidden === 1 ? '1 protected folder is' : hidden + ' protected folders are') + ' kept out of the gallery. ',
      h('a', { href: '#/settings/folders' }, 'Choose in Settings → Gallery folders')) : null);   // 5.1.2: a link straight to the topic
}
