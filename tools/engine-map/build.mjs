// Velora - tools/engine-map/build.mjs: writes the engine diagrams (SVG) into docs/engine-map. Run: node tools/engine-map/build.mjs
// Afterwards render to PNG with render.ps1 (headless Edge, muted, killed afterwards).
import { writeFileSync, mkdirSync } from 'node:fs';
import { Svg, esc } from './lib.mjs';
const OUT = new URL('../../docs/engine-map/', import.meta.url);
mkdirSync(OUT, { recursive: true });
const save = (name, svg) => writeFileSync(new URL(name, OUT), svg);

/* ================= 1. the whole system ================= */
{
  const s = new Svg(1200, '1 · The whole of Velora today (4.5.5 candidate)', 'Who runs where, and who talks to whom. This is the map BEFORE the 5.0 work (nothing here is new).');
  s.zone(20, 92, 1160, 336, 'THE WEB APP  -  the same code runs in the Velora window on the PC and as an app on the phone', 'ui');
  const mini = [
    ['Shell', ['main.js: door, pairing, tabs, veil', 'router.js: pages by #/address', 'store.js: status, update check', 'core/ui.js: dialogs, toast, PREFS + theme']],
    ['Views', ['home · vault · folder · activity', 'devices · settings', 'gallery.js: the Gallery tab bar', 'PC: side bar · phone: Gallery + Lock']],
    ['Gallery pages (29 files)', ['Muses, Swipe, Feed, Timeline, Wall', 'Canvas, Spectrum, Orbit, Favourites', 'Moments, Pulse, Tunnel, Bubbles, Sky', 'Compare, Select several, viewer, reel']],
    ['Look engine (CSS + applyPrefs)', ['tokens.css: Dark and Light colours', 'vault.css: the Glacier glass block', 'gallery / live / music .css', 'applyPrefs() sets html attributes']],
    ['Sound engine (js/sound)', ['compose + genres: writes songs', 'samples, voices, engine: the sound', 'player: cross-fade, My songs list', 'ui: music button + panel']],
    ['Photo loading (gallery/lib.js)', ['tierFor(): 480 / 1000 / 1800 / original', 'every page builds its own <img>', 'sw.js keeps only code + font', 'no photo is kept by the browser']],
  ];
  mini.forEach(([t, l], i) => s.box(36 + (i % 3) * 382, 124 + Math.floor(i / 3) * 150, 364, t, l, 'ui', { h: 136 }));

  s.zone(20, 452, 770, 436, 'AGENT PROCESS (runs as you)', 'pc');
  const server = s.box(36, 486, 340, 'VeloraServer  127.0.0.1:8765', ['Sessions: window / browser / phone', '/api/v1: status, prompts, lock', 'Serves the web app files (app/)', 'Music files (D:\\Music\\Pop)', 'Sends gallery calls to MuseDoor'], 'pc', { h: 152 });
  const door = s.box(426, 486, 348, 'Phone door  HTTPS :8766', ['Only paired phones (QR + your Yes)', 'Only Private / hotspot networks', 'NetGuard: college Wi-Fi never used', 'Max 48 connections, TLS 1.2 / 1.3', 'Remembers each phone\'s address'], 'pc', { h: 152 });
  const muse = s.box(36, 684, 340, 'MuseDoor  (gallery of the open folder)', ['Scans photos → the library list', 'Copy maker 480 / 1000 / 1800 / 2560 px', 'RAM cache 256 MB (newest kept)', 'Warm-up thread: small copy + colour', 'Favourites, add / save, live refresh'], 'pc', { h: 152 });
  const duty = s.box(426, 684, 348, 'Agent duties', ['Tray + Velora windows (WebView2)', 'Native password windows', 'Guards: Explorer, auto-lock, panic key', 'Network guard, phone-door rules', 'Talks to the Helper over a pipe'], 'pc', { h: 152 });
  const phone = s.box(830, 486, 350, 'Phone  (Chrome app, same web app)', ['Runs over HTTPS on the hotspot', 'Own look: lite Glacier, no Canvas', 'Phone-only: Moments, Pulse, Tunnel,', 'Bubbles; wake lock, vibration', 'Service worker: code + font only', 'New address → Reconnect code'], 'phone', { h: 172 });
  const vault = s.box(36, 912, 340, 'Opened vault folder  (your photos)', ['.velora inside it keeps:', '  library index (size, colour, hash)', '  cache.pack = every copy, one file', '  favourites'], 'disk', { h: 132 });
  const helper = s.box(426, 912, 348, 'Helper  (SYSTEM, starts at boot)', ['Owns the vaults + hardened locks', 'Checks every password (PBKDF2)', '3 wrong = locked for 1 hour', 'Watchdog: locks all if Agent stops', 'Sealed activity log'], 'sys', { h: 152 });
  s.arrow([[330, 428], [330, 486]], 'http 127.0.0.1');
  s.arrow([[1005, 428], [1005, 486]], 'same code, https');
  s.arrow([[830, 570], [774, 570]], 'TLS', { both: true });
  s.arrow([[426, 562], [376, 562]], 'API', { both: true });
  s.arrow([[206, 638], [206, 684]], 'photos');
  s.arrow([[206, 836], [206, 912]], 'reads / writes .velora');
  s.arrow([[600, 836], [600, 912]], 'pipe');
  s.arrow([[426, 990], [376, 990]], 'locks');
  s.note(830, 684, 350, ['How to read this', 'Blue = PC engine code (C#).', 'Purple = web app code (JavaScript/CSS).', 'Green = the phone.  Teal = the Helper.', 'Grey = files on disk.'], 'plain', { boldFirst: true });
  s.note(830, 800, 350, ['Three engines carry the load today:', '1  Look (CSS)   2  Sound   3  Photos.', 'Photos + Look both run in the page,', 'so on a phone they compete for the', 'same small CPU and memory.'], 'warn', { boldFirst: true });
  save('1-whole-system.svg', s.done(1100));
}

