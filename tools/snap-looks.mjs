// Velora - tools/snap-looks.mjs (5.0 Phase 2): pictures of every look - Dark / Light x Plain / Glacier / Neon / Glacier + Neon -
// on the PC (1280 x 800) and on a simulated phone (390 x 844, the dev https door), plus one overview sheet per device.
//   node --experimental-websocket tools/snap-looks.mjs [outDir]       (dev server on 8790; made-up sample photos only)
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { launch, sleep } from '../tests/ui/cdp.mjs';

const BASE = process.env.VELORA_BASE || 'http://127.0.0.1:8790';
const out = resolve(process.argv[2] || 'look-snaps');
mkdirSync(out, { recursive: true });
const LOOKS = [['plain', 'off', 'off'], ['glacier', 'on', 'off'], ['neon', 'off', 'on'], ['both', 'on', 'on']];
const THEMES = ['dark', 'light'];
const setLook = (b, theme, gl, ne) => b.eval(`(async () => { const U = await import('/app/js/core/ui.js'); const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); Object.assign(p, { theme: '${theme}', glacier: '${gl}', neon: '${ne}' }); localStorage.setItem('velora.prefs', JSON.stringify(p)); U.applyPrefs(); })()`);
const unveil = b => b.eval(`document.documentElement.classList.remove('veiled')`);

const lap = await launch({ width: 1280, height: 800, args: ['--mute-audio'] });
const p = await launch({ width: 390, height: 844, mobile: true, args: ['--ignore-certificate-errors', '--mute-audio'] });
const shots = { pc: [], phone: [] };
try {
  await lap.go(BASE + '/', 1500);
  await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
  const link = readFileSync(new URL('./.dev-pair.txt', import.meta.url), 'utf8').trim();
  await p.go(link, 2500);
  await p.eval(`[...document.querySelectorAll('button')].find(b => /Pair this phone/.test(b.textContent)).click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.shell')`)) break; }
  await lap.eval(`location.hash = '#/devices'`); await sleep(1200);
  await lap.eval(`(() => { const s = document.querySelector('[aria-label="Show Aespa on phones"]'); if (s && s.getAttribute('aria-checked') !== 'true') s.click(); })()`); await sleep(900);
  await p.eval(`location.hash = '#/gallery'`); await sleep(1500);
  for (let i = 0; i < 40 && !await p.eval(`!!document.querySelector('.mgrid .muse') || [...document.querySelectorAll('.fcard')].some(c => c.textContent.includes('Aespa'))`); i++) { await p.eval(`location.reload()`); await sleep(2500); }
  await p.eval(`(() => { const c = [...document.querySelectorAll('.fcard')].find(c => c.textContent.includes('Aespa')); if (c) c.querySelector('button').click(); })()`);
  for (let i = 0; i < 80; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.mgrid .muse img')`)) break; }
  // the laptop shows the same open folder (opening another one would close the phone's)
  await lap.eval(`location.hash = '#/gallery'`);
  for (let i = 0; i < 80; i++) { await sleep(250); if (await lap.eval(`!!document.querySelector('.mgrid .muse img')`)) break; }

  for (const th of THEMES) for (const [name, gl, ne] of LOOKS) {
    const tag = th + '-' + name;
    await setLook(lap, th, gl, ne); await setLook(p, th, gl, ne);
    for (const [page, hash] of [['home', '#/home'], ['gallery', '#/gallery'], ['settings', '#/settings']]) {
      await lap.eval(`location.hash = '${hash}'`); await sleep(page === 'gallery' ? 1800 : 900);
      if (page === 'settings') { await lap.eval(`(document.querySelector('[role=switch][aria-label="Neon look"]') || document.body).scrollIntoView({ block: 'center' })`); await sleep(400); }
      await unveil(lap); const f = out + '/pc-' + tag + '-' + page + '.png'; await lap.shot(f); shots.pc.push([tag, page, f]);
    }
    for (const [page, hash] of [['gallery', '#/gallery'], ['settings', '#/settings']]) {
      await p.eval(`location.hash = '${hash}'`); await sleep(page === 'gallery' ? 1800 : 900);
      if (page === 'settings') { await p.eval(`(document.querySelector('[role=switch][aria-label="Neon look"]') || document.body).scrollIntoView({ block: 'center' })`); await sleep(400); }
      await unveil(p); const f = out + '/phone-' + tag + '-' + page + '.png'; await p.shot(f); shots.phone.push([tag, page, f]);
    }
  }
  console.log('errors (PC): ' + lap.errors().length + ', (phone): ' + p.errors().length);
  for (const e of [...lap.errors(), ...p.errors()].slice(0, 6)) console.log('  ' + e);
} finally { await p.close(); }

// one overview sheet per device: rows = looks, columns = pages
try {
  for (const [dev, w] of [['pc', 1280], ['phone', 390]]) {
    const cols = dev === 'pc' ? 3 : 2, cell = dev === 'pc' ? 420 : 210;
    const rows = [...new Set(shots[dev].map(s => s[0]))];
    const html = `<!doctype html><meta charset=utf-8><body style="margin:0;background:#222;font:600 15px system-ui;color:#eee"><table style="border-spacing:8px">` +
      rows.map(r => `<tr><td style="width:120px;vertical-align:middle;text-transform:capitalize">${r.replace('-', '<br>')}</td>` + shots[dev].filter(s => s[0] === r).map(s => `<td><img src="file:///${s[2].replace(/\\/g, '/')}" style="width:${cell}px;display:block;border-radius:6px"></td>`).join('') + '</tr>').join('') + '</table>';
    const file = out + '/sheet-' + dev + '.html'; writeFileSync(file, html);
    const width = 140 + cols * (cell + 8) + 16, height = rows.length * ((dev === 'pc' ? cell * 800 / 1280 : cell * 844 / 390) + 8) + 16;
    await lap.send('Emulation.setDeviceMetricsOverride', { width: Math.round(width), height: Math.round(height), deviceScaleFactor: 1, mobile: false });
    await lap.go('file:///' + file.replace(/\\/g, '/'), 1500);
    await lap.shot(out + '/sheet-' + dev + '.png');
  }
} finally { await lap.close(); }
console.log('saved in ' + out);
