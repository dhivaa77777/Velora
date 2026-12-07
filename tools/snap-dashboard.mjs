// Velora - tools/snap-dashboard.mjs (5.0 step 3b): pictures of the dashboard and the dialogs - PC (Home in Dark, Light and
// Dark + Glacier + Neon, a narrow window, a confirm box, a choice box) and phone (gallery front with the glance line, a
// question sheet, a choice sheet, the "Leave without saving?" sheet). Dev server on 8790, made-up data only.
//   node --experimental-websocket tools/snap-dashboard.mjs [outDir]
import { readFileSync, mkdirSync } from 'node:fs';
import { resolve } from 'node:path';
import { launch, sleep } from '../tests/ui/cdp.mjs';

const BASE = process.env.VELORA_BASE || 'http://127.0.0.1:8790';
const out = resolve(process.argv[2] || 'dashboard-snaps');
mkdirSync(out, { recursive: true });
const setLook = (b, o) => b.eval(`(async () => { const U = await import('/app/js/core/ui.js'); const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); Object.assign(p, ${JSON.stringify(o)}); localStorage.setItem('velora.prefs', JSON.stringify(p)); U.applyPrefs(); })()`);
const unveil = b => b.eval(`document.documentElement.classList.remove('veiled')`);
const closeAll = b => b.eval(`import('/app/js/core/dialogs.js').then(d => d.closeAll('test'))`);

const lap = await launch({ width: 1440, height: 900, args: ['--mute-audio'] });
const p = await launch({ width: 390, height: 844, mobile: true, args: ['--ignore-certificate-errors', '--mute-audio'] });
try {
  await lap.go(BASE + '/', 1500);
  await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
  // share two made-up folders with phones and open one, so both screens have something to show
  const all = await lap.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.host.folders)`);
  for (const f of all.filter(f => /Aespa|Travel/.test(f.name))) await lap.eval(`fetch('/api/v1/phone/share?id=${f.id}&on=1', { method: 'POST', headers: { 'X-Velora': '1' } })`);
  await lap.eval(`location.hash = '#/home'`); await sleep(1200);
  await lap.eval(`(() => { const c = [...document.querySelectorAll('.fcard')].find(c => c.textContent.includes('Aespa')); const b = c && [...c.querySelectorAll('button')].find(x => x.textContent.includes('Open')); if (b) b.click(); })()`); await sleep(3000);
  for (const [tag, look] of [['dark', { theme: 'dark', glacier: 'off', neon: 'off' }], ['light', { theme: 'light', glacier: 'off', neon: 'off' }], ['dark-both', { theme: 'dark', glacier: 'on', neon: 'on' }]]) {
    await setLook(lap, look);
    await lap.eval(`location.hash = '#/vault'`); await sleep(500);
    await lap.eval(`location.hash = '#/home'`); await sleep(1400); await unveil(lap); await lap.shot(out + '/pc-home-' + tag + '.png');
  }
  await setLook(lap, { theme: 'dark', glacier: 'off', neon: 'off' });
  await lap.eval(`location.hash = '#/vault'`); await sleep(400); await lap.eval(`location.hash = '#/home'`); await sleep(1200);
  await lap.eval(`import('/app/js/core/ui.js').then(u => void u.confirm({ title: 'Forget Pixel?', text: 'It will have to be paired again before it can open anything.', ok: 'Forget', danger: true }))`); await sleep(700);
  await unveil(lap); await lap.shot(out + '/pc-confirm.png'); await closeAll(lap); await sleep(300);
  await lap.eval(`import('/app/js/core/ui.js').then(u => void u.choose({ title: 'Show Karina', options: [{ value: 'a', label: 'Play all', icon: 'play' }, { value: 'b', label: 'Swipe', icon: 'layers', hint: 'One photo at a time' }, { value: 'c', label: 'Feed', icon: 'film' }] }))`); await sleep(700);
  await unveil(lap); await lap.shot(out + '/pc-choose.png'); await closeAll(lap); await sleep(300);
  await lap.send('Emulation.setDeviceMetricsOverride', { width: 1000, height: 820, deviceScaleFactor: 1, mobile: false });
  await lap.eval(`location.hash = '#/vault'`); await sleep(400); await lap.eval(`location.hash = '#/home'`); await sleep(1200); await unveil(lap); await lap.shot(out + '/pc-home-narrow.png');
  await lap.send('Emulation.clearDeviceMetricsOverride');

  const link = readFileSync(new URL('./.dev-pair.txt', import.meta.url), 'utf8').trim();
  await p.go(link, 2500);
  await p.eval(`[...document.querySelectorAll('button')].find(b => /Pair this phone/.test(b.textContent)).click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.shell')`)) break; }
  await setLook(p, { theme: 'dark', glacier: 'off', neon: 'off' });
  await p.eval(`location.hash = '#/gallery'`); await sleep(2500); await unveil(p); await p.shot(out + '/phone-front.png');
  await p.eval(`import('/app/js/core/ui.js').then(u => void u.confirm({ title: 'Sign out of this phone?', text: 'A made-up question, to show the sheet.', ok: 'Sign out' }))`); await sleep(700);
  await unveil(p); await p.shot(out + '/phone-confirm.png'); await closeAll(p); await sleep(300);
  await p.eval(`import('/app/js/core/ui.js').then(u => void u.choose({ title: 'Show Karina', options: [{ value: 'a', label: 'Play all', icon: 'play' }, { value: 'b', label: 'Swipe', icon: 'layers' }, { value: 'c', label: 'Feed', icon: 'film' }, { value: 'd', label: 'Shuffle', icon: 'dice' }] }))`); await sleep(700);
  await unveil(p); await p.shot(out + '/phone-choose.png'); await closeAll(p); await sleep(300);
  await p.eval(`location.hash = '#/settings/gallery'`); await sleep(1200);
  await p.eval(`document.querySelector('[role=switch][aria-label="Wall"]').click()`); await sleep(300);
  await p.eval(`document.querySelector('.tabbar a[data-section="gallery"]').click()`); await sleep(900);
  await unveil(p); await p.shot(out + '/phone-leave.png');
  await p.eval(`document.querySelector('.dialog .opt[data-value="leave"]').click()`); await sleep(800);
  await setLook(p, { theme: 'dark', glacier: 'on', neon: 'on' });
  await p.eval(`location.hash = '#/settings'`); await sleep(500); await p.eval(`location.hash = '#/gallery'`); await sleep(2000); await unveil(p); await p.shot(out + '/phone-front-both.png');
  await setLook(p, { theme: 'dark', glacier: 'off', neon: 'off' });
  console.log('errors (PC): ' + lap.errors().length + ', (phone): ' + p.errors().length);
  for (const e of [...lap.errors(), ...p.errors()].slice(0, 6)) console.log('  ' + e);
  await lap.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`);
} finally { await p.close(); await lap.close(); }
console.log('saved in ' + out);
