// Velora - tests/ui/run.mjs: the app in real Edge against the dev server (tools/dev-server.ps1: sample folders only).
//   node --experimental-websocket tests/ui/run.mjs [base]     (base defaults to http://127.0.0.1:8790)
import { launch, sleep } from './cdp.mjs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { galleryTests } from './gallery.mjs';
import { phoneTests } from './phone.mjs';
import { foundationTests } from './foundation.mjs';
import { lookTests } from './look.mjs';
import { settingsTests } from './settings.mjs';
import { dashboardTests } from './dashboard.mjs';
import { imagesTests } from './images.mjs';
import { v6Tests } from './v6.mjs';
import { v62Tests } from './v62.mjs';
import { beamTests } from './beam.mjs';
import { atelierTests } from './atelier.mjs';
import { agentTests } from './agents.mjs';

const BASE = process.argv[2] || 'http://127.0.0.1:8790';
let pass = 0, fail = 0, skipped = 0;
const results = [];
// 5.0.2 (owner): run only the tests for what changed. VELORA_ONLY = a pattern of test names, e.g.
//   $env:VELORA_ONLY = 'My songs|Pulse|Swipe'; node --experimental-websocket tests/ui/run.mjs
// The steps the other tests stand on (open a folder, pair the phone, share and open a folder on it) always run.
const ONLY = process.env.VELORA_ONLY ? new RegExp(process.env.VELORA_ONLY, 'i') : null;
const SETUP = /^Open a folder:|^Gallery: open a folder|^Orbit is a setting|^Phone: pairing over|^Folders on phones|^Phone: open the folder from the phone/;
if (ONLY) console.log('  only tests matching /' + ONLY.source + '/ (plus the setup steps)');
async function test(name, fn) {
  if (ONLY && !ONLY.test(name) && !SETUP.test(name)) { skipped++; return; }
  const t0 = Date.now();
  // every test has 60 s at most, and its result is printed at once (a stuck step can never hide the others)
  let line;
  try { await Promise.race([fn(), new Promise((_, no) => setTimeout(() => no(new Error('timed out after 60 s')), 60000))]); pass++; line = '  PASS  ' + name.padEnd(62) + (Date.now() - t0) + ' ms'; }
  catch (e) { fail++; line = '  FAIL  ' + name.padEnd(62) + e.message; }
  results.push(line); console.log(line);
}
const ok = (c, what) => { if (!c) throw new Error(what); };
const errorsExceptPhone = b => b.errors().filter(e => !/api\/v1\/phone|503/.test(e) && !/401.*\/api\/ping/.test(e) && !/404.*api\/v1\/music\/file\/\.\./.test(e) && !/ERR_FILE_NOT_FOUND blob:/.test(e) && !/api\/cast(\?key=|$)/.test(e) && !/(404|403).*api\/people\/(nothing|cells)/.test(e))        // 6.2: the Cast test sends refused requests on purpose;   // 5.0: the Image Hub test opens revoked blob: addresses on purpose   // the 404 is the My songs test's deliberate path request   // a 401 ping = the gallery noticing a lock (by design)

