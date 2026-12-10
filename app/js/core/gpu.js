/* Velora - js/core/gpu.js (5.1): THE GPU SUPPORT ENGINE (page side). Its engine side is core/GpuEngine.cs.
   One place that knows what this window may ask of the graphics chip; every page ASKS it instead of guessing.

   THE TIER (what the chip can carry now)                                  html[data-gpu]
     'none'    no usable chip: the installer found none (gpu.txt), the owner chose none, or this window
               only has software drawing (SwiftShader, Microsoft Basic Render, a blocked driver)  -> "off"
     'basic'   a chip draws: built in, or Windows decides                                            -> "on"
     'strong'  a SEPARATE card draws (on a laptop only while plugged in - GpuEngine.cs)              -> "strong"

   ASK IT (the connections)                                 used by
     tier()          the tier above                          Settings, the Memory book
     rich(n)         how many particles / sparks / stars      book glow, Sky stars, Tunnel rings, Bubbles droplets
                     (none x0.5, basic x1, strong x2.5; a struggling page or Motion calm: fewer)
     sharpness(cap)  pixel ratio for a drawing canvas         Canvas, Sky, Tunnel, Spectrum, book glow
                     (none 1 - the CPU draws every pixel; strong: crisper than the screen, up to 3)
     blur()          may soft-focus / depth blur be used      Orbit's depth blur
     context2d(c,o)  a 2D canvas on the right side: kept on the chip while one draws; on the CPU
                     when pixels are read back and no chip draws (faster there)    Save with a look
     onChange(fn)    told when the tier changes (a switch)    the pages that size their effects
     busyWhile(p)    a switch waits while photos are saved or added               Save, Add photos
   The CSS side follows html[data-gpu] (fx.css, book.css) and the Resource Manager gets limit('gpu', 'lite') at 'none'
   and limit('pc-battery', 'lite' | 'calm') from the GPU policy's battery rule E1 (core/GpuPolicy.cs).

   GPU HELPS THE CPU: the chip takes ALL the drawing (glass, page turns, canvases, photos scaled on screen, looks), so the
   CPU is free for the photo work. Photo copies stay on the CPU (measured faster there: core/MuseDoor.Library.cs).
   THE CHOICE (Velora's own window only): Settings asks the window for the chips / power / what draws ({graphics:'get'}),
   sends the owner's choice ({graphics:'choose'}), and a switch is a hand-shake ('busy' while photos are saved, then a
   fade and 'ready') - the window comes back on the same page.
   SECURITY: reads only what the browser and Velora's window report; nothing is sent anywhere or stored by this file. */
import { limit, budget } from './resources.js';

let probed = null, decided = null, graphics = null, listening = false, work = 0, dialogSince = 0, tierNow = null;
const subs = new Set(), tierSubs = new Set();
const wv = () => (typeof window !== 'undefined' && window.chrome && window.chrome.webview) || null;

/* ---------------- the tier ---------------- */

/** This window's own look at the graphics chip (once). */
export function probe() {
  if (probed) return probed;
  let renderer = '', webgl = false, slow = false;
  const give = gl => { const lose = gl && gl.getExtension('WEBGL_lose_context'); if (lose) lose.loseContext(); };   // give contexts back at once
  try {
    const c = document.createElement('canvas');
    const gl = c.getContext('webgl2') || c.getContext('webgl');
    if (gl) {
      webgl = true;
      const dbg = gl.getExtension('WEBGL_debug_renderer_info');
      renderer = String((dbg ? gl.getParameter(dbg.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER)) || '');
      give(gl);
      // the browser's own verdict, whatever the brand or name: no context "without a major performance caveat" = drawn in software
      const strict = document.createElement('canvas').getContext('webgl', { failIfMajorPerformanceCaveat: true });
      slow = !strict; give(strict);
    }
  } catch { webgl = false; }
  const software = slow || /swiftshader|basic render|llvmpipe|software|microsoft basic|warp/i.test(renderer);
  probed = { webgl, software, renderer: renderer.slice(0, 160), ok: webgl && !software };
  return probed;
}

/** Starts the engine for this window (main.js, PC) from the hello reply; returns what was decided. */
export function start(hello) {
  const installer = hello && (hello.gpu === 'yes' || hello.gpu === 'no') ? hello.gpu : 'unknown';
  const p = probe();
  const use = installer !== 'no' && p.ok;
  decided = { use, installer, name: (hello && hello.gpuName) || '', renderer: p.renderer, webgl: p.webgl, software: p.software };
  setTier(use ? 'basic' : 'none');
  listen();
  ask();
  return decided;
}
/** The older name of start() (kept for callers from before the engine). */
export const decide = start;