/* ================= 2a. the photo path today ================= */
{
  const s = new Svg(1200, '2a · How one photo reaches the screen TODAY', 'Left = the path of every picture. Right (red) = where time is lost, from reading the code. Not yet measured on a real phone.');
  const X = 24, W = 700, NX = 750, NW = 426;
  let y = 96;
  const step = (title, lines, kind, note, nk = 'warn') => {
    const b = s.box(X, y, W, title, lines, kind);
    if (note) s.note(NX, y + 6, NW, note, nk, { boldFirst: true });
    y = b.b + 30; return b;
  };
  let b = step('1   A page asks for a photo', ['<img src="/t/KEY">     t 480 · g 1000 · m 1800 · o original', 'Home, Muses grid, Canvas, Sky, Tunnel, Bubbles,', 'Spectrum, Pulse ... each makes its own request'], 'ui',
    ['Nine pages, nine loaders', 'No shared memory, no shared order.', 'One photo can be asked at 2-3 sizes.']);
  s.arrow([[X + W / 2, b.b], [X + W / 2, b.b + 30]]);
  b = step('2   Network', ['PC window: http://127.0.0.1  (local, fast)', 'Phone: HTTPS over the phone\'s own hotspot  (slow link)'], 'pc',
    ['HTTP/1.1: about 6 downloads at a time', 'per address, the rest wait in a line.', 'Leaving a page does not cancel its photos.']);
  s.arrow([[X + W / 2, b.b], [X + W / 2, b.b + 30]]);
  b = step('3   Phone door (PC side)', ['Accepts a connection (max 48) + TLS handshake', 'Checks the phone is paired, passes it to the Server'], 'pc',
    ['Every photo goes through one pipe;', 'a new connection costs a TLS handshake.'], 'plain');
  s.arrow([[X + W / 2, b.b], [X + W / 2, b.b + 30]]);
  b = step('4   MuseDoor finds the photo', ['Find(key) → Photo → Copy(size)   ("a page is waiting" flag stops warm-up)'], 'pc');
  s.arrow([[X + W / 2, b.b], [X + W / 2, b.b + 30]]);
  // 5: three side by side
  const cw = 222, y5 = y;
  const a = s.box(X, y5, cw, '5a  RAM cache', ['256 MB, newest kept', 'hit = instant'], 'pc', { h: 112 });
  const bb = s.box(X + cw + 17, y5, cw, '5b  cache.pack', ['on disk in .velora', 'hit = one disk read'], 'disk', { h: 112 });
  const c = s.box(X + 2 * (cw + 17), y5, cw, '5c  Make now', ['decode at 2x, Fant', 'JPEG q90 / q95', '(cores-1) at once'], 'warn', { h: 112 });
  s.note(NX, y5 + 4, NW, ['Only the 480 px copy is made in advance.', '1000 / 1800 px copies are made WHILE the', 'page, and the phone, is waiting.'], 'warn', { boldFirst: true });
  y = y5 + 112 + 30;
  s.arrow([[a.cx, a.b], [a.cx, a.b + 15], [X + W / 2, a.b + 15]], null, { nohead: true }); s.arrow([[c.cx, c.b], [c.cx, c.b + 15], [X + W / 2, c.b + 15]], null, { nohead: true }); s.arrow([[bb.cx, bb.b], [bb.cx, bb.b + 30]]);
  b = step('6   Send the photo back', ['Cache-Control: no-store   (on purpose: no photo is left on the phone)'], 'pc',
    ['Safe, but every visit downloads the', 'same copy again over the hotspot.']);
  s.arrow([[X + W / 2, b.b], [X + W / 2, b.b + 30]]);
  b = step('7   The browser decodes and draws', ['JPEG decode on the main thread (some pages use decoding=async)', 'then the page paints, while animations also run'], 'ui',
    ['Canvas, Sky, Tunnel, Pulse animate at the', 'same time: slow frames on a weak phone.']);
  y += 6;
  const ybg = y;
  s.box(X, y, W, 'Background: GalleryWarm thread', ['Lowest priority. Makes the 480 px copy, colour and fingerprint of every new photo.', 'Waits while any page is asking for a photo.'], 'sys');
  y += 40 + 2 * 20 + 12 + 60;
  s.note(NX, ybg - 40, NW, ['Summary: the 5 biggest costs', '1  no-store: same copy downloaded again', '2  6-lane line, no cancel, no order', '3  big copies are made on demand', '4  every page loads on its own', '5  decoding on the main thread'], 'warn', { boldFirst: true });
  save('2a-photo-path-today.svg', s.done(y + 10));
}

