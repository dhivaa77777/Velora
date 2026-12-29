/* Velora - js/main.js: starts the app. Without a session it shows the door ("Open Velora" asks Velora's native window
   on this PC; a phone is paired from the laptop's QR code); with one it builds the shell and the live views. */
import { h, icon, mark } from './core/dom.js';
import { hello, live, isPhone } from './core/store.js';
import { get, post, ApiError } from './core/api.js';
import { applyPrefs, nativeAsk, toast, prefs } from './core/ui.js';
import { start } from './core/router.js';
import { lockAll, lockOpen } from './core/lock.js';
import { subscribe, folders, host, state } from './core/store.js';
import { applyRail, railButton, fullButton, startKeys } from './core/keys.js';
import { migrate } from './core/prefs.js';
import './core/tasks.js';                                              // 5.0: stops owned work on lock / session end
import { platform, deviceName } from './core/platform.js';
import { inApp } from './core/env.js';                                  // 7.2.0: the Velora Android app shows these pages too
// 6.7: ONE phone engine, one adapter per kind of phone (core/platform.js). The adapter's classes go on <html>: css/ios.css hangs its few
// rules on "ios", so Android and the PC are never touched
document.documentElement.classList.add(...platform().classes);

migrate();                                                           // 5.0 Settings Manager: tidy stored preferences once (nothing is lost)
applyPrefs();
applyRail();
// Every buzz (swipe, favourite, shake) waits for a real touch / click on the page: before that the browser refuses it and
// logs a warning, and a page nobody has touched has nothing to buzz about.
try {
  const vib = navigator.vibrate && navigator.vibrate.bind(navigator);
  if (vib) navigator.vibrate = pattern => (!navigator.userActivation || navigator.userActivation.hasBeenActive) ? vib(pattern) : false;
} catch { }
// Privacy veil: the moment Velora is not on screen every photo is blurred (the app switcher, Alt-Tab and the phone's
// recent-apps snapshot never show one). On the phone it also blurs as soon as Velora loses focus (that is when Android
// takes its snapshot); on the laptop a window behind another one stays sharp.
{
  const veil = on => document.documentElement.classList.toggle('veiled', on);
  document.addEventListener('visibilitychange', () => veil(document.hidden));
  addEventListener('pagehide', () => veil(true));
  addEventListener('pageshow', () => veil(document.hidden));
  if (isPhone()) { addEventListener('blur', () => veil(true)); addEventListener('focus', () => veil(false)); }
}
const root = document.getElementById('app');

const NAV = [['home', 'Home', '#/home'], ['gallery', 'Gallery', '#/gallery'], ['atelier', 'Atelier', '#/atelier'], ['vault', 'Vault', '#/vault'], ['beam', 'Beam', '#/beam'], ['activity', 'Activity', '#/activity'], ['devices', 'Devices', '#/devices'], ['settings', 'Settings', '#/settings']];
const NAVBY = Object.fromEntries(NAV.map(n => [n[0], n]));

async function boot() {
  let hi;
  // slower than 2.5 s = say what is going on instead of a blank screen
  const waiting = setTimeout(() => { if (isPhone()) message('Looking for your laptop…', 'Velora is checking whether your laptop can be reached over the hotspot (at ' + location.host + ').'); }, 2500);
  // 6.8.9: a phone that has a device key proves it first (devicekey.js); a phone without one, or a browser that cannot, goes on exactly as before.
  // It waits at most 8 s (a laptop that does not answer is then handled by the same messages as before).
  if (isPhone() && !/^#pair=/.test(location.hash)) {
    const k = await Promise.race([import('./core/devicekey.js').then(m => m.start()), new Promise(r => setTimeout(() => r('off'), 8000))]).catch(() => 'off');
    if (k === 'rekey') { clearTimeout(waiting); return rekey(); }
  }
  try { hi = await hello(); }
  catch { clearTimeout(waiting); return offline(); }
  clearTimeout(waiting);
  misses = 0;                                                         // the laptop answered: the next time it does not, the slow tries start from the beginning
  const pairCode = /^#pair=([\w-]+)(?:&n=([^&]*))?$/.exec(location.hash);
  if (isPhone() && pairCode) return pair(pairCode[1], pairCode[2] ? safeDecode(pairCode[2]) : '');
  if (!hi.session) return door();
  // 7.1.1: this PC's own add-ons (app/local, not part of the published app). The laptop says whether it has any; a copy without them asks for nothing.
  if (!isPhone() && hi.local) await import('../local/local.js').then(m => m.start()).catch(e => console.warn('add-ons: ' + e.message));
  shell();
}

