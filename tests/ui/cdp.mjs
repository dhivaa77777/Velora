// Velora - tests/ui/cdp.mjs: drives real Microsoft Edge (headless, throwaway profile) through its DevTools protocol.
// No downloads: Edge is part of Windows, Node's WebSocket is built in (run node with --experimental-websocket on v20).
import { spawn, spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const EDGE = 'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe';
const sleep = ms => new Promise(r => setTimeout(r, ms));
// Test browsers must never make sound on the owner's speakers/headphones (--mute-audio below) and must never outlive the run:
// kill the whole process tree, also when the test script crashes or is stopped.
const live = new Set();
// Edge may hand the window to another process, so the browser is found by its throwaway profile folder (never by name alone).
function killTree(p) {
  live.delete(p);
  try { spawnSync('taskkill', ['/PID', String(p.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { }
  if (p.profile) try { spawnSync('powershell', ['-NoProfile', '-Command', "Get-CimInstance Win32_Process -Filter \"Name='msedge.exe'\" | Where-Object { $_.CommandLine -like '*' + $env:VELORA_KILL + '*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }"], { stdio: 'ignore', env: { ...process.env, VELORA_KILL: p.profile } }); } catch { }
}
process.on('exit', () => { for (const p of [...live]) killTree(p); });
for (const s of ['SIGINT', 'SIGTERM']) process.on(s, () => process.exit(1));

// 6.8.7: VELORA_LOCALONLY=1 starts the test browser with the SAME network-off flags as Velora's own window (core/AppWindow.cs LocalOnlyArguments),
// so tools\check-outbound.ps1 can show that Velora's pages and server cause no traffic. Off by default: the tests run exactly as before.
const LOCAL_ONLY = process.env.VELORA_LOCALONLY === '1' ? ['--disable-background-networking', '--disable-component-update', '--disable-sync', '--disable-domain-reliability',
  '--disable-client-side-phishing-detection', '--no-pings', '--metrics-recording-only', '--disable-breakpad', '--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE 127.0.0.1 , EXCLUDE localhost',
  '--force-webrtc-ip-handling-policy=disable_non_proxied_udp', '--disable-quic', '--disable-features=msSmartScreenProtection,msEdgeShoppingAssistant,msWebOOUI,msEdgeSidebarV2,msUndersideButton,msImplicitSignin,msDiagnosticDataForceOptIn'] : [];

export async function launch({ width = 1280, height = 820, mobile = false, args = [], ua = null, dpr = 3 } = {}) {
  const profile = mkdtempSync(join(tmpdir(), 'velora-ui-'));
  const port = 9300 + Math.floor(Math.random() * 500);
  const proc = spawn(EDGE, ['--headless=new', '--mute-audio', '--disable-gpu', '--no-first-run', '--disable-extensions', '--remote-debugging-port=' + port,
    '--user-data-dir=' + profile, '--window-size=' + width + ',' + height, ...LOCAL_ONLY, ...args, 'about:blank'], { stdio: 'ignore' });
  proc.profile = profile; live.add(proc);
  let targets;
  for (let i = 0; i < 50; i++) {
    try { targets = await (await fetch('http://127.0.0.1:' + port + '/json')).json(); if (targets.some(t => t.type === 'page')) break; } catch { /* starting */ }
    await sleep(200);
  }
  const page = targets.find(t => t.type === 'page');
  const ws = new WebSocket(page.webSocketDebuggerUrl);
  await new Promise((ok, bad) => { ws.onopen = ok; ws.onerror = bad; });
  let id = 0; const waiting = new Map(); const events = [];
  ws.onmessage = m => {
    const d = JSON.parse(m.data);
    if (d.id && waiting.has(d.id)) { const w = waiting.get(d.id); waiting.delete(d.id); d.error ? w.bad(new Error(d.error.message)) : w.ok(d.result); }
    else if (d.method) events.push(d);
  };
  const send = (method, params = {}) => new Promise((ok, bad) => { const i = ++id; waiting.set(i, { ok, bad }); ws.send(JSON.stringify({ id: i, method, params })); setTimeout(() => { if (waiting.has(i)) { waiting.delete(i); bad(new Error(method + ' took over 30 s')); } }, 30000); });
  await send('Page.enable'); await send('Runtime.enable'); await send('Log.enable');
  // 6.0: the one-time "how lively?" question (core/firstrun.js) would pop up over every test page; the tests say it was already answered, and the 4.x tests (which count tiles on the made-up look-alike photos) run with Stacks off; v6.mjs turns them on itself
  await send('Page.addScriptToEvaluateOnNewDocument', { source: "try { localStorage.setItem('velora.firstrun', '1'); if (!localStorage.getItem('velora.prefs')) localStorage.setItem('velora.prefs', JSON.stringify({ feat_stacks: 'off' })); } catch (e) { }" });
  if (mobile) {
    await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: dpr, mobile: true });
    await send('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 });
    await send('Emulation.setUserAgentOverride', { userAgent: ua || 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36' });
  }
  const b = {
    send, events,
    async go(url, settle = 1500) { await send('Page.navigate', { url }); await sleep(settle); },
    async eval(expr) {
      let r;
      try { r = await send('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true }); }
      catch (e) { if (/took over/.test(e.message)) await b.stack(); throw e; }
      if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception ? r.exceptionDetails.exception.description : r.exceptionDetails.text);
      return r.result.value;
    },
    /** The page is stuck: pause its JavaScript and print where it is. */
    async stack() {
      try {
        await Promise.race([send('Debugger.enable'), sleep(3000)]);
        send('Debugger.pause').catch(() => {});
        for (let i = 0; i < 100; i++) {
          await sleep(100);
          const e = events.find(x => x.method === 'Debugger.paused');
          if (e) { console.log(['  STUCK AT:'].concat(e.params.callFrames.slice(0, 12).map(f => '    ' + (f.functionName || '(anonymous)') + ' @ ' + f.url.split('/').slice(-2).join('/') + ':' + (f.location.lineNumber + 1))).join(String.fromCharCode(10))); return; }
        }
        console.log('  STUCK: could not pause the page. Last browser events: ' + events.slice(-12).map(e => e.method + (e.method === 'Page.javascriptDialogOpening' ? '(' + e.params.type + ': ' + e.params.message + ')' : e.method === 'Page.frameNavigated' ? '(' + e.params.frame.url + ')' : '')).join(', '));
      } catch (err) { console.log('  STUCK: ' + err.message); }
    },
    async shot(file) { const r = await send('Page.captureScreenshot', { format: 'png' }); (await import('node:fs')).writeFileSync(file, Buffer.from(r.data, 'base64')); },
    errors() {
      return events.filter(e => (e.method === 'Runtime.exceptionThrown') || (e.method === 'Log.entryAdded' && e.params.entry.level === 'error') || (e.method === 'Runtime.consoleAPICalled' && e.params.type === 'error'))
        .map(e => e.method === 'Runtime.exceptionThrown' ? e.params.exceptionDetails.exception?.description || e.params.exceptionDetails.text : e.params.entry ? e.params.entry.text + ' ' + (e.params.entry.url || '') : e.params.args.map(a => a.value).join(' '));
    },
    async close() { try { ws.close(); } catch { } killTree(proc); await sleep(400); try { rmSync(profile, { recursive: true, force: true }); } catch { } }
  };
  return b;
}
export { sleep };
