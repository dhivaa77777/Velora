// Velora - tools/snap-settings.mjs (5.0 Phase 3): pictures of the organised Settings - PC (wide + narrow window) and phone
// (the list and every topic page), in Dark and with Glacier + Neon. Dev server on 8790, made-up data only.
//   node --experimental-websocket tools/snap-settings.mjs [outDir]
import { readFileSync, mkdirSync } from 'node:fs';
import { resolve } from 'node:path';
import { launch, sleep } from '../tests/ui/cdp.mjs';

const BASE = process.env.VELORA_BASE || 'http://127.0.0.1:8790';
const out = resolve(process.argv[2] || 'settings-snaps');
mkdirSync(out, { recursive: true });
const setLook = (b, o) => b.eval(`(async () => { const U = await import('/app/js/core/ui.js'); const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); Object.assign(p, ${JSON.stringify(o)}); localStorage.setItem('velora.prefs', JSON.stringify(p)); U.applyPrefs(); })()`);
const unveil = b => b.eval(`document.documentElement.classList.remove('veiled')`);

const lap = await launch({ width: 1440, height: 900, args: ['--mute-audio'] });
const p = await launch({ width: 390, height: 844, mobile: true, args: ['--ignore-certificate-errors', '--mute-audio'] });
try {
  await lap.go(BASE + '/', 1500);
  await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
  const link = readFileSync(new URL('./.dev-pair.txt', import.meta.url), 'utf8').trim();
  await p.go(link, 2500);
  await p.eval(`[...document.querySelectorAll('button')].find(b => /Pair this phone/.test(b.textContent)).click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.shell')`)) break; }
  for (const [tag, look] of [['dark', { theme: 'dark', glacier: 'off', neon: 'off' }], ['dark-both', { theme: 'dark', glacier: 'on', neon: 'on' }], ['light-neon', { theme: 'light', glacier: 'off', neon: 'on' }]]) {
    await setLook(lap, look); await setLook(p, look);
    await lap.eval(`location.hash = '#/home'`); await p.eval(`location.hash = '#/gallery'`); await sleep(700);   // leave Settings so it is drawn fresh with the new look
    await lap.eval(`location.hash = '#/settings'`); await sleep(1200); await unveil(lap); await lap.shot(out + '/pc-' + tag + '-top.png');
    await lap.eval(`location.hash = '#/settings/gallery'`); await sleep(1200); await unveil(lap); await lap.shot(out + '/pc-' + tag + '-gallery.png');
    await p.eval(`location.hash = '#/settings'`); await sleep(1200); await unveil(p); await p.shot(out + '/phone-' + tag + '-list.png');
    for (const t of ['look', 'gallery', 'device', 'about']) { await p.eval(`location.hash = '#/settings/${t}'`); await sleep(1100); await unveil(p); await p.shot(out + '/phone-' + tag + '-' + t + '.png'); }
  }
  // a narrow PC window: the topics become a row of chips
  await setLook(lap, { theme: 'dark', glacier: 'off', neon: 'off' });
  await lap.send('Emulation.setDeviceMetricsOverride', { width: 980, height: 800, deviceScaleFactor: 1, mobile: false });
  await lap.eval(`location.hash = '#/settings/music'`); await sleep(1200); await unveil(lap); await lap.shot(out + '/pc-narrow.png');
  console.log('errors (PC): ' + lap.errors().length + ', (phone): ' + p.errors().length);
  for (const e of [...lap.errors(), ...p.errors()].slice(0, 6)) console.log('  ' + e);
} finally { await p.close(); await lap.close(); }
console.log('saved in ' + out);
