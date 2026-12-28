// Velora for Android - tests: asks the dev server (as its laptop window) to switch the home Wi-Fi way on and to make a pairing link for the HOME door.
//   node --experimental-websocket android/test/home-link.mjs <file to write the link to>
import { writeFileSync } from 'node:fs';
import { launch, sleep } from '../../tests/ui/cdp.mjs';
const b = await launch({ width: 1200, height: 800 });
await b.go('http://127.0.0.1:8790/', 1500);
await b.eval(`document.querySelector('.enter button').click()`);
for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
const post = p => b.eval(`fetch('${p}', { method: 'POST', headers: { 'X-Velora': '1' } }).then(async r => r.status + ' ' + await r.text())`);
console.log('mark', JSON.stringify(await b.eval(`import('/app/js/core/ui.js').then(u => u.nativeAsk('home-mark', null, 'Home network', { name: 'Dev Home Wifi' }))`)).slice(0, 80));
console.log(await post('/api/v1/phone/network/door?on=1'));
let link = '';
for (let i = 0; i < 40 && !link; i++) {
  await sleep(500);
  const net = await b.eval(`fetch('/api/v1/phone/network', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
  if (!net.home || !net.home.listening) { if (i % 10 === 9) console.log(net.mode, JSON.stringify(net.home).slice(0, 300)); continue; }
  const r = await post('/api/v1/phone/pair?address=127.0.0.2');
  const m = /https:\/\/127\.0\.0\.2:\d+\/pair\?c=[^"]+/.exec(r.replace(/\\u0026/g, '&'));
  if (m) link = m[0]; else console.log('pair:', r.slice(0, 200));
}
console.log('link:', link);
writeFileSync(process.argv[2], link);
await b.close();
process.exit(link ? 0 : 1);
