/* Velora - js/core/tasks.js (5.0 Task Manager, this page): controlled background work.
     pool({ limit })      a queue with three lanes NOW / NEXT / LATER and at most `limit` jobs running at once:
                          pool.run(fn, { lane, key, signal }) -> Promise. Same key while queued or running = the SAME
                          promise (no duplicate work); a waiting job is moved to a higher lane if asked for again;
                          fn gets an AbortSignal that fires on cancel. The Image Hub's fetch pool is built on this.
     owned(owner)         timers, frame loops and pools that belong to one owner (a page) and stop together:
                          o.timeout / o.interval / o.frame / o.listen / o.add(stop); o.stop()
   Every pool and owner stops on the lifecycle notices "locked", "session-ended" and "shutdown" (nothing keeps running for
   a folder that is locked), and its waiting work is dropped then. Counts go to diagnostics (no names, no paths). */
import { on } from './lifecycle.js';
import { count } from './diagnostics.js';

export const LANES = { now: 0, next: 1, later: 2 };
const pools = new Set();

class Cancelled extends Error { constructor() { super('cancelled'); this.name = 'AbortError'; } }

export function pool({ limit = 4, name = 'pool' } = {}) {
  const waiting = [[], [], []];                    // one list per lane
  const byKey = new Map();                         // key -> job (waiting or running)
  const active = new Set();                       // jobs running now
  let running = 0, max = limit, closed = false;

  const pump = () => {
    while (running < max) {
      const lane = waiting.find(l => l.length); if (!lane) return;
      const job = lane.shift();
      if (job.ac.signal.aborted) continue;
      running++; job.started = true; active.add(job);
      Promise.resolve().then(() => job.fn(job.ac.signal)).then(job.ok, job.bad).finally(() => {
        running--; active.delete(job); if (job.key != null && byKey.get(job.key) === job) byKey.delete(job.key); pump();
      });
    }
  };
  const drop = job => {
    for (const l of waiting) { const i = l.indexOf(job); if (i >= 0) l.splice(i, 1); }
    if (job.key != null && byKey.get(job.key) === job) byKey.delete(job.key);
  };

  const api = {
    name,
    /** Queues fn(signal). lane: 'now' | 'next' | 'later' (default 'next'). */
    run(fn, { lane = 'next', key = null, signal = null } = {}) {
      const ln = LANES[lane] ?? 1;
      if (closed) return Promise.reject(new Cancelled());
      if (key != null && byKey.has(key)) {           // the same work again: share it, and move it up if it is more urgent now
        const job = byKey.get(key);
        if (!job.started && ln < job.lane) { drop(job); job.lane = ln; waiting[ln].push(job); if (key != null) byKey.set(key, job); }
        count(name, 'shared');
        return job.promise;
      }
      const ac = new AbortController();
      const job = { fn, key, lane: ln, ac, started: false };
      job.promise = new Promise((ok, bad) => { job.ok = ok; job.bad = bad; });
      job.cancel = () => { if (ac.signal.aborted) return; ac.abort(); drop(job); if (!job.started) job.bad(new Cancelled()); count(name, 'cancelled'); };
      if (signal) { if (signal.aborted) job.cancel(); else signal.addEventListener('abort', job.cancel, { once: true }); }
      if (key != null) byKey.set(key, job);
      waiting[ln].push(job);
      count(name, 'queued');
      pump();
      return job.promise;
    },
    /** Cancels the work with this key (waiting or running). */
    cancel(key) { const j = byKey.get(key); if (j) j.cancel(); },
    /** Cancels everything (waiting and running). The pool can be used again afterwards. */
    clear() { for (const j of [...active, ...byKey.values()]) j.cancel(); for (const l of waiting) for (const j of l.splice(0)) j.cancel(); },
    setLimit(n) { max = Math.max(1, n | 0); pump(); },
    get limit() { return max; },
    stats() { return { running, waiting: waiting.map(l => l.length), limit: max }; },
    close() { closed = true; api.clear(); pools.delete(api); }
  };
  pools.add(api);
  return api;
}
pool.Cancelled = Cancelled;

const owners = new Set();
/** Timers, loops, listeners and pools that belong to one owner and stop together (o.stop()). */
export function owned(name = 'page') {
  const stops = new Set();
  let stopped = false;
  const add = stop => { if (stopped) { stop(); return () => { }; } stops.add(stop); return () => { stops.delete(stop); stop(); }; };
  const o = {
    name,
    add,
    timeout(fn, ms) { const id = setTimeout(() => { stops.delete(s); fn(); }, ms); const s = () => clearTimeout(id); return add(s); },
    interval(fn, ms) { const id = setInterval(fn, ms); return add(() => clearInterval(id)); },
    /** A frame loop: fn(time) every frame until stopped (or until fn returns false). */
    frame(fn) { let id = 0, live = true; const loop = t => { if (!live) return; if (fn(t) === false) { live = false; return; } id = requestAnimationFrame(loop); }; id = requestAnimationFrame(loop); return add(() => { live = false; cancelAnimationFrame(id); }); },
    listen(target, type, fn, opts) { target.addEventListener(type, fn, opts); return add(() => target.removeEventListener(type, fn, opts)); },
    pool(opts) { const p = pool(Object.assign({ name }, opts)); add(() => p.close()); return p; },
    stop() { if (stopped) return; stopped = true; for (const s of [...stops]) { try { s(); } catch (e) { console.error(e); } } stops.clear(); owners.delete(o); count('tasks', 'owner-stopped'); },
    get stopped() { return stopped; },
    get size() { return stops.size; }
  };
  owners.add(o);
  return o;
}

/** Everything running in this page (for diagnostics and tests). */
export function stats() { return { pools: [...pools].map(p => Object.assign({ name: p.name }, p.stats())), owners: [...owners].map(o => ({ name: o.name, items: o.size })) }; }

// SECURITY: a lock, the end of the session or closing the page stops every owner and drops all waiting work at once.
const stopAll = () => { for (const o of [...owners]) o.stop(); for (const p of [...pools]) p.clear(); };
on('locked', stopAll);
on('session-ended', stopAll);
on('shutdown', stopAll);
