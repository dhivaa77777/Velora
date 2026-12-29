/* Velora - sw.js: makes Velora installable and lets the app frame open while the laptop is out of reach (it then says
   so). It keeps ONLY the app's own code, styles, icons and font - never a photo, a folder name, or any /api answer. */
const SHELL = 'velora-shell-v55';
const FONT = '/app/fonts/roboto-flex-v1.woff';
const FILES = ['/', '/app/css/tokens.css', '/app/css/app.css', '/app/css/vault.css', '/app/css/gallery.css', '/app/css/music.css', '/app/css/live.css', '/app/css/book.css', '/app/css/terra.css', '/app/css/atelier.css', '/app/css/people.css', '/app/css/shell.css', '/app/css/v6.css', '/app/css/v62.css', '/app/css/beam.css', '/app/css/ios.css', '/app/css/connect.css', '/app/js/main.js',
  '/app/js/core/dom.js', '/app/js/core/api.js', '/app/js/core/store.js', '/app/js/core/env.js', '/app/js/core/appupdate.js', '/app/js/core/appfloat.js', '/app/js/core/platforms/app.js', '/app/js/core/ui.js', '/app/js/core/typepw.js', '/app/js/core/format.js', '/app/js/core/router.js', '/app/js/core/keys.js', '/app/js/core/install.js', '/app/js/core/platform.js', '/app/js/core/platforms/android.js', '/app/js/core/platforms/ios.js', '/app/js/core/platforms/other.js',
  '/app/js/core/prefs.js', '/app/js/core/lifecycle.js', '/app/js/core/tasks.js', '/app/js/core/diagnostics.js', '/app/js/core/resources.js', '/app/js/core/phone-assist.js', '/app/js/core/theme.js', '/app/js/core/dialogs.js', '/app/js/core/lock.js', '/app/js/core/glance.js', '/app/js/core/images.js', '/app/js/core/features.js', '/app/js/core/speed.js', '/app/js/core/beam.js', '/app/js/core/beam-banner.js', '/app/js/core/homecheck.js', '/app/js/core/effects.js', '/app/js/gallery/modes.js', '/app/js/core/scanner.js', '/app/js/views/settings/places.js', '/app/js/core/places.js', '/app/js/views/connect.js', '/app/js/lib/qrread.js', '/app/js/lib/veloralink.js',
  '/app/css/theme/base-dark.css', '/app/css/theme/base-light.css', '/app/css/theme/addon-glacier.css', '/app/css/theme/addon-neon.css', '/app/css/theme/mix.css', '/app/css/theme/fx.css', '/app/css/theme/accent.css',
  '/app/js/lib/qr.js', '/app/icons/mark-locked.svg', '/app/icons/mark-open.svg', '/app/icons/mark-light.svg', '/app/icons/icon-192.png', FONT];

// When the laptop cannot be reached a request would hang for a minute (a blank screen): wait 3.5 s, then use the kept copy.
const WAIT = 3500;
const withTimeout = (p, ms) => new Promise((ok, bad) => { const t = setTimeout(() => bad(new Error('slow')), ms); p.then(r => { clearTimeout(t); ok(r); }, e => { clearTimeout(t); bad(e); }); });

// Shown when the app has never been kept on this phone and the laptop cannot be reached (plain page, tries again by itself).
const NOT_CONNECTED = '<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="color-scheme" content="dark">' +
  '<meta http-equiv="refresh" content="6"><title>Velora</title></head><body style="margin:0;min-height:100vh;display:grid;place-items:center;background:#0b0910;color:#f5f2fb;font-family:system-ui,sans-serif;text-align:center;padding:24px">' +
  '<div><h1 style="letter-spacing:.12em;font-weight:300">Not connected to your laptop</h1><p style="max-width:34ch;margin:12px auto;line-height:1.5;opacity:.8">This phone and your laptop are not connected right now, so Velora is not available. ' +
  'Turn on the hotspot, connect the laptop to it, and make sure Velora is running on the laptop. This page checks again by itself.</p>' +
  '<p style="max-width:34ch;margin:18px auto;line-height:1.5;opacity:.65;font-size:.9em">Still stuck? The hotspot gives the laptop a new address each time. On the laptop open Velora → Devices and scan the Reconnect code with the phone\'s camera.</p></div></body></html>';

self.addEventListener('install', e => { e.waitUntil(caches.open(SHELL).then(c => c.addAll(FILES)).then(() => self.skipWaiting())); });
self.addEventListener('activate', e => {
  e.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k !== SHELL).map(k => caches.delete(k)))).then(() => self.clients.claim()));
});
self.addEventListener('fetch', e => {
  const u = new URL(e.request.url);
  if (e.request.method !== 'GET' || u.origin !== location.origin) return;
  // the font never changes under its name: the kept copy first (downloaded once, then never again over the hotspot)
  if (u.pathname.startsWith('/app/fonts/')) {
    e.respondWith(caches.match(u.pathname).then(hit => hit || fetch(e.request).then(r => { if (r.ok) { const copy = r.clone(); caches.open(SHELL).then(c => c.put(u.pathname, copy)); } return r; })));
    return;
  }
  const shell = u.pathname === '/' || (u.pathname.startsWith('/app/') && /\.(js|css|svg|png)$/.test(u.pathname));
  if (!shell) return;                                   // everything else always goes to Velora (and is never kept)
  // network first: a running Velora always gives the newest app; the copy is only for when it cannot be reached (or is too slow)
  e.respondWith(withTimeout(fetch(e.request), WAIT).then(r => {
    if (r.ok) { const copy = r.clone(); caches.open(SHELL).then(c => c.put(u.pathname === '/' ? '/' : e.request, copy)); }
    return r;
  }).catch(() => caches.match(u.pathname === '/' ? '/' : e.request).then(hit => hit || (e.request.mode === 'navigate'
    ? new Response(NOT_CONNECTED, { status: 200, headers: { 'Content-Type': 'text/html; charset=utf-8' } })
    : Response.error()))));
});