/* ================= 2b. the photo path NEW ================= */
{
  const s = new Svg(1200, '2b · The photo path in 5.0: the Image Helper', 'Orange = NEW. Same pictures, same quality, same privacy; one shared door instead of nine private loaders.');
  const X = 24, W = 700, RX = 750, RW = 426;
  let y = 96;
  let b = s.box(X, y, W, 'Pages (all of them)', ['hub.want(photo, width, { lane, owner })', 'No page makes its own <img> loader or Image() any more.'], 'ui');
  s.arrow([[X + W / 2, b.b], [X + W / 2, b.b + 28]]); y = b.b + 28;
  s.zone(X - 6, y, W + 12, 388, 'IMAGE HUB  -  runs in the page, phone and PC  (app/js/core/images.js)', 'neu');
  const sub = [
    ['Dedupe', ['same photo + size = ONE request', 'a second page shares the result']],
    ['Lanes', ['NOW: what is on screen', 'NEXT: the next 3-6 photos', 'LATER: warm-up, off-screen']],
    ['Fetch pool', ['phone 4 at a time, PC 8', 'cancelled when the page is left', 'one retry, then a colour block']],
    ['Decode helper', ['Web Worker: fetch → blob →', 'createImageBitmap, off the main', 'thread; the page only draws']],
    ['Memory shelf', ['LRU by size: phone ~60 MB, PC ~200 MB', 'memory ONLY, wiped on lock / reset']],
    ['Upgrade in place', ['show the small copy at once,', 'swap to the sharp one when it lands']],
  ];
  sub.forEach(([t, l], i) => s.box(X + 8 + (i % 2) * 346, y + 34 + Math.floor(i / 2) * 116, 336, t, l, 'neu', { h: 108, tag: i === 3 ? 'WORKER' : undefined }));
  y += 388;
  s.arrow([[X + W / 2, y], [X + W / 2, y + 46]], 'fewer, ordered requests'); y += 46;
  s.zone(X - 6, y, W + 12, 262, 'PC ENGINE  -  MuseDoor', 'pc');
  s.box(X + 8, y + 34, W - 4, 'Copy Lane   (new, inside MuseDoor)', ['A queue with priorities: a page request always before warm-up', 'Idle time also pre-makes 1000 px copies (not only 480 px)', 'Optional later: a pack of tiny copies in one reply (beats the 6-lane limit)'], 'neu', { tag: 'NEW', h: 112 });
  const cw = 222, y5 = y + 34 + 112 + 14;
  s.box(X + 8, y5, cw, 'RAM cache', ['as today'], 'pc', { h: 70 });
  s.box(X + 8 + cw + 12, y5, cw, 'cache.pack', ['as today'], 'disk', { h: 70 });
  s.box(X + 8 + 2 * (cw + 12), y5, cw - 4, 'Make now', ['as today, but queued'], 'pc', { h: 70 });
  y += 262;
  s.arrow([[X + W / 2, y], [X + W / 2, y + 28]]); y += 28;
  const last = s.box(X, y, W, 'Screen', ['Sharp copy replaces the small one with no jump; scrolling stays smooth.'], 'ui', { h: 72 });

  const r1 = s.note(RX, 96, RW, ['What stays exactly the same', '• the viewer still gets the original bytes', '• no-store stays: nothing is written to the', '  phone\'s disk', '• a lock wipes the shelf like it wipes <img>', '• Contact Sheet photos stay in Muses only', '• local only, no outside request'], 'phone', { boldFirst: true });
  const r2 = s.note(RX, r1.b + 22, RW, ['How we will prove it is faster', '• a small Load meter (first photo time,', '  photos per second, shelf hits %)', '• simulated 390x844 phone on a slow link,', '  before and after, same photos', '• tests: lanes, dedupe, LRU, cancel,', '  wipe on lock, Contact Sheet rule'], 'sys', { boldFirst: true });
  const r3 = s.note(RX, r2.b + 22, RW, ['Your decision (A is recommended)', 'A  memory only: private, still much faster', 'B  also keep copies in the phone\'s cache:', '   fastest, but photos then stay on the', '   phone until it is cleared, which breaks', '   "lock wipes everything".'], 'warn', { boldFirst: true });
  s.note(RX, r3.b + 22, RW, ['Not promised yet', 'Real-phone speed can only be judged on', 'your phone. I will give numbers from the', 'simulated phone and say so honestly.'], 'plain', { boldFirst: true });
  save('2b-photo-path-new.svg', s.done(y + 72 + 24));
}