/** 'none' | 'basic' | 'strong' (before start(): 'basic' - a phone, or a page that has not asked yet). */
export const tier = () => tierNow || 'basic';
/** Told with the new tier whenever it changes; returns a function that stops it. */
export function onChange(fn) { tierSubs.add(fn); return () => tierSubs.delete(fn); }

function setTier(t) {
  if (t === tierNow) return;
  tierNow = t;
  limit('gpu', t === 'none' ? 'lite' : null);
  document.documentElement.dataset.gpu = t === 'none' ? 'off' : t === 'strong' ? 'strong' : 'on';
  tierSubs.forEach(fn => { try { fn(t); } catch { } });
}

/** 6.0 (WP-62): the recovery ladder's last rung - this window stops asking the chip for anything and draws with the CPU
    (a lost context, or a timed probe that was slow). Told to the pages through onChange like any tier change. */
export function stepDown(reason) {
  if (decided) { decided.use = false; decided.reason = String(reason || 'slow').slice(0, 40); }
  setTier('none');
}

/* ---------------- ask it ---------------- */

/** How many of something to draw, from the number a page uses on a normal chip. */
export function rich(n) {
  if (!(n > 0)) return 0;
  const t = tier(), lv = budget().level;
  // 'none' already asks for the lite level itself (limit('gpu')): not counted twice
  const k = (t === 'strong' ? 2.5 : t === 'none' ? .5 : 1) * (lv === 'calm' ? .35 : lv === 'lite' && t !== 'none' ? .6 : 1);
  return Math.max(1, Math.round(n * k));
}

/** The pixel ratio for a drawing canvas (cap: what the page used before, usually 2). */
export function sharpness(cap = 2) {
  const dpr = (typeof devicePixelRatio === 'number' && devicePixelRatio) || 1, t = tier();
  if (t === 'none') return 1;                                         // the CPU draws every pixel: no extra ones
  if (t === 'strong') return Math.min(Math.max(cap, 3), Math.max(dpr, 1.5));   // crisper edges, the card has room
  return Math.min(cap, dpr);
}

/** May soft-focus / depth blur be used (it is the costliest effect to draw). */
export const blur = () => tier() !== 'none' && budget().level === 'full';

/** A 2D context on the right side. opts.readBack: the page reads its pixels (toBlob / getImageData). */
export function context2d(canvas, opts = {}) {
  const readBack = !!opts.readBack;
  // with a chip the canvas stays on it (the chip filters and scales); with none, a read-back canvas is faster in memory
  return canvas.getContext('2d', { alpha: opts.alpha !== false, willReadFrequently: readBack && tier() === 'none' });
}

/** Photos being added or saved: a chip switch waits for it (pass a promise; it is returned). */
export function busyWhile(promise) { work++; const done = () => { work = Math.max(0, work - 1); }; Promise.resolve(promise).then(done, done); return promise; }

/* ---------------- the window's chip choice (Velora's own window only) ---------------- */

/** Can this page choose the chip (true only in Velora's own window). */
export const canChoose = () => !!wv();
/** The last answer from the window: { chips, listed, choice, power, using, policy } or null. */
export const graphicsNow = () => graphics;
/** Called with every answer from the window; returns a function that stops it. */
export function onGraphics(fn) { subs.add(fn); return () => subs.delete(fn); }
export function ask() { const w = wv(); if (w) try { w.postMessage({ graphics: 'get' }); } catch { } }
/** 'auto' (the recommendation), a chip id, 'windows' or 'none'. */
export function choose(choice) { const w = wv(); if (w) try { w.postMessage({ graphics: 'choose', choice }); } catch { } }

/* 7.0 hardening H3: a window restart (a chip switch) must never land in the middle of something. The page is "busy" (the window waits and
   asks again every 2 s) while photos are being saved, a box is open, a field is being typed in, and - unless the switch is urgent (the
   owner's own choice, a removed or crashed chip) - until the page has been quiet: no touch, key or wheel for 3 s when the switch saves
   the battery, for 30 s when it only moves up to a stronger chip, and then not while music plays, a slideshow runs or a photo is open
   (a stronger chip is a nicety, so it simply waits; a battery-saving switch waits for those at most 3 minutes). */
