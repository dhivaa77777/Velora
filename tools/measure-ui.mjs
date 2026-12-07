// Velora - tools/measure-ui.mjs (5.0.3, outside review point C): times what you wait for on screen, for the speed baseline.
//   node --experimental-websocket tools/measure-ui.mjs [base]       (prints a table, and RESULT {json} as its last line)
// Needs the dev server (tools/dev-server.ps1, port 8790) with its made-up sample folders and test tones - never the
// installed Velora, never a real folder. Headless Edge is muted and closed at the end (tests/ui/cdp.mjs).
import { launch, sleep } from '../tests/ui/cdp.mjs';

const BASE = process.argv[2] || 'http://127.0.0.1:8790';
const res = {};
const wait = async (b, expr, ms = 20000) => { const t = Date.now(); while (Date.now() - t < ms) { if (await b.eval(expr).catch(() => false)) return Date.now() - t; await sleep(25); } return null; };
const photosOnScreen = `(() => { const v = [...document.images].filter(i => /\\/(t|g|m|l|o)\\/[0-9a-f]{12}$/.test(i.dataset.src || i.currentSrc || i.src)).filter(i => { const r = i.getBoundingClientRect(); return r.width > 4 && r.bottom > 0 && r.top < innerHeight; }); return v.length > 0 && v.every(i => i.complete && i.naturalWidth > 0); })()`;

const b = await launch({ width: 1280, height: 820, args: ['--autoplay-policy=no-user-gesture-required'] });
try {
  await b.go(BASE + '/', 1200);
  if ((await wait(b, `!!document.querySelector('.enter button')`, 15000)) == null) throw new Error('no entry button at ' + BASE + ' - is the dev server running (and nobody signed in)?');
  let t = Date.now();
  await b.eval(`document.querySelector('.enter button').click()`);
  res['Velora opens (after the entry, to the first screen)'] = (await wait(b, `!!document.querySelector('.shell main h1')`)) ?? null;

  await b.eval(`location.hash = '#/vault'`); await wait(b, `!!document.querySelector('.fcard button')`);
  const already = await b.eval(`[...document.querySelectorAll('.fcard button')].some(x => /Show/.test(x.textContent))`);
  t = Date.now();
  await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => /Open|Show/.test(x.textContent)).click()`);
  await wait(b, `location.hash === '#/gallery'`);
  const g = await wait(b, photosOnScreen, 60000);
  res[(already ? 'Gallery shows its first photos (folder already open)' : 'Open a folder until its first photos show')] = g == null ? null : Date.now() - t;

  for (const [name, hash] of [['Timeline', '#/gallery/timeline'], ['Wall', '#/gallery/wall'], ['Muses again', '#/gallery']]) {
    t = Date.now(); await b.eval(`location.hash = '${hash}'`);
    const ms = await wait(b, photosOnScreen);
    res['Switch to ' + name + ' until its photos show'] = ms == null ? null : Date.now() - t;
  }

  if (!await b.eval(`!!document.querySelector('.music-panel')`)) await b.eval(`document.querySelector('.md-open').click()`);
  await wait(b, `document.querySelectorAll('.mp-song').length >= 3`);
  t = Date.now();
  await b.eval(`[...document.querySelectorAll('.mp-song')].find(x => /High Tone/.test(x.textContent)).click()`);
  const s = await wait(b, `import('/app/js/sound/player.js').then(p => p.st.playing && p.st.source === 'mine')`);
  res['My songs: tap until the song plays'] = s == null ? null : Date.now() - t;
  await b.eval(`import('/app/js/sound/player.js').then(p => p.st.playing && document.querySelector('.mp-ctl .md-play').click())`).catch(() => { });

  for (const [k, v] of Object.entries(res)) console.log('  ' + k.padEnd(58) + (v == null ? 'did not finish' : v + (/MB/.test(k) ? '' : ' ms')));
  console.log('RESULT ' + JSON.stringify(res));
} finally { await b.close(); }
