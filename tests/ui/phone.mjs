// Velora - tests/ui/phone.mjs: Velora on a PHONE, through the real encrypted phone door (TLS with Velora's own
// certificate, real pairing, phone-only rules). The dev host serves that door on a test-only port of this PC
// (BASE port + 6) instead of the hotspot; Edge runs as a phone (390 x 844, touch, Android). Sample photos only.
import { readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { launch, sleep } from './cdp.mjs';

export async function phoneTests(test, ok, BASE) {
  const port = +new URL(BASE).port + 6, PHONE = 'https://127.0.0.1:' + port;
  // the phone trusts Velora's certificate once (it installs Velora's CA); this headless phone just accepts it
  const p = await launch({ width: 390, height: 844, mobile: true, args: ['--ignore-certificate-errors'] });
  const errors = () => p.errors().filter(e => !/favicon|401|api\/pair\/info/.test(e) && !/403 .*(prompts\?kind=open|\/lock|phone\/unlock|phone\/typing|api\/people\/cells)/.test(e));   // 403s: the sharing test's deliberate refusals
  const touch = async (type, x, y) => p.send('Input.dispatchTouchEvent', { type, touchPoints: type === 'touchEnd' ? [] : [{ x, y }] });
  const swipe = async (x0, y0, x1, y1) => { await touch('touchStart', x0, y0); for (let i = 1; i <= 8; i++) { await touch('touchMove', x0 + (x1 - x0) * i / 8, y0 + (y1 - y0) * i / 8); await sleep(16); } await touch('touchEnd'); };

  await test('Phone: not paired - only a pairing message, nothing private', async () => {
    await p.go(PHONE + '/', 2500);
    const t = await p.eval('document.body.innerText');
    ok(/not paired/i.test(t), 'pairing message shown');
    ok(!/Aespa|Travel|Family|Karina/.test(t), 'no folder or person name');
    ok(await p.eval(`fetch('/api/v1/status').then(r => r.status)`) === 401, 'status refused');
    ok(await p.eval('location.protocol') === 'https:', 'encrypted (https)');
  });

  await test('Phone: pairing over the encrypted door (laptop confirms)', async () => {
    const link = readFileSync(new URL('../../tools/.dev-pair.txt', import.meta.url), 'utf8').trim();
    await p.go(link, 2500);
    ok(/Pair/.test(await p.eval('document.body.innerText')), 'pairing screen');
    ok(/^\d{4}$/.test(await p.eval(`(document.querySelector('.number') || {}).textContent || ''`)), 'shows the 4-digit number to compare');
    await p.eval(`[...document.querySelectorAll('button')].find(b => /Pair this phone/.test(b.textContent)).click()`);
    for (let i = 0; i < 40; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.shell')`)) break; }
    ok(await p.eval(`!!document.querySelector('.shell')`), 'paired: Velora opens on the phone');
    ok(await p.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.session)`) === 'phone', 'a phone session');
  });

  await test('Phone (6.8.9): device key - made at pairing and not copyable; a copied cookie alone opens nothing; the page proves itself again by itself; a lost key is replaced with a Yes', async () => {
    const state = () => p.eval(`fetch('/api/device/state').then(r => r.json())`);
    const st = await state();
    ok(st.paired && st.keyed && st.proven && /^[0-9a-f]+$/.test(st.id), 'paired, keyed and proven right after pairing: ' + JSON.stringify(st));
    const rec = await p.eval(`new Promise(res => { const o = indexedDB.open('velora-device'); o.onsuccess = () => { const t = o.result.transaction('k').objectStore('k').get('key'); t.onsuccess = () => { const v = t.result ? { ext: t.result.priv.extractable, alg: t.result.priv.algorithm.name, n: t.result.spki.length } : null; o.result.close(); res(v); }; }; })`);
    ok(rec && rec.ext === false && rec.alg === 'ECDSA' && rec.n > 100, 'the private key is kept in the page and is NOT extractable: ' + JSON.stringify(rec));
    // a copied long cookie, sent without the proof cookie, from outside the page
    await p.send('Network.enable');
    const jar = (await p.send('Network.getCookies', { urls: [PHONE] })).cookies;
    const long = jar.find(c => c.name === 'sfphone'), proof = jar.find(c => c.name === 'sfproof');
    ok(long && long.httpOnly && long.secure && proof && proof.httpOnly && proof.secure && proof.sameSite === 'Strict', 'both cookies are HttpOnly, Secure and SameSite=Strict');
    const { request } = await import('node:https');
    const raw = (cookie, path) => new Promise((res, rej) => { const q = request({ host: '127.0.0.1', port, path, rejectUnauthorized: false, headers: { Cookie: cookie } }, r => { let b = ''; r.on('data', d => b += d); r.on('end', () => res({ code: r.statusCode, body: b })); }); q.on('error', rej); q.end(); });
    const copied = await raw('sfphone=' + long.value, '/api/v1/status');
    ok(copied.code === 401 && /"proof":true/.test(copied.body), 'a copied cookie alone: refused, and told to prove itself: ' + copied.code + copied.body.slice(0, 80));
    const both = await raw('sfphone=' + long.value + '; sfproof=' + proof.value, '/api/v1/status');
    ok(both.code === 200, 'cookie + proof: in (' + both.code + ')');
    // the proof goes away (the phone slept): the page proves itself again, quietly, and the request just works
    await p.send('Network.deleteCookies', { name: 'sfproof', url: PHONE });
    ok(await p.eval(`fetch('/api/v1/status').then(r => r.status)`) === 200, 'the page repeats the request after a fresh proof');
    ok((await p.send('Network.getCookies', { urls: [PHONE] })).cookies.some(c => c.name === 'sfproof'), 'and a new proof cookie is there');
    // the phone's browser forgot its key (cleared the saved data) but kept the cookie: it asks for a new one, the laptop (here: the test host) says Yes
    const del = await p.eval(`new Promise(res => { const r = indexedDB.deleteDatabase('velora-device'); r.onsuccess = () => res('deleted'); r.onerror = () => res('error'); r.onblocked = () => res('blocked'); })`);
    await p.send('Network.deleteCookies', { name: 'sfproof', url: PHONE });
    await p.go(PHONE + '/?k=1', 3000);
    const shown = await p.eval('document.body.innerText');
    ok(/new key needed/i.test(shown), 'a lost key: the page says a new key is needed (and stays out of the gallery) [delete: ' + del + '; page: ' + JSON.stringify(shown.slice(0, 120)) + ']');
    await p.eval(`[...document.querySelectorAll('button')].find(b => /Ask the laptop for a new key/.test(b.textContent)).click()`);
    for (let i = 0; i < 40; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.shell')`)) break; }
    ok(await p.eval(`!!document.querySelector('.shell')`), 'after the Yes the phone is back in Velora');
    const st2 = await state();
    ok(st2.keyed && st2.proven, 'with its new key: ' + JSON.stringify(st2));
  });

  await test('Pairing page (4.5.3): a named link shows no name box - the phone is named after the hotspot; "Use another name" brings the box back', async () => {
    // the dev host writes a fresh code a moment after each pairing: wait until the one in the file is valid (looking at it claims nothing)
    let code = '';
    for (let i = 0; i < 24; i++) {
      code = /c=([0-9a-f]+)/.exec(readFileSync(new URL('../../tools/.dev-pair.txt', import.meta.url), 'utf8'))[1];
      if (await p.eval(`fetch('/api/pair/info?c=${code}').then(r => r.status)`) === 200) break;
      await sleep(250);
    }
    try {
      await p.go(PHONE + '/?t=1#pair=' + code + '&n=Test%20Hotspot', 2500);
      ok(/Pair this phone/.test(await p.eval('document.body.innerText')), 'the pairing page shows');
      ok(/called Test Hotspot/.test(await p.eval('document.body.innerText')), 'it says the phone will be called by the hotspot name');
      ok(await p.eval(`!document.querySelector('.enter input[type=text]').offsetParent`), 'and there is no name box to fill in');
      await p.eval(`document.querySelector('[data-rename]').click()`); await sleep(300);
      ok(await p.eval(`!!document.querySelector('.enter input[type=text]').offsetParent && document.querySelector('.enter input[type=text]').value === 'Test Hotspot'`), 'Use another name: the box comes back, already filled');
      await p.go(PHONE + '/?t=2#pair=' + code, 2500);                             // a link without a name keeps the old behaviour
      ok(await p.eval(`!!document.querySelector('.enter input[type=text]').offsetParent && !document.querySelector('[data-rename]')`), 'a link with no name still asks for one');
    } finally { await p.go(PHONE + '/', 2000); }                                    // never leave the phone on the pairing page for the next tests
  });

  await test('Folders on phones: none until chosen on the laptop; then only the chosen ones', async () => {
    const names = () => p.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.host ? s.host.folders.map(f => f.name).join(',') : 'NOHOST ' + JSON.stringify(s).slice(0, 200))`);
    const lap = await launch();
    await lap.go(BASE + '/', 1500); await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
    const all = await lap.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.host.folders)`);
    for (const f of all) await lap.eval(`fetch('/api/v1/phone/share?id=${f.id}&on=0', { method: 'POST', headers: { 'X-Velora': '1' } })`);
    ok(await names() === '', 'nothing shared: the phone sees no folder at all (' + await names() + ')');
    // switch two on in the laptop's Devices page (the real switches)
    await lap.eval(`location.hash = '#/devices'`); await sleep(1200);
    for (const n of ['Aespa', 'Travel 2026']) { await lap.eval(`document.querySelector('[aria-label="Show ${n} on phones"]').click()`); await sleep(700); }
    ok(await names() === 'Aespa,Travel 2026', 'only the chosen folders reach the phone (' + await names() + ')');
    const fam = all.find(f => f.name === 'Family').id;
    ok(await p.eval(`fetch('/api/v1/prompts?kind=open&folder=${fam}', { method: 'POST', headers: { 'X-Velora': '1' } }).then(r => r.status)`) === 403, 'a folder not shared cannot be opened from the phone');
    ok(await p.eval(`fetch('/api/v1/folders/${fam}/lock', { method: 'POST', headers: { 'X-Velora': '1' } }).then(r => r.status)`) === 403, 'nor locked');
    // an unshared folder open on the laptop: the phone gets none of its photos
    await lap.eval(`location.hash = '#/vault'`); await sleep(700);
    await lap.eval(`[...document.querySelectorAll('.fcard')].find(c => c.textContent.includes('Family')).querySelector('button').click()`); await sleep(2800);
    ok(await p.eval(`fetch('/api/library').then(r => r.status)`) !== 200, 'Family is open on the laptop, yet the phone gets nothing of it');
    await lap.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`); await sleep(500);
    await lap.close();
  });

  await test('Phone: layout - Gallery, Settings, Lock (5.0), no side bar, full-screen button, title "Velora"', async () => {
    await p.eval(`location.hash = '#/vault'`); await sleep(800);
    ok(await p.eval('location.hash') === '#/gallery', 'other pages lead to the gallery on a phone');
    ok(await p.eval(`[...document.querySelectorAll('.tabbar a, .tabbar button')].map(e => e.textContent.trim()).join(',')`) === 'Gallery,Atelier,Beam,Settings,Lock', 'tab bar: Gallery + Atelier + Beam + Settings + Lock (6.3: Beam is always there so it can be found; 7.6: Atelier; Gallery and Lock stay at the edges)');
    ok(await p.eval(`getComputedStyle(document.querySelector('.tabbar')).display`) !== 'none', 'tab bar');
    ok(await p.eval(`getComputedStyle(document.querySelector('.rail')).display`) === 'none', 'no side bar');
    ok(await p.eval(`getComputedStyle(document.querySelector('.rail-reveal')).display`) === 'none', 'no desktop side-bar button');
    ok(await p.eval(`!!document.querySelector('.topbar button[aria-label^="Full screen"]')`), 'full-screen button in the top bar');
    ok(await p.eval('document.title') === 'Velora', 'title is just Velora');
  });

  await test('Phone: typing the folder password ON the phone - off by default, switched on only on the laptop, same limits', async () => {
    const PW = 'dev-password-123';
    const typingOn = () => p.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.typing)`);
    ok(await typingOn() === false, 'off by default: the phone is told typing is off');
    const off = await p.eval(`fetch('/api/v1/phone/unlock', { method: 'POST', headers: { 'X-Velora': '1', 'Content-Type': 'application/x-www-form-urlencoded' }, body: 'folder=0123456789abcdef&password=x' }).then(async r => [r.status, (await r.json()).off])`);
    ok(off[0] === 403 && off[1] === true, 'the laptop refuses a typed password while it is off (' + off + ')');
    ok(await p.eval(`fetch('/api/v1/phone/typing?id=x&on=1', { method: 'POST', headers: { 'X-Velora': '1' } }).then(r => r.status)`) === 403, 'a phone cannot switch it on for itself');
    // the owner switches it on in the laptop's real Devices page (with the warning)
    const lap = await launch();
    await lap.go(BASE + '/', 1500); await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
    await lap.eval(`location.hash = '#/devices'`); await sleep(1500);
    ok(await lap.eval(`!!document.querySelector('[data-typing]') && document.querySelector('[data-typing]').getAttribute('aria-checked') === 'false'`), 'Devices: a per-phone switch, off');
    await lap.eval(`document.querySelector('[data-typing]').click()`); await sleep(500);
    ok(await lap.eval(`/trade-off/.test((document.querySelector('.dialog') || {}).textContent || '')`), 'the warning is shown before it is switched on');
    await lap.eval(`document.querySelector('.dialog .btn.primary').click()`); await sleep(1200);
    ok(await typingOn() === true, 'now on: the phone is told');
    // the phone: Open on a locked folder shows the password sheet (not a window on the laptop)
    await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
    await p.eval(`[...document.querySelectorAll('.fcard')].find(c => c.textContent.includes('Aespa')).querySelector('button').click()`); await sleep(700);
    ok(await p.eval(`!!document.querySelector('.dialog input[type=password]')`), 'a password sheet opens on the phone');
    ok(await p.eval(`!/Over to Velora|in the Velora window/.test(document.body.innerText)`), 'no "answer on the laptop" overlay');
    const submit = pw => p.eval(`(() => { const i = document.querySelector('.dialog input[type=password]'); i.value = ${JSON.stringify(pw)}; i.form.requestSubmit(); })()`);
    await submit('wrong-password'); await sleep(1500);
    const msg = await p.eval(`document.querySelector('#tp-msg').textContent`);
    ok(/Wrong password/.test(msg) && /2 attempts left/.test(msg), 'a wrong password says how many tries are left (' + msg + ')');
    ok(await p.eval(`document.querySelector('.dialog input[type=password]').value`) === '', 'the typed password is cleared from the page');
    await submit(PW); await sleep(2500);
    ok(await p.eval(`!document.querySelector('.dialog input[type=password]')`), 'the sheet closes when it is right');
    for (let i = 0; i < 60; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.mgrid .muse img')`)) break; }
    ok(await p.eval(`document.querySelectorAll('.mgrid .muse').length`) >= 3, 'the gallery opens on the phone');
    ok(await p.eval(`!performance.getEntriesByType('resource').some(e => /password|dev-password/i.test(e.name)) && !location.href.includes('dev-password')`), 'the password is in no address');
    ok(await p.eval(`(() => { try { return !JSON.stringify(Object.assign({}, localStorage, sessionStorage)).includes('dev-password'); } catch { return true; } })()`), 'and in no storage');
    // the laptop is told in its folder logs
    ok(await lap.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.host.folders.find(f => f.name === 'Aespa').state)`) === 'open', 'the folder is open on the laptop');
    // put everything back: lock, switch off in the real page
    await lap.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`); await sleep(500);
    await lap.eval(`document.querySelector('[data-typing]').click()`); await sleep(1200);
    ok(await typingOn() === false, 'switched off again on the laptop: the phone asks the laptop again');
    await lap.close();
  });

  await test('Phone: open the folder from the phone, photos over the encrypted door', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(1000);
    await p.eval(`[...document.querySelectorAll('.fcard')].find(c => c.textContent.includes('Aespa')).querySelector('button').click()`);
    for (let i = 0; i < 80; i++) { await sleep(250); if (await p.eval(`!!document.querySelector('.mgrid .muse img')`)) break; }
    await sleep(1500);
    ok(await p.eval(`document.querySelectorAll('.mgrid .muse').length`) >= 3, 'muses shown');
    ok(await p.eval(`[...document.querySelectorAll('.mgrid .muse img')].some(i => i.complete && i.naturalWidth > 0)`), 'photos load over https');
    ok(await p.eval(`[...document.querySelectorAll('.mgrid .muse')].every(a => /^#\\/gallery\\/muse\\/m[0-9a-f]{8}$/.test(a.getAttribute('href')))`), 'addresses carry codes, not names');
  });

  await test('Phone: Atelier - the phone paints a laptop photo itself; a video goes to the phone or into the protected folder', async () => {
    const fs = await import('node:fs'), os = await import('node:os'), path = await import('node:path');
    const until = async (js, what, n = 120) => { for (let i = 0; i < n; i++) { if (await p.eval(js)) return; await sleep(250); } ok(false, what + ' - ' + await p.eval(`[...document.querySelectorAll('.at-where, .at-note, .at-progress, .toast')].map(e => e.className + ': ' + e.textContent).join(' | ') || (document.querySelector('.atelier') || document.body).innerText.slice(0, 500)`) + ' ' + p.errors().slice(-3).join(' ; ')); };
    const downloads = fs.mkdtempSync(path.join(os.tmpdir(), 'velora-at-dl-'));
    await p.send('Browser.setDownloadBehavior', { behavior: 'allow', downloadPath: downloads });
    try {
      await p.eval(`location.hash = '#/atelier'`);
      await until(`!!document.querySelector('.atelier .mgrid a.muse')`, 'the people are listed on the phone');
      await p.eval(`document.querySelector('.atelier .mgrid a.muse').click()`);
      await until(`!!document.querySelector('.atelier a.at-pick')`, 'their photos');
      await p.eval(`document.querySelector('.atelier a.at-pick').click()`);
      await until(`!!document.querySelector('.at-canvas') && !!document.querySelector('.at-canvas').atelier`, 'the drawing starts on the phone');
      const said = await p.eval(`({ chip: document.querySelector('.at-chip').textContent, reader: document.querySelector('.at-reader').textContent, wide: document.documentElement.scrollWidth <= innerWidth + 1,
        canvas: Math.round(document.querySelector('.at-canvas').getBoundingClientRect().width), iw: innerWidth })`);
      ok(/^Painting on this phone/.test(said.chip) && /^Picture reader: (no face found|one face|\d+ faces|a crowd)/.test(said.reader), 'it says where it paints and what it saw: ' + JSON.stringify(said));
      ok(said.wide && said.canvas > said.iw * .4, 'nothing runs off the side and the painting is large: ' + JSON.stringify(said));
      await p.eval(`window.atelierVideoSeconds = 5; document.querySelector('[data-at="skip"]').click()`); await sleep(600); 
      // to the phone
      await p.eval(`document.querySelector('[data-at="save"]').click()`);
      await until(`!!document.querySelector('.at-where')`, 'it asks where');
      ok(await p.eval(`document.querySelector('.at-where').innerText.includes('On this phone') && !document.querySelector('.at-where input[type=text]')`), 'on this phone or in a protected folder - a phone types no path on the laptop');
      await p.eval(`document.querySelector('.at-where [data-at="here"]').click()`);
      // a browser does not say whether it kept the file, so the page does not claim "Saved"
      await until(`/Sent to this phone.*Check it is there/.test(document.querySelector('.at-note').textContent)`, 'the video is sent to the phone', 160);
      for (let i = 0; i < 40 && !fs.readdirSync(downloads).some(f => /\.(mp4|webm)$/.test(f)); i++) await sleep(250);
      const got = fs.readdirSync(downloads).filter(f => /\.(mp4|webm)$/.test(f));
      ok(got.length === 1 && fs.statSync(path.join(downloads, got[0])).size > 20000, 'the video arrives in the phone\u2019s downloads: ' + fs.readdirSync(downloads).join(', '));
      // into the protected folder
      await p.eval(`document.querySelector('[data-at="save"]').click()`);
      await until(`!!document.querySelector('.at-where')`, 'it asks again');
      await p.eval(`document.querySelectorAll('.at-where input[name="at-where"]')[1].click(); document.querySelector('.at-where [data-at="here"]').click()`);
      await until(`/in \u201cAtelier videos\u201d/.test(document.querySelector('.at-note').textContent)`, 'kept in the protected folder', 120);
      // what a phone may never do (these refusals are meant: they are taken out of the console again, for the tests after this one)
      const mark = p.events.length;
      const no = await p.eval(`(async () => { const post = (u, body) => fetch(u, { method: 'POST', headers: { 'X-Velora': '1' }, body: body || '' }).then(r => r.status);
        return [await post('/api/atelier?check=1&to=C%3A%5CUsers'), await post('/api/atelier?muse=x&style=oil&ext=mp4&to=C%3A%5CUsers', 'x'), await post('/api/atelier/send?permit=made-up&muse=x&ext=mp4', new Uint8Array([0,0,0,0,102,116,121,112,0,0,0,0,0])),
          await post('/api/atelier?muse=x&style=oil&ext=mp4&folder=0123456789abcdef', 'x'), await fetch('/api/atelier/take/made-up').then(r => r.status)]; })()`);
      await sleep(400); p.events.splice(mark);
      ok(no.join() === '403,403,403,403,404', 'a phone cannot name a place on the laptop, send without a yes, use an unshared folder or guess a video: ' + no.join());
    } finally {
      await p.send('Browser.setDownloadBehavior', { behavior: 'deny' }).catch(() => { });
      await p.eval(`delete window.atelierVideoSeconds; location.hash = '#/gallery'`).catch(() => { });
      fs.rmSync(downloads, { recursive: true, force: true });
    }
  });

  const atelierDrawing = async () => {
    const until = async (js, what, n = 100) => { for (let i = 0; i < n; i++) { if (await p.eval(js)) return; await sleep(250); } ok(false, what + ' - ' + await p.eval(`location.hash + ' ' + [...document.querySelectorAll('.at-where, .at-note, .at-progress, .toast')].map(e => e.className + ': ' + e.textContent).join(' | ')`)); };
    await p.eval(`location.hash = '#/atelier'`);
    await until(`!!document.querySelector('.atelier .mgrid a.muse')`, 'the people');
    await p.eval(`document.querySelector('.atelier .mgrid a.muse').click()`);
    await until(`!!document.querySelector('.atelier a.at-pick')`, 'their photos');
    await p.eval(`document.querySelector('.atelier a.at-pick').click()`);
    await until(`!!document.querySelector('.at-canvas') && !!document.querySelector('.at-canvas').atelier`, 'the drawing');
    return until;
  };
  const size = (width, height) => p.send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 2, mobile: true });

  await test('Phone: Atelier - sideways and narrow screens keep the phone layout, painting and styles in sight (7.6.1)', async () => {
    try {
      await atelierDrawing();
      await size(915, 412); await sleep(900);
      const side = await p.eval(`({ rail: getComputedStyle(document.querySelector('.rail')).display, bar: getComputedStyle(document.querySelector('.tabbar')).display, tall: Math.round(document.querySelector('.at-canvas').getBoundingClientRect().height), h: innerHeight })`);
      ok(side.rail === 'none' && side.bar !== 'none', 'sideways: the phone\u2019s bottom bar, not the laptop\u2019s side bar: ' + JSON.stringify(side));
      ok(side.tall <= side.h - 100, 'sideways: the whole painting fits: ' + JSON.stringify(side));
      await size(360, 760); await sleep(700);
      const hidden = await p.eval(`[...document.querySelectorAll('.at-styles button')].filter(b => { const r = b.getBoundingClientRect(); return r.width < 1 || r.left < 0 || r.right > innerWidth + 1; }).map(b => b.textContent)`);
      ok(hidden.length === 0, 'narrow: every paint style is in sight, none off the side: ' + hidden.join(', '));
    } finally {
      await size(390, 844).catch(() => { });
      await p.eval(`location.hash = '#/gallery'`).catch(() => { });
      await sleep(600);
    }
  });

  await test('Phone: Atelier - "Saved" only when the app saved it, and a failed save can be tried again (7.6.1)', async () => {
    try {
      const until = await atelierDrawing();
      // inside the app (stood in for here): the app says how the save ended, and the page says only that
      await p.eval(`window.atelierVideoSeconds = 5; window.VeloraApp = { tellsSaves: () => true, keepOn: () => { } };
        window.__f = window.fetch; window.fetch = async (u, o) => { const r = await window.__f(u, o); if (String(u).includes('/api/atelier/send')) window.__sent = (await r.clone().json()).file; return r; };
        document.querySelector('[data-at="skip"]').click()`); await sleep(600);
      const save = async () => {
        await p.eval(`window.__sent = ''; document.querySelector('[data-at="save"]').click()`);
        await until(`!!document.querySelector('.at-where [data-at="here"]')`, 'it asks where', 40);
        // "On this phone" (the dialog starts where the last video went)
        await p.eval(`document.querySelector('.at-where input[name="at-where"][value="phone"]').click(); document.querySelector('.at-where [data-at="here"]').click()`);
        await until(`!!window.__sent`, 'sent', 100); await sleep(500);
      };
      const answer = (done, error) => p.eval(`window.dispatchEvent(new CustomEvent('velora-saved', { detail: { path: window.__sent, ok: ${done}, error: '${error}', name: 'clip.mp4' } }))`);
      const note = () => p.eval(`document.querySelector('.at-note').textContent`);
      await save();
      ok(!/Saved as/.test(await note()), 'nothing is claimed before the app answers: ' + await note());
      await answer(false, 'no room'); await sleep(400);
      ok(/could not save it \(no room\)/.test(await note()) && !await p.eval(`document.querySelector('[data-at="save"]').disabled`), 'a failed save is said, and Save can be pressed again: ' + await note());
      await save();
      await answer(true, ''); await sleep(400);
      ok(/Saved as .clip\.mp4. to this phone/.test(await note()), 'saved, once the app says so: ' + await note());
    } finally {
      await p.eval(`if (window.__f) window.fetch = window.__f; delete window.VeloraApp; delete window.atelierVideoSeconds; location.hash = '#/gallery'`).catch(() => { });
    }
  });

  await test('Phone app: its "looking for your laptop" screen looks again by itself (7.6.1)', async () => {
    const http = await import('node:http');
    // the app's own screen with a made-up app behind it: the laptop is "not found" until a second search is asked for
    let searches = 0, state = 'notfound';
    const file = u => u.startsWith('/_velora/web/') ? '../../app/js/' + u.slice('/_velora/web/'.length) : '../../android/assets/' + u.slice('/_velora/'.length);
    const srv = http.createServer((q, a) => {
      const u = q.url.split('?')[0];
      if (u.startsWith('/_velora/api/')) { if (u.endsWith('/search')) { searches++; state = 'searching'; } a.setHeader('Content-Type', 'application/json'); return a.end(JSON.stringify({ paired: true, state, at: null, next: '/#/home', message: '', networks: 1, round: state === 'searching' ? 1 : 0 })); }
      try { const body = readFileSync(new URL(file(u === '/_velora/start' ? '/_velora/start.html' : u), import.meta.url)); a.setHeader('Content-Type', u.endsWith('.js') ? 'text/javascript' : u.endsWith('.css') ? 'text/css' : u.endsWith('.png') ? 'image/png' : 'text/html; charset=utf-8'); a.end(body); }
      catch { a.statusCode = 404; a.end(); }
    });
    await new Promise(go => srv.listen(0, '127.0.0.1', go));
    const s = await launch({ width: 390, height: 844, mobile: true });
    try {
      await s.go('http://127.0.0.1:' + srv.address().port + '/_velora/start', 1500);
      ok(await s.eval(`!document.getElementById('retry').hidden`), 'not found: Try again is there');
      for (let i = 0; i < 40 && !searches; i++) await sleep(250);
      ok(searches >= 1, 'and it looked again without a tap');
      await sleep(900);
      ok(await s.eval(`/Still looking/.test(document.getElementById('say').textContent) && !document.getElementById('retry').hidden && !document.getElementById('busy').hidden`), 'it says it is still looking, and the button stays');
    } finally { await s.close(); srv.close(); }
  });

  await test('Phone: every page fits the screen (portrait), no errors', async () => {
    for (const r of ['#/home', '#/gallery', '#/gallery/feed', '#/gallery/timeline', '#/gallery/wall', '#/gallery/orbit', '#/gallery/favs', '#/gallery/deck', '#/vault', '#/settings', '#/activity']) {
      await p.eval(`location.hash = '${r}'`); await sleep(1300);
      const w = await p.eval(`({ sw: document.documentElement.scrollWidth, iw: innerWidth })`);
      ok(w.sw <= w.iw + 1, r + ' wider than the screen (' + w.sw + ' > ' + w.iw + ')');
    }
    const first = await p.eval(`[...document.querySelectorAll('a')].length`); ok(first > 0, 'links');
    ok(errors().length === 0, 'console errors: ' + errors().join(' | '));
  });

  await test('Phone (7.0.0): Terra - a person\'s globe from her page, it fits the screen, a swipe turns it, a tap on a photo opens it; the everyone-globe is a Settings switch (off)', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(1000);
    ok(!/Terra/.test(await p.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent).join(',')`)), 'no Terra tab on the phone while the switch is off');
    await p.eval(`[...document.querySelectorAll('.mgrid .muse')].find(a => !/Contact Sheet/.test(a.textContent)).click()`); await sleep(1400);
    ok(await p.eval(`!!document.querySelector('[data-terra-link]')`), 'her page has a Terra button on the phone');
    await p.eval(`document.querySelector('[data-terra-link]').click()`);
    for (let i = 0; i < 40 && !await p.eval(`!!(document.querySelector('.tr-stage') && document.querySelector('.tr-stage').__terra && document.querySelector('.tr-stage').__terra.count() > 0)`); i++) await sleep(250);
    await sleep(800);
    const st = expr => p.eval(`(() => { const s = document.querySelector('.tr-stage'); return s && s.__terra ? (${expr}) : null; })()`);
    ok(await st(`s.__terra.count()`) > 0 && ['gl', 'css'].includes(await st(`s.__terra.engine()`)), 'the globe is there on the phone: ' + await st(`s.__terra.count() + ' photos, ' + s.__terra.engine()`));
    const w = await p.eval(`({ sw: document.documentElement.scrollWidth, iw: innerWidth, r: (() => { const r = document.querySelector('.tr-stage').getBoundingClientRect(); return [r.left, r.right, r.height]; })(), pill: (() => { const r = document.querySelector('.tr-pill').getBoundingClientRect(); return [r.left, r.right]; })() })`);
    ok(w.sw <= w.iw + 1 && w.r[0] >= -1 && w.r[1] <= w.iw + 1 && w.r[2] >= 300 && w.pill[0] >= -1 && w.pill[1] <= w.iw + 1, 'it fits the screen (' + JSON.stringify(w) + ')');
    const rot0 = await st(`s.__terra.rot()`), c = await p.eval(`(() => { const r = document.querySelector('.tr-stage').getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; })()`);
    await swipe(c.x - 60, c.y, c.x + 60, c.y + 20); await sleep(300);
    ok(Math.abs((await st(`s.__terra.rot()`))[1] - rot0[1]) > .2, 'a swipe turns the globe');
    await sleep(1000);
    let fr = null;
    for (let k = 0; k < 3 && !/\/@[0-9a-f]{12}/.test(await p.eval(`location.hash`)); k++) {     // a tap lands on the photo in front at that moment: try again if the globe had just turned on
      fr = await st(`s.__terra.front()`);
      await touch('touchStart', fr.x, fr.y); await sleep(40); await touch('touchEnd'); await sleep(1200);
    }
    ok(/\/@[0-9a-f]{12}/.test(await p.eval(`location.hash`)), 'a tap on a photo opens it: ' + JSON.stringify(fr) + ' ' + await p.eval(`innerHeight + ' ' + location.hash + ' ' + scrollY`));
    await p.eval(`history.back()`); await sleep(600);
    await p.eval(`location.hash = '#/settings'`); await sleep(900);
    await p.eval(`location.hash = '#/settings/gallery'`); await sleep(900);
    ok(await p.eval(`(document.querySelector('[role=switch][aria-label="Terra"]') || { getAttribute: () => 'none' }).getAttribute('aria-checked')`) === 'false', 'Settings > Gallery on the phone has the Terra switch, Off');
    ok(errors().length === 0, 'console errors: ' + errors().join(' | '));
  });

  await test('Phone (7.0.0): People info - a phone reads what the laptop wrote on a person\'s page, cannot change it (the laptop refuses), and has no Birthday or Edit button', async () => {
    const lap = await launch();
    await lap.go(BASE + '/', 1500); await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
    await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
    const who = await p.eval(`import('/app/js/gallery/lib.js').then(async L => { await L.load(); return L.S.muses.filter(m => !L.isSheet(m))[0].name; })`);
    const lapPost = (path, body) => lap.eval(`fetch('${path}', { method: 'POST', headers: { 'X-Velora': '1', 'X-Muse': '1' }, body: ${JSON.stringify(body)} }).then(r => r.status)`);
    const lapGet = path => lap.eval(`fetch('${path}', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
    await lapPost('/api/people/columns', ['birthday\tdate\tBirthday\t', 'c1\ttext\tBorn place\t', 'c2\tlongtext\tNotes\t'].join('\n'));
    ok(await lapPost('/api/people/cells', who + '\tc1\tPhone Town\n' + who + '\tbirthday\t1999-04-05') === 200, 'the laptop writes details for ' + who);
    const t = await p.eval(`fetch('/api/people').then(r => r.json())`);
    ok(t.canEdit === false && t.rows[who] && t.rows[who].c1 === 'Phone Town' && t.people.includes(who), 'the phone reads the table and is told it can only read');
    ok(await p.eval(`fetch('/api/people/cells', { method: 'POST', headers: { 'X-Velora': '1', 'X-Muse': '1' }, body: ${JSON.stringify(who + '\tc1\thacked')} }).then(r => r.status)`) === 403, 'a change sent from the phone is refused by the laptop (403)');
    ok((await lapGet('/api/people')).rows[who].c1 === 'Phone Town', 'and nothing changed');
    await p.eval(`import('/app/js/gallery/people.js').then(P => P.ensure(true))`);
    const ref = await p.eval(`import('/app/js/gallery/lib.js').then(L => L.ref(${JSON.stringify(who)}))`);
    await p.eval(`location.hash = '#/gallery/muse/${ref}'`); await sleep(2000);
    ok(/Phone Town/.test(await p.eval(`(document.querySelector('[data-pi-card]') || {}).textContent || ''`)), 'her page on the phone shows the details card');
    ok(!await p.eval(`!!document.querySelector('[data-pi-card] a[href="#/settings/people"]')`) && !await p.eval(`[...document.querySelectorAll('.m-copy .btn')].some(x => /Set birthday|April/.test(x.textContent))`), 'no Edit link and no Birthday button on the phone (editing is the laptop\'s)');
    const w = await p.eval(`({ sw: document.documentElement.scrollWidth, iw: innerWidth })`);
    ok(w.sw <= w.iw + 1, 'it fits the screen (' + JSON.stringify(w) + ')');
    // leave the sample folder as found
    const t0 = await lapGet('/api/people'); const lines = [];
    for (const n of t0.people) { for (const c of t0.columns) lines.push(n + '\t' + c.id + '\t'); lines.push(n + '\t_on\t1'); }
    await lapPost('/api/people/cells', lines.join('\n'));
    await lap.close();
    await p.eval(`location.hash = '#/gallery'`); await sleep(400);
  });

  await test('Phone: the Spectrum (4.5.2) fits the screen - every photo whole in its own shape, the colour bar works by touch, a tile opens the viewer', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(800);
    ok(/Spectrum/.test(await p.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent).join(',')`)), 'Spectrum is in the phone menu');
    ok(!/Canvas/.test(await p.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent).join(',')`)), 'the Canvas (PC only) is not on the phone');
    await p.eval(`location.hash = '#/gallery/spectrum'`); await sleep(3000);
    const room = `document.querySelector('.sp-room').__velora`;
    const geo = () => p.eval(`(() => { const r = document.querySelector('.sp-room').getBoundingClientRect(); return { rw: Math.round(r.width), sw: document.documentElement.scrollWidth, iw: innerWidth, tiles: [...document.querySelectorAll('.sp-tile:not(.gone)')].map(t => { const b = t.getBoundingClientRect(); return { l: Math.round(b.left - r.left), r: Math.round(b.right - r.left), w: b.width, h: b.height }; }) }; })()`);
    let g = await geo(), t = await p.eval(`${room}.tiles()`);
    ok(t.length > 10, 'the room shows photos on the phone: ' + t.length);
    ok(g.sw <= g.iw + 1, 'the page is not wider than the screen (' + g.sw + ' > ' + g.iw + ')');
    ok(g.tiles.every(x => x.l >= -1 && x.r <= g.rw + 1), 'every tile is inside the screen width ' + g.rw + ': ' + JSON.stringify(g.tiles.filter(x => x.l < -1 || x.r > g.rw + 1).slice(0, 3)));
    ok(t.every(x => Math.abs(x.w / x.h - x.pw / x.ph) < .004), 'every photo whole in its own shape (no cropping)');
    ok(t.every(x => x.w >= 50 && x.h >= 50), 'no tile too small to see');
    // a very wide panorama and a very tall photo alone in a row never push past the screen (the layout is the same code the phone runs)
    const ext = await p.eval(`import('/app/js/gallery/spectrum.js').then(m => { const mk = (w, h) => ({ p: { w, h } }), W = ${g.rw}, bad = []; for (const list of [[mk(8000, 1000)], [mk(1000, 8000)], [mk(6000, 1000), mk(1000, 1000)], [mk(3000, 2000), mk(8000, 1000)], [mk(3000, 2000), mk(2000, 3000), mk(5000, 1000)]]) { const L = m.layoutRows(list, W, 140); for (const t of L.tiles) if (t.x + t.w > W + 1 || Math.abs(t.w / t.h - t.p.w / t.p.h) > .004) bad.push(Math.round(t.x + t.w)); } return bad; })`);
    ok(ext.length === 0, 'extreme shapes (panorama, tall) stay inside ' + g.rw + ' px and keep their shape: ' + ext);
    // the colour bar by touch: tap near the right end, then drag back
    const bar = await p.eval(`(() => { const r = document.querySelector('.sp-hues').getBoundingClientRect(); return { x: r.left, w: r.width, y: r.top + r.height / 2, h: r.height }; })()`);
    ok(bar.w > 250 && bar.h >= 30, 'the colour bar is big enough to touch: ' + Math.round(bar.w) + ' x ' + Math.round(bar.h));
    await swipe(bar.x + bar.w * .2, bar.y, bar.x + bar.w * .62, bar.y); await sleep(1500);
    const hue = await p.eval(`${room}.want.hue`);
    ok(hue !== null && hue > 150 && hue < 260, 'dragging the bar with a finger picks a colour: ' + hue);
    t = await p.eval(`${room}.tiles()`); g = await geo();
    ok(t.length > 5 && g.tiles.every(x => x.r <= g.rw + 1) && t.every(x => Math.abs(x.w / x.h - x.pw / x.ph) < .004), 'after the colour changed: photos still whole and inside the screen');
    ok((await p.eval(`document.documentElement.scrollWidth`)) <= (await p.eval(`innerWidth`)) + 1, 'the chips and the buttons wrap: no sideways scrolling');
    await p.eval(`document.querySelector('.sp-tile:not(.gone)').click()`); await sleep(1500);
    const v = await p.eval(`(() => { const v = document.querySelector('.viewer'); if (!v) return null; const s = v.querySelector('.v-stage').getBoundingClientRect(), i = v.querySelector('.v-img').getBoundingClientRect(); return { iw: innerWidth, sl: Math.round(s.left), sw: Math.round(s.width), il: Math.round(i.left), ir: Math.round(i.right), vw: v.scrollWidth }; })()`);
    ok(v && v.sl === 0 && v.sw === v.iw && v.il >= 0 && v.ir <= v.iw + 1 && v.vw <= v.iw, 'a Spectrum tile opens the full-screen viewer that fits the phone exactly: ' + JSON.stringify(v));
    await p.eval(`history.back()`); await sleep(700);
    ok(errors().length === 0, 'console errors: ' + errors().join(' | '));
  });

  await test('Phone: Settings -> Gallery (4.5.2) - the switches fit and are easy to touch, Save changes works, Glacier row (lite engine), no Canvas row', async () => {
    await p.eval(`location.hash = '#/settings/gallery'`); await sleep(1500);                    // 5.0: Settings -> Gallery is its own page on the phone
    const m = await p.eval(`(() => { const c = document.querySelector('.card.glass'); if (!c) return null; const cr = c.getBoundingClientRect(), sw = [...c.querySelectorAll('button.sw')].map(b => { const r = b.getBoundingClientRect(), row = b.closest('.setting').getBoundingClientRect(); return { n: b.getAttribute('aria-label'), w: Math.round(r.width), rowH: Math.round(row.height), inside: r.left >= cr.left && r.right <= cr.right + 1 }; }); return { sw, cw: Math.round(cr.width), iw: innerWidth, sc: document.documentElement.scrollWidth, text: c.innerText }; })()`);
    ok(m && m.sw.length >= 5, 'the gallery switches are there: ' + (m && m.sw.map(x => x.n).join(',')));
    ok(m.sc <= m.iw + 1, 'Settings is not wider than the screen');
    ok(m.sw.every(x => x.inside), 'every switch is inside the card');
    ok(m.sw.every(x => x.rowH >= 52), 'each row is tall enough to touch the switch (' + m.sw.map(x => x.rowH).join(',') + ')');
    ok(!m.sw.some(x => /Canvas/.test(x.n)), 'Canvas is not offered on the phone: ' + m.sw.map(x => x.n).join(','));
    ok(m.sw.some(x => x.n === 'Spectrum'), 'Spectrum has its switch');
    // 5.0: the Glacier look moved to Settings -> Look (with Neon), still on the phone with its lighter version
    await p.eval(`location.hash = '#/settings/look'`); await sleep(1000);
    const lk = await p.eval(`({ sw: [...document.querySelectorAll('[role=switch]')].map(x => x.getAttribute('aria-label')), text: (document.querySelector('.glacier-row') || {}).innerText || '' })`);
    ok(lk.sw.includes('Glacier look') && lk.sw.includes('Neon look'), 'Glacier look (and Neon look) are offered on the phone: ' + lk.sw.join(','));
    ok(/lighter on a phone/i.test(lk.text), 'the Glacier row explains the lighter phone version');
    await p.eval(`location.hash = '#/settings/gallery'`); await sleep(1000);
    const before = await p.eval(`document.querySelector('[role=switch][aria-label="Wall"]').getAttribute('aria-checked')`);
    await p.eval(`document.querySelector('[role=switch][aria-label="Wall"]').scrollIntoView({ block: 'center' })`); await sleep(300);
    const pt = await p.eval(`(() => { const r = document.querySelector('[role=switch][aria-label="Wall"]').getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; })()`);
    await touch('touchStart', pt.x, pt.y); await touch('touchEnd'); await sleep(500);
    ok(await p.eval(`document.querySelector('[role=switch][aria-label="Wall"]').getAttribute('aria-checked')`) !== before, 'a finger tap turns the switch (nothing reloads)');
    const bar = await p.eval(`(() => { const b = document.querySelector('.set-save'), r = b.getBoundingClientRect(), s = b.querySelector('.btn.primary').getBoundingClientRect(); return { dirty: b.classList.contains('dirty'), msg: b.querySelector('.set-msg').textContent, top: Math.round(r.top), bottom: Math.round(r.bottom), ih: innerHeight, tb: Math.round((document.querySelector('.tabbar') || { getBoundingClientRect: () => ({ top: -1 }) }).getBoundingClientRect().top), inView: r.bottom <= innerHeight + 1 && r.top >= 0, right: Math.round(s.right), iw: innerWidth, saveH: Math.round(s.height), text: b.innerText }; })()`);
    ok(bar.dirty && /1 change/.test(bar.msg), 'the bar says what is not saved: ' + bar.msg);
    ok(bar.inView && bar.right <= bar.iw && bar.bottom <= bar.tb + 1, 'the Save changes bar is on the screen, above the tab bar, inside its width: ' + JSON.stringify(bar));
    ok(bar.saveH >= 36, 'Save changes is a big enough button: ' + bar.saveH + ' px');
    await p.eval(`document.querySelector('.set-save .btn.primary').click()`); await sleep(900);
    ok(await p.eval(`document.querySelector('[role=switch][aria-label="Wall"]').getAttribute('aria-checked')`) !== before, 'Save changes keeps it');
    await p.eval(`location.hash = '#/gallery'`); await sleep(900);
    const tabs = await p.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent).join(',')`);
    ok(/Wall/.test(tabs) === (before !== 'true'), 'the gallery menu follows the switch (' + tabs + ')');
    // put it back
    await p.eval(`location.hash = '#/settings/gallery'`); await sleep(1000);
    await p.eval(`document.querySelector('[role=switch][aria-label="Wall"]').click()`); await sleep(200); await p.eval(`document.querySelector('.set-save .btn.primary').click()`); await sleep(700);
    ok(await p.eval(`document.querySelector('[role=switch][aria-label="Wall"]').getAttribute('aria-checked')`) === before, 'put back as it was');
    ok(errors().length === 0, 'console errors: ' + errors().join(' | '));
  });

  await test('Phone: Glacier look (4.5.3) - the lite engine: glass on the big surfaces only, static colour, light and dark', async () => {
    const was = await p.eval(`localStorage.getItem('velora.prefs') || '{}'`);
    try {
      for (const th of ['dark', 'light']) {
        await p.eval(`localStorage.setItem('velora.prefs', JSON.stringify({ theme: '${th}', glacier: 'on' })); location.reload()`); await sleep(2500);
        for (const page of ['#/gallery', '#/settings']) {
          await p.eval(`location.hash = '${page}'`); await sleep(900);
          const g = await p.eval(`(() => { const d = document.documentElement.dataset, bar = document.querySelector('.tabbar, .rail'), pill = document.querySelector('.g-tab'); const bf = e => e ? getComputedStyle(e).backdropFilter : ''; return { gl: d.glacier, en: d.glacierEngine, th: d.themeResolved, bar: bf(bar), pill: bf(pill), anim: getComputedStyle(document.body, '::before').animationName, sw: document.documentElement.scrollWidth <= innerWidth + 1 }; })()`);
          ok(g.gl === 'on' && g.en === 'lite' && g.th === th, th + ' ' + page + ': lite engine: ' + JSON.stringify(g));
          ok(/blur/.test(g.bar) && !/blur/.test(g.pill || ''), th + ' ' + page + ': the bar is glass, small controls are not blurred: ' + JSON.stringify(g));
          ok(g.anim === 'none' && g.sw, th + ' ' + page + ': the colour does not move, nothing overflows');
        }
      }
    } finally { await p.eval(`localStorage.setItem('velora.prefs', ${JSON.stringify(was)}); location.reload()`); await sleep(2000); await p.eval(`location.hash = '#/home'`); await sleep(600); }
    ok(errors().length === 0, 'console errors: ' + errors().join(' | '));
  });

  await test('Phone: My songs (4.5.5) - the songs on the PC are listed in the music panel, fit the screen, and a tap picks one', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
    await p.eval(`document.querySelector('.md-open').click()`); await sleep(500);
    for (let i = 0; i < 40 && await p.eval(`document.querySelectorAll('.mp-song').length`) < 3; i++) await sleep(250);
    const g = await p.eval(`(() => { const pn = document.querySelector('.music-panel').getBoundingClientRect(), r = [...document.querySelectorAll('.mp-song')].map(x => x.getBoundingClientRect()); return { n: r.length, left: Math.round(pn.left), right: Math.round(pn.right), iw: innerWidth, rowH: Math.round(Math.min(...r.map(x => x.height))), sw: document.documentElement.scrollWidth, head: document.querySelector('.mp-mine-h').textContent }; })()`);
    ok(g.n === 4 && /My songs/.test(g.head), 'the songs are listed on the phone: ' + JSON.stringify(g));
    ok(g.left >= 0 && g.right <= g.iw && g.sw <= g.iw + 1, 'the panel fits the phone screen: ' + JSON.stringify(g));
    ok(g.rowH >= 40, 'each song is big enough to tap: ' + g.rowH + ' px');
    const pt = await p.eval(`(() => { const r = [...document.querySelectorAll('.mp-song')].find(x => /Mid Tone/.test(x.textContent)); r.scrollIntoView({ block: 'center' }); const q = r.getBoundingClientRect(); return { x: q.left + q.width / 2, y: q.top + q.height / 2 }; })()`);
    await sleep(300);
    const pt2 = await p.eval(`(() => { const q = [...document.querySelectorAll('.mp-song')].find(x => /Mid Tone/.test(x.textContent)).getBoundingClientRect(); return { x: q.left + q.width / 2, y: q.top + q.height / 2 }; })()`);
    await touch('touchStart', pt2.x, pt2.y); await touch('touchEnd'); await sleep(900);
    const st = await p.eval(`import('/app/js/sound/player.js').then(m => ({ source: m.st.source, title: m.st.track && m.st.track.title }))`);
    ok(st.source === 'mine' && st.title === 'Mid Tone', 'a tap picks the song: ' + JSON.stringify(st));
    await p.eval(`import('/app/js/sound/player.js').then(m => m.pause())`); await sleep(300);
    await p.eval(`document.querySelector('.music-panel .mp-head .md-mini').click()`); await sleep(300);
    ok(errors().length === 0, 'console errors: ' + errors().join(' | '));
  });

  await test('Phone: the mobile upgrade (4.5.5) - roomy Settings rows, a solid music panel, a dock that steps aside, tabs that show there are more, a screen that stays on', async () => {
    // 1. Settings: a row with a 3-way switch puts the switch BELOW its words, full width
    await p.eval(`location.hash = '#/settings/look'`); await sleep(1200);
    const rows = await p.eval(`[...document.querySelectorAll('.setting')].filter(r => r.querySelector(':scope > .seg')).map(r => { const w = r.querySelector('.what').getBoundingClientRect(), s = r.querySelector('.seg').getBoundingClientRect(), q = r.getBoundingClientRect(); return { below: s.top >= w.bottom - 1, wide: Math.round(s.width / q.width * 100), words: Math.round(w.width / q.width * 100) }; })`);
    ok(rows.length >= 3 && rows.every(r => r.below && r.wide >= 90 && r.words >= 90), 'Theme, Motion and Text size: the switch is below the words and the words have the whole width: ' + JSON.stringify(rows));
    // 2. the dock steps aside while the page scrolls down, returns on scroll up, and a tap on its edge only brings it back
    const dockTucked = () => p.eval(`document.querySelector('.music-dock').classList.contains('tuck')`);
    await p.eval(`scrollTo(0, 0)`); await sleep(300);
    ok(!await dockTucked(), 'at the top the dock is in place');
    await p.eval(`scrollTo(0, 250)`); await sleep(250); await p.eval(`scrollTo(0, 520)`); await sleep(350);
    ok(await dockTucked(), 'scrolling down slides the dock out of the way');
    await p.eval(`scrollTo(0, 380)`); await sleep(350);
    ok(!await dockTucked(), 'scrolling up brings it back');
    await p.eval(`scrollTo(0, 250)`); await sleep(250); await p.eval(`scrollTo(0, 560)`); await sleep(350);
    await p.eval(`document.querySelector('.music-dock').click()`); await sleep(300);
    ok(!await dockTucked() && !await p.eval(`!!document.querySelector('.music-panel')`), 'a tap on the tucked dock brings it back and does not press anything');
    await p.eval(`scrollTo(0, 0)`); await sleep(300);
    // 3. the music panel is solid: nothing of the page shows through it
    await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
    await p.eval(`document.querySelector('.md-open').click()`); await sleep(600);
    const pan = await p.eval(`(() => { const d = document.querySelector('.music-dock'), pn = document.querySelector('.music-panel'), c = getComputedStyle(pn).backgroundColor; return { op: getComputedStyle(d).opacity, dbf: getComputedStyle(d).backdropFilter, bg: c, pbf: getComputedStyle(pn).backdropFilter }; })()`);
    ok(pan.op === '1' && pan.dbf === 'none' && pan.pbf === 'none' && !/\//.test(pan.bg) && /^rgb\(/.test(pan.bg), 'the open music panel is solid (no see-through, no blur on the dock): ' + JSON.stringify(pan));
    await p.eval(`document.querySelector('.music-panel .mp-head .md-mini').click()`); await sleep(300);
    // 4. the Gallery tabs: more of them than the screen is wide -> a fade hint, and the tab of this page starts in view
    await p.eval(`location.hash = '#/gallery/spectrum'`); await sleep(1500);
    const nav = await p.eval(`(() => { const n = document.querySelector('.g-nav'), c = n.querySelector('[aria-current="page"]').getBoundingClientRect(), r = n.getBoundingClientRect(); return { wide: n.scrollWidth > n.clientWidth, cls: n.className, inView: c.left >= r.left - 1 && c.right <= r.right + 1 }; })()`);
    ok(nav.wide && /more-/.test(nav.cls) && nav.inView, 'the tabs show there are more to the side, and this page\'s tab is in view: ' + JSON.stringify(nav));
    // 5. the screen stays on while the slideshow plays (the browser may refuse it; the request itself is what we count)
    const aw = await p.eval(`import('/app/js/gallery/awake.js').then(m => { const s = []; const a = m.keepAwake(), b = m.keepAwake(); s.push(m.awakeState().wanted); a(); a(); s.push(m.awakeState().wanted); b(); s.push(m.awakeState().wanted); return s.join(','); })`);
    ok(aw === '2,1,0', 'several callers can ask; the screen is let go when the last one is done (' + aw + ')');
    await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
    await p.eval(`document.querySelector('.mgrid .muse').click()`); await sleep(1500);
    await p.eval(`document.querySelector('.gm').click()`); await sleep(1500);
    await p.eval(`document.querySelector('.viewer [aria-label="Autoplay"]').click()`); await sleep(400);
    ok(await p.eval(`import('/app/js/gallery/awake.js').then(m => m.awakeState().wanted)`) === 1, 'autoplay in the viewer asks to keep the screen on');
    await p.eval(`document.querySelector('.viewer [aria-label="Autoplay"]').click()`); await sleep(300);
    ok(await p.eval(`import('/app/js/gallery/awake.js').then(m => m.awakeState().wanted)`) === 0, 'stopping the autoplay lets the screen go');
    await p.eval(`document.querySelector('.viewer [aria-label="Autoplay"]').click()`); await sleep(300);
    await p.eval(`history.back()`); await sleep(900);
    ok(await p.eval(`!document.querySelector('.viewer')`) && await p.eval(`import('/app/js/gallery/awake.js').then(m => m.awakeState().wanted)`) === 0, 'closing the viewer while it plays lets the screen go too');
    ok(errors().length === 0, 'console errors: ' + errors().join(' | '));
  });

  await test('Phone: the new gallery pages (4.5.5) - Moments, Pulse, Tunnel, Bubbles, Sky, Compare, Select several, and the split Settings', async () => {
    const tabs = () => p.eval(`[...document.querySelectorAll('.g-nav a, .g-nav button')].map(e => e.textContent.trim()).join(',')`);
    const awake = () => p.eval(`import('/app/js/gallery/awake.js').then(m => m.awakeState().wanted)`);
    const tapAt = async (x, y) => { await touch('touchStart', x, y); await sleep(40); await touch('touchEnd'); };
    await p.eval(`location.hash = '#/gallery'`); await sleep(1300);
    const t0 = await tabs();
    ok(/Moments/.test(t0) && /Pulse/.test(t0) && /Tunnel/.test(t0) && /Bubbles/.test(t0) && /Sky/.test(t0) && /Compare/.test(t0) && !/Canvas/.test(t0), 'the phone has the six new tabs and no Canvas: ' + t0);
    // Moments
    await p.eval(`location.hash = '#/gallery/moments'`); await sleep(1800);
    const mo = await p.eval(`({ cards: document.querySelectorAll('.mo-card').length, chips: [...document.querySelectorAll('.mo-chip[data-mood]')].map(c => c.dataset.mood).join(), why: !!document.querySelector('.mo-why span'), fit: document.querySelector('.mo-feed').getBoundingClientRect().bottom <= innerHeight, sw: document.documentElement.scrollWidth <= innerWidth + 1 })`);
    ok(mo.cards >= 3 && mo.chips === 'today,warm,cool,soft,night' && mo.why && mo.fit && mo.sw, 'Moments: cards with a reason, the mood chips, fits the screen: ' + JSON.stringify(mo));
    await p.eval(`document.querySelector('.mo-chip[data-mood="warm"]').click()`); await sleep(400);
    ok(await p.eval(`document.querySelector('.mo-chip[data-mood="warm"]').getAttribute('aria-pressed')`) === 'true', 'a mood chip can be picked');
    // Pulse
    await p.eval(`location.hash = '#/gallery/pulse'`); await sleep(1800);
    ok(await awake() === 1, 'Pulse asks to keep the screen on');
    const pu = await p.eval(`(() => { const s = document.querySelector('.pu-stage').getBoundingClientRect(); return { x: s.left + s.width / 2, y: s.top + s.height / 3, w: s.width, iw: innerWidth, who: document.querySelector('.pu-who').textContent }; })()`);
    ok(pu.w <= pu.iw && pu.who.length > 0, 'Pulse: the stage fits the phone and names the muse: ' + JSON.stringify(pu));
    // 5.0.2 (owner): a proper rectangle - all four corners the same small rounding, no arch on top
    const rad = await p.eval(`(() => { const c = getComputedStyle(document.querySelector('.pu-stage')); return [c.borderTopLeftRadius, c.borderTopRightRadius, c.borderBottomLeftRadius, c.borderBottomRightRadius]; })()`);
    ok(rad.every(r => r === rad[0] && !/ /.test(r) && parseFloat(r) <= 32), 'Pulse is a rectangle (same small corners, no curved top): ' + rad.join(' | '));
    await tapAt(pu.x, pu.y); await sleep(500);
    ok(await p.eval(`document.querySelector('.pu-fx').textContent`) !== '-', 'a tap makes a cut with an effect');
    await p.eval(`location.hash = '#/gallery'`); await sleep(900);
    ok(await awake() === 0, 'leaving Pulse lets the screen go');
    // Tunnel
    await p.eval(`location.hash = '#/gallery/tunnel'`); await sleep(2200);
    const tu = await p.eval(`(() => { const c = document.querySelector('.tu-stage canvas'), g = c.getContext('2d'), seen = new Set(); for (let i = 0; i < 40; i++) { const d = g.getImageData(Math.floor(c.width * ((i % 8) + .5) / 8), Math.floor(c.height * (Math.floor(i / 8) + .5) / 5), 1, 1).data; seen.add(d[0] + ',' + d[1] + ',' + d[2]); } return { colours: seen.size, w: c.width }; })()`);
    ok(tu.colours >= 6, 'Tunnel: the canvas is drawn (not blank): ' + JSON.stringify(tu));
    // Bubbles: a tap pops one, shows the photo big, and a new one floats in
    await p.eval(`location.hash = '#/gallery/bubbles'`); await sleep(1800);
    const bb = await p.eval(`(() => { const s = document.querySelector('.bb-stage').getBoundingClientRect(); const b = [...document.querySelectorAll('.bb:not(.pop)')].map(e => e.getBoundingClientRect()).find(r => r.top > s.top + 20 && r.bottom < s.bottom - 20 && r.left > 10 && r.right < innerWidth - 10); return b ? { x: b.left + b.width / 2, y: b.top + b.height / 2, n: document.querySelectorAll('.bb').length } : null; })()`);
    ok(bb && bb.n >= 6, 'Bubbles: bubbles are floating: ' + JSON.stringify(bb));
    await tapAt(bb.x, bb.y); await sleep(500);
    const after = await p.eval(`({ total: document.querySelector('.bb-total').textContent, show: !document.querySelector('.bb-show').hidden, n: document.querySelectorAll('.bb:not(.pop)').length })`);
    ok(after.total === 'Popped 1' && after.show && after.n >= 6, 'a tap pops a bubble, shows its photo big, and another floats up: ' + JSON.stringify(after));
    // Sky
    await p.eval(`location.hash = '#/gallery/sky'`); await sleep(2000);
    const sk = await p.eval(`(() => { const c = document.querySelector('.sk-stage canvas'); return { n: c && c.__velora ? c.__velora.names().length : -1, fits: c.getBoundingClientRect().right <= innerWidth + 1 }; })()`);
    ok(sk.n >= 2 && sk.fits, 'Sky: a cluster for each muse, fits the phone: ' + JSON.stringify(sk));
    // Compare
    await p.eval(`location.hash = '#/gallery/compare'`); await sleep(1800);
    const cp = await p.eval(`(() => { const st = document.querySelector('.cp-stage').getBoundingClientRect(); return { imgs: document.querySelectorAll('.cp-img').length, keep: document.querySelectorAll('.cp-keep').length, fits: st.right <= innerWidth + 1 && st.bottom < innerHeight, x: st.left + st.width * .25, y: st.top + st.height / 2 }; })()`);
    ok(cp.imgs === 2 && cp.keep === 2 && cp.fits, 'Compare: two photos, two keep buttons, fits: ' + JSON.stringify(cp));
    await touch('touchStart', cp.x + 100, cp.y); await touch('touchMove', cp.x, cp.y); await touch('touchEnd'); await sleep(300);
    const v = +await p.eval(`document.querySelector('.cp-line').getAttribute('aria-valuenow')`);
    ok(v < 45, 'dragging the slider on the phone moves it (' + v + ')');
    // Select several: press and hold a photo
    await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
    await p.eval(`document.querySelector('.mgrid .muse').click()`); await sleep(1500);
    await p.eval(`document.querySelector('.gm').scrollIntoView({ block: 'center' })`); await sleep(500);
    const tile = await p.eval(`(() => { const r = document.querySelector('.gm').getBoundingClientRect(); const top = Math.max(r.top, 0), bot = Math.min(r.bottom, innerHeight - 90); return { x: r.left + r.width / 2, y: (top + bot) / 2 }; })()`);
    await touch('touchStart', tile.x, tile.y); await sleep(750); await touch('touchEnd'); await sleep(400);
    const sel = await p.eval(`({ on: document.querySelectorAll('.sel-on').length, bar: !!document.querySelector('.sel-bar'), viewer: !!document.querySelector('.viewer') })`);
    ok(sel.on === 1 && sel.bar && !sel.viewer, 'a long press picks the photo (and does not open it): ' + JSON.stringify(sel));
    await p.eval(`[...document.querySelectorAll('.sel-bar button')].find(b => b.textContent.trim() === 'Clear').click()`); await sleep(300);
    ok(await p.eval(`!document.querySelector('.sel-bar') && !document.querySelector('.sel-on')`), 'Clear lets go of them all');
    // Settings: two cards, a switch for each, and a page switched off disappears
    await p.eval(`location.hash = '#/settings/gallery'`); await sleep(1300);
    const st = await p.eval(`({ heads: [...document.querySelectorAll('h2.section-title')].map(h => h.textContent).filter(t => /^Gallery/.test(t)).join('|'), sw: [...document.querySelectorAll('[role=switch]')].map(x => x.getAttribute('aria-label')) })`);
    const need = ['Moments', 'Pulse', 'Tunnel', 'Bubbles', 'Sky', 'Compare', 'Memory book', 'Select several', 'Keep the screen on', 'Music button steps aside'];   // 5.1: the Memory book on the phone too
    ok(st.heads === 'Gallery · Ways to look|Gallery · Terra globe|Gallery · Live and tools|Gallery · More functions' && need.every(n => st.sw.includes(n)) && !st.sw.includes('Canvas'), 'Settings on the phone: two Gallery parts with every switch (and no Canvas): ' + JSON.stringify(st));
    await p.eval(`document.querySelector('[role=switch][aria-label="Pulse"]').click(); document.querySelector('.set-save .btn.primary').click()`); await sleep(900);
    await p.eval(`location.hash = '#/gallery'`); await sleep(1000);
    ok(!/Pulse/.test(await tabs()) && /Tunnel/.test(await tabs()), 'Pulse switched off: its tab is gone, the others stay: ' + await tabs());
    await p.eval(`location.hash = '#/gallery/pulse'`); await sleep(1200);
    ok(await p.eval(`!document.querySelector('.pu-stage') && !!document.querySelector('.mgrid')`), 'and its address shows the gallery home');
    await p.eval(`location.hash = '#/settings/gallery'`); await sleep(1000);
    await p.eval(`document.querySelector('[role=switch][aria-label="Pulse"]').click(); document.querySelector('.set-save .btn.primary').click()`); await sleep(900);
    // "Music button steps aside" off: the dock stays put while scrolling
    await p.eval(`document.querySelector('[role=switch][aria-label="Music button steps aside"]').click(); document.querySelector('.set-save .btn.primary').click()`); await sleep(900);
    await p.eval(`scrollTo(0, 250)`); await sleep(250); await p.eval(`scrollTo(0, 560)`); await sleep(350);
    ok(!await p.eval(`document.querySelector('.music-dock').classList.contains('tuck')`), 'with the tuck switched off the music button stays where it is');
    await p.eval(`document.querySelector('[role=switch][aria-label="Music button steps aside"]').click(); document.querySelector('.set-save .btn.primary').click()`); await sleep(900);
    await p.eval(`scrollTo(0, 0)`);
    ok(/Pulse/.test(await (async () => { await p.eval(`location.hash = '#/gallery'`); await sleep(900); return tabs(); })()), 'Pulse is back on again');
    ok(errors().length === 0, 'console errors: ' + errors().join(' | '));
  });

  await test('Phone: viewer - the ORIGINAL file, swipe to the next photo, swipe down to close', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
    await p.eval(`document.querySelector('.mgrid .muse').click()`); await sleep(1500);
    await p.eval(`document.querySelector('.gm').click()`); await sleep(1500);
    ok(await p.eval(`!!document.querySelector('.viewer')`), 'viewer open');
    ok(/^\/o\/[0-9a-f]{12}$/.test(await p.eval(`document.querySelector('.v-img').getAttribute('src')`)), 'shows /o/ (the original file)');
    const before = await p.eval('location.hash');
    await swipe(320, 420, 60, 430); await sleep(900);
    ok(await p.eval('location.hash') !== before, 'swipe left = next photo');
    await swipe(195, 300, 200, 650); await sleep(900);
    ok(await p.eval(`!document.querySelector('.viewer')`), 'swipe down closes');
  });

  await test('Phone: the full-screen viewer fills the screen exactly - never shifted or cut off (also opened from Swipe and Feed)', async () => {
    const geo = () => p.eval(`(() => { const v = document.querySelector('.viewer'); if (!v) return null; const s = v.querySelector('.v-stage').getBoundingClientRect(), b = v.querySelector('.v-bottom').getBoundingClientRect(), i = v.querySelector('.v-img').getBoundingClientRect(); return { iw: innerWidth, sl: Math.round(s.left), sw: Math.round(s.width), bw: Math.round(b.width), il: Math.round(i.left), ir: Math.round(i.right), vw: v.scrollWidth, nb: v.querySelectorAll('.v-bar button').length, out: [...v.querySelectorAll('.v-bar button')].filter(x => { const r = x.getBoundingClientRect(); return r.left < 0 || r.right > innerWidth || r.width < 30; }).length }; })()`);
    const fits = (g, what) => { ok(g && g.sl === 0 && g.sw === g.iw && g.bw <= g.iw && g.vw <= g.iw && g.il >= 0 && g.ir <= g.iw + 1, what + ' - the viewer is wider than the screen: ' + JSON.stringify(g)); ok(g && g.nb >= 6 && g.out === 0, what + ' - every button of the bottom row (Close too) is on the screen and big enough to touch: ' + JSON.stringify(g)); };
    await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
    await p.eval(`document.querySelector('.mgrid .muse').click()`); await sleep(1500);
    await p.eval(`document.querySelector('.gm').click()`); await sleep(1800);
    fits(await geo(), 'from the grid');
    await p.eval(`history.back()`); await sleep(800);
    await p.eval(`location.hash = '#/gallery/deck'`); await sleep(1500);
    await swipe(195, 520, 200, 200); await sleep(1800);                              // Swipe: up = full screen
    fits(await geo(), 'from Swipe');
    await p.eval(`history.back()`); await sleep(800);
    await p.eval(`location.hash = '#/gallery/feed'`); await sleep(1500);
    await p.eval(`document.querySelector('.f-open').click()`); await sleep(1800);
    fits(await geo(), 'from Feed');
    await p.eval(`history.back()`); await sleep(600);
  });

  await test('Settings on the phone: "Check for updates" says so when it is the newest, and asks the laptop', async () => {
    await p.eval(`location.hash = '#/settings/about'`); await sleep(1200);
    ok(await p.eval(`!!document.querySelector('#upd-btn')`), 'the button is in Settings on the phone');
    await p.eval(`document.querySelector('#upd-btn').click()`); await sleep(1500);
    ok(/newest Velora/.test(await p.eval(`document.querySelector('#upd-msg').textContent`)), 'says it is the newest when nothing is newer');
    ok(await p.eval(`!!document.querySelector('.shell')`), 'the app stays open (no reload)');
  });

  await test('5.0 Settings (phone): a list of topics, each opens its own page with a way back; Save battery', async () => {
    await p.eval(`location.hash = '#/settings'`); await sleep(1200);
    const l = await p.eval(`({ items: [...document.querySelectorAll('.set-item')].map(a => ({ t: a.querySelector('b').textContent, h: Math.round(a.getBoundingClientRect().height) })), wide: document.documentElement.scrollWidth <= innerWidth + 1, sw: document.querySelectorAll('[role=switch]').length })`);
    ok(l.items.map(x => x.t).join('|') === 'Look|Gallery|Gallery folders|Music|This phone|Policy|About & updates', 'the phone topics (no Security - a phone only opens folders): ' + l.items.map(x => x.t).join('|'));
    ok(l.items.every(x => x.h >= 60), 'every topic is a big row to touch (' + l.items.map(x => x.h).join(',') + ')');
    ok(l.wide && l.sw === 0, 'the list fits the screen and holds no switches itself');
    const r = await p.eval(`(() => { const a = document.querySelector('.set-item[data-topic="device"]').getBoundingClientRect(); return { x: a.left + a.width / 2, y: a.top + a.height / 2 }; })()`);
    await touch('touchStart', r.x, r.y); await touch('touchEnd'); await sleep(1100);
    const d = await p.eval(`({ hash: location.hash, h1: document.querySelector('main h1').textContent, back: !!document.querySelector('.set-back'), rows: [...document.querySelectorAll('.setting .what b')].map(b => b.textContent) })`);
    ok(d.hash === '#/settings/device' && d.h1 === 'This phone' && d.back, 'a tap opens This phone, with a way back: ' + JSON.stringify(d));
    ok(['Shake for a surprise', 'Save battery', 'Lock everything'].every(n => d.rows.includes(n)), 'This phone: shake, Save battery, lock (' + d.rows.join(', ') + ')');
    // Save battery: Off is kept, On again
    await p.eval(`[...document.querySelectorAll('[aria-label="Save battery"] button')].find(x => x.textContent === 'Off').click()`); await sleep(500);
    ok(await p.eval(`JSON.parse(localStorage.getItem('velora.prefs')).assist_calm === 'off'`), 'Save battery Off is kept');
    await p.eval(`[...document.querySelectorAll('[aria-label="Save battery"] button')].find(x => x.textContent === 'On').click()`); await sleep(500);
    ok(await p.eval(`JSON.parse(localStorage.getItem('velora.prefs')).assist_calm === 'on'`), 'and On again');
    // the way back, and the phone's Back
    await p.eval(`document.querySelector('.set-back').click()`); await sleep(900);
    ok(await p.eval(`location.hash === '#/settings' && !!document.querySelector('.set-list')`), 'Settings link goes back to the list');
    await p.eval(`location.hash = '#/settings/look'`); await sleep(900);
    await p.eval(`history.back()`); await sleep(900);
    ok(await p.eval(`location.hash === '#/settings' && !!document.querySelector('.set-list')`), 'Back from a topic returns to the list');
    // an unsaved switch shows a badge on its topic in the list
    await p.eval(`location.hash = '#/settings/look'`); await sleep(900);
    await p.eval(`document.querySelector('[role=switch][aria-label="Neon look"]').click()`); await sleep(200);
    await p.eval(`document.querySelector('.set-back').click()`); await sleep(900);
    ok(await p.eval(`(document.querySelector('.set-item[data-topic="look"] .set-badge') || {}).textContent === '1'`), 'the list shows 1 unsaved change on Look');
    await p.eval(`location.hash = '#/settings/look'`); await sleep(900);
    await p.eval(`[...document.querySelectorAll('.set-save button')].find(x => x.textContent === 'Discard').click()`); await sleep(300);
    ok(errors().length === 0, 'console errors: ' + errors().join(' | '));
  });

  await test('Phone: pull down on the gallery home to shuffle', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(1300); await p.eval('scrollTo(0, 0)');
    const order = () => p.eval(`[...document.querySelectorAll('.mgrid .muse b')].map(b => b.textContent).join(',')`);
    let changed = false;
    for (let i = 0; i < 4 && !changed; i++) {                                     // a shuffle can deal the same order by chance
      const a = await order();
      await swipe(195, 160, 195, 520); await sleep(900);
      changed = (await order()) !== a;
    }
    ok(changed, 'the muses were dealt in a new order');
  });

  await test('Phone: Swipe deck - right = ♥, left = next, up = original, undo', async () => {
    await p.eval(`location.hash = '#/gallery/deck'`); await sleep(1500);
    ok(await p.eval(`document.querySelectorAll('.deck-card').length`) >= 2, 'a stack of cards');
    const fit = await p.eval(`(() => { const t = document.querySelector('.tabbar').getBoundingClientRect().top; return { love: document.querySelector('.deck-btn.love').getBoundingClientRect().bottom, card: document.querySelector('.deck-stage').getBoundingClientRect().bottom, tab: t }; })()`);
    ok(fit.love <= fit.tab && fit.card <= fit.tab, 'cards and buttons fully above the tab bar (' + Math.round(fit.card) + '/' + Math.round(fit.love) + ' vs ' + Math.round(fit.tab) + ')');
    const favs0 = (await p.eval(`fetch('/api/library').then(r => r.json())`)).favs.length;
    const top = () => p.eval(`document.querySelector('.deck-tilt').lastElementChild.dataset.key`);
    const k0 = await top();
    await swipe(120, 420, 360, 430); await sleep(900);                              // right
    const favs1 = (await p.eval(`fetch('/api/library').then(r => r.json())`)).favs;
    ok(favs1.includes(k0) && favs1.length >= favs0, 'swipe right made it a favourite (kept in the folder)');
    const k1 = await top(); ok(k1 !== k0, 'the next card came up');
    await swipe(300, 420, 40, 430); await sleep(800);                               // left
    const k2 = await top(); ok(k2 !== k1, 'swipe left = next');
    await p.eval(`document.querySelector('.deck-btn.undo').click()`); await sleep(500);
    ok(await top() === k1, 'undo brings the last card back');
    await swipe(195, 520, 200, 200); await sleep(1300);                             // up
    ok(await p.eval(`!!document.querySelector('.viewer')`) && /^\/o\//.test(await p.eval(`document.querySelector('.v-img').getAttribute('src')`)), 'swipe up opens the ORIGINAL');
    await p.eval(`history.back()`); await sleep(700);
    await p.eval(`fetch('/api/favs?key=${k0}&on=0', { method: 'POST', headers: { 'X-Velora': '1' } })`);   // leave favourites as they were
    ok(errors().length === 0, 'console errors: ' + errors().join(' | '));
  });

  await test('Phone: hold a photo to peek; slide up opens it, letting go closes', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
    await p.eval(`document.querySelector('.mgrid .muse').click()`); await sleep(1500);
    const r = await p.eval(`(() => { const t = document.querySelector('.gm'); t.scrollIntoView({ block: 'center' }); const q = t.getBoundingClientRect(); return [q.left + q.width / 2, q.top + q.height / 2]; })()`); await sleep(400);
    await touch('touchStart', r[0], r[1]); await sleep(650);
    ok(await p.eval(`!!document.querySelector('.peek img')`), 'holding shows a large preview');
    await touch('touchEnd'); await sleep(300);
    ok(await p.eval(`!document.querySelector('.peek') && !document.querySelector('.viewer')`), 'letting go closes it (nothing opened)');
    await touch('touchStart', r[0], r[1]); await sleep(650);
    for (let i = 1; i <= 6; i++) { await touch('touchMove', r[0], r[1] - i * 20); await sleep(20); }
    ok(await p.eval(`document.querySelector('.peek').classList.contains('go')`), 'sliding up says "open"');
    await touch('touchEnd'); await sleep(1200);
    ok(await p.eval(`!!document.querySelector('.viewer')`), 'releasing after sliding up opens the photo');
    await p.eval(`history.back()`); await sleep(600);
  });

  await test('Phone: pinch the grid - apart = bigger tiles, together = smaller', async () => {
    await p.eval(`sessionStorage.setItem('velora.size', 'm'); location.hash = '#/gallery'`); await sleep(900);
    await p.eval(`document.querySelector('.mgrid .muse').click()`); await sleep(1500);
    const size = () => p.eval(`document.querySelector('.masonry').dataset.size`);
    ok(await size() === 'm', 'starts at M');
    const pinch = async (d0, d1) => {
      const cy = await p.eval(`(() => { const g = document.querySelector('.masonry'); g.scrollIntoView({ block: 'start' }); return Math.min(innerHeight - 120, g.getBoundingClientRect().top + 200); })()`), cx = 195, pts = d => [{ x: cx - d / 2, y: cy, id: 0 }, { x: cx + d / 2, y: cy, id: 1 }];
      await p.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: pts(d0) });
      for (let i = 1; i <= 8; i++) { await p.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: pts(d0 + (d1 - d0) * i / 8) }); await sleep(16); }
      await p.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] }); await sleep(700);
    };
    await pinch(80, 200); ok(await size() === 'l', 'fingers apart = L (' + await size() + ')');
    await pinch(240, 80); ok(['m', 's'].includes(await size()), 'fingers together = smaller (' + await size() + ')');
  });

  await test('Phone: On this day - photos from today in earlier years', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(1500);
    ok(await p.eval(`!!document.querySelector('.memories')`), 'the row is there');
    ok(/On this day/.test(await p.eval(`document.querySelector('.memories h2').textContent`)), 'titled "On this day"');
    const labels = await p.eval(`[...document.querySelectorAll('.mem-tile b')].map(b => b.textContent)`);
    ok(labels.length === 3 && labels[0] === '1 year ago' && labels[2] === '3 years ago', 'the 3 dated samples, newest first: ' + labels.join(', '));
    await p.eval(`document.querySelector('.mem-tile').click()`); await sleep(1200);
    ok(await p.eval(`!!document.querySelector('.viewer')`), 'tapping opens it');
    await p.eval(`history.back()`); await sleep(600);
  });

  await test('Phone (6.1): the photo tools open on a phone - Tools door, Sketch by touch, Judge, Boards, Beat reel; the phone learns a capped number of photos', async () => {
    await p.eval(`location.hash = '#/gallery/tools'`); await sleep(1500);
    const cards = await p.eval(`[...document.querySelectorAll('.tl-card b')].map(b => b.textContent)`);
    ok(['Sketch search', 'Best shot judge', 'Boards', 'Beat reel'].every(n => cards.includes(n)) && !cards.includes('Date detective'), 'the door lists the tools that are on (Date detective is off): ' + cards.join(', '));
    ok(await p.eval(`document.querySelector('.tl-grid').scrollWidth <= innerWidth + 1`), 'one column, nothing wider than the screen');
    // Sketch: paint with a finger
    await p.eval(`location.hash = '#/gallery/sketch'`); await sleep(1500);
    const r = await p.eval(`(() => { const b = document.querySelector('.sk-board').getBoundingClientRect(); return [b.left, b.top, b.width, b.height]; })()`);
    ok(r[2] >= 280 && r[2] <= 400, 'the sketch board is a thumb-sized square (' + Math.round(r[2]) + ' px)');
    await touch('touchStart', r[0] + r[2] * .1, r[1] + r[3] * .1);
    for (let i = 1; i <= 8; i++) { await touch('touchMove', r[0] + r[2] * (.1 + i * .1), r[1] + r[3] * (.1 + i * .1)); await sleep(16); }
    await touch('touchEnd', 0, 0); await sleep(500);
    ok(await p.eval(`document.querySelectorAll('.sk-cell.on').length`) >= 6, 'a finger paints cells');
    for (let i = 0; i < 30; i++) { if (await p.eval(`document.querySelectorAll('.sk-hit').length`) > 0) break; await sleep(500); }
    ok(await p.eval(`document.querySelectorAll('.sk-hit').length`) > 0, 'matches appear');
    ok(await p.eval(`[...document.querySelectorAll('.sk-chip, .sk-tools button')].every(b => !b.offsetParent || b.getBoundingClientRect().height >= 40)`), 'the buttons are big enough for a thumb');
    for (const pg of ['judge', 'boards', 'beatreel']) {
      await p.eval(`location.hash = '#/gallery/${pg}'`); await sleep(1400);
      ok(await p.eval(`!!document.querySelector('.g-head h1') && document.body.scrollWidth <= innerWidth + 1`), pg + ' opens and fits the screen');
    }
    ok(!errors().length, 'no script error: ' + errors().join(' | ').slice(0, 200));
    await p.eval(`location.hash = '#/gallery'`); await sleep(600);
  });

  await test('Phone (6.2): Sorter by thumb, Pocket Moments, Bedside frame, Photo Shoot by tap', async () => {
    await p.eval(`localStorage.setItem('velora.shoot.sound', '0'); localStorage.setItem('velora.shoot.secs', '3')`);
    // ---- Sorter
    await p.eval(`location.hash = '#/gallery/sorter'`); await sleep(1800);
    ok(!!(await p.eval(`document.querySelector('.so-card')`)), 'the Sorter opens with a card');
    const count0 = +(await p.eval(`document.querySelector('.so-count').textContent`)).replace(/\D/g, '');
    const keyOf = () => p.eval(`(document.querySelector('.so-card:not(.back) img') || {}).dataset ? document.querySelector('.so-card:not(.back) img').dataset.src.split('/').pop() : ''`);
    const k1 = await keyOf(), mk = k => p.eval(`Promise.all([import('/app/js/gallery/lib.js'), import('/app/js/gallery/marks.js')]).then(([L, K]) => { const q = L.S.byKey.get('${k}'); return JSON.stringify([K.flag(q), K.label(q)]); })`);
    const cr = JSON.parse(await p.eval(`(() => { const r = document.querySelector('.so-card:not(.back)').getBoundingClientRect(); return JSON.stringify([r.left + r.width / 2, r.top + r.height / 2, r.width, r.height]); })()`));
    ok(cr[2] > 300 && cr[2] <= 390 && cr[3] >= 260, 'the card is big and fits the screen (' + Math.round(cr[2]) + ' x ' + Math.round(cr[3]) + ')');
    await swipe(cr[0], cr[1] + 40, cr[0], cr[1] - 200); await sleep(1100);
    ok(JSON.parse(await mk(k1))[0] === 'pick' && (await keyOf()) !== k1, 'swipe up = Pick: the photo is marked and the next card is there');
    ok(+(await p.eval(`document.querySelector('.so-count').textContent`)).replace(/\D/g, '') === count0 - 1, 'the counter went down by one');
    await p.eval(`[...document.querySelectorAll('.so-btn')].find(b => /Undo/.test(b.textContent)).click()`); await sleep(900);
    ok(JSON.parse(await mk(k1))[0] === '' && (await keyOf()) === k1, 'Undo takes the pick back and returns to that photo');
    await swipe(cr[0], cr[1], cr[0] + 220, cr[1] + 10); await sleep(700);
    ok(await p.eval(`!document.querySelector('.so-sheet').hidden && document.querySelectorAll('.so-dot').length === 5`), 'swipe right = Colour: five big colour dots appear under the thumb');
    await p.eval(`document.querySelector('.so-dot[aria-label="green"]').click()`); await sleep(1000);
    ok(JSON.parse(await mk(k1))[1] === 'green', 'a dot sets the colour label');
    const k2 = await keyOf(); await swipe(cr[0], cr[1] - 40, cr[0], cr[1] + 220); await sleep(1100);
    ok(JSON.parse(await mk(k2))[0] === 'reject', 'swipe down = Reject');
    ok(await p.eval(`[...document.querySelectorAll('.so-bar .so-btn')].every(b => b.getBoundingClientRect().height >= 44)`), 'the buttons are thumb-sized');
    await p.eval(`Promise.all([import('/app/js/gallery/lib.js'), import('/app/js/gallery/marks.js')]).then(([L, K]) => Promise.all([K.setMark(L.S.byKey.get('${k1}'), 'l', 'green', false), K.setMark(L.S.byKey.get('${k2}'), 'f', 'reject', false)]))`); await sleep(600);
    // ---- Pocket Moments
    await p.eval(`location.hash = '#/gallery/pocket'`); await sleep(1500);
    ok(!!(await p.eval(`document.querySelector('.pk-title')`)) && await p.eval(`document.querySelectorAll('.pk-bars i').length`) >= 3, 'Pocket opens with a title card and the story bars');
    await p.eval(`document.querySelector('.pk-title .btn').click()`); await sleep(900);
    const cap1 = await p.eval(`document.querySelector('.pk-cap').textContent`);
    ok(!!(await p.eval(`document.querySelector('.pk-photo')`)) && cap1.length > 3, 'the first moment shows a photo and its reason: ' + cap1);
    ok(await p.eval(`(() => { const s = document.querySelector('.pk-stage').getBoundingClientRect(), i = document.querySelector('.pk-photo'); const r = i.getBoundingClientRect(); return getComputedStyle(i).objectFit === 'contain' && r.width <= s.width + 8 && s.right <= innerWidth + 1; })()`), 'the photo is never cropped and the story fits the screen');
    const sr = JSON.parse(await p.eval(`(() => { const r = document.querySelector('.pk-stage').getBoundingClientRect(); return JSON.stringify([r.left, r.top, r.width, r.height]); })()`));
    await touch('touchStart', sr[0] + sr[2] * .8, sr[1] + sr[3] * .5); await touch('touchEnd', 0, 0); await sleep(700);
    ok((await p.eval(`document.querySelectorAll('.pk-bars i b')[0].style.transform`)) === 'scaleX(1)', 'a tap on the right moves to the next moment (the first bar is full)');
    // ---- Bedside frame
    await p.eval(`location.hash = '#/gallery/bedside'`); await sleep(1800);
    ok(/\d{1,2}[:.]\d{2}/.test(await p.eval(`document.querySelector('.bd-clock b').textContent`)) && await p.eval(`document.querySelectorAll('.bd-photo').length`) >= 1, 'the frame shows a clock and a photo');
    ok(await p.eval(`document.documentElement.scrollWidth <= innerWidth + 1 && !!document.querySelector('.bd-stage.ui')`), 'it fits the screen and shows its settings first');
    await p.eval(`[...document.querySelectorAll('.bd-ui .mo-chip')].find(b => /15 min/.test(b.textContent)).click()`); await sleep(300);
    ok(await p.eval(`localStorage.getItem('velora.bedside.sleep') === '15'`), 'the sleep timer choice is kept');
    await p.eval(`localStorage.setItem('velora.bedside.sleep', '30')`);
    // ---- Photo Shoot by tap
    await p.eval(`location.hash = '#/gallery/shoot'`); await sleep(1800);
    await p.eval(`document.querySelector('.sh-screen .btn.primary').click()`);
    let st = null;
    for (let i = 0; i < 30; i++) { await sleep(250); st = JSON.parse(await p.eval(`JSON.stringify(document.querySelector('.sh-canvas').velora.state())`)); if (st.targets.length) break; }
    ok(st.targets.length > 0, 'targets fly on a phone too');
    const cv = JSON.parse(await p.eval(`(() => { const r = document.querySelector('.sh-canvas').getBoundingClientRect(); return JSON.stringify([r.left, r.top, r.width, r.height]); })()`));
    ok(cv[2] <= 391 && cv[3] >= 340, 'the field fits the phone (' + Math.round(cv[2]) + ' x ' + Math.round(cv[3]) + ')');
    let tg = null;
    for (let i = 0; i < 40 && !tg; i++) { tg = JSON.parse(await p.eval(`JSON.stringify(document.querySelector('.sh-canvas').velora.state().targets.find(t => t.x > 50 && t.x < ${Math.floor(cv[2]) - 60} && t.y > 60 && t.y < ${Math.floor(cv[3]) - 90}) || null)`)); if (!tg) await sleep(150); }       // one that is really on screen
    await touch('touchStart', cv[0] + tg.x + 12, cv[1] + tg.y + 8); await touch('touchEnd', 0, 0);       // a thumb that lands a little off the target
    for (let i = 0; i < 12; i++) { await sleep(200); if (await p.eval(`!!document.querySelector('.sh-card')`)) break; }
    const after = JSON.parse(await p.eval(`JSON.stringify(document.querySelector('.sh-canvas').velora.state())`));
    ok(after.hits === 1 && !!(await p.eval(`document.querySelector('.sh-card')`)), 'a tap near a target hits it (aim help for fingers) and opens the card (' + JSON.stringify({ tg, cv, shots: after.shots, hits: after.hits, left: after.targets.map(x => [Math.round(x.x), Math.round(x.y)]) }) + ')');
    await sleep(800);
    ok(await p.eval(`(() => { const c = document.querySelector('.sh-card').getBoundingClientRect(), s = document.querySelector('.sh-stage').getBoundingClientRect(); return c.left >= s.left - 1 && c.right <= s.right + 1 && c.top >= s.top - 1 && c.bottom <= s.bottom + 1; })()`), 'the card sits inside the phone screen');
    ok(!errors().length, 'no script error: ' + errors().join(' | ').slice(0, 200));
    await p.eval(`location.hash = '#/gallery'`); await sleep(500);
  });

  await test('Phone (6.2): Cast to laptop - the phone sends one photo and the laptop window shows it; a phone never reads a cast', async () => {
    const pc = await launch({ width: 1200, height: 800 });
    try {
      await pc.go(BASE + '/', 1500); await pc.eval(`document.querySelector('.enter button').click()`);
      for (let i = 0; i < 40; i++) { await sleep(250); if (await pc.eval(`!!document.querySelector('.shell')`)) break; }
      await pc.eval(`location.hash = '#/gallery'`); await sleep(2500);
      ok(await pc.eval(`!!document.querySelector('.mgrid .muse')`), 'the laptop window shows the gallery');
      await p.eval(`location.hash = '#/gallery'`); await sleep(1500);
      const key = await p.eval(`import('/app/js/gallery/lib.js').then(L => L.S.muses.flatMap(m => m.photos).find(q => !/^contact/i.test(q.muse)).key)`);
      await p.eval(`location.hash = '#/gallery/muse/' + document.querySelector('.mgrid .muse').getAttribute('href').split('/').pop()`); await sleep(1500);
      await p.eval(`document.querySelector('.masonry .gm').click()`); await sleep(1200);
      ok(!!(await p.eval(`document.querySelector('.viewer [aria-label="Show on laptop"]')`)), 'the phone viewer has a "Show on laptop" button');
      const sent = await p.eval(`import('/app/js/core/api.js').then(a => a.post('/api/cast', { key: '${key}' })).then(() => 'sent', e => 'failed ' + e.message)`);
      ok(sent === 'sent', 'the phone sent the photo (' + sent + ')');
      let shown = '';
      for (let i = 0; i < 14; i++) { await sleep(500); shown = await pc.eval(`(document.querySelector('.ca-over img') || {}).dataset ? document.querySelector('.ca-over img').dataset.src : ''`); if (shown) break; }
      ok(shown && shown.endsWith(key), 'the laptop window opened that photo big (' + shown + ')');
      ok(await pc.eval(`(() => { const i = document.querySelector('.ca-over img'); return !!i && getComputedStyle(i).objectFit === 'contain' && i.getBoundingClientRect().right <= innerWidth && i.getBoundingClientRect().bottom <= innerHeight; })()`), 'it fits the laptop screen, uncropped');
      const back = await p.eval(`fetch('/api/cast').then(r => r.text())`); ok(/"n":0/.test(back) && !back.includes(key), 'a phone asking what was cast gets nothing');
      await pc.eval(`dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }))`); await sleep(500);
      ok(await pc.eval(`!document.querySelector('.ca-over')`), 'Escape closes it on the laptop');
      await p.eval(`history.back()`); await sleep(400); await p.eval(`location.hash = '#/gallery'`); await sleep(400);
    } finally { await pc.close(); }
  });

  await test('Phone: shake for a surprise (and Off in Settings stops it)', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(1200);
    const shake = () => p.eval(`(async () => { for (let i = 0; i < 4; i++) { dispatchEvent(new DeviceMotionEvent('devicemotion', { acceleration: { x: 26, y: 3, z: 2 }, accelerationIncludingGravity: { x: 26, y: 12, z: 2 }, interval: 16 })); await new Promise(r => setTimeout(r, 90)); } })()`);
    await shake(); await sleep(1500);
    ok(/^#\/gallery\/muse\/m[0-9a-f]{8}$/.test(await p.eval('location.hash')), 'shaking opened a random muse (' + await p.eval('location.hash') + ')');
    await p.eval(`location.hash = '#/settings/device'`); await sleep(900);
    ok(await p.eval(`!!document.querySelector('[aria-label="Shake for a surprise"]')`), 'the switch is in Settings');
    await p.eval(`[...document.querySelectorAll('[aria-label="Shake for a surprise"] button')].find(b => b.textContent === 'Off').click()`); await sleep(500);
    await p.eval(`location.hash = '#/gallery'`); await sleep(5000);                 // after the 2.5 s quiet time
    await shake(); await sleep(1500);
    ok(await p.eval('location.hash') === '#/gallery', 'Off: shaking does nothing');
    await p.eval(`(() => { const k = 'velora.prefs', v = JSON.parse(localStorage.getItem(k) || '{}'); v.shake = 'on'; localStorage.setItem(k, JSON.stringify(v)); })()`);
  });

  await test('Phone: "Make Velora an app" - certificate download + install steps', async () => {
    await p.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`); await sleep(800);
    await p.eval(`localStorage.removeItem('velora.setupHidden'); location.hash = '#/gallery'`); await sleep(1500);
    ok(await p.eval(`!!document.querySelector('.setup')`), 'the setup guide is on the phone Home');
    ok(/certificate/i.test(await p.eval(`document.querySelector('.setup').innerText`)) && /Install/i.test(await p.eval(`document.querySelector('.setup').innerText`)), 'both steps are explained');
    const ca = await p.eval(`fetch('/ca.crt').then(async r => ({ status: r.status, type: r.headers.get('content-type'), size: (await r.arrayBuffer()).byteLength }))`);
    ok(ca.status === 200 && /x509/.test(ca.type) && ca.size > 300, 'the certificate downloads (' + JSON.stringify(ca) + ')');

  });

  await test('Phone (iPhone 6.7): one engine, an adapter per phone kind - iPhone, Android and other each get only their own steps; /ca.crt stays as it was', async () => {
    const ANDROID = 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
    const IPHONE = 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_4 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.4 Mobile/15E148 Safari/604.1';
    // the routes (reachable before pairing too: they sit with the pairing routes)
    const r = await p.eval(`Promise.all(['/ca.crt', '/ca-ios.crt', '/ca.mobileconfig'].map(u => fetch(u).then(async x => ({ u, s: x.status, t: x.headers.get('content-type'), d: x.headers.get('content-disposition') || '', n: (await x.arrayBuffer()).byteLength })))).then(a => a)`);
    const by = Object.fromEntries(r.map(x => [x.u, x]));
    ok(by['/ca.crt'].s === 200 && /attachment/.test(by['/ca.crt'].d) && /x509/.test(by['/ca.crt'].t), 'Android route unchanged: certificate as a download (' + JSON.stringify(by['/ca.crt']) + ')');
    ok(by['/ca-ios.crt'].s === 200 && /x509/.test(by['/ca-ios.crt'].t) && !/attachment/.test(by['/ca-ios.crt'].d) && by['/ca-ios.crt'].n === by['/ca.crt'].n, 'iPhone certificate: the same bytes, not forced to download (' + JSON.stringify(by['/ca-ios.crt']) + ')');
    ok(by['/ca.mobileconfig'].s === 200 && /apple-aspen-config/.test(by['/ca.mobileconfig'].t) && by['/ca.mobileconfig'].n > 800, 'the profile has the Apple type (' + JSON.stringify(by['/ca.mobileconfig']) + ')');
    const prof = await p.eval(`fetch('/ca.mobileconfig').then(x => x.text())`);
    ok(/com\.apple\.security\.root/.test(prof) && !/com\.apple\.vpn|proxy/i.test(prof), 'the profile holds only a certificate payload');
    // one engine, one adapter per kind of phone: the same page, three kinds of phone, each gets only its own steps
    // (a brand-new phone has no old copy of the app: drop this test phone's service worker and cached pages first)
    await p.eval(`(async () => { for (const r of await navigator.serviceWorker.getRegistrations()) await r.unregister(); for (const k of await caches.keys()) await caches.delete(k); return 1; })()`);
    await p.send('Network.enable').catch(() => {}); await p.send('Network.clearBrowserCache').catch(() => {});
    // (this headless phone accepts any certificate, so it would count as "trusted" and the card would go away: make the certificate untrusted, as on a new phone)
    const stub = await p.send('Page.addScriptToEvaluateOnNewDocument', { source: "if (navigator.serviceWorker) navigator.serviceWorker.register = () => Promise.reject(new Error('untrusted'));" });
    const LINUX = 'Mozilla/5.0 (X11; Linux x86_64; rv:128.0) Gecko/20100101 Firefox/128.0';
    const seen = {};
    try {
      for (const [kind, ua] of [['ios', IPHONE], ['android', ANDROID], ['other', LINUX]]) {
        await p.send('Emulation.setUserAgentOverride', { userAgent: ua });
        await p.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`); await sleep(600);
        await p.eval(`localStorage.removeItem('velora.setupHidden')`);
        await p.go(PHONE + '/', 1500); await p.go(PHONE + '/#/gallery', 2500);
        seen[kind] = {
          cls: await p.eval(`document.documentElement.className`),
          text: await p.eval(`(document.querySelector('.setup') || {}).innerText || ''`),
          plainProfile: await p.eval(`!!document.querySelector('.setup a[href="/ca.mobileconfig"]') && !document.querySelector('.setup a[download]')`),
          crt: await p.eval(`!!document.querySelector('.setup a[href="/ca.crt"][download]')`),
          css: await p.eval(`[...document.styleSheets].some(x => /\\/app\\/css\\/ios\\.css/.test(x.href || ''))`),
          errs: p.errors().filter(e => !/40[13] |favicon|api\/pair\/info/.test(e)).join(' / ')
        };
      }
    } finally {
      await p.send('Emulation.setUserAgentOverride', { userAgent: ANDROID });
      await p.send('Page.removeScriptToEvaluateOnNewDocument', { identifier: stub.identifier }).catch(() => {});
    }
    const I = seen.ios, A = seen.android, O = seen.other;
    ok(/\bios\b/.test(I.cls) && /Get the Velora profile/.test(I.text) && /Certificate Trust Settings/.test(I.text) && /VPN & Device Management/.test(I.text), 'iPhone: class ios + the iPhone steps: ' + I.cls + ' / ' + I.text.slice(0, 100));
    ok(!/Encryption & credentials|Install a certificate|Download the certificate/.test(I.text) && I.plainProfile && !I.crt, 'iPhone: no Android words; the profile is a plain link (a "download" link would save it to Files instead of Settings)');
    ok(I.css, 'ios.css is loaded');
    ok(!/\bios\b/.test(A.cls) && /1\. Trust Velora/.test(A.text) && /Download the certificate/.test(A.text) && /Encryption & credentials/.test(A.text) && /2\. Install Velora/.test(A.text), 'Android: no ios class, the Android steps exactly as before (' + A.text.slice(0, 80).replace(/\n/g, ' ') + ')');
    ok(!/Certificate Trust Settings|Get the Velora profile/.test(A.text) && A.crt && !A.plainProfile, 'Android: nothing of the iPhone steps; the certificate download link is the old one');
    ok(!/\bios\b/.test(O.cls) && /Let this phone trust Velora/.test(O.text) && !/Certificate Trust Settings|Encryption & credentials/.test(O.text) && O.crt, 'another phone kind: the plain steps with the ordinary certificate link (' + O.text.slice(0, 80).replace(/\n/g, ' ') + ')');
    ok(!I.errs && !A.errs && !O.errs, 'no page errors on any of them: ' + [I.errs, A.errs, O.errs].join(' | '));
  });

  await test('Laptop AND phone at the same time: paste, favourite and lock reach both', async () => {
    const { mkdirSync, copyFileSync, readdirSync, rmSync } = await import('node:fs');
    const { join } = await import('node:path');
    const { tmpdir } = await import('node:os');
    const lap = await launch();
    await lap.go(BASE + '/', 1500);
    await lap.eval(`document.querySelector('.enter button').click()`);
    for (let i = 0; i < 40; i++) { await sleep(250); if (await lap.eval(`!!document.querySelector('.shell')`)) break; }
    await lap.eval(`location.hash = '#/vault'`); await sleep(700);
    if (await lap.eval(`[...document.querySelectorAll('.fcard button')].some(x => x.textContent.includes('Open'))`)) {
      await lap.eval(`[...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open')).click()`); await sleep(2500);
    }
    await lap.eval(`location.hash = '#/gallery'`); await p.eval(`location.hash = '#/gallery'`);
    for (let i = 0; i < 40; i++) { await sleep(250); if (await lap.eval(`!!document.querySelector('.mgrid .muse')`) && await p.eval(`!!document.querySelector('.mgrid .muse')`)) break; }
    const total = b => b.eval(`import('/app/js/gallery/lib.js').then(m => m.S.lib ? m.S.lib.total : -1)`);
    const t0 = await total(lap), t1 = await total(p);
    ok(t0 > 0 && t0 === t1, 'both show the same gallery (' + t0 + ' / ' + t1 + ')');

    // a paste lands while both are open: 120 new photos over 4 muses (2 of them new people)
    const root = join(tmpdir(), 'velora-dev-gallery'), src = readdirSync(join(root, 'Karina')).filter(f => f.endsWith('.jpg')).map(f => join(root, 'Karina', f));
    const made = [];
    for (let i = 0; i < 120; i++) {
      const muse = ['Karina', 'Winter', 'Ningning', 'Lily'][i % 4], dir = join(root, muse);
      mkdirSync(dir, { recursive: true });
      const to = join(dir, 'pasted-' + i + '.jpg'); copyFileSync(src[i % src.length], to); made.push(to);
    }
    let a = 0, b2 = 0;
    for (let i = 0; i < 40; i++) { await sleep(500); a = await total(lap); b2 = await total(p); if (a >= t0 + 120 && b2 >= t0 + 120) break; }
    ok(a === t0 + 120, 'the laptop shows all 120 new photos by itself (' + (a - t0) + ')');
    ok(b2 === t0 + 120, 'the phone shows all 120 new photos by itself (' + (b2 - t0) + ')');
    ok(await p.eval(`!![...document.querySelectorAll('.mgrid .muse b')].find(b => b.textContent === 'Ningning')`), 'a new person appears on the phone');

    // a favourite made on the phone is seen on the laptop
    const key = await p.eval(`import('/app/js/gallery/lib.js').then(m => m.S.muses[0].photos[0].key)`);
    await p.eval(`fetch('/api/favs?key=${key}&on=1', { method: 'POST', headers: { 'X-Velora': '1' } })`);
    ok((await lap.eval(`fetch('/api/library').then(r => r.json())`)).favs.includes(key), 'favourite made on the phone is on the laptop');
    await p.eval(`fetch('/api/favs?key=${key}&on=0', { method: 'POST', headers: { 'X-Velora': '1' } })`);

    // locking on the laptop clears the phone at once
    await lap.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`);
    for (let i = 0; i < 30; i++) { await sleep(400); if (await p.eval(`![...document.querySelectorAll('img')].some(i => /^\\/(o|t|g|m)\\//.test(i.getAttribute('src') || ''))`)) break; }
    ok(await p.eval(`![...document.querySelectorAll('img')].some(i => /^\\/(o|t|g|m)\\//.test(i.getAttribute('src') || ''))`), 'locking on the laptop took every photo off the phone');
    ok(await p.eval(`fetch('/o/${key}').then(r => r.status)`) !== 200, 'and the phone can fetch none');
    await lap.close();
    for (const f of made) rmSync(f, { force: true });
    for (const m of ['Ningning', 'Lily']) rmSync(join(root, m), { recursive: true, force: true });
  });

  await test('Updates reach the phone app: a newer Velora reloads it by itself', async () => {
    await p.eval(`location.hash = '#/home'`); await sleep(800);
    await p.eval(`window.__before = 1; import('/app/js/core/store.js').then(m => { m.state.hello.version = '0.0.1'; return m.checkUpdate(); })`);
    for (let i = 0; i < 20; i++) { await sleep(300); try { if (await p.eval(`!window.__before && !!document.querySelector('.shell')`)) break; } catch { } }
    ok(await p.eval(`!window.__before`), 'the app reloaded into the new version');
    ok(/was updated/.test(await p.eval(`(document.querySelector('.toasts') || {}).innerText || ''`)), 'and says so');
  });

  await test('Phone not connected to the laptop: a plain message, never a blank screen (gap 48)', async () => {
    for (let i = 0; i < 30; i++) { if (await p.eval(`navigator.serviceWorker.getRegistration().then(r => !!(r && r.active))`)) break; await sleep(300); }
    await p.eval(`location.hash = '#/gallery'`); await sleep(500);
    await p.send('Network.enable');
    try {
    const said = async (ms) => { for (let i = 0; i < ms / 500; i++) { await sleep(500); try { if (/not connected to your laptop/i.test(await p.eval(`document.body.innerText`))) return true; } catch { } } return false; };
    // 1. the laptop refuses at once (hotspot off): the kept app opens and says so
    await p.send('Network.emulateNetworkConditions', { offline: true, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
    await p.go(PHONE + '/', 500);
    ok(await said(12000), 'unreachable: "Not connected to your laptop"');
    const t = await p.eval(`document.body.innerText`);
    ok(/hotspot/i.test(t) && /Try again/.test(t), 'tells what to do and offers Try again');
    ok(/Reconnect code/.test(t) && /new address/i.test(t) && t.includes('127.0.0.1'), 'and the one thing "try again" cannot fix: the laptop has a new address - scan the Reconnect code (names the address it looks at)');
    // 2. the laptop never answers (a request would hang): it still gives up and says so
    await p.send('Network.emulateNetworkConditions', { offline: false, latency: 30000, downloadThroughput: 1000, uploadThroughput: 1000 });
    await p.go(PHONE + '/', 500);
    ok(await said(40000), 'hanging: the same message instead of a blank screen');
    // 3. connected again: back to Velora by itself
    await p.send('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
    for (let i = 0; i < 40; i++) { await sleep(500); try { if (await p.eval(`!!document.querySelector('.shell')`)) break; } catch { } }
    ok(await p.eval(`!!document.querySelector('.shell')`), 'when the laptop is reachable again Velora opens by itself');
    } finally { await p.send('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 }); }   // never leave the phone offline for the next tests
  });

  await test('Reconnect (4.5.3): a new hotspot address shows a Reconnect code by itself on the laptop; Cancel leaves a button to bring it back', async () => {
    const lap = await launch();
    try {
      await lap.go(BASE + '/', 1500); await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
      await lap.eval(`location.hash = '#/devices'`); await sleep(1200);
      ok(await lap.eval(`!document.querySelector('.reconnect') && !document.querySelector('.pairing')`), 'nothing to reconnect: no banner, no code');
      // what the laptop would report when the hotspot gave it an address no paired phone has reached (the pairing answer is stubbed: this PC is not on a hotspot)
      // (the laptop's own 2-second wake-ups re-read /api/v1/phone, so the stand-in answer is given every time, not set once)
      await lap.eval(`(async () => {
        window.__realFetch = window.fetch;
        window.__over = { enabled: true, addresses: ['10.133.44.228'], reconnect: true };
        window.fetch = async (u, o) => {
          const url = String(u);
          if (url.startsWith('/api/v1/phone/pair')) return new Response(JSON.stringify({ url: 'https://10.133.44.228:8766/pair?c=abc123&n=Test', number: '4321', address: '10.133.44.228', name: 'Pixel 8a' }), { status: 200, headers: { 'Content-Type': 'application/json' } });
          if (url === '/api/v1/phone') { const real = await (await window.__realFetch(u, o)).json(); return new Response(JSON.stringify(Object.assign(real, window.__over)), { status: 200, headers: { 'Content-Type': 'application/json' } }); }
          return window.__realFetch(u, o);
        };
        const s = await import('/app/js/core/store.js');
        await s.refresh();
      })()`);
      await sleep(900);
      ok(await lap.eval(`!!document.querySelector('.pairing')`), 'the code is already showing (nobody had to press anything)');
      ok(/Reconnect your phone/.test(await lap.eval(`(document.querySelector('.pairing .kicker') || {}).textContent || ''`)), 'and it says it is a reconnect');
      ok(await lap.eval(`(document.querySelector('.pairing .number') || {}).textContent`) === '4321' && await lap.eval(`!!document.querySelector('.pairing .qr svg')`), 'with the number to compare and a QR code');
      ok(/is replaced, not added twice/.test(await lap.eval(`document.querySelector('.pairing').textContent`)) && /old Velora icon/.test(await lap.eval(`document.querySelector('.pairing').textContent`)), 'the steps say the old entry is replaced and the old icon goes');
      ok(/called Pixel 8a/.test(await lap.eval(`(document.querySelector('[data-phone-name]') || {}).textContent || ''`)), 'the card says the phone will be named after the hotspot');
      await lap.eval(`[...document.querySelectorAll('.pairing button')].find(b => /Cancel/.test(b.textContent)).click()`); await sleep(500);
      ok(await lap.eval(`!document.querySelector('.pairing') && !!document.querySelector('.reconnect')`), 'Cancel: the code goes, a Reconnect card stays');
      ok(/10\.133\.44\.228/.test(await lap.eval(`document.querySelector('.reconnect').textContent`)), 'and names the new address');
      await sleep(600);
      ok(await lap.eval(`!document.querySelector('.pairing')`), 'it does not pop the code up again by itself');
      await lap.eval(`[...document.querySelectorAll('.reconnect button')].find(b => /Reconnect code/.test(b.textContent)).click()`); await sleep(700);
      ok(await lap.eval(`!!document.querySelector('.pairing') && !document.querySelector('.reconnect')`), 'the button brings the code back');
      // a phone reached the address (the laptop's answer changes): the card and the code are no longer needed
      await lap.eval(`(async () => { const s = await import('/app/js/core/store.js'); window.__over.reconnect = false; await s.refresh(); [...document.querySelectorAll('.pairing button')].find(b => /Cancel/.test(b.textContent)).click(); })()`); await sleep(500);
      ok(await lap.eval(`!document.querySelector('.reconnect') && !document.querySelector('.pairing')`), 'once a phone has reached the address nothing is shown');
    } finally { try { await lap.eval(`if (window.__realFetch) window.fetch = window.__realFetch`); } catch { } await lap.close(); }
    ok(!errors().some(e => /reconnect/i.test(e)), 'no errors');
  });

  await test('Hotspot (4.5.3): a Public hotspot shows "Make it Private" (and "always" by its name); trusted hotspots can be dropped', async () => {
    const lap = await launch();
    try {
      await lap.go(BASE + '/', 1500); await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
      await lap.eval(`location.hash = '#/devices'`); await sleep(1200);
      ok(await lap.eval(`!document.querySelector('.public-net')`), 'a normal laptop: no hotspot card');
      await lap.eval(`(async () => {
        window.__realFetch = window.fetch; window.__posts = [];
        window.__over = { enabled: true, addresses: [], publicNets: ['Pixel 8a 57'], trusted: ['Old Phone'], why: 'Public' };
        window.fetch = async (u, o) => {
          const url = String(u);
          if (o && o.method === 'POST' && /^\\/api\\/v1\\/phone\\/(private|trust)/.test(url)) {
            window.__posts.push(url);
            if (/private/.test(url)) window.__over = Object.assign({}, window.__over, { publicNets: [], addresses: ['10.133.44.228'] });
            if (/trust/.test(url)) window.__over = Object.assign({}, window.__over, { trusted: [] });
            return new Response('{"ok":true}', { status: 200, headers: { 'Content-Type': 'application/json' } });
          }
          if (url === '/api/v1/phone') { const real = await (await window.__realFetch(u, o)).json(); return new Response(JSON.stringify(Object.assign(real, window.__over)), { status: 200, headers: { 'Content-Type': 'application/json' } }); }
          return window.__realFetch(u, o);
        };
        const s = await import('/app/js/core/store.js'); await s.refresh();
      })()`);
      await sleep(900);
      const card = await lap.eval(`(document.querySelector('.public-net') || {}).textContent || ''`);
      ok(/Windows calls “Pixel 8a 57” a Public network/.test(card) && /Pixel 8a\)/.test(card), 'the card names the hotspot and the name that would be trusted (' + card.slice(0, 90) + ')');
      ok(await lap.eval(`document.querySelectorAll('.public-net button').length`) === 2, 'two buttons: once, or always');
      await lap.eval(`(document.querySelector('details.dv-more') || {}).open = true`); await sleep(300);   // 7.2.0: they sit in "Checks and speed", folded
      ok(/Old Phone/.test(await lap.eval(`document.body.innerText`)) && await lap.eval(`!!document.querySelector('[data-untrust="Old Phone"]')`), 'trusted hotspots are listed with a way to stop');
      await lap.eval(`document.querySelector('[data-private-always]').click()`); await sleep(1200);
      const posts = await lap.eval(`window.__posts`);
      ok(posts.length === 1 && /name=Pixel\+8a\+57/.test(posts[0]) && /always=1/.test(posts[0]), 'the always button asks for the name AND always: ' + posts[0]);
      ok(await lap.eval(`!document.querySelector('.public-net')`), 'once Private the card is gone');
      await lap.eval(`document.querySelector('[data-untrust]').click()`); await sleep(1000);
      ok((await lap.eval(`window.__posts`)).some(x => /phone\/trust.*on=0/.test(x)), 'Stop trusting asks the laptop');
      ok(await lap.eval(`!document.querySelector('[data-untrust]')`), 'and the list no longer shows it');
    } finally { try { await lap.eval(`if (window.__realFetch) window.fetch = window.__realFetch`); } catch { } await lap.close(); }
  });

  await test('Privacy veil: photos blur the moment Velora leaves the screen (app switcher)', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(1000);
    await p.eval(`dispatchEvent(new Event('blur'))`); await sleep(100);
    const blurred = await p.eval(`(() => { const i = document.querySelector('img'); return document.documentElement.classList.contains('veiled') && i ? getComputedStyle(i).filter : ''; })()`);
    ok(/blur/.test(blurred), 'photos blurred when the phone switches away (' + blurred + ')');
    await p.eval(`dispatchEvent(new Event('focus'))`); await sleep(100);
    ok(await p.eval(`!document.documentElement.classList.contains('veiled')`), 'sharp again on return');
    const ping = await p.eval(`fetch('/api/ping?active=1').then(r => r.status)`);
    ok(ping === 401 || ping === 200, 'the activity check answers (' + ping + ')');
  });

  await test('Phone: the same font as the laptop, readable sizes', async () => {
    await p.eval(`location.hash = '#/home'`); await sleep(900); await p.eval('document.fonts.ready');
    ok(await p.eval(`document.fonts.check('16px "Velora Flex"')`), 'Velora\'s font loaded on the phone');
    const sizes = await p.eval(`[...document.querySelectorAll('.tabbar a span, main p, main h1')].filter(e => e.offsetParent).map(e => parseFloat(getComputedStyle(e).fontSize))`);
    ok(sizes.every(s => s >= 11.5), 'nothing below 11.5 px: ' + sizes.join(', '));
    ok(await p.eval(`getComputedStyle(document.documentElement).textSizeAdjust || getComputedStyle(document.documentElement).webkitTextSizeAdjust`) === '100%', 'Android does not resize text on its own');
  });

  await test('Phone: the Lock button locks the open folder', async () => {
    await p.eval(`location.hash = '#/gallery'`); await sleep(1000);
    const btn = await p.eval(`(() => { const c = [...document.querySelectorAll('.fcard')].find(c => c.textContent.includes('Aespa')); return c ? !!c.querySelector('button').click() || true : false; })()`);
    ok(btn, 'Aespa offered on the phone');
    for (let i = 0; i < 30; i++) { await sleep(300); if (await p.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.host.folders.some(f => f.state === 'open'))`)) break; }
    await p.eval(`document.querySelector('.tab-lock').click()`); await sleep(1500);
    ok(await p.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => !s.host.folders.some(f => f.state === 'open'))`), 'locked from the phone');
  });

  await test('Phone: landscape fits too', async () => {
    await p.send('Emulation.setDeviceMetricsOverride', { width: 844, height: 390, deviceScaleFactor: 3, mobile: true });
    for (const r of ['#/home', '#/gallery', '#/gallery/timeline', '#/vault']) {
      await p.eval(`location.hash = '${r}'`); await sleep(1000);
      const w = await p.eval(`({ sw: document.documentElement.scrollWidth, iw: innerWidth })`);
      ok(w.sw <= w.iw + 1, r + ' wider than the screen in landscape (' + w.sw + ' > ' + w.iw + ')');
    }
    await p.send('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: 3, mobile: true });
  });

  await test('Phone: a phone may only OPEN folders (no settings, no lock-all)', async () => {
    const r = await p.eval(`fetch('/api/v1/prompts?kind=settings', { method: 'POST', headers: { 'X-Velora': '1' } }).then(r => r.status)`);
    ok(r === 403 || r === 400, 'settings refused for a phone (' + r + ')');
  });


  await test('5.0 Phone dashboard + sheets: glance line, Settings tab, room for music, boxes rise from the bottom, swipe / lock close them', async () => {
    const e0 = errors().length;                                                    // this test runs last: only its own errors count
    await p.eval(`location.hash = '#/gallery'`); await sleep(1500);
    const g = await p.eval(`({ glance: (document.querySelector('.glance') || {}).innerText || '', first: document.querySelector('main .page') && document.querySelector('main .page').firstElementChild.classList.contains('glance') })`);
    ok(/Laptop connected/.test(g.glance) && g.first, 'the gallery front starts with the glance line: ' + JSON.stringify(g));
    // the music button floats above the tab bar and the page leaves room for it
    const room = await p.eval(`(() => { const d = document.querySelector('.music-dock'), t = document.querySelector('.tabbar'); return d ? { pad: parseFloat(getComputedStyle(document.querySelector('.main')).paddingBottom), dock: Math.round(d.getBoundingClientRect().bottom), tab: Math.round(t.getBoundingClientRect().top), dockH: Math.round(d.getBoundingClientRect().height) } : null; })()`);
    ok(!room || (room.dock <= room.tab + 1 && room.pad >= room.dockH + (844 - room.tab)), 'the music button sits above the tab bar and the page ends above both: ' + JSON.stringify(room));
    // the Settings tab
    await p.eval(`document.querySelector('.tabbar a[data-section="settings"]').click()`); await sleep(1100);
    ok(await p.eval(`location.hash === '#/settings' && document.querySelector('.tabbar a[data-section="settings"]').getAttribute('aria-current') === 'page'`), 'the Settings tab opens Settings and is marked');
    // a question rises from the bottom: full width, a handle, big buttons; a swipe down closes it
    await p.eval(`import('/app/js/core/ui.js').then(u => { window.__r = 'open'; u.confirm({ title: 'Test?', text: 'A made-up question.', ok: 'Yes' }).then(v => { window.__r = v; }); })`); await sleep(600);
    const s = await p.eval(`(() => { const d = document.querySelector('.dialog'), r = d.getBoundingClientRect(), b = d.querySelector('.actions .btn.primary').getBoundingClientRect(); return { left: Math.round(r.left), right: Math.round(r.right), bottom: Math.round(r.bottom), ih: innerHeight, iw: innerWidth, grab: !!d.querySelector('.grab') && getComputedStyle(d.querySelector('.grab')).display !== 'none', btnW: Math.round(b.width), btnH: Math.round(b.height), focus: d.contains(document.activeElement) }; })()`);
    ok(s.left <= 1 && s.right >= s.iw - 1 && Math.abs(s.bottom - s.ih) <= 2, 'a sheet from the bottom, full width: ' + JSON.stringify(s));
    ok(s.grab && s.btnH >= 44 && s.btnW > s.iw * .7 && s.focus, 'with a handle, big buttons and the focus inside: ' + JSON.stringify(s));
    const top = await p.eval(`Math.round(document.querySelector('.dialog').getBoundingClientRect().top)`);
    await swipe(195, top + 20, 195, top + 300); await sleep(600);
    ok(await p.eval(`!document.querySelector('.scrim') && window.__r === false`), 'a swipe down closes it (= Cancel)');
    // choices are a sheet of big rows
    await p.eval(`import('/app/js/core/ui.js').then(u => { window.__c = 'open'; u.choose({ title: 'Show', options: [{ value: 'a', label: 'Play all', icon: 'play' }, { value: 'b', label: 'Swipe', icon: 'layers' }] }).then(v => { window.__c = v; }); })`); await sleep(600);
    const rows = await p.eval(`[...document.querySelectorAll('.dialog .opt')].map(o => Math.round(o.getBoundingClientRect().height))`);
    ok(rows.length === 2 && rows.every(x => x >= 52), 'choices are big rows: ' + rows.join(','));
    const opt = await p.eval(`(() => { const r = document.querySelector('.dialog .opt[data-value="b"]').getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; })()`);
    await touch('touchStart', opt.x, opt.y); await touch('touchEnd'); await sleep(500);
    ok(await p.eval(`window.__c === 'b' && !document.querySelector('.scrim')`), 'a tap picks a choice');
    // a box that must be answered has no handle and cannot be swiped away
    await p.eval(`import('/app/js/core/dialogs.js').then(d => { const el = document.createElement('div'); el.innerHTML = '<h2>Waiting</h2><p>Answer on the laptop.</p>'; window.__w = d.show(el, { mustAnswer: true, focus: el }); })`); await sleep(500);
    const wt = await p.eval(`Math.round(document.querySelector('.dialog').getBoundingClientRect().top)`);
    ok(await p.eval(`!document.querySelector('.dialog .grab')`), 'a must-answer box has no handle');
    await swipe(195, wt + 20, 195, wt + 300); await sleep(500);
    await p.eval(`document.querySelector('.scrim').click()`); await sleep(300);
    ok(await p.eval(`!!document.querySelector('.scrim.must')`), 'swipe and tapping outside do not close it');
    // security: a lock closes every box at once and clears what was typed
    await p.eval(`import('/app/js/core/ui.js').then(u => { window.__i = 'open'; u.input({ title: 'Name', value: '' }).then(v => { window.__i = v; }); })`); await sleep(500);
    await p.eval(`(() => { const i = document.querySelectorAll('.dialog input')[0]; i.value = 'typed-secret'; window.__inp = i; })()`);
    ok(await p.eval(`document.querySelectorAll('.scrim').length`) === 2, 'two boxes open');
    await p.eval(`import('/app/js/core/lifecycle.js').then(l => l.signal('locked', { reason: 'test' }))`); await sleep(400);
    const lk = await p.eval(`(async () => { const d = await import('/app/js/core/dialogs.js'); return { open: document.querySelectorAll('.scrim').length, typed: window.__inp.value, input: window.__i, st: d.stats() }; })()`);
    ok(lk.open === 0 && lk.typed === '' && lk.input === null && lk.st.open === 0 && lk.st.lockCloses >= 2, 'a lock closed both boxes and cleared the typing: ' + JSON.stringify(lk));
    // This phone -> Lock everything now does what the Lock tab does (the laptop refused lock-all from a phone)
    await p.eval(`location.hash = '#/settings/device'`); await sleep(1000);
    await p.eval(`[...document.querySelectorAll('.setting')].find(s => /Lock everything/.test(s.innerText)).querySelector('button').click()`); await sleep(900);
    const t = await p.eval(`[...document.querySelectorAll('.toast')].map(x => x.textContent).join(' | ')`);
    ok(/Nothing is open|locked\./.test(t) && !/403|not allowed|refused/i.test(t), 'This phone -> Lock everything locks like the Lock tab: ' + t);
    // leaving Settings with a switch not saved asks first (a sheet); Stay keeps it, Leave without saving drops it
    // 5.0.3 (review problem 11): this step once failed on timing - it now waits for each state instead of fixed pauses
    await p.eval(`location.hash = '#/settings/gallery'`);
    for (let i = 0; i < 30 && !await p.eval(`!!document.querySelector('[role=switch][aria-label="Wall"]')`); i++) await sleep(100);
    await sleep(300);
    const was = await p.eval(`document.querySelector('[role=switch][aria-label="Wall"]').getAttribute('aria-checked')`);
    await p.eval(`document.querySelector('[role=switch][aria-label="Wall"]').click()`);
    for (let i = 0; i < 20 && !await p.eval(`/1 change/.test((document.querySelector('.set-msg') || {}).textContent || '')`); i++) await sleep(100);
    ok(await p.eval(`/1 change/.test((document.querySelector('.set-msg') || {}).textContent || '')`), 'the switch counts as a change not yet saved');
    await p.eval(`document.querySelector('.tabbar a[data-section="gallery"]').click()`);
    for (let i = 0; i < 20 && !await p.eval(`!!document.querySelector('.dialog h2')`); i++) await sleep(100);
    const ask = await p.eval(`({ hash: location.hash, h2: (document.querySelector('.dialog h2') || {}).textContent })`);
    ok(ask.hash === '#/settings/gallery' && ask.h2 === 'Leave without saving?', 'leaving with a switch not saved asks first: ' + JSON.stringify(ask));
    await p.eval(`[...document.querySelectorAll('.dialog .actions button')].find(b => b.textContent === 'Stay').click()`); await sleep(500);
    ok(await p.eval(`location.hash === '#/settings/gallery' && /1 change/.test(document.querySelector('.set-msg').textContent)`), 'Stay keeps the page and the change');
    await p.eval(`document.querySelector('.tabbar a[data-section="gallery"]').click()`); await sleep(800);
    await p.eval(`document.querySelector('.dialog .opt[data-value="leave"]').click()`); await sleep(1200);
    ok(await p.eval(`location.hash`) === '#/gallery', 'Leave without saving goes where you were going');
    await p.eval(`location.hash = '#/settings/gallery'`); await sleep(1000);
    ok(await p.eval(`document.querySelector('[role=switch][aria-label="Wall"]').getAttribute('aria-checked')`) === was, 'and the switch was not saved');
    ok(errors().length === e0, 'console errors: ' + errors().slice(e0).join(' | '));
  });

  // ---------------- 6.8.12: the "Not connected" screen, the camera box, the places ----------------
  /** A video file for the test browser's FAKE camera: the same picture ten times, a QR code of <text> on white (made by Velora's own QR maker). */
  async function fakeCamera(text, file) {
    const { qr } = await import('../../app/js/lib/qr.js');
    const q = qr(text), n = q.size, W = 640, H = 480, scale = Math.floor(H * 0.8 / n), size = n * scale, ox = (W - size) >> 1, oy = (H - size) >> 1;
    const Y = Buffer.alloc(W * H, 235);
    for (let r = 0; r < n; r++) for (let c = 0; c < n; c++) if (q.get(c, r)) for (let y = 0; y < scale; y++) for (let x = 0; x < scale; x++) Y[(oy + r * scale + y) * W + ox + c * scale + x] = 16;
    const U = Buffer.alloc(W * H / 4, 128), frame = Buffer.concat([Buffer.from('FRAME\n'), Y, U, U]);
    writeFileSync(file, Buffer.concat([Buffer.from('YUV4MPEG2 W' + W + ' H' + H + ' F10:1 Ip A1:1 C420jpeg\n'), ...Array(10).fill(frame)]));
  }

  await test('Phone (6.8.12): Devices - one phone with where it is known, how it is connected and "Local link - uses no internet data"; the phone lists its places and has the camera box', async () => {
    const lap = await launch();
    await lap.go(BASE + '/', 1500); await lap.eval(`document.querySelector('.enter button').click()`); await sleep(2500);
    await lap.eval(`location.hash = '#/devices'`); await sleep(1500);
    for (let i = 0; i < 20 && !await lap.eval(`!!document.querySelector('[data-phone-places]')`); i++) await sleep(300);
    const row = await lap.eval(`(document.querySelector('[data-phone-places]') || {}).textContent || ''`);
    ok(/Phone hotspot/.test(row), 'the phone says where it is known: ' + row);
    ok(await lap.eval(`/Local link - uses no internet data[.]/.test((document.querySelector('.phone-block') || {}).textContent || '')`), 'and that the link is local and uses no internet data');
    await lap.close();
    // on the phone itself
    await p.eval(`location.hash = '#/settings/device'`); await sleep(1500);
    ok(await p.eval(`!!document.querySelector('[data-places-card]') && !!document.querySelector('[data-places-scan]')`), 'the phone page has "Places this phone knows" and Scan a Velora code');
    for (let i = 0; i < 20 && !await p.eval(`!!document.querySelector('[data-place]')`); i++) await sleep(300);
    ok(await p.eval(`/Phone hotspot/.test((document.querySelector('[data-places-card]') || {}).textContent || '')`), 'the places this phone reached are listed (kept on the phone)');
    const kept = await p.eval(`localStorage.getItem('velora.places')`);
    ok(/"door":"hotspot"/.test(kept || '') && /https:[/][/]127[.]0[.]0[.]1:/.test(kept || ''), 'and stored on the phone: ' + kept);
    // without a camera (this test browser has none) the box says so plainly and can be closed
    await p.eval(`document.querySelector('[data-places-scan]').click()`);
    for (let i = 0; i < 20 && !await p.eval(`!!document.querySelector('[data-scanner][data-scan-state="error"]')`); i++) await sleep(300);
    ok(await p.eval(`/camera/i.test((document.querySelector('[data-scanner] .scan-say') || {}).textContent || '')`), 'no camera: it says so in plain words');
    await p.eval(`document.querySelector('[data-scan-close]').click()`); await sleep(300);
    ok(await p.eval(`!document.querySelector('[data-scanner]')`), 'Close removes the box');
    await p.eval(`location.hash = '#/home'`);
  });

  await test('Phone (6.8.12): "Not connected" screen - reasons, places, and Scan a Velora code with a fake camera (the laptop\'s code is a Velora code; another code is not)', async () => {
    const code = '0123456789abcdef0123456789abcdef';
    for (const [text, want] of [['https://192.168.1.8:8767/pair?c=' + code, 'velora'], ['https://example.com/pair?c=' + code, 'other']]) {
      const file = join(tmpdir(), 'velora-fake-camera-' + want + '.y4m');
      await fakeCamera(text, file);
      const c = await launch({ width: 390, height: 844, mobile: true, args: ['--ignore-certificate-errors', '--use-fake-ui-for-media-stream', '--use-fake-device-for-media-stream', '--use-file-for-fake-video-capture=' + file] });
      try {
        await c.go(PHONE + '/', 2500);
        for (let i = 0; i < 30; i++) { if (await c.eval(`navigator.serviceWorker.getRegistration().then(r => !!(r && r.active))`)) break; await sleep(300); }
        await c.send('Network.enable');
        await c.send('Network.emulateNetworkConditions', { offline: true, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
        await c.go(PHONE + '/', 500);
        for (let i = 0; i < 40 && !await c.eval(`!!document.querySelector('[data-connect]')`); i++) await sleep(300);
        const t = await c.eval(`document.body.innerText`);
        ok(/not connected to your laptop/i.test(t) && /try again/i.test(t) && /scan a velora code/i.test(t) && /places this phone knows/i.test(t), 'the screen: why, Try again, Scan a Velora code, the places: ' + t.slice(0, 120));
        ok(/is the laptop on/i.test(t) && /same wi-fi/i.test(t) && /reconnect code/i.test(t), 'the reasons in plain words');
        ok(await c.eval(`!document.querySelector('[data-scanner]')`) && await c.eval(`!!navigator.mediaDevices`), 'the camera is not on until the button is pressed');
        await c.eval(`document.querySelector('[data-connect-scan]').click()`);
        for (let i = 0; i < 60; i++) { await sleep(300); const st = await c.eval(`(document.querySelector('[data-scanner]') || {dataset: {}}).dataset.scanState`); if (st === 'velora' || st === 'other' || st === 'error') break; }
        const st = await c.eval(`document.querySelector('[data-scanner]').dataset.scanState`);
        ok(st === want, 'the fake camera showed a ' + want + ' code and the box says ' + st + ': ' + await c.eval(`document.querySelector('[data-scanner] .scan-say').textContent`));
        ok(await c.eval(`document.querySelector('.scan-video').srcObject === null`), 'the camera was switched off the moment the code was read');
        ok(await c.eval(`document.querySelector('[data-scanner]').getBoundingClientRect().top < 40`), 'the box is at the top of the screen');
        if (want === 'velora') {
          ok(await c.eval(`(document.querySelector('[data-scan-host]') || {}).textContent`) === '192.168.1.8' && /Connect to/.test(await c.eval(`document.querySelector('[data-scanner] .scan-say').textContent`)), 'a Velora code shows its address first: Connect to 192.168.1.8?');
          ok(await c.eval(`!!document.querySelector('[data-scan-go]')`) && await c.eval(`!document.querySelector('[data-scanner] button[data-scan-capture]') && ![...document.querySelectorAll('[data-scanner] button')].some(b => /capture|photo|record|save/i.test(b.textContent))`), 'a Connect button, and no capture button');
        } else {
          ok(await c.eval(`document.querySelector('[data-scanner] .scan-say').textContent`) === 'This is not a Velora code.' && await c.eval(`!document.querySelector('[data-scan-go]')`), 'another code: "This is not a Velora code." and nothing to open');
        }
        // the page tries again by itself in the background without taking the box away
        await sleep(6500);
        ok(await c.eval(`!!document.querySelector('[data-scanner]')`), 'the slow background try leaves the open box alone');
        await c.eval(`document.querySelector('[data-scan-again]').click()`);
        for (let i = 0; i < 60; i++) { await sleep(300); const s2 = await c.eval(`(document.querySelector('[data-scanner]') || {dataset: {}}).dataset.scanState`); if (s2 === want) break; }
        ok(await c.eval(`document.querySelector('[data-scanner]').dataset.scanState`) === want, 'Scan again works');
        await c.eval(`document.querySelector('[data-scan-close]').click()`); await sleep(300);
        ok(await c.eval(`!document.querySelector('[data-scanner]')`), 'Close removes the box');
        await c.send('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
      } finally { await c.close(); }
    }
  });

  await p.close();
}
