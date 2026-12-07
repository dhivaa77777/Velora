// Velora - tests/ui/scale.mjs: the Canvas and the Spectrum on a BIG scratch library (10,000+ photos in %TEMP%): timings, CPU, screenshots.
//   node --experimental-websocket tests/ui/scale.mjs <outdir>
import { launch, sleep } from './cdp.mjs';
import { mkdirSync } from 'node:fs';
const out = process.argv[2] || '.'; mkdirSync(out, { recursive: true });
const b = await launch({ width: 1440, height: 900 });
const metrics = async () => Object.fromEntries((await b.send('Performance.getMetrics')).metrics.map(m => [m.name, m.value]));
try {
  await b.go('http://127.0.0.1:8790/', 1500);
  await b.send('Performance.enable');
  await b.eval(`document.querySelector('.enter button').click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
  await b.eval(`location.hash = '#/vault'`); await sleep(600);
  const t0 = Date.now();
  await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open'))?.click()`);
  for (let i = 0; i < 1200; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse')`)) break; }
  console.log('library opened after', ((Date.now() - t0) / 1000).toFixed(1), 's; photos in gallery:', await b.eval(`import('/app/js/gallery/lib.js').then(l => l.S.muses.reduce((s, m) => s + m.photos.length, 0))`));
  for (const mode of ['people', 'time', 'colour']) {
    await b.eval(`localStorage.setItem('velora.prefs', JSON.stringify({ canvas_layout: '${mode}' })); location.hash = '#/gallery'`); await sleep(600);
    const t1 = Date.now(); await b.eval(`location.hash = '#/gallery/canvas'`);
    for (let i = 0; i < 200; i++) { await sleep(100); if (await b.eval(`!!document.querySelector('canvas.cv')?.__velora?.count()`)) break; }
    const ms = Date.now() - t1; await sleep(2500);
    const info = await b.eval(`(() => { const c = document.querySelector('canvas.cv').__velora; return { islands: c.world.islands.length, cards: c.cards().length, drawn: c.count() }; })()`);
    const m0 = await metrics(); await b.eval(`(() => { const c = document.querySelector('canvas.cv').__velora; let k = 0; const f = () => { c.view.x += 40 * Math.sin(k / 20); c.view.y += 20 * Math.cos(k / 25); c.draw(); if (++k < 300) requestAnimationFrame(f); }; f(); })()`); await sleep(5200);
    const m1 = await metrics();
    console.log(mode.padEnd(7), 'canvas ready in', ms, 'ms;', JSON.stringify(info), ' panning main-thread', ((m1.TaskDuration - m0.TaskDuration) / 5.2 * 100).toFixed(0) + '% of one core');
    await b.shot(out + '/canvas-' + mode + '.png');
  }
  await b.eval(`location.hash = '#/gallery'`); await sleep(500);
  const t2 = Date.now(); await b.eval(`location.hash = '#/gallery/spectrum'`);
  for (let i = 0; i < 200; i++) { await sleep(100); if (await b.eval(`(document.querySelector('.sp-room')?.__velora?.tiles().length || 0) > 5`)) break; }
  console.log('spectrum ready in', Date.now() - t2, 'ms; tiles', await b.eval(`document.querySelector('.sp-room').__velora.tiles().length`));
  await sleep(2500); await b.shot(out + '/spectrum-rainbow.png');
  const t3 = Date.now(); await b.eval(`document.querySelector('.sp-room').__velora.setHue(215)`); await sleep(1800); console.log('spectrum re-gathered after setHue in <', Date.now() - t3, 'ms'); await b.shot(out + '/spectrum-blue.png');
  await b.eval(`(() => { const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); p.theme = 'light'; localStorage.setItem('velora.prefs', JSON.stringify(p)); document.documentElement.dataset.theme = 'light'; })()`); await sleep(1000); await b.shot(out + '/spectrum-blue-light.png');
  await b.eval(`location.hash = '#/gallery/canvas'`); await sleep(3000); await b.shot(out + '/canvas-colour-light.png');
} finally { await b.close(); }
process.exit(0);
