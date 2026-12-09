// Velora - tests/ui/snap-theme.mjs: screenshots of the main pages in one theme (dev server, sample photos only; muted, closed after).
//   node --experimental-websocket tests/ui/snap-theme.mjs light <outdir> [page ...]
import { launch, sleep } from './cdp.mjs';
import { mkdirSync } from 'node:fs';
const BASE = 'http://127.0.0.1:8790', theme = process.argv[2] || 'light', dir = process.argv[3] || '.', pages = process.argv.slice(4);
mkdirSync(dir, { recursive: true });
const list = pages.length ? pages : ['', 'deck', 'feed', 'timeline', 'wall', 'canvas', 'favs'];
const b = await launch({ width: 1440, height: 900 });
try {
  await b.go(BASE + '/', 1200);
  await b.eval(`localStorage.setItem('velora.prefs', JSON.stringify({ theme: ${JSON.stringify(theme)}, view_wall: 'on', orbit: 'on', glacier: ${JSON.stringify(process.env.GLACIER ? 'on' : 'off')} })); location.reload()`); await sleep(1500);
  await b.eval(`document.querySelector('.enter button').click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
  await b.shot(dir + '/' + theme + '-home.png');
  await b.eval(`location.hash = '#/vault'`); await sleep(500);
  await b.shot(dir + '/' + theme + '-vault.png');
  await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open'))?.click()`);
  for (let i = 0; i < 80; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse')`)) break; }
  for (const p of list) { await b.eval(`location.hash = '#/gallery${p ? '/' + p : ''}'`); await sleep(2500); await b.shot(dir + '/' + theme + '-' + (p || 'muses') + '.png'); }
  await b.eval(`location.hash = '#/settings/gallery'`); await sleep(800); await b.shot(dir + '/' + theme + '-settings.png'); await b.eval(`document.querySelector('.card.glass').scrollIntoView({block:'center'}); document.querySelector('[role=switch][aria-label="Wall"]').click()`); await sleep(600); await b.shot(dir + '/' + theme + '-settings-gallery.png');
} finally { await b.close(); }
process.exit(0);
