/* Velora - js/core/homecheck.js (6.8.11): the phone's part of the owner's "Test the home Wi-Fi" (Settings > Network on the laptop).
   Only when the owner pressed that button, the laptop says "a test is waiting" in the status this phone already gets - and only to a phone that came
   in through the home Wi-Fi door. The phone then, by itself and once: sends 12 tiny messages (the middle round trip is the answer to "is this path
   local?"), fetches 1 MB and sends 0.5 MB through the same door, and tells the laptop the numbers. The laptop never connects to anything; nothing leaves
   the home network; nothing is stored here. A phone that cannot reach the laptop this way simply cannot report, and the laptop says why after 3 minutes. */
import { get, post } from './api.js';
import { subscribe } from './store.js';

let doing = '';
let done = '';
const sleep = ms => new Promise(r => setTimeout(r, ms));
const now = () => performance.now();

async function measure(id) {
  const rtts = [];
  for (let i = 0; i < 12; i++) {
    const t0 = now();
    await get('/api/v1/home/ping?t=' + id);
    rtts.push(now() - t0);
    await sleep(100);
  }
  rtts.sort((a, b) => a - b);
  const rtt = rtts[Math.floor(rtts.length / 2)];
  let t0 = now();
  const r = await fetch('/api/v1/home/blob?t=' + id + '&n=1048576', { credentials: 'same-origin', cache: 'no-store' });
  const buf = await r.arrayBuffer();
  const down = buf.byteLength / 1048576 / Math.max(0.001, (now() - t0) / 1000);
  t0 = now();
  const u = await fetch('/api/v1/home/up?t=' + id, { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: { 'X-Velora': '1', 'X-Muse': '1' }, body: new Uint8Array(512 * 1024) });
  await u.text();
  const up = 0.5 / Math.max(0.001, (now() - t0) / 1000);
  return { rtt, down, up };
}

async function run(id) {
  doing = id;
  try {
    const m = await measure(id);
    await post('/api/v1/home/result', { t: id, rtt: m.rtt.toFixed(1), down: m.down.toFixed(2), up: m.up.toFixed(2) });
  } catch {
    try { await post('/api/v1/home/result', { t: id, failed: '1' }); } catch { /* the laptop explains after 3 minutes */ }
  } finally { done = id; doing = ''; }
}

/** Starts watching the status for a waiting test (phone only; does nothing until the owner presses the button on the laptop). */
export function start() {
  subscribe(st => {
    const t = st && st.status && st.status.homeTest;
    if (t && t.id && t.id !== done && t.id !== doing) run(t.id);
  });
}
