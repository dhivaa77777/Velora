/* Velora - js/core/diagnostics.js (5.0): which module is busy, what took long, what failed, whether cancelling worked.
   SECURITY: kept in this page's memory only (never written to disk, never sent anywhere) and limited to COUNTS and TIMES
   under short fixed labels. A label must look like "image-hub" or "fetch-ms"; anything else (a folder or person name, a
   path, a password, an address) is refused and counted as "refused". Photo keys are random-looking 12-hex ids and are not
   kept either - only how many. The record ends when the page closes. */

const SAFE = /^[a-z][a-z0-9-]{0,31}$/;
const counters = new Map();                       // 'module:name' -> number
const timings = new Map();                        // 'module:name' -> { n, sum, max, last: [up to 50 ms values] }
let refused = 0;

const KEYLIKE = /[0-9a-f]{8,}/;                   // a photo key (12 hex) or any long id: refused, never kept
const ok = (m, n) => SAFE.test(m) && SAFE.test(n) && !KEYLIKE.test(m) && !KEYLIKE.test(n);
const id = (m, n) => m + ':' + n;

/** Adds `by` to a counter (module and name: short lower-case labels). */
export function count(module, name, by = 1) {
  if (!ok(module, name) || !Number.isFinite(by)) { refused++; return; }
  const k = id(module, name);
  counters.set(k, (counters.get(k) || 0) + by);
}

/** Records how long something took (ms). */
export function time(module, name, ms) {
  if (!ok(module, name) || !Number.isFinite(ms) || ms < 0) { refused++; return; }
  const k = id(module, name);
  const t = timings.get(k) || { n: 0, sum: 0, max: 0, last: [] };
  t.n++; t.sum += ms; if (ms > t.max) t.max = ms;
  t.last.push(Math.round(ms)); if (t.last.length > 50) t.last.shift();
  timings.set(k, t);
}

/** Times a promise: await measure('image-hub', 'fetch-ms', somePromise). */
export async function measure(module, name, promise) {
  const t0 = performance.now();
  try { return await promise; } finally { time(module, name, performance.now() - t0); }
}

/** Everything recorded so far: { counters: {...}, timings: { 'm:n': { n, avg, max, p95 } }, refused }. */
export function snapshot() {
  const tm = {};
  for (const [k, t] of timings) {
    const s = t.last.slice().sort((a, b) => a - b);
    tm[k] = { n: t.n, avg: Math.round(t.sum / t.n), max: Math.round(t.max), p95: s.length ? s[Math.min(s.length - 1, Math.floor(s.length * .95))] : 0 };
  }
  return { counters: Object.fromEntries(counters), timings: tm, refused };
}

export function clear() { counters.clear(); timings.clear(); refused = 0; }

/* Long tasks (the page was blocked for 50 ms or more): counted and timed, when the browser reports them. */
try {
  new PerformanceObserver(list => { for (const e of list.getEntries()) { count('page', 'long-task'); time('page', 'long-task-ms', e.duration); } })
    .observe({ type: 'longtask', buffered: false });
} catch { /* not offered by this browser */ }
