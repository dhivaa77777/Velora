// Velora - tests/ui/snap-peoplebuttons.mjs: presses the three People info buttons with REAL mouse clicks (not element.click()) and pictures what the owner would see.
//   node --experimental-websocket tests/ui/snap-peoplebuttons.mjs <out-prefix> [width height]      (dev server on 8790, sample photos only)
import { launch, sleep } from './cdp.mjs';
const out = process.argv[2] || 'pb', W = +process.argv[3] || 1900, H = +process.argv[4] || 1000;
const b = await launch({ width: W, height: H });
await b.go('http://127.0.0.1:8790/', 1500);
await b.eval(`document.querySelector('.enter button').click()`);
for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
await b.eval(`location.hash = '#/vault'`); await sleep(500);
await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => /Open|Show/.test(x.textContent)).click()`);
for (let i = 0; i < 80; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse')`)) break; }
await b.eval(`location.hash = '#/settings/people'`); await sleep(1800);
const center = sel => b.eval(`(() => { const e = document.querySelector('${sel}'); if (!e) return null; const r = e.getBoundingClientRect(); const x = r.left + r.width / 2, y = r.top + r.height / 2, top = document.elementFromPoint(x, y); return { x, y, w: r.width, hit: top === e || e.contains(top), top: top ? (top.tagName + '.' + top.className).slice(0, 60) : null }; })()`);
const click = async (x, y) => { await b.send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y }); await b.send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', buttons: 1, clickCount: 1 }); await b.send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', buttons: 0, clickCount: 1 }); };
for (const [name, sel] of [['add', '[data-pi-add]'], ['sheet', '[data-pi-sheet]'], ['copy', '[data-pi-copy]']]) {
  const c = await center(sel); console.log(name, JSON.stringify(c));
  if (!c) continue;
  await click(c.x, c.y); await sleep(900);
  const seen = await b.eval(`({ dialog: !!document.querySelector('.dialog'), visible: (() => { const d = document.querySelector('.dialog'); if (!d) return false; const r = d.getBoundingClientRect(); const t = document.elementFromPoint(r.left + r.width / 2, r.top + 20); return !!t && d.contains(t); })(), toast: (document.querySelector('.toast') || {}).textContent || '' })`);
  console.log('  after a real click:', JSON.stringify(seen));
  await b.shot(out + '-' + name + '.png');
  await b.eval(`(() => { const x = [...document.querySelectorAll('.dialog .btn')].find(b => /Cancel|Close/.test(b.textContent)); if (x) x.click(); })()`); await sleep(500);
}
process.exit(0);
