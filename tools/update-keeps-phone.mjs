// Velora - tools/update-keeps-phone.mjs: REHEARSAL of an update against a phone that is already paired and has the app.
//   1. a dev server runs the PREVIOUS release's real app files (the backup the last update made) as version 4.2.0
//   2. an Pixel-like phone pairs with it, the app's service worker is installed and kept
//   3. the server is stopped and started again with the NEW app files as version 4.3.0 (what update.ps1 does)
//   4. checks: still paired (no QR, no pairing screen), same certificate (the phone keeps trusting it), the phone
//      reloaded into the new version BY ITSELF, the new service worker took over, the old kept files were dropped
// Sample photos only. Run with the preview dev server stopped:
//   node --experimental-websocket tools/update-keeps-phone.mjs [path-to-previous-release-folder]
import { spawn, execFileSync } from 'node:child_process';
import { readFileSync, existsSync } from 'node:fs';
import { launch, sleep } from '../tests/ui/cdp.mjs';

const PORT = 8890, BASE = 'http://127.0.0.1:' + PORT;
const OLD = process.argv[2] || 'C:\\ProgramData\\VeloraRollback\\velora-before-update-2026-12-01_193906';
const here = new URL('../', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
const DEV = here + 'tools/dev-server.ps1';
if (!existsSync(OLD + '\\app\\sw.js')) { console.log('previous release not found: ' + OLD); process.exit(2); }

let failed = 0, server = null;
const say = (ok, text) => { console.log((ok ? '  OK    ' : '  FAIL  ') + text); if (!ok) failed++; };
const head = t => console.log('\n' + t);
const hello = async () => { try { return await (await fetch(BASE + '/api/v1/hello')).json(); } catch { return null; } };

async function startServer(version, appDir) {
  const env = { ...process.env, VELORA_DEV_LAN: '1', VELORA_DEV_VERSION: version };
  if (appDir) env.VELORA_DEV_APP = appDir; else delete env.VELORA_DEV_APP;
  server = spawn('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', DEV, '-Port', String(PORT)], { env, stdio: 'ignore' });
  for (let i = 0; i < 80; i++) { await sleep(500); const h = await hello(); if (h && h.version === version) return true; }
  return false;
}
function stopServer() { if (server) { try { execFileSync('taskkill', ['/PID', String(server.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { } server = null; } }
const snapshot = `(async () => ({ caches: await caches.keys(), version: (await (await fetch('/api/v1/hello')).json()).version, session: (await (await fetch('/api/v1/status')).json()).session,
  ca: Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', await (await fetch('/ca.crt')).arrayBuffer()))).map(b => b.toString(16).padStart(2, '0')).join('') }))()`;

const phone = await launch({ width: 420, height: 915, mobile: true, dpr: 3, args: ['--ignore-certificate-errors'],
  ua: 'Mozilla/5.0 (Linux; Android 15; Pixel 8a) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36' });
try {
  head('1. The laptop runs the PREVIOUS Velora (4.2.0, its real app files)');
  say(await startServer('4.2.0', OLD + '\\app'), 'the previous release is serving');

  head('2. The phone pairs and keeps the app');
  await phone.go(readFileSync(here + 'tools/.dev-pair.txt', 'utf8').trim(), 2500);
  await phone.eval(`[...document.querySelectorAll('button')].find(b => /Pair this phone/.test(b.textContent)).click()`);
  for (let i = 0; i < 40; i++) { await sleep(250); if (await phone.eval(`!!document.querySelector('.shell')`)) break; }
  say(await phone.eval(`!!document.querySelector('.shell')`), 'paired: Velora opens on the phone');
  for (let i = 0; i < 40; i++) { if (await phone.eval(`navigator.serviceWorker.getRegistration().then(r => !!(r && r.active))`)) break; await sleep(300); }
  const before = await phone.eval(snapshot);
  say(before.version === '4.2.0' && before.session === 'phone', 'the phone runs ' + before.version + ' as a ' + before.session + ' session');
  say(before.caches.includes('velora-shell-v4'), 'the phone has the previous app kept (' + before.caches.join(', ') + ')');
  await phone.eval(`window.__oldPage = 1`);

  head('3. UPDATE: the laptop stops and comes back as the NEW Velora (4.3.0)');
  stopServer(); await sleep(3000);
  say(!(await hello()), 'the laptop is away for a moment (the update restarting it)');
  say(await startServer('4.3.0', null), 'the new release is serving (4.3.0, new app files)');

  head('4. The phone, untouched, takes the update by itself');
  let how = '';
  for (let i = 0; i < 40; i++) { await sleep(500); try { if (!(await phone.eval(`window.__oldPage`))) { how = 'its live connection came back'; break; } } catch { } }
  if (!how) {                                              // the app brought back to the front (hours later)
    await phone.eval(`document.dispatchEvent(new Event('visibilitychange'))`);
    for (let i = 0; i < 20; i++) { await sleep(500); try { if (!(await phone.eval(`window.__oldPage`))) { how = 'the app was brought to the front'; break; } } catch { } }
  }
  say(!!how, 'the phone reloaded into the new version by itself (' + (how || 'it did not') + ')');
  for (let i = 0; i < 30; i++) { try { if (await phone.eval(`!!document.querySelector('.shell')`)) break; } catch { } await sleep(500); }
  const text = await phone.eval(`document.body.innerText`);
  say(await phone.eval(`!!document.querySelector('.shell')`) && !/not paired|not connected/i.test(text), 'still paired: Velora opens, no pairing screen, no QR code to scan again');
  const after = await phone.eval(snapshot);
  say(after.version === '4.3.0' && after.session === 'phone', 'it runs ' + after.version + ' and is still a ' + after.session + ' session (the same phone, no new pairing)');
  say(after.ca === before.ca, 'the certificate is the SAME one (the phone keeps trusting it; nothing to install again)');
  let keys = [];
  for (let i = 0; i < 24; i++) { keys = await phone.eval(`caches.keys()`); if (keys.includes('velora-shell-v5') && !keys.includes('velora-shell-v4')) break; await sleep(500); }
  say(keys.includes('velora-shell-v5') && !keys.includes('velora-shell-v4'), 'the new service worker took over and dropped the old kept files (' + keys.join(', ') + ')');
  say(await phone.eval(`document.documentElement.scrollWidth <= innerWidth + 1`), 'fits the screen');
} catch (e) {
  say(false, 'stopped: ' + e.message);
} finally {
  await phone.close(); stopServer();
  console.log('\n' + (failed ? failed + ' check(s) FAILED' : 'Every check passed: an update keeps the paired phone and updates its app by itself') + '.');
  process.exit(failed ? 1 : 0);
}
