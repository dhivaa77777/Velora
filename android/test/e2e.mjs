// Velora for Android - the whole path on a PC: a browser that says it is the app, going through the app's own door (AppTest ... serve), pairs with
// the dev server's phone door and uses Velora. Run: node --experimental-websocket android/test/e2e.mjs <secret>
import { readFileSync } from 'node:fs';
import http from 'node:http';
import { launch, sleep } from '../../tests/ui/cdp.mjs';
const secret = process.argv[2], B = 'http://127.0.0.1:47811';
// the number of the app the laptop carries: an app of that number is current, one below it is offered the newer file
const current = JSON.parse(readFileSync(new URL('../../app/apk/velora.json', import.meta.url))).versionCode;
const b = await launch({ width: 390, height: 844, mobile: true });
let pass = 0, fail = 0;
const ok = (yes, what) => { if (yes) pass++; else { fail++; console.log('FAIL', what); } };
const agent = code => b.send('Network.setUserAgentOverride', { userAgent: 'Mozilla/5.0 (Linux; Android 15) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140 Mobile Safari/537.36 VeloraApp/1.0 (code ' + code + ')' });
await agent(current);
await b.send('Network.setCookie', { name: 'velora_app', value: secret, url: B, path: '/', sameSite: 'Strict' });
const until = async (expr, ms = 15000) => { for (let t = 0; t < ms; t += 250) { if (await b.eval(expr).catch(() => false)) return true; await sleep(250); } return false; };
await b.go(B + '/_velora/start', 800);
ok(await until(`location.pathname === '/' && !!document.querySelector('.number')`), 'the app goes on to the pairing page: ' + await b.eval('location.href'));
await b.eval(`[...document.querySelectorAll('button')].find(x => /Pair this phone/.test(x.textContent)).click()`);
ok(await until(`!!document.querySelector('.shell')`), 'paired through the app’s door');
ok(await until(`!!document.querySelector('.phone-tabs')`), 'the phone layout, not the laptop one');
ok(await b.eval(`!document.querySelector('[data-get-app]') && !document.querySelector('.card.setup')`), 'no "install the app" or certificate steps inside the app');
ok(await b.eval(`fetch('/api/v1/status').then(r => r.status)`) === 200, 'the phone’s own status through the door');
await b.eval(`location.hash = '#/settings'`); await sleep(1200);
ok(await b.eval(`!!document.querySelector('.set-item, .set-list')`), 'the phone settings open');
await b.go(B + '/', 1500);
ok(await until(`!!document.querySelector('.shell')`), 'opening the app again goes straight in (still paired)');
// updates: an older app is offered the laptop's one, this one is not, and the file comes through the door
ok(!await b.eval(`!!document.querySelector('[data-app-update]')`), 'the current app is not offered an update');
await agent(current - 1); await b.go('about:blank', 300); await b.go(B + '/', 2000);
ok(await until(`!!document.querySelector('[data-app-update] a[href="/velora.apk"]')`), 'an older app is offered the newer one: ' + await b.eval(`fetch('/velora-app.json').then(async r => r.status + ' ' + (await r.text()).slice(0, 80) + ' | ' + navigator.userAgent.slice(-30) + ' | ' + !!document.querySelector('.shell') + ' ' + location.href)`));
ok(await b.eval(`fetch('/velora.apk').then(async r => { const a = new Uint8Array(await r.arrayBuffer()); return r.status === 200 && a[0] === 80 && a[1] === 75 && a.length > 20000; })`), 'the app file comes through the door');
await agent(current);

// Settings > This phone > App updates: asked, it answers either way; and the app's own first screen carries the owner's copyright
const check = async () => { await b.eval(`document.querySelector('[data-update-check]').click()`); await until(`!/^(|Checking…)$/.test(document.querySelector('[data-update-say]').textContent)`); return b.eval(`document.querySelector('[data-update-say]').textContent`); };
await b.go(B + '/#/settings/device', 2500);
ok(await until(`!!document.querySelector('[data-find="appupdate"] [data-update-check]')`), 'Settings > This phone has Check for updates');
ok((await check()) === 'You have the newest version.' && !await b.eval(`!!document.querySelector('[data-app-check] a')`), 'the current app is told it is the newest');
await agent(current - 1); await b.go('about:blank', 300); await b.go(B + '/#/settings/device', 2500);
await until(`!!document.querySelector('[data-update-check]')`);
ok(/is ready/.test(await check()) && await b.eval(`!!document.querySelector('[data-app-check] a[href="/velora.apk"]')`), 'an older app is told a newer one is ready, with a button to get it');
await agent(current);
ok(await b.eval(`fetch('/_velora/start').then(r => r.text()).then(t => t.includes('© 2026 dhivaa77777 · Velora is open source'))`), 'the first screen carries the copyright');