function shell() {
  const main = h('main.main#main', { tabindex: '-1' });
  // 7.2.0: Atelier sits below Gallery only where the laptop says so: a PC with a graphics card of its own, or (7.6.0) a paired phone
  const atelier = !!(state.hello && state.hello.atelier), has = key => key !== 'atelier' || atelier;
  document.documentElement.classList.toggle('on-phone', isPhone());          // 7.6.1: a phone keeps the phone's layout sideways too (css/app.css)
  const navLink = ([key, label, href], cls) => h('a' + (cls || ''), { href, 'data-section': key }, icon(key), h('span', label));
  root.replaceChildren(h('div.shell',
    h('a.sr', { href: '#main', onclick: e => { e.preventDefault(); main.focus(); } }, 'Skip to content'),
    h('aside.rail', { 'aria-label': 'Velora' },
      h('div.rail-top', h('a.brand', { href: '#/home' }, mark('open', 'mark'), h('b', 'Velora')), railButton()),
      h('nav.nav', { 'aria-label': 'Sections' }, NAV.filter(n => has(n[0])).map(n => navLink(n))),
      h('div.foot', isPhone() ? null : railHealth(),
        h('div.row', { style: { gap: '6px' } }, h('button.btn.sm', { type: 'button', onclick: lockAll, style: { flex: 1 } }, icon('lock'), 'Lock all'), fullButton())),
      h('p.keys-hint', 'Press ? for keys')),
    h('div.rail-reveal', railButton(), fullButton()),                   // shown only while the side bar is hidden
    h('div', { style: { minWidth: 0 } },
      h('header.topbar', h('a.brand', { href: '#/home' }, mark('open', 'mark'), h('b', 'Velora')), h('span.spacer'),
        fullButton(), h('a.btn.ghost.sm', { href: '#/settings', 'aria-label': 'Settings', 'data-section': 'settings' }, icon('settings'))),
      main,
      // 5.2.3 (owner): a very small copyright line on the PC - Home, Vault, Activity, Devices, Settings; never in the gallery, never on the phone
      isPhone() ? null : h('p.copyright', '\u00a9 2026 dhivaa77777 \u00b7 Velora is open source under the MIT License')),
    // a phone shows the gallery only (of the folders chosen for phones on the laptop), its own Settings and a Lock button
    // (5.0: Settings added between them - Gallery and Lock keep their places at the edges, under the thumbs)
    isPhone() ? h('nav.tabbar.phone-tabs' + (atelier ? '.with-atelier' : ''), { 'aria-label': 'Sections' }, navLink(NAVBY.gallery), atelier ? navLink(NAVBY.atelier) : null, navLink(NAVBY.beam), navLink(NAVBY.settings),
      h('button.tab-lock', { type: 'button', onclick: lockOpen }, icon('lock'), h('span', 'Lock')))
      : h('nav.tabbar', { 'aria-label': 'Sections' }, ['home', 'gallery', 'atelier', 'vault', 'beam', 'devices'].filter(has).map(k => navLink(NAVBY[k])))));
  // 6.3 (Beam): the "file transfer running" bar (with Pause transfer) under the top bar of every page, and the Beam tab only while Beam is on
  import('./core/beam-banner.js').then(m => m.mount(main.parentNode, main)).catch(() => { /* the app works without it */ });
  start(main);
  live();
  if (inApp()) import('./core/appfloat.js').then(m => m.start()).catch(() => { /* the app works without it */ });
  if (inApp()) import('./core/appupdate.js').then(m => m.offerUpdate(main.parentNode)).catch(() => { /* the app works without it */ });
  if (isPhone()) import('./core/phone-assist.js').then(m => m.start()).catch(() => { /* the app works without it */ });
  if (isPhone()) import('./core/places.js').then(m => m.remember()).catch(() => { /* the places are only a help for the "Not connected" screen */ });
  // 5.1: the laptop's window - draw with the graphics chip when the installer and this window both find a usable one
  else import('./core/gpu.js').then(m => m.start(state.hello)).catch(() => { /* full effects, as before */ });
  if (isPhone()) import('./core/homecheck.js').then(m => m.start()).catch(() => { /* only used when the owner presses "Test the home Wi-Fi" on the laptop */ });
  // 6.0: the speed layer (timed GPU test, recovery ladder, battery rule, touch pause) - numbers only, nothing stored
  setTimeout(() => import('./core/speed.js').then(m => m.start()).catch(() => { /* the app works without it */ }), 1200);
  import('./core/effects.js').then(m => m.start()).catch(() => { /* effects are optional */ });
  import('./core/firstrun.js').then(m => { m.listen(); setTimeout(m.askOnce, 3500); }).catch(() => { /* optional */ });
  // the music dock (one player for the whole app) and the per-page / per-person music
  Promise.all([import('./sound/ui.js'), import('./sound/context.js')]).then(([ui, ctx]) => { ui.mountDock(document.querySelector('.shell')); ctx.watch(); }).catch(() => { /* no music is better than no app */ });
  try { const u = sessionStorage.getItem('velora.updated'); if (u) { sessionStorage.removeItem('velora.updated'); toast('Velora was updated to ' + u + '.'); } } catch { }
  // S (or shaking the phone): a random muse, as Muse's "Surprise"   R: deal a new random order
  const surprise = async () => {
    const lib = await import('./gallery/lib.js');
    const all = lib.S.muses;
    if (!all.length) { location.hash = '#/gallery'; return; }
    const m = all[Math.floor(Math.random() * all.length)];
    toast(m.name);
    location.hash = '#/gallery/muse/' + lib.ref(m.name);
  };
  startKeys({ surprise, shuffle: async () => { const lib = await import('./gallery/lib.js'); lib.reshuffle(); toast('A new random order'); } });
  // phone: shake for a surprise (Settings switches it off); never while a photo, reel or story is open
  if (isPhone() && prefs().shake !== 'off') import('./gallery/touch.js').then(t => t.startShake(() => {
    if (prefs().shake !== 'off' && !document.querySelector('.viewer, .reel, .st-view, .scrim, .peek')) surprise();
  }));
}