async function signedIn(opts) {
  const b = await launch(opts);
  await b.go(BASE + '/', 1500);
  await b.eval(`document.querySelector('.enter button').click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.shell')`)) break; }
  ok(await b.eval(`!!document.querySelector('.shell')`), 'signed in through the native question');
  await b.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`); await sleep(400);   // start from a known state
  return b;
}

await test('Without a session: only the door, no folder names', async () => {
  const b = await launch();
  await b.go(BASE + '/#/vault', 1500);
  const t = await b.eval(`document.body.innerText`);
  ok(/Open Velora/.test(t), 'door shown');
  ok(!/Aespa|Travel|Family/.test(t), 'no folder name leaks');
  ok(await b.eval(`fetch('/api/v1/status').then(r => r.status)`) === 401, 'status refused');
  await b.close();
});

const b = await signedIn({ args: ['--autoplay-policy=no-user-gesture-required'] });

await test('Every view renders with a heading and no errors', async () => {
  for (const r of ['#/home', '#/gallery', '#/vault', '#/activity', '#/devices', '#/settings', '#/protect']) {
    await b.eval(`location.hash = '${r}'`); await sleep(500);
    const h1 = await b.eval(`(document.querySelector('main h1') || {}).textContent || ''`);
    ok(h1.length > 0, r + ' has a heading');
    const cur = await b.eval(`(document.querySelector('.nav [aria-current="page"]') || {}).textContent || ''`);
    ok(cur.length > 0, r + ' marks its section');
  }
  const errs = errorsExceptPhone(b);
  ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
});

await test('Folder page shows everything the old dashboard had', async () => {
  await b.eval(`location.hash = '#/vault'`); await sleep(400);
  await b.eval(`document.querySelector('a.fcard').click()`); await sleep(500);
  const t = await b.eval(`document.querySelector('main').innerText`);
  ok(!/PIN|Copy-out|Paste-in/.test(await b.eval(`document.querySelector('main').innerText`)), 'one password: no PIN / Copy-out / Paste-in anywhere on the folder page');
    for (const w of ['Open', 'File Explorer', 'Browse & search', 'Change protection', 'Password', 'Recovery code','Backup kit', 'See activity', 'Remove protection', 'Last opened', 'Wrong passwords'])
    ok(t.includes(w), 'has "' + w + '"');
  ok(/^#\/vault\/[0-9a-f]{16}$/.test(await b.eval('location.hash')), 'the folder has its own address');
  // 5.0.3 (outside review, point A): the page says whether the folder is encrypted, and what a lock without encryption cannot stop
  const sum = await b.eval(`document.querySelector('.fhead p.muted').textContent`);
  ok(/(^|· )(Encrypted|Not encrypted)( ·|$)/.test(sum), 'the summary names the encryption either way: ' + sum);
  ok(/Not encrypted/.test(sum) ? /Windows administrator, or someone with this PC.s disk, could still read them/.test(t) : /even for a Windows administrator/.test(t), 'the Encryption line says what an administrator can or cannot read');
  await b.eval(`location.hash = '#/protect'`); await sleep(400);
  ok(/not a Windows administrator or someone with the disk/.test(await b.eval(`document.querySelector('main').innerText`)), 'Protect a folder says the same before you choose');
});

await test('Open a folder: native window, then it shows as open everywhere', async () => {
  await b.eval(`location.hash = '#/vault'`); await sleep(400);
  await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open')).click()`);
  await sleep(300);
  ok(await b.eval(`!!document.querySelector('.scrim .waiting')`), 'waiting overlay while the native window is open');
  for (let i = 0; i < 30; i++) { await sleep(200); if (await b.eval(`location.hash`) === '#/gallery') break; }
  ok(await b.eval(`location.hash`) === '#/gallery', 'lands in the gallery');
  await b.eval(`location.hash = '#/home'`); await sleep(600);
  ok(/open/i.test(await b.eval(`document.querySelector('.hero h1').textContent`)), 'home says it is open');
});

await test('Lock all: everything locked, live (no reload)', async () => {
  await b.eval(`[...document.querySelectorAll('button')].find(x => x.textContent.includes('Lock all now')).click()`);
  for (let i = 0; i < 20; i++) { await sleep(200); if (/All locked/.test(await b.eval(`document.querySelector('.hero h1').textContent`))) break; }
  ok(/All locked/.test(await b.eval(`document.querySelector('.hero h1').textContent`)), 'home updated by itself');
});

