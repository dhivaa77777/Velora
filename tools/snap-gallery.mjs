// Velora - tools/snap-gallery.mjs: screenshots of the gallery pages on the dev server's SAMPLE photos (laptop + phone sized)
// into docs/gallery-4.3/.   node --experimental-websocket tools/snap-gallery.mjs [http://127.0.0.1:8790]
import { mkdirSync } from 'node:fs';
import { launch, sleep } from '../tests/ui/cdp.mjs';

const BASE = process.argv[2] || 'http://127.0.0.1:8790';
const OUT = new URL('../docs/gallery-4.3/', import.meta.url);
mkdirSync(OUT, { recursive: true });
const file = n => new URL(n, OUT).pathname.replace(/^\/([A-Za-z]:)/, '$1');

async function session(opts) {
  const b = await launch(opts);
  await b.go(BASE + '/', 1500);
  await b.eval(`document.querySelector('.enter button').click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
  await b.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`); await sleep(500);   // start from a known state
  await b.eval(`location.hash = '#/vault'`); await sleep(600);
  await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open')).click()`);
  for (let i = 0; i < 60; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse')`)) break; }
  return b;
}
const lap = await session({ width: 1536, height: 864 });
for (const [n, hash, wait] of [['laptop-swipe', '#/gallery/deck', 1800], ['laptop-orbit', '#/gallery/orbit', 2500], ['laptop-menu', '#/gallery', 2000]]) {
  await lap.eval(`location.hash = '${hash}'`); await sleep(wait); await lap.shot(file(n + '.png'));
}
await lap.eval(`location.hash = '#/gallery/reel/*'`); await sleep(1800);
for (const v of ['cinema', 'polaroid', 'duo']) { await lap.eval(`document.querySelector('.r-styles [data-v="${v}"]').click()`); await sleep(2200); await lap.shot(file('laptop-slideshow-' + v + '.png')); }
await lap.eval(`location.hash = '#/gallery/deck'`); await sleep(1500);
await lap.eval(`document.querySelector('.deck-btn.open').click()`); await sleep(1500); await lap.shot(file('laptop-viewer.png'));
await lap.close();
// phone width (the laptop page at 420 x 915: layout only - the real phone door is checked by tests/ui/phone.mjs)
const ph = await session({ width: 420, height: 915, mobile: true });
for (const [n, hash, wait] of [['phone-swipe', '#/gallery/deck', 1800], ['phone-orbit', '#/gallery/orbit', 2500]]) {
  await ph.eval(`location.hash = '${hash}'`); await sleep(wait); await ph.shot(file(n + '.png'));
}
await ph.eval(`location.hash = '#/gallery/reel/*'`); await sleep(1800);
for (const v of ['polaroid', 'duo']) { await ph.eval(`document.querySelector('.r-styles [data-v="${v}"]').click()`); await sleep(2200); await ph.shot(file('phone-slideshow-' + v + '.png')); }
await ph.close();
console.log('done');
process.exit(0);