/* ================= 3. the look engine ================= */
{
  const s = new Svg(1200, '3 · The Look engine: today and in 5.0', 'Themes are ONLY Dark, Light, System. Glacier and Neon are optional add-ons; both on = they mix and follow the theme.');
  const LX = 24, LW = 560, RX = 616, RW = 560;
  s.text(LX, 104, 'TODAY', { bold: true, size: 18, fill: '#d64545' }); s.text(RX, 104, 'IN 5.0', { bold: true, size: 18, fill: '#e8890c' });
  let y = 118, b;
  const L = [];
  b = s.box(LX, y, LW, 'Choice (Settings)', ['theme: System | Dark | Light', 'glacier: on | off  (sits in a Gallery card)', 'stored in localStorage "velora.prefs"'], 'plain'); L.push(b);
  s.arrow([[LX + LW / 2, b.b], [LX + LW / 2, b.b + 26]]); y = b.b + 26;
  b = s.box(LX, y, LW, 'applyPrefs()   core/ui.js', ['sets html: data-theme, data-theme-resolved,', 'data-motion, data-glacier, data-glacier-engine', 'also text scale and <meta theme-color>'], 'ui');
  s.arrow([[LX + LW / 2, b.b], [LX + LW / 2, b.b + 26]]); y = b.b + 26;
  b = s.box(LX, y, LW, 'CSS layers', ['tokens.css: Dark values, Light values (written 3 times:', '  @media light, [data-theme=light], resolved)', 'vault.css: Glacier rules for dozens of parts', 'gallery / live / music .css: some colours of their own'], 'ui');
  s.arrow([[LX + LW / 2, b.b], [LX + LW / 2, b.b + 26]]); y = b.b + 26;
  b = s.box(LX, y, LW, 'Weak spots', ['Light colours repeated in 3 places', 'Glacier rules sit at the end of vault.css', 'Look choices and gallery switches share one list', 'No clean place to plug in a second add-on', 'Canvas / Sky / Tunnel read colours their own way'], 'warn');
  const leftEnd = b.b;

  y = 118;
  b = s.box(RX, y, RW, 'Theme choice: only 3 values', ['theme = system | dark | light   (nothing else)', 'anything old or unknown becomes "system"', 'add-ons:  glacier on | off  ·  neon on | off', 'one prefs module  core/prefs.js'], 'neu', { tag: 'NEW' });
  s.arrow([[RX + RW / 2, b.b], [RX + RW / 2, b.b + 26]]); y = b.b + 26;
  b = s.box(RX, y, RW, 'Theme Engine   core/theme.js', ['1  resolve: "system" follows the OS live', '2  add-ons: [ glacier, neon ] plug in', '3  device level: full (PC) · lite (phone) · calm', '4  writes 4 attributes on <html>:', '   data-theme-resolved  data-addon-glacier', '   data-addon-neon  data-fx'], 'neu', { tag: 'NEW' });
  s.arrow([[RX + RW / 2, b.b], [RX + RW / 2, b.b + 26]]); y = b.b + 26;
  b = s.box(RX, y, RW, 'CSS in plug-in files   css/theme/', ['base-dark.css · base-light.css   (tokens, once)', 'addon-glacier.css   addon-neon.css', 'mix.css   (rules when both add-ons are on)', 'fx-lite.css · fx-calm.css   (device levels)'], 'neu', { tag: 'NEW' });
  s.arrow([[RX + RW / 2, b.b], [RX + RW / 2, b.b + 26]]); y = b.b + 26;
  b = s.box(RX, y, RW, 'Everything reads the same tokens', ['Canvas, Sky, Tunnel, Pulse read the same CSS variables', 'through theme.palette(). Change a token once and the', 'whole app follows, photos are never tinted.'], 'sys');
  y = Math.max(b.b, leftEnd) + 34;

  // swatches
  s.text(24, y, 'How the two add-ons look and mix (drawn sketches, not the final look)', { bold: true, size: 19 }); y += 18;
  let cid_ = 0; const cols = ['Plain', 'Glacier', 'Neon', 'Glacier + Neon'];
  const sw = (x, yy, theme, mode) => {
    const dark = theme === 'dark', W = 270, H = 150;
    const bg = dark ? '#0b0910' : '#f6f2fa', card = dark ? '#171320' : '#ffffff', ink = dark ? '#f5f2fb' : '#1d1830';
    const glacier = mode === 1 || mode === 3, neon = mode === 2 || mode === 3;
    const cid = 'c' + (cid_++); let o = `<clipPath id="${cid}"><rect x="${x}" y="${yy}" width="${W}" height="${H}" rx="14"/></clipPath><g><rect x="${x}" y="${yy}" width="${W}" height="${H}" rx="14" fill="${bg}" stroke="${dark ? '#3a3350' : '#d8d0e8'}"/>`;
    if (glacier) {
      o += `<g clip-path="url(#${cid})"><circle cx="${x + 60}" cy="${yy + 40}" r="48" fill="${dark ? '#7c5cd6' : '#c9b6ff'}" opacity="${dark ? .75 : .8}" filter="url(#glow)"/><circle cx="${x + 220}" cy="${yy + 110}" r="46" fill="${dark ? '#2f7fd6' : '#a9d4ff'}" opacity="${dark ? .7 : .8}" filter="url(#glow)"/></g>`;
    }
    const cx = x + 30, cy = yy + 32, cw = W - 60, ch = 86;
    if (glacier) o += `<rect x="${cx}" y="${cy}" width="${cw}" height="${ch}" rx="12" fill="${dark ? '#ffffff' : '#ffffff'}" opacity="${dark ? .1 : .55}"/><rect x="${cx}" y="${cy}" width="${cw}" height="${ch}" rx="12" fill="none" stroke="${dark ? '#ffffff' : '#ffffff'}" stroke-opacity="${dark ? .28 : .9}" stroke-width="1.4"/>`;
    else o += `<rect x="${cx}" y="${cy}" width="${cw}" height="${ch}" rx="12" fill="${card}" stroke="${dark ? '#2b2540' : '#e4dcf0'}"/>`;
    if (neon) {
      const c1 = dark ? '#b46cff' : '#7c3aed', c2 = dark ? '#35e0ff' : '#0a7fb0';
      if (dark) o += `<rect x="${cx}" y="${cy}" width="${cw}" height="${ch}" rx="12" fill="none" stroke="${c1}" stroke-width="${glacier ? 3 : 5}" opacity="${glacier ? .55 : .8}" filter="url(#glow)"/>`;
      else o += `<rect x="${cx + 2}" y="${cy + 6}" width="${cw}" height="${ch}" rx="12" fill="${c1}" opacity=".18" filter="url(#glow)"/>`;
      o += `<rect x="${cx}" y="${cy}" width="${cw}" height="${ch}" rx="12" fill="none" stroke="${c1}" stroke-width="${dark ? 2 : 2.2}"/>`;
      o += `<rect x="${cx + 16}" y="${cy + ch - 22}" width="${cw * .45}" height="5" rx="2.5" fill="${c2}"/>`;
      if (dark) o += `<rect x="${cx + 16}" y="${cy + ch - 22}" width="${cw * .45}" height="5" rx="2.5" fill="${c2}" opacity=".9" filter="url(#glow)"/>`;
    } else o += `<rect x="${cx + 16}" y="${cy + ch - 22}" width="${cw * .45}" height="5" rx="2.5" fill="${dark ? '#9a86e8' : '#8d74e0'}"/>`;
    o += `<text x="${cx + 16}" y="${cy + 30}" font-size="18" font-weight="700" fill="${ink}"${neon && dark ? ' style="text-shadow:0 0 8px #b46cff"' : ''}>Giselle</text><text x="${cx + 16}" y="${cy + 52}" font-size="13" fill="${ink}" opacity=".72">42 photos · Muse of the day</text></g>`;
    s.raw(o);
  };
  ['dark', 'light'].forEach((th, r) => {
    s.text(24, y + 20 + r * 214, th === 'dark' ? 'DARK theme' : 'LIGHT theme', { bold: true, size: 14, fill: '#5a5275' });
    cols.forEach((c, i) => { sw(24 + i * 290, y + 28 + r * 214, th, i); s.text(24 + i * 290 + 135, y + 28 + r * 214 + 172, c, { bold: true, size: 15, anchor: 'middle' }); });
  });
  y += 28 + 2 * 214;
  s.note(24, y, 568, ['Mix rules', 'Glacier owns SURFACES: fill, blur, sheen.', 'Neon owns EDGES, GLOW and ACCENTS.', 'Both on: glow is about 60% over glass and at most', 'one animated layer. Photos are never tinted.'], 'neu', { boldFirst: true });
  s.note(608, y, 568, ['Neon follows the theme', 'Dark: bright cyan / magenta / violet edges and glow', 'on near-black.  Light: the same hues, deeper (readable',  'text), drawn as coloured ink edges + a soft coloured', 'shadow instead of glow.'], 'neu', { boldFirst: true });
  y += 130;
  s.note(24, y, 1152, ['Device levels', 'FULL (PC): blur on every surface, the colour behind drifts slowly.', 'LITE (phone): blur only on big surfaces, colour stays still, easy on the battery.', 'CALM: switches on by itself when the system asks for reduced motion or transparency.'], 'plain', { boldFirst: true });
  save('3-look-engine.svg', s.done(y + 130));
}

