// Velora - tools/virtual-phone.mjs: a VIRTUAL PHONE (an Pixel-like Android phone in headless Edge) joins Velora exactly
// the way the owner's phone does - but against the dev server's SAMPLE folders, never the real ones:
//   1. the laptop opens Devices -> "Add a phone" and shows a QR code
//   2. the phone SCANS that code from a picture of the laptop screen (OpenCV's QR reader, like a camera)
//   3. the phone opens the link, both show the same 4-digit number, the phone asks, the laptop says yes
//   4. the phone downloads Velora's certificate (the "trust once" step) and is checked
//   5. Chrome is asked whether Velora can be INSTALLED as an app on this phone (manifest, icons, service worker)
//   6. the installed-app view (standalone) opens straight into Velora, no QR, no tabs
// Run:  $env:VELORA_DEV_LAN='1'; .\tools\dev-server.ps1      (pretends this PC is on a private hotspot)
//       node --experimental-websocket tools/virtual-phone.mjs [http://127.0.0.1:8790]
// Screenshots go to docs/virtual-phone/.
import { execFileSync } from 'node:child_process';
import { mkdirSync, writeFileSync, readFileSync } from 'node:fs';
import { X509Certificate } from 'node:crypto';
import { launch, sleep } from '../tests/ui/cdp.mjs';

const BASE = process.argv[2] || 'http://127.0.0.1:8790';
const OUT = new URL('../docs/virtual-phone/', import.meta.url);
mkdirSync(OUT, { recursive: true });
const file = n => new URL(n, OUT).pathname.replace(/^\/([A-Za-z]:)/, '$1');
let step = 0, failed = 0;
const say = (ok, text) => { console.log((ok ? '  OK    ' : '  FAIL  ') + text); if (!ok) failed++; };
const head = t => console.log('\n' + (++step) + '. ' + t);

// the phone: an Pixel-like Android phone (6.6" 1260 x 2750 screen, about 420 x 915 CSS pixels at 3x), Chrome
const PHONE = { width: 420, height: 915, dpr: 3, mobile: true, args: ['--ignore-certificate-errors'],
  ua: 'Mozilla/5.0 (Linux; Android 15; Pixel 8a) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36' };

