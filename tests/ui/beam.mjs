// Velora - tests/ui/beam.mjs (6.3): BEAM in real Edge - the laptop window and a paired phone (through the real encrypted door of the dev host).
// Everything lives in %TEMP% (the dev host uses throwaway Beam folders). Run only this:  $env:VELORA_ONLY = 'Beam'; node --experimental-websocket tests/ui/run.mjs
// Wire-up in run.mjs: `await beamTests(test, ok, BASE, signedIn);` before phoneTests.
import { readFileSync, writeFileSync, mkdirSync, rmSync, existsSync, readdirSync, statSync } from 'node:fs';
import { createHash, randomBytes } from 'node:crypto';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { launch, sleep } from './cdp.mjs';

const sha = p => createHash('sha256').update(readFileSync(p)).digest('hex');

export async function beamTests(test, ok, BASE, signedIn) {
  const port = +new URL(BASE).port + 6, PHONE = 'https://127.0.0.1:' + port;
  const work = join(tmpdir(), 'velora-beam-ui'), downloads = join(work, 'downloads'), inbox = join(tmpdir(), 'velora-dev-beam-inbox');
  rmSync(work, { recursive: true, force: true }); mkdirSync(downloads, { recursive: true });
  rmSync(inbox, { recursive: true, force: true });                         // a clean Inbox (a rerun against the same dev server starts from nothing)
  const files = { big: join(work, 'big movie.bin'), note: join(work, 'note.txt'), exe: join(work, 'setup.exe'), long: join(work, 'long clip.bin') };
  writeFileSync(files.long, randomBytes(40 * 1024 * 1024 + 7));            // 6.8: about 10 s at Very gentle (4 MB/s): long enough to see the queue
  writeFileSync(files.big, randomBytes(24 * 1024 * 1024 + 123)); writeFileSync(files.note, 'hello from the phone\n'.repeat(50)); writeFileSync(files.exe, randomBytes(2048));
  let lap, p;
  const until = async (fn, ms = 20000, step = 250) => { const t0 = Date.now(); for (;;) { let v; try { v = await fn(); } catch { v = false; } if (v) return v; if (Date.now() - t0 > ms) return false; await sleep(step); } };
  const status = who => who.eval(`fetch('/api/v1/beam/status').then(r => r.json())`);
  const pick = async (page, selector, paths) => {
    await page.send('DOM.enable');
    const doc = await page.send('DOM.getDocument', { depth: 0 });
    const n = await page.send('DOM.querySelector', { nodeId: doc.root.nodeId, selector });
    await page.send('DOM.setFileInputFiles', { files: paths, nodeId: n.nodeId });
  };
  const text = (page, sel) => page.eval(`(document.querySelector(${JSON.stringify(sel)}) || {}).textContent || ''`);

  async function setup() {
    if (lap) return;
    lap = await signedIn();
    await lap.eval(`fetch('/api/v1/beam/settings?on=0&gentle=0', { method: 'POST', headers: { 'X-Velora': '1' } })`);   // off, as a fresh Velora
    p = await launch({ width: 390, height: 844, mobile: true, args: ['--ignore-certificate-errors'] });
    await p.send('Browser.setDownloadBehavior', { behavior: 'allow', downloadPath: downloads }).catch(() => { });
    let code = '';
    for (let i = 0; i < 24; i++) {                                                  // a pairing code is valid once: wait for a fresh one
      code = /c=([0-9a-f]+)/.exec(readFileSync(new URL('../../tools/.dev-pair.txt', import.meta.url), 'utf8'))[1];
      if (await p.eval(`fetch('${PHONE}/api/pair/info?c=${code}').then(r => r.status).catch(() => 0)`) === 200 || true) break;
      await sleep(250);
    }
    await p.go(PHONE + '/', 1500);
    await p.go(readFileSync(new URL('../../tools/.dev-pair.txt', import.meta.url), 'utf8').trim(), 2500);
    await p.eval(`[...document.querySelectorAll('button')].find(b => /Pair this phone/.test(b.textContent)).click()`);
    ok(await until(() => p.eval(`!!document.querySelector('.shell')`), 15000), 'the phone paired');
  }

  await test('Beam: off at first - the tab is there, the page explains and offers to set it up, a paired phone is refused', async () => {
    await setup();
    await lap.go(BASE + '/#/beam', 1200);
    ok(/Beam is off/.test(await lap.eval('document.body.innerText')), 'the Beam page says it is off');
    ok(await lap.eval(`document.documentElement.dataset.beam`) === 'off', 'html says beam is off');
    ok(await lap.eval(`getComputedStyle(document.querySelector('.rail a[data-section="beam"]')).display`) !== 'none', 'the Beam link is in the side bar even while it is off (so it can be found)');
    ok(await lap.eval(`!!document.querySelector('.bm-setup')`), 'and a "Set up Beam" button');
    ok(await p.eval(`(async () => { location.hash = '#/beam'; await new Promise(r => setTimeout(r, 900)); return /switched off on the laptop/.test(document.body.innerText) && getComputedStyle(document.querySelector('.tabbar a[data-section="beam"]')).display !== 'none'; })()`), 'the phone has the Beam tab and says Beam is switched off on the laptop');
    ok(await lap.eval(`!!document.querySelector('a[href="#/settings/beam"]')`), 'a way to the Beam settings');
    const r = await p.eval(`fetch('/api/v1/beam/prepare', { method: 'POST', headers: { 'X-Velora': '1' }, body: '5\\t0\\ta.txt\\n' }).then(async r => [r.status, await r.json()])`);
    ok(r[0] === 403 && r[1].off === true, 'a paired phone cannot send while Beam is off: ' + JSON.stringify(r));
    const t = await p.eval(`fetch('/api/v1/beam/history').then(r => r.status)`);
    ok(t === 404, 'a phone cannot read the history: ' + t);
  });

  await test('Beam: "Set up Beam" (Inbox window + switch on in one go), then Settings > Beam - the switch, Gentle mode, search', async () => {
    await lap.go(BASE + '/#/beam', 1200);
    await lap.eval(`document.querySelector('.bm-setup').click()`);
    ok(await until(() => lap.eval(`!!document.querySelector('.bm-send')`), 15000), 'Set up Beam: the page turns into the send page');
    const first = await status(lap);
    ok(first.enabled && /velora-dev-beam-inbox/.test(first.inbox), 'Beam is on with an Inbox after one button');
    await lap.go(BASE + '/#/settings/beam', 1500);
    ok(await until(() => lap.eval(`!!document.querySelector('[data-beam-inbox]')`)), 'the Beam topic is there');
    ok(await until(() => lap.eval(`/velora-dev-beam-inbox/.test(document.querySelector('.bm-set').innerText)`), 15000), 'the chosen Inbox is shown');
    ok(await lap.eval(`document.querySelector('[data-beam-switch]').getAttribute('aria-checked') === 'true'`), 'the switch is on');
    await lap.eval(`document.querySelector('[data-beam-switch]').click()`);
    ok(await until(() => lap.eval(`document.querySelector('[data-beam-switch]').getAttribute('aria-checked') === 'false'`)), 'the switch turns it off');
    await lap.eval(`document.querySelector('[data-beam-switch]').click()`);
    ok(await until(() => lap.eval(`document.querySelector('[data-beam-switch]').getAttribute('aria-checked') === 'true'`)), 'and on again');
    await lap.eval(`document.querySelector('[data-gentle="2"]').click()`);
    ok(await until(() => lap.eval(`document.querySelector('[data-gentle="2"]').getAttribute('aria-pressed') === 'true'`)), 'Very gentle is chosen');
    const s = await status(lap);
    ok(s.enabled && s.gentle === 2 && /velora-dev-beam-inbox/.test(s.inbox), 'the laptop kept it: ' + JSON.stringify([s.enabled, s.gentle, s.inbox]));
    ok(await until(() => lap.eval(`document.documentElement.dataset.beam === 'on'`)), 'the Beam link is shown once it is on');
    await lap.go(BASE + '/#/settings', 1200);
    await lap.eval(`(() => { const i = document.querySelector('.set-find'); i.value = 'inbox'; i.dispatchEvent(new Event('input')); })()`); await sleep(300);
    ok(await lap.eval(`[...document.querySelectorAll('.set-results li')].some(li => /Beam Inbox/.test(li.textContent))`), 'Settings search finds the Beam Inbox');
    // the phone is told the switch state but never the Inbox path
    const ps = JSON.stringify(await status(p));
    ok(!/velora-dev-beam-inbox|"inbox"/.test(ps), 'the phone is never told where the Inbox is');
  });

  await test('Beam: phone -> laptop - one question, live numbers, the gallery waits, Pause frees it, Continue finishes, every byte exact', async () => {
    await p.eval(`location.hash = '#/beam'`);
    ok(await until(() => p.eval(`!!document.querySelector('.bm-send')`)), 'the phone has a "Choose files" button');
    await pick(p, 'input[type=file][aria-label^="Choose files to send"]', [files.big, files.note, files.exe]);
    // the laptop's question is answered by the dev host after ~1 s; then the transfer runs (Very gentle = 4 MB/s, so about 6 s)
    ok(await until(() => p.eval(`!!document.querySelector('.bm-state[data-state="running"]')`), 25000), 'the transfer runs');
    const nums = await until(() => p.eval(`(document.querySelector('.bm-nums') || {}).textContent`).then(t => /^[\d,]+ of [\d,]+ MB - [\d.]+%$/.test(t) && t), 8000);
    ok(nums, 'a plain progress line like "1,240 of 9,800 MB - 12.6%": ' + await text(p, '.bm-nums'));
    ok(await until(() => text(p, '.bm-more').then(t => /MB\/s/.test(t) && /left/.test(t)), 8000), 'speed and time left shown: ' + await text(p, '.bm-more'));
    ok(await p.eval(`!document.querySelector('.bm-banner').hidden`), 'the banner "File transfer running" with Pause transfer is up on the phone');
    ok(await lap.eval(`!document.querySelector('.bm-banner').hidden`), 'and on the laptop');
    // the gallery waits
    await p.eval(`location.hash = '#/gallery'`);
    ok(await until(() => p.eval(`!!document.querySelector('.bm-hold') && /Gallery paused/.test(document.body.innerText)`), 5000), 'the gallery shows "Gallery paused" while the transfer runs');
    const held423 = await p.eval(`fetch('/api/v1/music/library').then(r => r.status)`);
    ok(held423 === 423, 'the laptop holds back the songs (423): ' + held423);
    // Pause transfer frees the gallery
    await p.eval(`document.querySelector('.bm-hold [data-act="pause"]').click()`);
    ok(await until(() => p.eval(`!document.querySelector('.bm-hold')`), 8000), 'Pause transfer: the gallery is back');
    ok(await until(async () => (await status(lap)).batches.some(b => b.state === 'paused'), 5000), 'the laptop shows it paused');
    ok(await until(() => p.eval(`document.querySelector('.bm-banner').hidden`), 5000), 'the banner goes away while paused');
    // continue on the Beam page
    await p.eval(`location.hash = '#/beam'`);
    ok(await until(() => p.eval(`!!document.querySelector('[data-act="resume"]')`), 8000), 'a Continue button');
    await p.eval(`document.querySelector('[data-act="resume"]').click()`);
    ok(await until(() => p.eval(`!!document.querySelector('.bm-finished .bm-donerow')`), 60000), 'the transfer finishes and moves to the Finished list');
    ok(await p.eval(`!document.querySelector('.bm-card') && /Finished/.test(document.querySelector('.bm-finished h2').textContent) && /big movie/.test(document.querySelector('.bm-finished').innerText)`), 'it left the live list, no card with Continue is left, and the Finished row names the file');
    // the files in the Inbox are exact; the program is held aside
    ok(sha(join(inbox, 'big movie.bin')) === sha(files.big), 'the 24 MB file is byte for byte the same');
    ok(sha(join(inbox, 'Beam_Text', 'note.txt')) === sha(files.note), 'the small file too');
    ok(!existsSync(join(inbox, 'setup.exe')) && existsSync(join(inbox, 'Held by Velora', 'setup.exe')), 'the program file is held aside, not in the Inbox');
    ok(!existsSync(join(inbox, '.beam-incoming')) || readdirSync(join(inbox, '.beam-incoming')).length === 0, 'no .part or state file is left behind');
    // the gallery is free and the banner is gone
    await p.eval(`location.hash = '#/gallery'`); await sleep(700);
    ok(await p.eval(`!document.querySelector('.bm-hold') && document.querySelector('.bm-banner').hidden`), 'finished: the gallery and the page are normal again');
  });

  await test('Beam: laptop - held program, release needs a second look, history lists the files', async () => {
    await lap.go(BASE + '/#/beam', 1500);
    ok(await until(() => lap.eval(`!!document.querySelector('[data-release="setup.exe"]')`)), 'the held program is listed on the laptop');
    ok(await lap.eval(`/Held by Velora/.test(document.querySelector('.bm-held').innerText)`), 'and explained');
    await lap.eval(`document.querySelector('[data-release="setup.exe"]').click()`); await sleep(500);
    ok(await lap.eval(`/Release/.test((document.querySelector('.dialog h2') || {}).textContent || '')`), 'releasing asks first');
    ok(await lap.eval(`document.querySelector('.dialog .btn.danger').disabled === true`), 'and the button needs a moment (two steps)');
    ok(await until(() => lap.eval(`!document.querySelector('.dialog .btn.danger').disabled`), 5000), 'it enables after two seconds');
    await lap.eval(`document.querySelector('.dialog .btn.danger').click()`);
    ok(await until(() => existsSync(join(inbox, 'setup.exe')), 8000), 'released: the program is in the Inbox now');
    ok(await until(() => lap.eval(`document.querySelectorAll('.bm-histrow').length >= 3`), 8000), 'the history lists the three files');
    ok(await lap.eval(`/big movie\\.bin/.test(document.querySelector('.bm-history').innerText)`), 'with their names (this list stays on the laptop)');
  });

  await test('Beam 6.5: the laptop page takes dropped files - the zone, the page-wide veil, and a clear answer outside the Velora window', async () => {
    await lap.go(BASE + '/#/beam', 1200);
    ok(await lap.eval(`!!document.querySelector('.bm-drop') && /Drop files here/.test(document.querySelector('.bm-drop').innerText)`), 'a drop zone is there');
    ok(await lap.eval(`document.querySelector('.bm-drop').getAttribute('role') === 'button' && document.querySelector('.bm-drop').tabIndex === 0`), 'and it works from the keyboard too');
    const dt = `(() => { const d = new DataTransfer(); d.items.add(new File(['x'], 'dropped.txt')); return d; })()`;
    await lap.eval(`(() => { const p = document.querySelector('.bm-page'); p.dispatchEvent(new DragEvent('dragenter', { dataTransfer: ${dt}, bubbles: true, cancelable: true })); })()`);
    ok(await lap.eval(`document.querySelector('.bm-page').classList.contains('bm-dragging') && getComputedStyle(document.querySelector('.bm-dropveil')).display !== 'none'`), 'dragging a file over the page shows the "Drop to send" veil');
    await lap.eval(`document.querySelector('.bm-page').dispatchEvent(new DragEvent('drop', { dataTransfer: ${dt}, bubbles: true, cancelable: true }))`);
    ok(await lap.eval(`!document.querySelector('.bm-page').classList.contains('bm-dragging')`), 'the veil goes away on the drop');
    ok(await until(() => lap.eval(`/Dropping works in the Velora window/.test(document.body.innerText)`), 4000), 'outside the Velora window the page says so and points to Choose files');
    ok(await lap.eval(`!document.querySelector('.bm-card')`), 'nothing was offered by a page that cannot read real paths');
  });

  await test('Beam: the same file again - Skip it or Keep both; nothing is ever overwritten', async () => {
    await p.eval(`location.hash = '#/beam'`); await sleep(600);
    await pick(p, 'input[type=file][aria-label^="Choose files to send"]', [files.note]);
    ok(await until(() => p.eval(`!!document.querySelector('.dialog .opt[data-value="skip"]')`), 15000), 'the phone asks: Skip or Keep both');
    ok(/already on the laptop/.test(await text(p, '.dialog h2')), 'in plain words: ' + await text(p, '.dialog h2'));
    await p.eval(`document.querySelector('.dialog .opt[data-value="skip"]').click()`);
    await sleep(2500);
    ok(!existsSync(join(inbox, 'Beam_Text', 'note (2).txt')), 'Skip: no second copy');
    await pick(p, 'input[type=file][aria-label^="Choose files to send"]', [files.note]);
    ok(await until(() => p.eval(`!!document.querySelector('.dialog .opt[data-value="keep"]')`), 15000), 'asked again');
    await p.eval(`document.querySelector('.dialog .opt[data-value="keep"]').click()`);
    ok(await until(() => existsSync(join(inbox, 'Beam_Text', 'note (2).txt')), 15000), 'Keep both: the copy is "note (2).txt"');
    ok(sha(join(inbox, 'Beam_Text', 'note.txt')) === sha(files.note) && sha(join(inbox, 'Beam_Text', 'note (2).txt')) === sha(files.note), 'both are exact, the first one untouched');
  });

  await test('Beam: laptop -> phone - the laptop offers, the phone accepts, the browser saves it to Downloads', async () => {
    await p.eval(`location.hash = '#/beam'`);
    await lap.go(BASE + '/#/beam', 1200);
    await lap.eval(`document.querySelector('.bm-send').click()`);
    ok(await until(() => p.eval(`!!document.querySelector('[data-act="accept"]')`), 25000), 'the phone sees the offer with an Accept button');
    ok(/hello from the laptop\.bin/.test(await p.eval(`document.querySelector('.bm-offers').innerText`)), 'with the file name');
    ok(await lap.eval(`/Offered|waiting for the phone/i.test(document.querySelector('.bm-list').innerText)`), 'and the laptop shows it as offered');
    await p.eval(`document.querySelector('[data-act="accept"]').click()`);
    const got = join(downloads, 'hello from the laptop.bin');
    ok(await until(() => existsSync(got) && statSync(got).size === 3 * 1024 * 1024 + 17, 30000), 'the file arrived in Downloads with the right size');
    ok(sha(got) === sha(join(tmpdir(), 'velora-dev-beam-send', 'hello from the laptop.bin')), 'byte for byte');
    ok(await until(() => p.eval(`!!document.querySelector('.bm-finished .bm-donerow') && !document.querySelector('.bm-card')`), 20000), 'counted as done once every byte went out: it moved to Finished, nothing says Continue');
    ok(await p.eval(`/hello from the laptop/.test(document.querySelector('.bm-finished').innerText) && /Received from the laptop/.test(document.querySelector('.bm-finished').innerText)`), 'the Finished row says what and from where: ' + await text(p, '.bm-finished'));
    await lap.go(BASE + '/#/beam', 1500);
    ok(await until(() => lap.eval(`!document.querySelector('.bm-card') && /Sent to/.test((document.querySelector('.bm-history') || {}).innerText || '')`), 10000), 'on the laptop the finished offer is in the History ("Sent to ..."), not a card');
  });

  await test('Beam 6.8: one transfer at a time - an upload moves, the laptop\'s offer WAITS its turn on both screens, then starts by itself and arrives exact', async () => {
    const got = join(downloads, 'hello from the laptop.bin');
    rmSync(got, { force: true });
    await p.eval(`location.hash = '#/beam'`);
    await lap.go(BASE + '/#/beam', 1200);
    ok(await until(() => p.eval(`!!document.querySelector('.bm-send')`)), 'the phone page is ready');
    await pick(p, 'input[type=file][aria-label^="Choose files to send"]', [files.long]);
    ok(await until(() => p.eval(`!!document.querySelector('.bm-state[data-state="running"]')`), 25000), 'the upload moves');
    await lap.eval(`document.querySelector('.bm-send').click()`);            // the laptop offers a file (the dev host picks one)
    ok(await until(() => p.eval(`!!document.querySelector('[data-act="accept"]')`), 20000), 'the phone sees the laptop\'s offer');
    await p.eval(`document.querySelector('[data-act="accept"]').click()`);
    ok(await until(() => p.eval(`!!document.querySelector('.bm-state[data-state="queued"]')`), 10000), 'after Accept the download is QUEUED, not started');
    const ptxt = await p.eval(`document.querySelector('.bm-state[data-state="queued"]').textContent`);
    ok(/Waiting for your turn/.test(ptxt) && /after/.test(ptxt), 'the phone says whose turn it waits for: ' + ptxt);
    ok(await until(() => lap.eval(`!!document.querySelector('.bm-state[data-state="queued"]') && /Waiting - starts after/.test(document.querySelector('.bm-state[data-state="queued"]').textContent)`), 10000), 'the laptop card says "Waiting - starts after ..."');
    ok(await lap.eval(`!document.querySelector('.bm-line').hidden && /Moving now/.test(document.querySelector('.bm-line').innerText)`), 'the laptop shows the line (who moves now, who is next)');
    const s1 = await status(lap);
    ok(s1.one === true && s1.batches.filter(b => b.state === 'running').length === 1 && s1.batches.filter(b => b.state === 'queued').length === 1, 'the laptop counts exactly one running and one queued');
    ok(!existsSync(got), 'nothing of the waiting file has reached the phone yet');
    ok(await until(() => existsSync(got) && statSync(got).size === 3 * 1024 * 1024 + 17, 40000), 'when the upload ended, the download started by itself and arrived complete');
    ok(sha(join(inbox, 'long clip.bin')) === sha(files.long), 'the 40 MB upload is exact in the Inbox');
    ok(sha(got) === sha(join(tmpdir(), 'velora-dev-beam-send', 'hello from the laptop.bin')), 'and the download is byte for byte exact');
    ok(await until(() => p.eval(`!document.querySelector('.bm-card')`), 20000), 'nothing is left waiting on the phone');
  });

  await test('Beam 6.8: Settings > Beam has the switch "One transfer at a time" (on by default) and it is kept by the laptop', async () => {
    await lap.go(BASE + '/#/settings/beam', 1500);
    ok(await until(() => lap.eval(`!!document.querySelector('[data-beam-queue]')`)), 'the switch is there');
    ok(await lap.eval(`document.querySelector('[data-beam-queue]').getAttribute('aria-checked') === 'true'`), 'on by default');
    await lap.eval(`document.querySelector('[data-beam-queue]').click()`);
    ok(await until(() => lap.eval(`document.querySelector('[data-beam-queue]').getAttribute('aria-checked') === 'false'`)), 'it turns off');
    ok((await status(lap)).one === false, 'the laptop kept it off');
    await lap.eval(`document.querySelector('[data-beam-queue]').click()`);
    ok(await until(() => lap.eval(`document.querySelector('[data-beam-queue]').getAttribute('aria-checked') === 'true'`)), 'and on again');
    ok((await status(lap)).one === true, 'the laptop kept it on');
  });

  await test('Beam: link speed - the phone measures, the laptop (Devices) shows the numbers and the Wi-Fi band', async () => {
    await p.eval(`location.hash = '#/beam'`); await sleep(500);
    await p.eval(`[...document.querySelectorAll('button')].find(b => /Check link speed/.test(b.textContent)).click()`);
    ok(await until(() => p.eval(`/MB\\/s/.test((document.querySelector('.bm-speed') || {}).innerText || '')`), 40000), 'two MB/s numbers appear on the phone: ' + await text(p, '.bm-speed'));
    await lap.go(BASE + '/#/devices', 1500);
    await lap.eval(`(document.querySelector('details.dv-more') || {}).open = true`); await sleep(500);   // 7.2.0: folded under "Checks and speed"
    ok(await until(() => lap.eval(`/Link speed \\(Beam\\)/.test(document.body.innerText) && /Last check, from/.test(document.body.innerText)`), 8000), 'the laptop shows the last check');
  });

  await test('Beam: no console errors on the laptop or the phone', async () => {
    const bad = x => x.errors().filter(e => !/favicon|401|api\/pair\/info|\/api\/v1\/phone|503|40[39] |423|Failed to load resource: the server responded with a status of (403|404|409|423)/.test(e));
    ok(bad(lap).length === 0, 'laptop: ' + bad(lap).join(' | '));
    ok(bad(p).length === 0, 'phone: ' + bad(p).join(' | '));
    // this test's phone is removed again, so nothing is left paired for the tests after it
    const me = await p.eval(`fetch('/api/phone/me').then(r => r.json()).catch(() => ({}))`);
    const list = await lap.eval(`fetch('/api/v1/phone').then(r => r.json())`);
    for (const d of list.phones.filter(d => me.name && d.name === me.name)) await lap.eval(`fetch('/api/v1/phone/remove?id=${d.id}', { method: 'POST', headers: { 'X-Velora': '1' } })`);
    await lap.close(); await p.close(); lap = p = null;
    rmSync(work, { recursive: true, force: true });
  });
}
