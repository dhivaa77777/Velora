// Velora - tools/snap-phone.mjs: pictures of Velora on a simulated PHONE (390 x 844, touch, Android) through the real encrypted phone door
// of the dev server (sample photos only). The phone pairs by itself (the dev host says yes).
//   node --experimental-websocket tools/snap-phone.mjs [outDir] [theme: dark|light] [glacier: on|off]
import { readFileSync, mkdirSync } from 'node:fs';
import { launch, sleep } from '../tests/ui/cdp.mjs';

const BASE = process.env.VELORA_BASE || 'http://127.0.0.1:8790';
const out = process.argv[2] || 'phone-snaps', theme = process.argv[3] || 'dark', glacier = process.argv[4] || 'on';
mkdirSync(out, { recursive: true });
const PHONE = 'https://127.0.0.1:' + (+new URL(BASE).port + 6);

const lap = await launch({ width: 1200, height: 800 });
await lap.go(BASE + '/', 1500);
await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
// open one folder on the laptop and share it with phones (the dev sample: Aespa)
await lap.eval(`fetch('/api/v1/status').then(r => r.json())`);

const p = await launch({ width: 390, height: 844, mobile: true, args: ['--ignore-certificate-errors', '--autoplay-policy=no-user-gesture-required'] });
const link = readFileSync(new URL('./.dev-pair.txt', import.meta.url), 'utf8').trim();
await p.go(link, 2500);
await p.eval(`[...document.querySelectorAll('button')].find(b => /Pair this phone/.test(b.textContent)).click()`);
for (let i = 0; i < 40; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.shell')`)) break; }
await p.eval(`localStorage.setItem('velora.prefs', JSON.stringify({ theme: '${theme}', glacier: '${glacier}', view_wall: 'on' })); location.reload()`); await sleep(2500);
const shot = async (name, hash, pre) => {
  if (hash) { await p.eval(`location.hash = '${hash}'`); await sleep(1300); }
  if (pre) { await p.eval(pre); await sleep(900); }
  await p.eval(`document.querySelectorAll('.veiled').forEach(e => e.classList.remove('veiled'))`);
  await p.shot(out + '/' + name + '.png'); console.log('  ' + name);
};
await shot('1-gallery', '#/gallery');
await shot('2-wall', '#/gallery/wall');
await shot('3-spectrum', '#/gallery/spectrum');
await p.eval(`location.hash = '#/gallery'`); await sleep(900);
await shot('4-muse', null, `document.querySelector('.mgrid .muse').click()`);
await shot('5-viewer', null, `document.querySelector('.gm').click()`);
await p.eval(`history.back()`); await sleep(700);
await shot('6-settings', '#/settings');
await p.eval(`window.scrollTo(0, document.body.scrollHeight)`); await sleep(400);
await shot('7-settings-bottom');
await shot('8-music-panel', '#/gallery', `document.querySelector('.md-open').click()`);
await p.close(); await lap.close();
