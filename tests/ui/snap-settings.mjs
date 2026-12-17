// Velora - tests/ui/snap-settings.mjs: pictures of the regrouped Settings (6 groups + tabs) and the People info page.
//   node --experimental-websocket tests/ui/snap-settings.mjs <out-prefix> [width height]      (dev server on 8790, sample photos only)
import { launch, sleep } from './cdp.mjs';
const out = process.argv[2] || 'st', W = +process.argv[3] || 1500, H = +process.argv[4] || 850;
const b = await launch({ width: W, height: H });
await b.go('http://127.0.0.1:8790/', 1500);
await b.eval(`document.querySelector('.enter button').click()`);
for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
for (const r of ['gallery', 'network', 'about', 'people']) { await b.eval(`location.hash = '#/settings/${r}'`); await sleep(1500); await b.shot(out + '-' + r + '.png'); }
process.exit(0);
