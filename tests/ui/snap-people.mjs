// Velora - tests/ui/snap-people.mjs: pictures of People info (the table in Settings and the card on a person's page); dev server, sample photos and made-up details only.
//   node --experimental-websocket tests/ui/snap-people.mjs <out-prefix>      (leaves the sample folder's table as it was found)
import { launch, sleep } from './cdp.mjs';
const BASE = 'http://127.0.0.1:8790', out = process.argv[2] || 'people';
const b = await launch({ width: 1440, height: 900 });
await b.go(BASE + '/', 1500);
await b.eval(`document.querySelector('.enter button').click()`);
for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
await b.eval(`location.hash = '#/vault'`); await sleep(500);
await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => /Open|Show/.test(x.textContent)).click()`);
for (let i = 0; i < 80; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse')`)) break; }
const post = (path, body) => b.eval(`fetch('${path}', { method: 'POST', headers: { 'X-Velora': '1', 'X-Muse': '1' }, body: ${JSON.stringify(body)} }).then(r => r.status)`);
const api = path => b.eval(`fetch('${path}', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
await post('/api/people/columns', ['birthday\tdate\tBirthday / debut\t', 'c1\ttext\tBorn place\t', 'c2\tlongtext\tNotes\t', '\tchoice\tGroup\tIVE|aespa|NewJeans', '\ttags\tRoles\tSinger|Dancer|Leader', '\trating\tFavourite\t', '\tyesno\tActive\t'].join('\n'));
const t = await api('/api/people'), id = n => t.columns.find(c => c.name === n).id, who = ['Giselle', 'Karina', 'Winter'];
const rows = [
  [who[0], 'birthday', '2000-10-30'], [who[0], 'c1', 'Tokyo'], [who[0], id('Group'), 'aespa'], [who[0], id('Roles'), 'Singer|Dancer'], [who[0], id('Favourite'), '5'], [who[0], id('Active'), '1'],
  [who[1], 'birthday', '2020-05-01'], [who[1], 'c2', 'Debut single released in May.\nA made-up note for this picture.'], [who[1], id('Group'), 'aespa'], [who[1], id('Roles'), 'Leader'], [who[1], id('Favourite'), '4'],
  [who[2], 'birthday', '2001-01-01'], [who[2], id('Group'), 'NewJeans'], [who[2], id('Active'), '0']];
await post('/api/people/cells', rows.map(r => r.join('\t')).join('\n'));
await b.eval(`location.hash = '#/settings/people'`); await sleep(1800);
await b.shot(out + '-table.png');
const ref = await b.eval(`import('/app/js/gallery/lib.js').then(L => L.ref('Giselle'))`);
await b.eval(`location.hash = '#/gallery/muse/${ref}'`); await sleep(2200);
await b.shot(out + '-card.png');
// leave the sample folder as found
await post('/api/people/columns', ['birthday\tdate\tBirthday\t', 'c1\ttext\tBorn place\t', 'c2\tlongtext\tNotes\t'].join('\n'));
const t0 = await api('/api/people'); const lines = [];
for (const w of t0.people) { for (const c of t0.columns) lines.push(w + '\t' + c.id + '\t'); lines.push(w + '\t_on\t1'); }
await post('/api/people/cells', lines.join('\n'));
process.exit(0);
