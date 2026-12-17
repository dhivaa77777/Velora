// Velora - tests/ui/snap-terra.mjs: screenshots of Terra (dev server, sample photos only).  node --experimental-websocket tests/ui/snap-terra.mjs <out-prefix> [css]
import { launch, sleep } from './cdp.mjs';
const BASE = 'http://127.0.0.1:8790', out = process.argv[2] || 'terra', mode0 = process.argv[3] || '', mode = mode0 === 'many' ? '' : mode0;
const b = await launch({ width: 1440, height: 900 });
await b.go(BASE + '/', 1500);
await b.eval(`document.querySelector('.enter button').click()`);
for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
await b.eval(`location.hash = '#/vault'`); await sleep(500);
await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => /Open|Show/.test(x.textContent)).click()`);
for (let i = 0; i < 80; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse')`)) break; }
await b.eval(`(() => { const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); p.view_terra = 'on'; localStorage.setItem('velora.prefs', JSON.stringify(p)); window.__terraForce = '${mode || 'gl'}'; })()`);
if (process.argv[3] === 'many') {   // pretend there are six people with ~35 photos each (the sample's own pictures, repeated) to see a full 200-photo globe
  await b.eval(`import('/app/js/gallery/lib.js').then(m => { const all = m.S.muses.filter(x => !/contact/i.test(x.name)).flatMap(x => x.photos); const names = ['Aria','Mira','Kavya','Zoya','Nisha','Tara']; m.S.muses = names.map((n, i) => ({ name: n, photos: Array.from({ length: 36 }, (_, j) => Object.assign({}, all[(i * 7 + j) % all.length], { muse: n, w: [600, 400, 500, 300][(i + j) % 4] * 1, h: [400, 600, 500, 700][(i + 2 * j) % 4] })) })); m.S.byName = new Map(); m.S.muses.forEach(x => { m.S.byName.set(x.name, x); m.S.byName.set(m.ref(x.name), x); }); m.reshuffle(); })`);
}
await b.eval(`location.hash = '#/gallery/terra'`); await sleep(4500);
console.log('engine:', await b.eval(`(document.querySelector('.tr-stage') || {dataset:{}}).dataset.engine`), 'note:', await b.eval(`(document.querySelector('.tr-note') || {}).textContent`));
await b.shot(out + '-main.png');
if (process.argv[3] === 'many') {
  await b.eval(`document.querySelector('[data-terra-size="compact"]').click()`); await sleep(4500);
  console.log('note:', await b.eval(`document.querySelector('.tr-note').textContent`));
  await b.shot(out + '-compact.png');
  for (const id of ['ocean', 'earth', 'night', 'sunset', 'theme']) {
    await b.eval(`document.querySelector('[data-terra-look="${id}"]').click()`); await sleep(1500);
    await b.shot(out + '-look-' + id + '.png');
  }
  process.exit(0);
}
await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1200);
await b.shot(out + '-person-page.png');
await b.eval(`document.querySelector('[data-terra-link]').click()`); await sleep(4500);
await b.shot(out + '-person.png');
process.exit(0);