// a folder's password typed on the phone, the way a person does it: the sheet stays open while they type, long enough for the laptop to
// close the quiet connection - the password must still arrive, and the gallery must then show that folder's pictures through the app's door
const lap = await launch({ width: 1200, height: 800 });
await lap.go('http://127.0.0.1:8790/', 1500);
await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
const post = p => lap.eval(`fetch('${p}', { method: 'POST', headers: { 'X-Velora': '1' } }).then(r => r.status)`);
await post('/api/v1/lock-all');
const aespa = (await lap.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.host.folders)`)).find(f => f.name === 'Aespa');
await post('/api/v1/phone/share?id=' + aespa.id + '&on=1');
await lap.eval(`location.hash = '#/devices'`); await sleep(1500);
if (await lap.eval(`[...document.querySelectorAll('[data-typing]')].at(-1).getAttribute('aria-checked') === 'false'`)) {
  await lap.eval(`[...document.querySelectorAll('[data-typing]')].at(-1).click()`); await sleep(700);
  await lap.eval(`document.querySelector('.dialog .btn.primary').click()`); await sleep(1200);
}
await b.go(B + '/#/gallery', 2500);
ok(await until(`[...document.querySelectorAll('.fcard')].some(c => c.textContent.includes('Aespa'))`), 'the shared folder is listed: ' + await b.eval(`location.hash + ' | ' + document.body.innerText.slice(0, 500).replaceAll('\\n', ' / ')`));
await b.eval(`[...document.querySelectorAll('.fcard')].find(c => c.textContent.includes('Aespa')).querySelector('button').click()`); await sleep(700);
ok(await until(`!!document.querySelector('.dialog input[type=password]')`), 'a password sheet opens in the app');
await sleep(40000);                                                    // typing slowly: longer than the laptop keeps a quiet connection
await b.eval(`(() => { const i = document.querySelector('.dialog input[type=password]'); i.value = 'dev-password-123'; i.form.requestSubmit(); })()`);
ok(await until(`!document.querySelector('.dialog input[type=password]')`), 'a password typed after a pause reaches the laptop: ' + await b.eval(`(document.querySelector('#tp-msg') || {}).textContent || ''`));
ok(await until(`[...document.querySelectorAll('.mgrid .muse img')].some(i => i.complete && i.naturalWidth > 0)`, 20000), 'the gallery shows the folder’s pictures in the app');
await post('/api/v1/lock-all');

// the same on ONE connection into the app's door, so there is no luck in it: a request, a quiet wait, then something sent (never repeated)
const cookie = (await b.send('Network.getCookies', { urls: [B] })).cookies.map(c => c.name + '=' + c.value).join('; ');
const one = new http.Agent({ keepAlive: true, maxSockets: 1 });
const ask = (method, path, body) => new Promise(done => {
  const q = http.request(B + path, { method, agent: one, headers: Object.assign({ Cookie: cookie, 'X-Velora': '1', Origin: B, Accept: 'application/json' }, body ? { 'Content-Type': 'application/x-www-form-urlencoded', 'Content-Length': Buffer.byteLength(body) } : {}) }, r => {
    let text = ''; r.on('data', d => { text += d; }); r.on('end', () => done({ status: r.statusCode, text: text.slice(0, 120) }));
  });
  q.on('error', e => done({ status: 0, text: e.message }));
  q.end(body);
});
ok((await ask('GET', '/api/v1/status')).status === 200, 'one connection: a first request');
await sleep(45000);
const late = await ask('POST', '/api/v1/phone/unlock', 'folder=' + aespa.id + '&password=dev-password-123');
ok(late.status === 200 && late.text.includes('allowed'), 'one connection: a password sent after a quiet wait arrives: ' + late.status + ' ' + late.text);
await post('/api/v1/lock-all');
one.destroy();

// opened on the laptop instead: the app's gallery shows it too
await lap.eval(`location.hash = '#/vault'`); await sleep(900);
await lap.eval(`[...document.querySelectorAll('.fcard')].find(c => c.textContent.includes('Aespa')).querySelector('button').click()`); await sleep(3000);
await b.go(B + '/#/gallery', 2500);
ok(await until(`[...document.querySelectorAll('.mgrid .muse img')].some(i => i.complete && i.naturalWidth > 0)`, 20000), 'a folder opened on the laptop shows in the app');
// "Laptop connected" is said for 5 seconds, then stays out of the way
const card = () => b.eval(`(() => { const g = document.querySelector('.glance'); return !g ? 'none' : g.offsetHeight ? 'shown' : 'hidden'; })()`);
await b.go('about:blank', 300); await b.go(B + '/#/gallery', 1500);
await until(`!!document.querySelector('.glance')`);
ok(await card() === 'shown', 'the connected line is shown when the gallery opens');
await sleep(6000);
ok(await card() === 'hidden', 'and goes away after 5 seconds');
await b.eval(`location.hash = '#/settings/device'`); await sleep(1200); await b.eval(`location.hash = '#/gallery'`); await sleep(1500);
ok(await card() === 'hidden', 'and does not come back when you return to the gallery');

// closing the app: the laptop accepts the goodbye from this paired phone, and only as a POST with the Velora header
ok(await b.eval(`fetch('/api/v1/phone/bye', { method: 'POST', headers: { 'X-Velora': '1' } }).then(r => r.status)`) === 200, 'the laptop accepts the goodbye of a paired phone');
ok(await b.eval(`fetch('/api/v1/phone/bye', { method: 'POST' }).then(r => r.status)`) === 403, 'and not without the Velora header');

// a person's page: the photos at the top have a size on a phone screen, and the line counts photos
await b.eval(`document.querySelector('.mgrid .muse').click()`);
ok(await until(`(() => { const i = document.querySelector('.m-stack img'); return !!i && i.getBoundingClientRect().width > 100 && i.naturalWidth > 0; })()`, 20000), "the photos at the top of a person's page are shown on a phone");
ok(await until(`[...document.querySelectorAll('p.muted.small')].some(p => /^[0-9,]+ photos? · random order/.test(p.textContent))`), 'the line above the photos counts photos');
await post('/api/v1/lock-all');
await lap.close();

// the floating window: the app's bridge is stood in for; off by default, told when a photo is on screen
await b.send('Page.addScriptToEvaluateOnNewDocument', { source: 'window.__float = []; window.VeloraApp = { setFloat: (w, p) => window.__float.push(w + "," + p), keepOn: () => { }, localAllowed: () => true, askLocal: () => { } };' });
await b.go('about:blank', 300); await b.go(B + '/#/settings/device', 2500);
ok(await until(`!!document.querySelector('[data-find="appfloat"]')`), 'Settings > This phone has the Floating window switch');
ok((await b.eval(`window.__float.at(-1)`)) === 'false,false', 'off by default: ' + await b.eval(`window.__float.join(' ') + ' | ' + performance.getEntriesByType('resource').filter(e => /appfloat|appupdate|main\\.js/.test(e.name)).map(e => e.name.split('/').pop()) + ' | ' + typeof window.VeloraApp + ' ' + navigator.userAgent.slice(-24)`) + ' | ' + JSON.stringify(b.errors()).slice(-500));
await b.eval(`[...document.querySelectorAll('[data-find="appfloat"] button')].find(x => x.textContent === 'On').click()`); await sleep(600);
await b.eval(`document.body.append(Object.assign(document.createElement('div'), { className: 'viewer', id: 'fake-viewer' }))`); await sleep(600);
ok((await b.eval(`window.__float.at(-1)`)) === 'true,true', 'switched on and a photo open: the app may float');
await b.eval(`document.getElementById('fake-viewer').remove()`); await sleep(600);
ok((await b.eval(`window.__float.at(-1)`)) === 'true,false', 'photo closed: it may not');

// every screen size: from a small old phone to a tablet, upright and sideways - nothing wider than the screen
const SIZES = [[320, 568], [360, 640], [393, 873], [430, 932], [600, 960], [800, 1280], [844, 390], [640, 360]];
const fits = async what => { const w = await b.eval(`Math.max(document.documentElement.scrollWidth, document.body.scrollWidth) - innerWidth`); ok(w <= 1, what + ': ' + w + ' px too wide'); };
const size = (w, h) => b.send('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: 2, mobile: true });
for (const [w, h] of SIZES) {
  await size(w, h);
  for (const page of ['#/gallery', '#/settings', '#/settings/gallery', '#/beam']) {
    await b.eval(`location.hash = '${page}'`); await sleep(350);
    await fits(w + 'x' + h + ' ' + page);
  }
  ok(await b.eval(`(() => { const t = document.querySelector('.phone-tabs'); if (!t) return false; const r = t.getBoundingClientRect(); return r.bottom <= innerHeight + 1 && r.right <= innerWidth + 1; })()`), w + 'x' + h + ': the bottom bar is on screen');
}
// the app's own screen before pairing (logo, scan button) at every size
await b.eval(`fetch('/_velora/api/forget', { method: 'POST' })`);
for (const [w, h] of SIZES) {
  await size(w, h);
  await b.go(B + '/_velora/start', 600);
  await until(`!document.getElementById('scanBtn').hidden`, 4000);
  await fits(w + 'x' + h + ' the start screen');
  ok(await b.eval(`(() => { const r = document.getElementById('scanBtn').getBoundingClientRect(); return r.width > 0 && r.right <= innerWidth && r.left >= 0; })()`), w + 'x' + h + ': the Scan button is usable');
}

const errs = b.errors().filter(e => !/401|favicon|503|403.*\/phone\/bye/.test(e));   // the 403 is asked for above, on purpose
ok(errs.length === 0, 'console errors: ' + errs.join(' | ').slice(0, 600));
console.log(pass + ' passed, ' + fail + ' failed');
await b.close();
process.exit(fail ? 1 : 0);