const lap = await launch({ width: 1366, height: 860 });
let phone = null;
try {
  head('Laptop: Velora -> Devices -> Add a phone');
  await lap.go(BASE + '/', 1500);
  await lap.eval(`document.querySelector('.enter button').click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await lap.eval(`!!document.querySelector('.shell')`)) break; }
  await lap.eval(`location.hash = '#/devices'`); await sleep(1500);
  const before = await lap.eval(`fetch('/api/v1/phone').then(r => r.json())`);
  say(before.addresses.length > 0, 'the phone door is open on ' + (before.addresses.join(', ') || 'nothing - start the dev server with VELORA_DEV_LAN=1'));
  const btn = `[...document.querySelectorAll('button')].find(x => /Add a phone/.test(x.textContent))`;
  say(!(await lap.eval(btn + '.disabled')), '"Add a phone" can be clicked');
  await lap.eval(btn + '.click()');
  for (let i = 0; i < 40; i++) { await sleep(50); if (await lap.eval(`!!document.querySelector('.pairing .qr svg')`)) break; }
  say(await lap.eval(`!!document.querySelector('.pairing .qr svg')`), 'the QR code is on the laptop screen');
  const laptopNumber = await lap.eval(`document.querySelector('.pairing .number').textContent`);
  await sleep(900);
  await lap.shot(file('1-laptop-qr.png'));

  head('Phone: scan the QR code with the camera');
  const r = await lap.eval(`(() => { const q = document.querySelector('.pairing .qr').getBoundingClientRect(); return { x: q.left + scrollX - 24, y: q.top + scrollY - 24, width: q.width + 48, height: q.height + 48 }; })()`);   // page positions (the page scrolled to the card)
  const pic = await lap.send('Page.captureScreenshot', { format: 'png', clip: { ...r, scale: 2 } });
  writeFileSync(file('2-what-the-camera-sees.png'), Buffer.from(pic.data, 'base64'));
  let link = '';
  try { link = execFileSync('python', [file('../../tools/read-qr.py'), file('2-what-the-camera-sees.png')], { encoding: 'utf8' }).trim(); } catch (e) { link = ''; }
  say(/^https:\/\/[\d.]+:\d+\/pair\?c=[0-9a-f]{32}$/.test(link), 'the camera read the code: ' + (link ? link.replace(/c=.*/, 'c=…(one-use code)') : 'nothing'));

  head('Phone (Pixel-like, Android 15, Chrome): open the link and pair');
  phone = await launch(PHONE);
  await phone.go(link, 2500);
  const phoneNumber = await phone.eval(`(document.querySelector('.number') || {}).textContent || ''`);
  say(phoneNumber === laptopNumber, 'both show the same number: laptop ' + laptopNumber + ', phone ' + phoneNumber);
  await phone.shot(file('3-phone-pairing.png'));
  await phone.eval(`[...document.querySelectorAll('button')].find(b => /Pair this phone/.test(b.textContent)).click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await phone.eval(`!!document.querySelector('.shell')`)) break; }
  say(await phone.eval(`!!document.querySelector('.shell')`), 'the laptop said yes: Velora opened on the phone');
  say(await phone.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.session)`) === 'phone', 'it has a phone session (only the gallery of shared folders)');
  await sleep(1500);
  const after = await lap.eval(`fetch('/api/v1/phone').then(r => r.json())`);
  say(after.phones.length === before.phones.length + 1, 'the laptop lists the new phone (' + after.phones[after.phones.length - 1].name + ')');
  await sleep(2500);
  await lap.shot(file('4-laptop-after-pairing.png'));
  await phone.shot(file('5-phone-home.png'));

  head('Phone: download Velora\'s certificate (the "trust once" step)');
  const cert = await phone.eval(`fetch('/ca.crt').then(async r => ({ status: r.status, type: r.headers.get('content-type'), body: Array.from(new Uint8Array(await r.arrayBuffer())) }))`);
  let ca = null;
  try { ca = new X509Certificate(Buffer.from(cert.body)); } catch { }
  say(cert.status === 200 && !!ca && ca.ca, 'downloaded ' + (cert.type || '?') + ', a CA certificate: ' + (ca ? ca.subject.replace(/\n/g, ', ') : 'unreadable'));

  head('Phone: can Chrome install Velora as an app?');
  for (let i = 0; i < 30; i++) { await sleep(300); if (await phone.eval(`navigator.serviceWorker.getRegistration().then(r => !!(r && r.active))`)) break; }
  say(await phone.eval(`navigator.serviceWorker.getRegistration().then(r => !!(r && r.active))`), 'the service worker runs (needed to install)');
  const man = await phone.send('Page.getAppManifest');
  say(!!man.url && (!man.errors || man.errors.length === 0), 'manifest read: ' + man.url + (man.errors && man.errors.length ? ' errors: ' + JSON.stringify(man.errors) : ''));
  const inst = await phone.send('Page.getInstallabilityErrors');
  const errs = (inst.installabilityErrors || []).map(e => e.errorId);
  say(errs.length === 0, errs.length ? 'Chrome would NOT offer Install: ' + errs.join(', ') : 'Chrome would offer "Install" - nothing missing (name, icons, start page, standalone, service worker)');

  head('Phone: open it the way the app icon does (its start page, days later)');
  // (headless Edge cannot pretend to be an installed window - display-mode emulation is not supported there - so this
  //  checks what the icon relies on: the start page opens Velora at once on the remembered pairing, no QR code)
  let start = '/';
  try { start = JSON.parse(man.data).start_url || '/'; } catch { }
  const startUrl = new URL(start, link).href;
  await phone.go(BASE.replace(/^http:/, 'http:') + '/', 300);          // leave Velora first (like closing the app)
  await phone.go(startUrl, 2500);
  say(await phone.eval(`!!document.querySelector('.shell') && !/not paired/i.test(document.body.innerText)`), 'the start page (' + new URL(startUrl).pathname + new URL(startUrl).hash + ') opens straight into Velora - no QR code, no pairing again');
  say(await phone.eval(`location.hash`) === '#/gallery', 'a phone lands on the gallery');
  await phone.shot(file('6-phone-installed-app.png'));
  const fit = await phone.eval(`document.documentElement.scrollWidth <= innerWidth + 1`);
  say(fit, 'fits the phone screen (no sideways scroll)');
} catch (e) {
  say(false, 'stopped: ' + e.message);
} finally {
  await lap.close(); if (phone) await phone.close();
  console.log('\n' + (failed ? failed + ' step(s) FAILED' : 'Every step passed') + '. Screenshots: docs/virtual-phone/');
  process.exit(failed ? 1 : 0);
}