/** 5.0: the side bar's small health line on every PC page - the helper, and phones on the hotspot now. Updates itself. */
function railHealth() {
  const box = h('div.rail-health', { role: 'status', 'aria-label': 'Velora health' });
  const draw = () => {
    if (!state.status) { box.replaceChildren(h('span', h('i.dot.off'), 'Connecting…')); return; }
    const hs = host(), p = state.phone, now = Date.now();
    const onNow = p ? p.phones.filter(d => d.seen && now - d.seen < 3 * 60000).length : 0;
    const open = folders().filter(f => f.state === 'open').length;
    box.replaceChildren(
      h('span', h('i.dot' + (hs.helper === false ? '.bad' : '')), hs.helper === false ? 'Helper not running' : 'Helper running'),
      h('span', h('i.dot' + (open ? '.warn' : '')), open ? open + ' open' : 'All locked'),
      p ? h('span', h('i.dot' + (onNow ? '' : '.off')), onNow ? (onNow === 1 ? '1 phone on now' : onNow + ' phones on now') : (p.enabled ? 'No phone on now' : 'Phones off')) : null);
  };
  subscribe(draw); draw();
  return box;
}

/* ---------- no session yet ---------- */
function door() {
  const phone = isPhone();
  const btn = h('button.btn.primary', { type: 'button', onclick: letMeIn }, icon('unlock'), 'Open Velora');
  root.replaceChildren(h('main.enter', h('div',
    mark('locked', 'emblem'), h('h1', 'Velora'),
    phone ? h('p', 'This phone is not paired yet. On the laptop open Velora → Devices → Add a phone, then scan the code.')
      : h('p', 'Your folders are locked. Velora will ask, in its own window on this PC, whether this window may open it.'),
    // 6.7: a phone kind whose Home Screen icon has its own memory (an iPhone) says so here; the words come from its adapter (null on Android)
    phone && platform().iconNote && (navigator.standalone === true || matchMedia('(display-mode: standalone)').matches)
      ? h('p.small.muted', { style: { maxWidth: '340px', margin: '0 auto' } }, platform().iconNote) : null,
    phone && inApp() ? scanAgain() : null,
    phone ? null : btn)));
  if (!phone) btn.focus();

  async function letMeIn() {
    btn.disabled = true;
    const a = await nativeAsk('session', null, 'Allow this window?');
    if (a.state === 'allowed' && a.enter) { location.replace(a.enter); return; }
    btn.disabled = false;
  }
}

