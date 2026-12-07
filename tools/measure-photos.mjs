// Velora - tools/measure-photos.mjs (5.0 groundwork): measures how photos load and how smooth the pages are on a SIMULATED PHONE
// (390 x 844, CPU slowed 4x, a hotspot-like link) through the dev https door. Read-only: it changes nothing in the app.
//   node --experimental-websocket tools/measure-photos.mjs <label>      -> docs/benchmarks/<label>.json + a table
// Needs the dev server (tools/dev-server.ps1, port 8790) started clean. Made-up sample photos only (%TEMP%\velora-dev-gallery).
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
import { launch, sleep } from '../tests/ui/cdp.mjs';

const BASE = process.env.VELORA_BASE || 'http://127.0.0.1:8790';
const label = process.argv[2] || 'run';
const WINDOW = +(process.env.VELORA_WINDOW || 8000);           // ms each page is watched
const LINK = { offline: false, latency: 30, downloadThroughput: 2.5e6, uploadThroughput: 1e6 };   // ~20 Mbit/s, 30 ms: a phone hotspot
const CPU = 4;
const PHOTO = /\/(t|g|m|l|o)\/([0-9a-f]{12})$/;

const lap = await launch({ width: 1200, height: 800 });
const p = await launch({ width: 390, height: 844, mobile: true, args: ['--ignore-certificate-errors', '--mute-audio'] });
try {
  await lap.go(BASE + '/', 1500);
  await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
  const link = readFileSync(new URL('./.dev-pair.txt', import.meta.url), 'utf8').trim();
  await p.go(link, 2500);
  await p.eval(`[...document.querySelectorAll('button')].find(b => /Pair this phone/.test(b.textContent)).click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.shell')`)) break; }
  await p.eval(`localStorage.setItem('velora.prefs', JSON.stringify({ theme: 'dark' })); location.reload()`); await sleep(2500);
  await lap.eval(`location.hash = '#/devices'`); await sleep(1200);
  await lap.eval(`(() => { const s = document.querySelector('[aria-label="Show Aespa on phones"]'); if (s && s.getAttribute('aria-checked') !== 'true') s.click(); })()`); await sleep(900);
  await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
  for (let i = 0; i < 40 && !await p.eval(`!!document.querySelector('.mgrid .muse') || [...document.querySelectorAll('.fcard')].some(c => c.textContent.includes('Aespa'))`); i++) { await p.eval(`location.reload()`); await sleep(2500); }
  await p.eval(`(() => { const c = [...document.querySelectorAll('.fcard')].find(c => c.textContent.includes('Aespa')); if (c) c.querySelector('button').click(); })()`);
  for (let i = 0; i < 80; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.mgrid .muse img')`)) break; }

  // a muse page address (the first person that is not the Contact Sheet)
  const museRef = await p.eval(`import('/app/js/gallery/lib.js').then(m => { const x = m.S.muses.find(u => !m.isSheet(u)); return x ? m.ref(x.name) : '' })`);
  const photoCount = await p.eval(`import('/app/js/gallery/lib.js').then(m => m.S.byKey.size)`);

  await p.send('Network.enable');
  await p.send('Network.emulateNetworkConditions', LINK);
  await p.send('Emulation.setCPUThrottlingRate', { rate: CPU });

  // frame + long-task recorder inside the page (survives hash changes: same document)
  await p.eval(`(() => { if (window.__vm) return; const vm = window.__vm = { f: [], lt: 0, on: false };
    const loop = t => { if (vm.on) vm.f.push(t); requestAnimationFrame(loop); }; requestAnimationFrame(loop);
    try { new PerformanceObserver(l => { if (vm.on) for (const e of l.getEntries()) vm.lt += e.duration; }).observe({ type: 'longtask', buffered: false }); } catch { } })()`);

  const pages = [['home', '#/gallery'], ['muse', '#/gallery/muse/' + museRef], ['moments', '#/gallery/moments'], ['swipe', '#/gallery/deck'], ['feed', '#/gallery/feed'],
    ['timeline', '#/gallery/timeline'], ['wall', '#/gallery/wall'], ['pulse', '#/gallery/pulse'], ['tunnel', '#/gallery/tunnel'], ['bubbles', '#/gallery/bubbles'],
    ['sky', '#/gallery/sky'], ['compare', '#/gallery/compare'], ['home-again', '#/gallery']];
  const results = [];
  let clock = null;                                   // CDP monotonic seconds -> wall ms
  for (const [name, hash] of pages) {
    const from = p.events.length;
    await p.eval(`window.__vm.f = []; window.__vm.lt = 0; window.__vm.on = true`);
    const t0 = Date.now();
    await p.eval(`location.hash = ${JSON.stringify(hash)}`);
    // poll until the photos that are on screen have arrived (DOM pages) or the window ends
    let visibleReady = null;
    while (Date.now() - t0 < WINDOW) {
      await sleep(150);
      if (visibleReady == null) {
        const ok = await p.eval(`(() => { const vis = [...document.images].filter(i => /\\/(t|g|m|l|o)\\/[0-9a-f]{12}$/.test(i.dataset.src || i.currentSrc || i.src)).filter(i => { const r = i.getBoundingClientRect(); return r.width > 4 && r.height > 4 && r.bottom > 0 && r.top < innerHeight && r.right > 0 && r.left < innerWidth; });
          return vis.length > 0 && vis.every(i => i.complete && i.naturalWidth > 0) })()`).catch(() => false);
        if (ok) visibleReady = Date.now() - t0;
      }
    }
    const fr = await p.eval(`(() => { const vm = window.__vm; vm.on = false; const f = vm.f, d = []; for (let i = 1; i < f.length; i++) d.push(f[i] - f[i - 1]); d.sort((a, b) => a - b);
      return { frames: f.length, span: f.length > 1 ? f[f.length - 1] - f[0] : 0, p95: d.length ? d[Math.floor(d.length * .95)] : 0, longTask: Math.round(vm.lt) } })()`);
    const ev = p.events.slice(from);
    const reqs = new Map(); let firstDone = null, bytes = 0, cancelled = 0, failed = 0;
    for (const e of ev) {
      if (e.method === 'Network.requestWillBeSent') {
        if (!clock) clock = e.params.wallTime * 1000 - e.params.timestamp * 1000;
        const m = PHOTO.exec(new URL(e.params.request.url).pathname); if (m) reqs.set(e.params.requestId, { tier: m[1], key: m[2], url: m[0] });
      } else if (e.method === 'Network.loadingFinished' && reqs.has(e.params.requestId)) {
        const r = reqs.get(e.params.requestId); r.done = true; bytes += e.params.encodedDataLength;
        const at = clock ? e.params.timestamp * 1000 + clock - t0 : null; if (at != null && (firstDone == null || at < firstDone)) firstDone = at;
      } else if (e.method === 'Network.loadingFailed' && reqs.has(e.params.requestId)) { if (e.params.canceled) cancelled++; else failed++; }
    }
    // requests started on the PREVIOUS page that were still finishing on this one (work nobody needs any more)
    const prevIds = new Set(results.length ? results[results.length - 1]._ids : []);
    let carried = 0; for (const e of ev) if (e.method === 'Network.loadingFinished' && prevIds.has(e.params.requestId) && !reqs.has(e.params.requestId)) carried++;
    const urls = [...reqs.values()].map(r => r.url), sameUrl = urls.length - new Set(urls).size;
    const tiersPerKey = new Map(); for (const r of reqs.values()) { if (!tiersPerKey.has(r.key)) tiersPerKey.set(r.key, new Set()); tiersPerKey.get(r.key).add(r.tier); }
    const multiTier = [...tiersPerKey.values()].filter(s => s.size > 1).length;
    const fps = fr.span > 0 ? Math.round((fr.frames - 1) / (fr.span / 1000)) : 0;
    const row = { page: name, photoRequests: reqs.size, mb: +(bytes / 1048576).toFixed(2), firstPhotoMs: firstDone == null ? null : Math.round(firstDone), visibleReadyMs: visibleReady,
      sameUrlTwice: sameUrl, photosAtSeveralSizes: multiTier, cancelled, failed, carriedFromLastPage: carried, fps, p95FrameMs: Math.round(fr.p95), longTaskMs: fr.longTask, _ids: [...reqs.keys()] };
    results.push(row);
    console.log(`  ${name.padEnd(11)} req ${String(row.photoRequests).padStart(3)}  ${String(row.mb).padStart(5)} MB  first ${String(row.firstPhotoMs ?? '-').padStart(5)} ms  visible ${String(row.visibleReadyMs ?? '-').padStart(5)} ms  dup ${row.sameUrlTwice}/${row.photosAtSeveralSizes}  carried ${row.carriedFromLastPage}  fps ${String(fps).padStart(2)}  p95 ${row.p95FrameMs} ms  long ${row.longTaskMs} ms`);
  }
  const out = { label, when: new Date().toISOString(), device: '390x844 phone, dpr 3, CPU 4x slower, link 20 Mbit/s 30 ms', windowMs: WINDOW, samplePhotos: photoCount,
    pages: results.map(({ _ids, ...r }) => r), errors: p.errors().filter(e => !/favicon/.test(e)) };
  const sum = k => out.pages.reduce((a, r) => a + (r[k] || 0), 0);
  out.totals = { photoRequests: sum('photoRequests'), mb: +sum('mb').toFixed(2), sameUrlTwice: sum('sameUrlTwice'), photosAtSeveralSizes: sum('photosAtSeveralSizes'), carriedFromLastPage: sum('carriedFromLastPage'), longTaskMs: sum('longTaskMs') };
  const dir = new URL('../docs/benchmarks/', import.meta.url); mkdirSync(dir, { recursive: true });
  writeFileSync(new URL(label + '.json', dir), JSON.stringify(out, null, 2));
  console.log('totals: ' + JSON.stringify(out.totals) + '\nerrors: ' + out.errors.length + '\nsaved docs/benchmarks/' + label + '.json');
} finally { await p.close(); await lap.close(); }