await test('Activity: password-gated, filter, search, details', async () => {
  await b.eval(`location.hash = '#/activity'`); await sleep(400);
  await b.eval(`document.querySelector('.fcard button').click()`);
  for (let i = 0; i < 30; i++) { await sleep(200); if (/^#\/activity\/[0-9a-f]{16}$/.test(await b.eval('location.hash'))) break; }
  ok(/^#\/activity\/[0-9a-f]{16}$/.test(await b.eval('location.hash')), 'activity opened after the native window');
  ok(/verified/i.test(await b.eval(`document.querySelector('.integrity').textContent`)), 'integrity badge');
  const all = await b.eval(`document.querySelectorAll('.event').length`);
  ok(all >= 6, 'events listed (' + all + ')');
  await b.eval(`[...document.querySelectorAll('.seg button')].find(x => x.textContent === 'Security').click()`); await sleep(150);
  const sec = await b.eval(`document.querySelectorAll('.event').length`);
  ok(sec > 0 && sec < all, 'security filter narrows (' + sec + ')');
  for (const [chip, words] of [['Added', /12 items added/], ['Beam', /Beam: received 3 files/]]) {
    await b.eval(`[...document.querySelectorAll('.seg button')].find(x => x.textContent === '${chip}').click()`); await sleep(150);
    ok(words.test(await b.eval(`document.querySelector('.card').textContent`)), chip + ' filter shows its line');
  }
  await b.eval(`[...document.querySelectorAll('.seg button')].find(x => x.textContent === 'All').click()`);
  for (let i = 0; i < 30; i++) { await sleep(300); if (/2 items copied/.test(await b.eval(`document.querySelector('.card').textContent`))) break; }
  ok(/2 items copied/.test(await b.eval(`document.querySelector('.card').textContent`)), 'the watcher adds a new line by itself');
  ok(/Live/.test(await b.eval(`document.querySelector('.live-note').textContent`)), 'and the page says it is live');
  await b.eval(`[...document.querySelectorAll('.seg button')].find(x => x.textContent === 'All').click()`);
  await b.eval(`(() => { const i = document.querySelector('.filters input'); i.value = 'pasted'; i.dispatchEvent(new Event('input')); })()`); await sleep(150);
  ok(await b.eval(`document.querySelectorAll('.event').length`) === 1, 'search finds one (pasted)');
  await b.eval(`(() => { const i = document.querySelector('.filters input'); i.value = 'copied'; i.dispatchEvent(new Event('input')); })()`); await sleep(150);
  await b.eval(`document.querySelector('.event pre').closest('.event').click()`); await sleep(100);
  ok(await b.eval(`!document.querySelector('.event pre').hidden`), 'details open');
});

await test('Back and forward restore the view', async () => {
  await b.eval(`location.hash = '#/settings'`); await sleep(400);
  await b.eval(`location.hash = '#/devices'`); await sleep(400);
  await b.eval(`history.back()`); await sleep(500);
  ok(await b.eval(`location.hash.startsWith('#/settings') && !!document.querySelector('.set-nav')`), 'back -> Settings');
  await b.eval(`history.forward()`); await sleep(500);
  ok(await b.eval(`document.querySelector('main h1').textContent`) === 'Devices', 'forward -> Devices');
});

await test('Add a phone: the QR code appears at once and stays still; Cancel removes it (gap 45)', async () => {
  // no hotspot on the test PC: the button is off with a reason
  await b.eval(`location.hash = '#/devices'`); await sleep(800);
  ok(await b.eval(`[...document.querySelectorAll('button')].find(x => /Add a phone/.test(x.textContent)).disabled`), 'no private network = button off');
  // pretend the laptop is on the hotspot (only this page's view of /phone; the pairing answer is the real shape)
  await b.eval(`(() => { const of = window.fetch; window.__fetch0 = of; window.fetch = async (u, o) => { const s = String(u);
    if (/\\/api\\/v1\\/phone\\/pair/.test(s)) return new Response(JSON.stringify({ url: 'https://10.0.0.2:8766/pair?c=00112233445566778899aabbccddeeff', number: '4821', address: '10.0.0.2' }), { status: 200, headers: { 'Content-Type': 'application/json' } });
    const r = await of(u, o);
    if (/\\/api\\/v1\\/phone(\\?|$)/.test(s) && (!o || !o.method || o.method === 'GET')) { const j = await r.clone().json(); j.addresses = ['10.0.0.2']; j.why = ''; return new Response(JSON.stringify(j), { status: 200, headers: { 'Content-Type': 'application/json' } }); }
    return r; }; })()`);
  await b.eval(`location.hash = '#/home'`); await sleep(500); await b.eval(`location.hash = '#/devices'`); await sleep(400);
  for (let i = 0; i < 40; i++) { if (await b.eval(`!([...document.querySelectorAll('button')].find(x => /Add a phone/.test(x.textContent)) || {}).disabled`)) break; await sleep(250); }
  ok(!(await b.eval(`[...document.querySelectorAll('button')].find(x => /Add a phone/.test(x.textContent)).disabled`)), 'on the hotspot = button on');
  const r = await b.eval(`(async () => { const btn = [...document.querySelectorAll('button')].find(x => /Add a phone/.test(x.textContent)); const t0 = performance.now(); btn.click();
    for (let i = 0; i < 40; i++) { await new Promise(r => setTimeout(r, 25)); if (document.querySelector('.pairing .qr svg')) break; }
    const ms = Math.round(performance.now() - t0), card = document.querySelector('.pairing');
    await new Promise(r => setTimeout(r, 4500));
    return { ms, shown: !!card, number: card && card.querySelector('.number').textContent, still: document.querySelector('.pairing') === card }; })()`);
  ok(r.shown && r.ms < 600, 'the QR code appears at once (' + r.ms + ' ms)');
  ok(r.number === '4821', 'the matching number is shown');
  ok(r.still, 'the card stays put while the page checks for the phone every 2 s');
  await b.eval(`[...document.querySelectorAll('.pairing button')].find(x => /Cancel|Done/.test(x.textContent)).click()`); await sleep(200);
  ok(!(await b.eval(`!!document.querySelector('.pairing')`)), 'Cancel removes it at once');
  await b.eval(`window.fetch = window.__fetch0`);
  await sleep(2600);                                            // the page picks up the real phone settings again before the next test
});

await test('Add a phone with TWO private networks (Wi-Fi card + dongle): choose the network the phone is on (6.7)', async () => {
  await b.eval(`location.hash = '#/devices'`); await sleep(600);
  // pretend the laptop has two doors; record what the page asks for when a phone is added
  await b.eval(`(() => { const of = window.fetch; window.__fetch0 = of; window.__pairAsked = []; window.fetch = async (u, o) => { const s = String(u);
    if (/\\/api\\/v1\\/phone\\/pair/.test(s)) { window.__pairAsked.push(s); const addr = (/address=([^&]+)/.exec(s) || [])[1] || '10.0.0.2'; return new Response(JSON.stringify({ url: 'https://' + addr + ':8766/pair?c=00112233445566778899aabbccddeeff', number: '4821', address: addr, name: addr === '192.168.1.9' ? 'iPhone hotspot' : 'Pixel hotspot' }), { status: 200, headers: { 'Content-Type': 'application/json' } }); }
    const r = await of(u, o);
    if (/\\/api\\/v1\\/phone(\\?|$)/.test(s) && (!o || !o.method || o.method === 'GET')) { const j = await r.clone().json(); j.enabled = true; j.addresses = ['10.0.0.2', '192.168.1.9']; j.nets = [{ address: '10.0.0.2', name: 'Pixel hotspot' }, { address: '192.168.1.9', name: 'iPhone hotspot' }]; j.why = ''; return new Response(JSON.stringify(j), { status: 200, headers: { 'Content-Type': 'application/json' } }); }
    return r; }; })()`);
  await b.eval(`location.hash = '#/home'`); await sleep(500); await b.eval(`location.hash = '#/devices'`); await sleep(500);
  for (let i = 0; i < 40; i++) { if (await b.eval(`!!document.querySelector('select[data-nets]')`)) break; await sleep(250); }
  const opts = await b.eval(`[...document.querySelectorAll('select[data-nets] option')].map(o => o.textContent)`);
  ok(opts.length === 2 && /Pixel hotspot \(10\.0\.0\.2\)/.test(opts[0]) && /iPhone hotspot \(192\.168\.1\.9\)/.test(opts[1]), 'both networks are offered by name: ' + JSON.stringify(opts));
  // default: the first network, nothing extra asked for
  await b.eval(`[...document.querySelectorAll('button')].find(x => /Add a phone/.test(x.textContent)).click()`); await sleep(500);
  let asked = await b.eval(`window.__pairAsked.slice()`);
  ok(asked.length === 1 && /address=10\.0\.0\.2/.test(asked[0]) && !/192\.168/.test(asked[0]), 'default: the first network (' + asked.join(' ') + ')');
  await b.eval(`[...document.querySelectorAll('.pairing button')].find(x => /Cancel|Done/.test(x.textContent)).click()`); await sleep(300);
  // the owner picks the second network: the QR code is made for THAT address
  await b.eval(`(() => { const sel = document.querySelector('select[data-nets]'); sel.value = '192.168.1.9'; sel.dispatchEvent(new Event('change', { bubbles: true })); })()`); await sleep(200);
  await b.eval(`[...document.querySelectorAll('button')].find(x => /Add a phone/.test(x.textContent)).click()`); await sleep(500);
  asked = await b.eval(`window.__pairAsked.slice()`);
  ok(asked.length === 2 && /address=192\.168\.1\.9/.test(asked[1]), 'the second network was asked for (' + asked[1] + ')');
  ok(/192\.168\.1\.9/.test(await b.eval(`(document.querySelector('.pairing') || {}).innerText || ''`)) || await b.eval(`!!document.querySelector('.pairing')`), 'the pairing card is shown');
  await b.eval(`[...document.querySelectorAll('.pairing button')].find(x => /Cancel|Done/.test(x.textContent)).click()`); await sleep(200);
  await b.eval(`window.fetch = window.__fetch0`);
  await sleep(2600);
});

await test('Light theme and motion switch apply at once', async () => {
  await b.eval(`location.hash = '#/settings'`); await sleep(400);
  await b.eval(`[...document.querySelectorAll('.seg button')].find(x => x.textContent === 'Light').click()`); await sleep(300);
  ok(await b.eval(`document.documentElement.dataset.theme`) === 'light', 'light theme set');
  const bg = await b.eval(`getComputedStyle(document.body).backgroundColor`);
  ok(/246, 242, 250/.test(bg), 'pearl background (' + bg + ')');
  await b.eval(`[...document.querySelectorAll('.seg button')].find(x => x.textContent === 'Off').click()`); await sleep(200);
  ok(await b.eval(`document.documentElement.dataset.motion`) === 'off', 'motion off');
  await b.eval(`[...document.querySelectorAll('.seg button')].find(x => x.textContent === 'System').click()`);
  await b.eval(`[...document.querySelectorAll('.seg button')].filter(x => x.textContent === 'System')[1].click()`);
});

await test('Keyboard: focus moves to the page heading, focus ring visible', async () => {
  await b.eval(`location.hash = '#/vault'`); await sleep(500);
  ok(await b.eval(`document.activeElement.tagName`) === 'H1', 'heading focused after navigation');
  await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Tab', code: 'Tab', windowsVirtualKeyCode: 9 });
  await b.send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Tab', code: 'Tab', windowsVirtualKeyCode: 9 });
  await sleep(100);
  const outline = await b.eval(`getComputedStyle(document.activeElement).outlineStyle`);
  ok(outline !== 'none', 'focus ring on ' + await b.eval('document.activeElement.textContent.trim().slice(0,30)'));
});

await test('Dialog traps focus and Escape closes it', async () => {
  await b.eval(`location.hash = '#/settings'`); await sleep(400);
  await b.eval(`location.hash = '#/settings/device'`); await sleep(500);
  await b.eval(`[...document.querySelectorAll('button')].find(x => x.textContent.includes('Sign out')).click()`); await sleep(300);
  ok(await b.eval(`!!document.querySelector('.dialog') && document.querySelector('.dialog').contains(document.activeElement)`), 'focus inside the dialog');
  await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  await sleep(200);
  ok(await b.eval(`!document.querySelector('.dialog')`), 'Escape closed it');
});

await galleryTests(b, test, ok, BASE, errorsExceptPhone);
await imagesTests(b, test, ok, BASE, errorsExceptPhone);
await v6Tests(b, test, ok, BASE);
await v62Tests(b, test, ok, BASE);
await atelierTests(b, test, ok, BASE);
await agentTests(b, test, ok, BASE);
await foundationTests(b, test, ok, BASE, errorsExceptPhone);
await lookTests(b, test, ok, BASE, errorsExceptPhone);
await settingsTests(b, test, ok, BASE, errorsExceptPhone);
await dashboardTests(b, test, ok, BASE, errorsExceptPhone);

await b.shot(join(tmpdir(), 'velora-last-desktop.png'));   // 5.0.3: a picture of the last run goes to %TEMP%, never into the project
await b.close();

await test('Phone layout: tab bar, no side rail, nothing wider than the screen', async () => {
  const p = await signedIn({ width: 390, height: 844, mobile: true });
  ok(await p.eval(`getComputedStyle(document.querySelector('.tabbar')).display`) !== 'none', 'tab bar shown');
  ok(await p.eval(`getComputedStyle(document.querySelector('.rail')).display`) === 'none', 'rail hidden');
  for (const r of ['#/home', '#/vault', '#/settings']) {
    await p.eval(`location.hash = '${r}'`); await sleep(400);
    ok(await p.eval(`document.documentElement.scrollWidth <= innerWidth + 1`), r + ': no sideways scrolling');
  }
  await p.eval(`location.hash = '#/home'`); await sleep(500);
  await p.shot(join(tmpdir(), 'velora-last-phone.png'));
  await p.close();
});

await phoneTests(test, ok, BASE);
await beamTests(test, ok, BASE, signedIn);                         // 6.3: Beam (file transfer), after the phone tests: it pairs its own phone and removes it again

await test('Sign out ends the session', async () => {
  const s = await signedIn();
  await s.eval(`fetch('/api/v1/session/end', { method: 'POST', headers: { 'X-Velora': '1' } })`);
  ok(await s.eval(`fetch('/api/v1/status').then(r => r.status)`) === 401, 'session gone');
  await s.close();
});

console.log(pass + ' passed, ' + fail + ' failed' + (skipped ? ', ' + skipped + ' not run (not matching VELORA_ONLY)' : ''));
process.exit(fail);
