// Velora - tests/ui/snap-canvas.mjs: one screenshot of the Canvas (dev server, sample photos only).  node --experimental-websocket tests/ui/snap-canvas.mjs <out.png>
import { launch, sleep } from './cdp.mjs';
const BASE = 'http://127.0.0.1:8790', out = process.argv[2] || 'canvas.png';
const b = await launch({ width: 1440, height: 900 });
await b.go(BASE + '/', 1500);
await b.eval(`document.querySelector('.enter button').click()`);
for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
await b.eval(`location.hash = '#/vault'`); await sleep(500);
await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open')).click()`);
for (let i = 0; i < 80; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse')`)) break; }
await b.eval(`location.hash = '#/gallery/canvas'`); await sleep(3500);
await b.shot(out);
await b.eval(`(() => { const c = document.querySelector('canvas.cv').__velora, i = c.world.islands[1], it = i.rows[0].items[0]; c.zoomTo(it.x + it.w * 2, it.y + it.h, 1.2); })()`); await sleep(3000);
await b.shot(out.replace('.png', '-zoom.png'));
process.exit(0);