/* ================= 4. settings ================= */
{
  const s = new Svg(1200, '4 · Settings: today and organised (PC and phone)', 'Today everything is one long page. In 5.0 every topic gets its own place and the same Save bar.');
  s.text(24, 104, 'TODAY: one long scroll (PC and phone)', { bold: true, size: 17, fill: '#d64545' });
  const today = [['Appearance', 'Theme · Motion · Text size · Shake (phone)'], ['Music', 'Play / pause · kind of music'], ['Gallery · Ways to look', 'Glacier + a switch per page · Save bar'], ['Gallery · Live and tools', 'Moments... Select several · Save bar'], ['Security  (PC only)', 'Panic key · auto-lock · Windows lock'], ['Backup kit  (PC only)', 'Save or restore'], ['This window', 'Lock all · Sign out'], ['About', 'Version · update check · helper · privacy']];
  today.forEach(([t, d], i) => s.box(24, 120 + i * 78, 330, t, [d], i === 2 || i === 3 ? 'warn' : 'plain', { h: 68, ts: 16 }));
  s.note(24, 120 + 8 * 78 + 4, 330, ['Problems: Glacier hides in a Gallery card;', 'long scroll; two Save bars; no Neon place.'], 'warn');

  s.text(390, 104, 'IN 5.0: PC (two panes)', { bold: true, size: 17, fill: '#e8890c' });
  // PC mock
  s.raw('<rect x="390" y="120" width="790" height="420" rx="14" fill="#fff" stroke="#b9b2cf" stroke-width="2"/><rect x="390" y="120" width="200" height="420" rx="14" fill="#efe9ff" stroke="#b9b2cf" stroke-width="2"/>');
  ['Look', 'Gallery', 'Music', 'This PC', 'Security & backup', 'About & updates'].forEach((t, i) => {
    s.raw(`<rect x="402" y="${134 + i * 50}" width="176" height="40" rx="10" fill="${i === 0 ? '#7c5cd6' : '#ffffff'}" stroke="#b9b2cf"/><text x="418" y="${159 + i * 50}" font-size="15" font-weight="700" fill="${i === 0 ? '#fff' : '#1d1830'}">${esc(t)}</text>`);
  });
  s.text(612, 148, 'LOOK', { bold: true, size: 14, fill: '#7c5cd6' });
  s.box(612, 158, 550, 'Theme', ['Dark  ·  Light  ·  System        (only these three)'], 'neu', { h: 76, ts: 16 });
  s.box(612, 244, 550, 'Add-ons  (optional)', ['[ switch ] Glacier look      [ switch ] Neon look', 'live preview card below changes at once'], 'neu', { h: 90, ts: 16 });
  s.box(612, 344, 262, 'Motion', ['System · On · Off'], 'plain', { h: 68, ts: 16 });
  s.box(900, 344, 262, 'Text size', ['100% · 112% · 125%'], 'plain', { h: 68, ts: 16 });
  s.raw('<rect x="612" y="466" width="550" height="60" rx="12" fill="#efe9ff" stroke="#7c5cd6" stroke-width="1.6"/><rect x="628" y="482" width="150" height="28" rx="14" fill="#7c5cd6"/><text x="703" y="501" font-size="14" fill="#fff" text-anchor="middle" font-weight="700">Save changes</text><text x="800" y="501" font-size="14" fill="#2c2545">Discard      1 change not saved yet</text>');

  s.text(390, 570, 'IN 5.0: phone (list, then one topic at a time)', { bold: true, size: 17, fill: '#e8890c' });
  const ph = (x, title, rows, bar) => {
    s.raw(`<rect x="${x}" y="586" width="250" height="470" rx="26" fill="#fff" stroke="#3a3350" stroke-width="3"/><text x="${x + 18}" y="620" font-size="16" font-weight="700" fill="#1d1830">${esc(title)}</text>`);
    rows.forEach((r, i) => s.raw(`<rect x="${x + 14}" y="${638 + i * 50}" width="222" height="42" rx="10" fill="#efe9ff" stroke="#b9b2cf"/><text x="${x + 28}" y="${664 + i * 50}" font-size="14" fill="#1d1830">${esc(r)}</text>`));
    if (bar) s.raw(`<rect x="${x + 14}" y="936" width="222" height="40" rx="10" fill="#7c5cd6"/><text x="${x + 125}" y="961" font-size="14" fill="#fff" text-anchor="middle" font-weight="700">Save changes</text>`);
    s.raw(`<rect x="${x + 14}" y="1000" width="222" height="40" rx="10" fill="#e4dcf0"/><text x="${x + 62}" y="1025" font-size="13" fill="#3d3558">Gallery</text><text x="${x + 168}" y="1025" font-size="13" fill="#3d3558">Lock</text>`);
  };
  ph(390, 'Settings', ['Look  ›', 'Gallery  ›', 'Music  ›', 'This phone  ›', 'About & updates  ›'], false);
  ph(666, '‹  Look', ['Theme   Dark | Light | System', 'Glacier look      [ on ]', 'Neon look           [ off ]', 'Motion · Text size'], true);
  s.note(942, 586, 238, ['Rules for both', '• one Save bar per page', '• big touch rows (44 px)', '• one line of help per row', '• same names on PC and phone', '• PC-only topics are simply', '  not listed on the phone'], 'neu', { boldFirst: true });
  s.note(942, 800, 238, ['Gallery topic keeps:', 'Ways to look, Live pages,', 'Tools, each with its switch.', 'Glacier moves to Look.'], 'plain', { boldFirst: true });
  save('4-settings-organised.svg', s.done(1080));
}