/* ---------- phone pairing (from the laptop's QR code) ---------- */
function safeDecode(s) { try { return decodeURIComponent(s); } catch { return ''; } }

async function pair(code, nameHint) {
  let info;
  try { info = await get('/api/pair/info?c=' + encodeURIComponent(code)); }
  catch (e) { return message('Pairing code expired', e.message || 'Make a new code on the laptop: Velora → Devices → Add a phone.', inApp() ? scanAgain() : null); }
  // a phone coming back from the laptop's Reconnect code brings the name it had, so the laptop recognises it and replaces the old entry
  const name = h('input', { type: 'text', value: (nameHint || guessName()).slice(0, 60), maxlength: '60', 'aria-label': 'Name for this phone' });
  // Chrome on Android hides the phone model from the page ("K"): ask for it (works on https), unless a name was given or typed
  try {
    const ud = navigator.userAgentData;
    if (!nameHint && ud && ud.getHighEntropyValues) ud.getHighEntropyValues(['model']).then(v => { if (v.model && v.model.length > 1 && document.activeElement !== name && name.value === guessName()) name.value = v.model.slice(0, 60); }).catch(() => { });
  } catch { }
  const btn = h('button.btn.primary', { type: 'button', onclick: claim }, 'Pair this phone');
  // 4.5.3: the laptop names the phone after its hotspot - nobody has to type a name. "Use another name" is still there.
  const field = h('label.field', { style: { maxWidth: '320px', margin: '0 auto 16px' }, hidden: !!nameHint }, icon('phone'), name);
  const named = nameHint ? h('p', { style: { margin: '0 auto 16px', maxWidth: '320px' } }, 'This phone will be called ', h('b', nameHint.slice(0, 60)), ' (your hotspot’s name). ',
    h('a', { href: '#', 'data-rename': '', onclick: e => { e.preventDefault(); field.hidden = false; named.hidden = true; name.focus(); } }, 'Use another name')) : null;
  root.replaceChildren(h('main.enter', h('div',
    mark('locked', 'emblem'), h('h1', 'Pair'),
    h('p', 'Check that the laptop shows the same number:'), h('div.number', { style: { font: '300 2.6rem var(--font-display)', letterSpacing: '.3em', margin: '8px 0 20px' } }, info.number),
    named, field, btn,
    // 7.2.0: an Android phone can use the Velora app instead: it finds the laptop by itself and needs no certificate in the phone's settings
    platform().id === 'android' && !inApp() ? h('p.small', { 'data-get-app': '', style: { marginTop: '18px', maxWidth: '340px', marginInline: 'auto' } },
      h('a.btn.sm', { href: '/velora.apk', download: 'Velora.apk' }, icon('download'), 'Get the Velora app'),
      h('br'), 'Install it, open it and scan this same code from inside the app.') : null,
    inApp() ? null : h('p.small.muted', { style: { marginTop: '18px', maxWidth: '340px', marginInline: 'auto' } }, 'After pairing, Velora shows two one-time steps: trust its certificate (no more warnings) and install it as an app - then it opens from its own icon, straight in.'))));

  async function claim() {
    btn.disabled = true; btn.textContent = 'Answer on the laptop…';
    try {
      let key = '';
      try { key = (await import('./core/devicekey.js').then(m => m.forPairing())) || ''; } catch { key = ''; }          // 6.8.9: the public half of this phone's new key (the laptop's Yes covers it)
      const r = await fetch('/api/pair/claim?c=' + encodeURIComponent(code) + '&name=' + encodeURIComponent(name.value.trim() || 'Phone') + (key ? '&k=' + encodeURIComponent(key) : ''),
        { method: 'POST', credentials: 'same-origin', headers: { 'X-Velora': '1', 'X-Muse': '1' } });
      const d = await r.json().catch(() => ({}));
      if (!r.ok) throw new ApiError(r.status, d.error || 'Not paired.');
      history.replaceState(null, '', '/#/home');
      location.reload();
    } catch (e) { btn.disabled = false; btn.textContent = 'Try again'; toast(e.message, true); }
  }
}

