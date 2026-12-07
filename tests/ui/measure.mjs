// Velora - tests/ui/measure.mjs: how much CPU / memory the web app takes (dev server, sample photos, muted test browser).
import { launch, sleep } from './cdp.mjs';
import { execFileSync } from 'node:child_process';
const BASE = 'http://127.0.0.1:8790';
const b = await launch({ width: 1440, height: 900, args: ['--autoplay-policy=no-user-gesture-required'] });
const metrics = async () => Object.fromEntries((await b.send('Performance.getMetrics')).metrics.map(m => [m.name, m.value]));
const edgeMB = () => { try { return +execFileSync('powershell', ['-NoProfile', '-Command', "(Get-CimInstance Win32_Process -Filter \"Name='msedge.exe'\" | Where-Object { $_.CommandLine -like '*velora-ui-*' } | ForEach-Object { (Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue).WorkingSet64 } | Measure-Object -Sum).Sum / 1MB"]).toString().trim(); } catch { return NaN; } };
try {
  console.log('start');
  await b.go(BASE + '/', 1200);
  await b.eval(`document.querySelector('.enter button').click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
  await b.eval(`location.hash = '#/vault'`); await sleep(500);
  const tOpen = Date.now();
  await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open'))?.click()`);
  for (let i = 0; i < 480; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse')`)) break; }
  console.log('library opened and first page shown after ' + ((Date.now() - tOpen) / 1000).toFixed(1) + ' s; photos: ' + await b.eval(`document.querySelector('.g-count, .kicker')?.textContent || ''`));
  await b.send('Performance.enable'); console.log('opened');
  const scen = async (name, hash, act) => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(600); await b.eval(`location.hash = '${hash}'`); await sleep(3500);
    if (act) await act();
    const m0 = await metrics(), t0 = Date.now(); await sleep(8000); const m1 = await metrics(), s = (Date.now() - t0) / 1000;
    const cpu = (m1.TaskDuration - m0.TaskDuration) / s * 100;            // % of ONE core the page's main thread worked
    console.log(name.padEnd(34), 'main-thread CPU ' + cpu.toFixed(1).padStart(5) + '% of one core (' + (cpu / 12).toFixed(1) + '% of the whole CPU)   JS heap ' + (m1.JSHeapUsedSize / 1048576).toFixed(0) + ' MB   all browser processes ' + edgeMB().toFixed(0) + ' MB');
  };
  const first = process.argv[2] === 'music';
  if (!first) {
  await scen('Gallery home (idle)', '#/gallery');
  await scen('Wall (photos moving)', '#/gallery/wall');
  await scen('Canvas (idle)', '#/gallery/canvas');
  await scen('Canvas (panning)', '#/gallery/canvas', async () => { await b.eval(`(() => { const c = document.querySelector('canvas.cv').__velora; let k = 0; const f = () => { c.view.x += 6 * Math.sin(k / 20); c.view.y += 3 * Math.cos(k / 25); c.draw(); if (++k < 600) requestAnimationFrame(f); }; f(); })()`); });
  await scen('Swipe', '#/gallery/deck');
  await scen('Canvas tour (zooming in on 8 people)', '#/gallery/canvas', async () => { await b.eval(`(async () => { const c = document.querySelector('canvas.cv').__velora; const isl = c.world.islands; for (let k = 0; k < 8; k++) { const i = isl[(k * 3) % isl.length], it = i.rows[0].items[0]; c.zoomTo(it.x + it.w * 2, it.y + it.h, 1.1); await new Promise(r => setTimeout(r, 900)); } })()`); await sleep(7500); });
  }
  await scen('Music playing (lo-fi, muted)', '#/gallery', async () => { const t0 = Date.now(); await b.eval(`import('/app/js/sound/player.js').then(p => { window.__p = p; p.toggle(); return 1; })`);
    let up = 0; for (let i = 0; i < 160; i++) { await sleep(250); if (await b.eval(`!!(window.__p && window.__p.st.playing && !window.__p.st.loading)`)) { up = (Date.now() - t0) / 1000; break; } }
    console.log('   first song ready after ' + up + ' s'); });
} finally { await b.close(); }
process.exit(0);
