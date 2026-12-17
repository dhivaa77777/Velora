// Velora - tests/ui/snap-master.mjs: a picture of Settings > Security & backup > Velora master password (dev server, made-up data).  node --experimental-websocket tests/ui/snap-master.mjs <out.png>
import { launch, sleep } from './cdp.mjs';
const b = await launch({ width: 1440, height: 900 });
await b.go('http://127.0.0.1:8790/', 1500);
await b.eval(`document.querySelector('.enter button').click()`);
for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
await b.eval(`location.hash = '#/settings/security'`); await sleep(1500);
await b.shot(process.argv[2] || 'master.png');
process.exit(0);
