// Velora - tools/snap-live.mjs: pictures (and the console errors) of the new gallery pages (4.5.5) on a simulated PHONE (390 x 844) through the dev https door.
//   node --experimental-websocket tools/snap-live.mjs [outDir]
import { readFileSync, mkdirSync } from 'node:fs';
import { launch, sleep } from '../tests/ui/cdp.mjs';

const BASE = process.env.VELORA_BASE || 'http://127.0.0.1:8790';
const out = process.argv[2] || 'live-snaps';
mkdirSync(out, { recursive: true });

const lap = await launch({ width: 1200, height: 800 });
await lap.go(BASE + '/', 1500);
await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);

const p = await launch({ width: 390, height: 844, mobile: true, args: ['--ignore-certificate-errors', '--autoplay-policy=no-user-gesture-required', '--mute-audio'] });
const link = readFileSync(new URL('./.dev-pair.txt', import.meta.url), 'utf8').trim();
await p.go(link, 2500);
await p.eval(`[...document.querySelectorAll('button')].find(b => /Pair this phone/.test(b.textContent)).click()`);
for (let i = 0; i < 40; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.shell')`)) break; }
await p.eval(`localStorage.setItem('velora.prefs', JSON.stringify({ theme: 'dark', glacier: 'on' })); location.reload()`); await sleep(2500);
// the laptop shows Aespa on phones (the real switch), then the phone opens it
await lap.eval(`location.hash = '#/devices'`); await sleep(1200);
await lap.eval(`(() => { const s = document.querySelector('[aria-label="Show Aespa on phones"]'); if (s && s.getAttribute('aria-checked') !== 'true') s.click(); })()`); await sleep(900);
await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
for (let i = 0; i < 40 && !await p.eval(`!!document.querySelector('.mgrid .muse') || [...document.querySelectorAll('.fcard')].some(c => c.textContent.includes('Aespa'))`); i++) { await p.eval(`location.reload()`); await sleep(2500); }
await p.eval(`(() => { const c = [...document.querySelectorAll('.fcard')].find(c => c.textContent.includes('Aespa')); if (c) c.querySelector('button').click(); })()`);
for (let i = 0; i < 80; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.mgrid .muse img')`)) break; }
const shot = async (name, hash, pre, wait = 1500) => {
  if (hash) { await p.eval(`location.hash = '${hash}'`); await sleep(wait); }
  if (pre) { await p.eval(pre); await sleep(900); }
  await p.eval(`document.querySelectorAll('.veiled').forEach(e => e.classList.remove('veiled'))`);
  await p.shot(out + '/' + name + '.png'); console.log('  ' + name + '  errors so far: ' + p.errors().length);
};
await shot('1-tabs', '#/gallery');
await shot('2-moments', '#/gallery/moments');
await shot('3-moments-warm', null, `document.querySelector('[data-mood=warm]').click()`);
await shot('4-pulse', '#/gallery/pulse', null, 2200);
await shot('5-tunnel', '#/gallery/tunnel', null, 2500);
await shot('6-bubbles', '#/gallery/bubbles', null, 2500);
await shot('7-bubble-pop', null, `document.querySelector('.bb').click()`);
await shot('8-sky', '#/gallery/sky', null, 2000);
await shot('9-sky-in', null, `(() => { const c = document.querySelector('.lv-canvas'), r = c.getBoundingClientRect(); const ev = t => new PointerEvent(t, { clientX: r.left + r.width / 2 + 2, clientY: r.top + r.height / 2 + 2, pointerId: 1, bubbles: true }); c.dispatchEvent(ev('pointerdown')); c.dispatchEvent(ev('pointerup')); })()`);
await sleep(1500); await shot('10-sky-in2');
await shot('11-compare', '#/gallery/compare');
await shot('12-settings', '#/settings');
await p.eval(`window.scrollTo(0, document.body.scrollHeight * .55)`); await sleep(400); await shot('13-settings-live');
console.log('errors:\n' + p.errors().join('\n'));
await p.close(); await lap.close();