let lastInput = Date.now(), asked = 0, playerMod = null, viewerMod = null, switchGen = 0;
if (typeof addEventListener === 'function') for (const ev of ['pointerdown', 'pointermove', 'keydown', 'wheel', 'touchstart']) addEventListener(ev, () => { lastInput = Date.now(); }, { passive: true, capture: true });
const musicOn = () => { try { return !!(playerMod && playerMod.isOn()); } catch { return false; } };
const photoOpen = () => { try { return /\/reel\//.test(location.hash) || !!(viewerMod && viewerMod.isOpen()); } catch { return false; } };
export function busyNow(sw = {}) {
  if (work > 0) return true;
  // a box that is open (maybe a password being typed) is waited for up to a minute
  if (document.querySelector('.scrim')) { if (!dialogSince) dialogSince = Date.now(); if (Date.now() - dialogSince < 60000) return true; } else dialogSince = 0;
  if (sw.urgent) return false;
  const a = document.activeElement, typing = a && (a.tagName === 'TEXTAREA' || (a.tagName === 'INPUT' && /^(text|search|password|email|number|url|tel)$/i.test(a.type || 'text')));
  if (typing && Date.now() - lastInput < 60000) return true;
  const quiet = sw.weaker ? 3000 : 30000;
  if (Date.now() - lastInput < quiet) return true;
  if (!asked) asked = Date.now();
  if (sw.weaker && Date.now() - asked > 180000) return false;               // the battery matters more after 3 minutes
  return musicOn() || photoOpen();
}

function listen() {
  const w = wv();
  if (!w || listening) return;
  listening = true;
  w.addEventListener('message', e => {
    const d = e && e.data;
    if (!d || typeof d !== 'object') return;
    if (d.graphics && typeof d.graphics === 'object') {
      graphics = d.graphics;
      const u = graphics.using || {};
      if (decided && decided.use) setTier(u.mode === 'none' ? 'none' : u.strong ? 'strong' : 'basic');
      // GPU policy E1 (core/GpuPolicy.cs): laptop battery at 20% or less -> lighter effects, 10% or less -> calm
      const fx = graphics.power && graphics.power.effects;
      limit('pc-battery', fx === 'lite' || fx === 'calm' ? fx : null);
      subs.forEach(fn => { try { fn(graphics); } catch { } });
    }
    if (d.graphicsCancel) {                                                  // the wish went away again (the charger came back): nothing to switch
      switchGen++; asked = 0; document.documentElement.classList.remove('gpu-switching');
    }
    if (d.graphicsSwitch) {
      const sw = d.graphicsSwitch, gen = ++switchGen; asked = 0;
      import('../sound/player.js').then(m => { playerMod = m; }).catch(() => { });
      import('../gallery/viewer.js').then(m => { viewerMod = m; }).catch(() => { });
      const tick = () => {
        if (gen !== switchGen) return;                                       // cancelled, or a newer switch took over
        if (busyNow(sw)) { try { w.postMessage({ graphics: 'busy' }); } catch { } setTimeout(tick, 2000); return; }
        document.documentElement.classList.add('gpu-switching');            // a soft fade; the window comes back on the same page
        // if the window never restarts (it was cancelled in the last moment), the fade must not stay: it is lifted after 12 s
        setTimeout(() => { if (gen === switchGen) { try { w.postMessage({ graphics: 'ready' }); } catch { } } }, 420);
        setTimeout(() => { if (gen === switchGen) document.documentElement.classList.remove('gpu-switching'); }, 12000);
      };
      setTimeout(tick, 300);
    }
  });
}

/* ---------------- for Settings and the tests ---------------- */

/** What start() decided (null before). */
export function status() { return decided; }

/** One line for Settings. */
export function describe() {
  const d = decided;
  if (!d) return 'Not checked yet.';
  if (d.use) return 'In use for drawing (glass, page turns, animations)' + (graphics && graphics.using && graphics.using.chip ? ': ' + graphics.using.chip : d.name ? ': ' + d.name : d.renderer ? ': ' + d.renderer : '') + '. Photo copies are made by the CPU, which is faster for them.';
  if (d.installer === 'no') return 'None usable was found when Velora was installed, so the window draws with the CPU and uses lighter effects.';
  return 'This window could not use a graphics chip' + (d.software ? ' (software drawing only)' : '') + ', so it uses lighter effects.';
}