/** 6.8.9: this phone has lost its device key (its browser cleared the saved data). It may ask for a new one; the owner says Yes on the laptop. */
function rekey() {
  const status = h('p', { 'aria-live': 'polite' }, 'Your laptop knows this phone, but the key that proves it is gone (the browser cleared its saved data). Ask the laptop for a new one.');
  const btn = h('button.btn.primary', { type: 'button', onclick: go }, 'Ask the laptop for a new key');
  root.replaceChildren(h('main.enter', h('div', mark('locked', 'emblem'), h('h1', { style: { fontSize: '2rem', letterSpacing: '.12em' } }, 'New key needed'), status, btn)));
  async function go() {
    btn.disabled = true;
    try {
      const dk = await import('./core/devicekey.js');
      await dk.rekey(n => { status.replaceChildren('Check that the laptop shows ', h('b', n), ', then say Yes there.'); btn.textContent = 'Waiting for the laptop…'; });
      location.reload();
    } catch (e) { btn.disabled = false; btn.textContent = 'Try again'; status.textContent = e.message || 'Not done.'; }
  }
}

function guessName() {
  return deviceName();                                                  // the model on Android, "iPhone" / "iPad" on iOS, else "Phone" (core/platform.js)
}

// 7.2.0: in the Android app a phone that is not (or no longer) paired needs a way back to the app's own camera screen
function scanAgain() { return h('p', { style: { marginTop: '18px' } }, h('a.btn.primary', { href: '/_velora/start?scan', 'data-scan-again': '' }, 'Scan the laptop’s code')); }

function message(title, text, extra) {
  root.replaceChildren(h('main.enter', h('div', mark('locked', 'emblem'), h('h1', { style: { fontSize: '2rem', letterSpacing: '.12em' } }, title), h('p', text), extra || null)));
}

let retry = 0, misses = 0, visWait = null;
/** 6.8.12: the phone is not connected: the Connect screen (views/connect.js) and slow, polite tries - 5 s, then 15 s, then every 60 s, never while the screen is off. */
function offline() {
  clearTimeout(retry);
  if (inApp()) { location.replace('/_velora/start'); return; }        // 7.2.0: the Android app finds the laptop again itself
  if (isPhone()) {
    const delay = [5, 15, 60][Math.min(misses, 2)]; misses++;
    connectScreen(delay);
    retry = setTimeout(() => {
      if (!document.hidden) return boot();
      if (visWait) return;                                            // the screen is off: wait until it is back, then try at once
      visWait = () => { if (document.hidden) return; document.removeEventListener('visibilitychange', visWait); visWait = null; boot(); };
      document.addEventListener('visibilitychange', visWait);
    }, delay * 1000);
  } else {
    message('Velora is not running', 'Start Velora from the Start menu, then reload this page.');
    retry = setTimeout(boot, 5000);
  }
}

async function connectScreen(delay) {
  // already on the screen (a try failed again) - or the scanner box is open: leave the page alone, only say when the next try is
  const shown = document.querySelector('[data-connect]');
  if (shown) { const t = shown.querySelector('[data-connect-next]'); if (t) t.textContent = 'Trying again by itself in ' + delay + ' s.'; return; }
  try {
    const m = await import('./views/connect.js');
    if (document.querySelector('[data-connect]')) return;
    root.replaceChildren(m.connectView({ host: location.host, secondsToNext: delay, tryAgain: () => { clearTimeout(retry); boot(); } }));
  } catch {
    // the screen's own files could not be read: the plain message, as before
    message('Not connected to your laptop', 'This phone and your laptop are not connected right now, so Velora is not available. Turn on the hotspot, connect the laptop to it (set that network to Private) and make sure Velora is running on the laptop. This screen tries again by itself.',
      h('div', { style: { maxWidth: '360px', margin: '0 auto' } },
        h('p', { style: { marginTop: '18px' } }, h('button.btn.primary', { type: 'button', onclick: () => { clearTimeout(retry); boot(); } }, 'Try again')),
        h('p.small.muted', { style: { marginTop: '22px', lineHeight: '1.5' } }, 'Still stuck? The laptop may have a new address and this app is looking at the old one (' + location.host + '). ',
          h('b', 'On the laptop open Velora → Devices: it shows a Reconnect code. Scan it with the phone’s camera'), ' - then install Velora again and remove this old icon.')));
  }
}

if ('serviceWorker' in navigator && !inApp() && (location.protocol === 'https:' || location.hostname === '127.0.0.1' || location.hostname === 'localhost'))
  navigator.serviceWorker.register('/sw.js').catch(() => { /* the app works without it */ });

boot();