/* ================= 5. code layout ================= */
{
  const s = new Svg(1200, '5 · How the code links, and the layout I propose', 'Left = today. Right = target. NEW = a new file, MOVED = same code, new home. Behaviour does not change in step 1.');
  const mono = { mono: true, fs: 13.5, lh: 19 };
  s.box(24, 100, 560, 'TODAY (web app)', [
    'app/js/core/', '  ui.js        dialogs + toast + PREFS + theme', '  store.js router.js api.js dom.js keys.js ...',
    'app/js/gallery/', '  lib.js       library + favourites + tierFor', '  29 pages, each loads its own pictures',
    'app/js/views/', '  settings.js  one long page (155 lines)', '  gallery.js home.js vault.js devices.js ...',
    'app/js/sound/  (compose, genres, engine, player ...)', 'app/css/', '  tokens.css   Dark + Light (Light written 3x)',
    '  vault.css    ... and the Glacier block', '  gallery.css live.css music.css app.css',
    'core/ (C#)', '  MuseDoor.Images.cs   copy maker + RAM cache', '  MuseDoor.Http.cs     /t /g /m /o routes',
    'app/sw.js      cache v10'], 'plain', mono);
  s.box(616, 100, 560, 'TARGET (5.0)', [
    'app/js/core/', '  ui.js        dialogs + toast only            MOVED', '  prefs.js     all preferences, migrates old keys  NEW',
    '  theme.js     the Theme Engine                   NEW', '  images.js    ImageHub (lanes, shelf, pool)      NEW', '  images.worker.js   decode off main thread        NEW',
    'app/js/gallery/   lib.js = library only; pages call', '                    hub.want() for pictures        CHANGED',
    'app/js/views/settings/   (a folder)                 NEW', '  index.js look.js gallery.js music.js device.js', '  security.js about.js        (one Save bar helper)',
    'app/js/sound/  unchanged', 'app/css/theme/   base-dark base-light               NEW', '  addon-glacier addon-neon mix fx-lite fx-calm',
    '  vault.css loses the Glacier block               MOVED', 'core/ (C#)', '  MuseDoor.CopyLane.cs  priority queue, pre-make     NEW',
    'app/sw.js      cache v11 (new files listed)'], 'neu', mono);
  let y = 100 + 40 + 17 * 19 + 12 + 30;
  s.box(24, y, 1152, 'Tests that come with it', ['tests/ui/theme.mjs NEW: only 3 themes, add-ons on/off in Dark and Light, mix rules, reduced motion, phone lite level', 'tests/ui/images.mjs NEW: dedupe, lanes, cancel, LRU, wipe on lock, Contact Sheet never loaded', 'tests/core/CopyLaneTests.cs NEW: page before warm-up, pre-make, nothing written outside .velora   ·   existing: core 106, helper 10, UI 81 stay green'], 'sys', { fs: 14 });
  y += 40 + 3 * 20 + 12 + 26;
  s.text(24, y, 'Build order (each step is tested before the next; nothing is installed until you type "update")', { bold: true, size: 18 }); y += 16;
  const steps = ['1  prefs.js + theme.js\nmove Glacier into css/theme\n(looks identical)', '2  Neon + mix rules\nDark and Light', '3  Settings folder\nPC two panes, phone list', '4  ImageHub (client)\nmove pages onto it', '5  Copy Lane (server)\nqueue + pre-make', '6  Load meter, measure\nfull tests, 5.0 candidate'];
  steps.forEach((t, i) => { const ls = t.split('\n'); s.box(24 + i * 193, y, 183, ls[0], ls.slice(1), i < 3 ? 'ui' : 'neu', { h: 96, ts: 14, fs: 12.5, lh: 17 }); if (i) s.arrow([[24 + i * 193 - 10, y + 48], [24 + i * 193, y + 48]], null, { sw: 2 }); });
  y += 96 + 20;
  s.note(24, y, 1152, ['Why this order: the theme work is mostly CSS and settings, so it is safe and visible first.', 'The Image Helper touches every gallery page, so it comes after the look is settled and is measured before and after.'], 'plain');
  save('5-code-layout.svg', s.done(y + 80));
}
console.log('written to', OUT.pathname);
