// Velora - tests/ui/foundation.mjs (5.0 Phase 1): the new foundation modules in the real app page (sample data only).
// Settings Manager, lifecycle, Task Manager, diagnostics, Resource Manager, Phone Assist - and that a REAL lock reaches them.
import { sleep } from './cdp.mjs';

export async function foundationTests(b, test, ok, BASE, errorsExceptPhone) {
  const run = async js => { const r = await b.eval(`(async () => { try { return JSON.stringify(await (async () => { ${js} })()); } catch (e) { return JSON.stringify({ thrown: String(e && e.stack || e) }); } })()`); const v = JSON.parse(r); if (v && v.thrown) throw new Error(v.thrown); return v; };

  await test('5.0 Settings Manager: old preferences kept, wrong values corrected, unknown keys kept, draft', async () => {
    const r = await run(`
      const P = await import('/app/js/core/prefs.js'), U = await import('/app/js/core/ui.js');
      const saved = localStorage.getItem('velora.prefs');
      try {
        // a 4.x device's stored preferences, with a few things that are not allowed
        localStorage.setItem('velora.prefs', JSON.stringify({ theme: 'light', motion: 'off', text: '1.25', glacier: 'on', view_pulse: 'off', tool_select: 'on', canvas_layout: 'time', orbit: 'on', shake: 'off', future_key: 'kept' }));
        const before = U.prefs();
        const old = JSON.stringify(before);
        P.migrate();
        const after = JSON.stringify(U.prefs());
        localStorage.setItem('velora.prefs', JSON.stringify({ theme: 'midnight', motion: 'fast', view_wall: 'maybe', canvas_layout: 'zig', other: 5 }));
        const bad = P.all();
        const d = P.draft(); d.set('theme', 'dark'); const dirty1 = d.dirty(); d.set('theme', 'system'); const dirty2 = d.dirty();
        d.set('glacier', 'on'); d.set('theme', 'nonsense'); const keys = d.keys(); d.save();
        const savedNow = P.all();
        let heard = null; const off = P.onChange((p, k) => { heard = k; }); U.setPref('text', '1.125'); off();
        const resetTo = P.reset(['text']).text;
        return { old, after, bad, dirty1, dirty2, keys, savedGlacier: savedNow.glacier, heard, resetTo, root: document.documentElement.style.getPropertyValue('--text-scale') };
      } finally { if (saved == null) localStorage.removeItem('velora.prefs'); else localStorage.setItem('velora.prefs', saved); U.applyPrefs(); }`);
    ok(r.old === r.after, 'a 4.x device keeps every preference after the 5.0 tidy (' + r.old + ' -> ' + r.after + ')');
    ok(r.bad.theme === 'system' && r.bad.motion === 'system', 'only System / Dark / Light themes (a wrong one -> System)');
    ok(!('view_wall' in r.bad) && !('canvas_layout' in r.bad), 'a page switch or layout with a wrong value is dropped (its default applies)');
    ok(r.bad.other === 5, 'a key Velora does not know is kept as it is');
    ok(r.dirty1 && !r.dirty2, 'switching back = no unsaved change');
    ok(r.keys.join() === 'glacier', 'a value that is not allowed never enters the draft (' + r.keys.join() + ')');
    ok(r.savedGlacier === 'on', 'draft saved');
    ok(r.heard && r.heard.join() === 'text', 'listeners hear which key changed');
    ok(r.resetTo === '1', 'reset puts one key back to its default');
  });

  await test('5.0 Task Manager: lanes, at most N at once, shared work, cancel, owners stop together', async () => {
    const r = await run(`
      const T = await import('/app/js/core/tasks.js');
      const p = T.pool({ limit: 2, name: 'test-pool' });
      const order = [], gate = []; let most = 0, now = 0;
      const job = (n, ms = 30) => async sig => { now++; most = Math.max(most, now); order.push(n); await new Promise((ok, no) => { const t = setTimeout(ok, ms); sig.addEventListener('abort', () => { clearTimeout(t); no(new DOMException('x', 'AbortError')); }); }); now--; return n; };
      const all = [p.run(job('a'), { lane: 'later' }), p.run(job('b'), { lane: 'later' }), p.run(job('c'), { lane: 'later' }), p.run(job('d'), { lane: 'now' }), p.run(job('e'), { lane: 'next' })];
      await Promise.all(all);
      const first = order.join('');
      // the same key = the same work
      let calls = 0; const same = async () => { calls++; await new Promise(r => setTimeout(r, 40)); return 7; };
      const [x, y] = await Promise.all([p.run(same, { key: 'k1' }), p.run(same, { key: 'k1', lane: 'now' })]);
      // cancel: one waiting, one running
      const slow = T.pool({ limit: 1, name: 'test-slow' });
      const r1 = slow.run(job('r', 2000), { key: 'run' }).catch(e => e.name);
      const w1 = slow.run(job('w', 10), { key: 'wait' }).catch(e => e.name);
      await new Promise(r => setTimeout(r, 30));
      slow.cancel('wait'); slow.cancel('run');
      const cancelled = [await r1, await w1];
      // owners
      const o = T.owned('test-page'); let ticks = 0, frames = 0, fired = false;
      o.interval(() => ticks++, 20); o.frame(() => { frames++; }); o.timeout(() => { fired = true; }, 500);
      await new Promise(r => setTimeout(r, 120)); o.stop(); const t1 = ticks, f1 = frames;
      await new Promise(r => setTimeout(r, 600));
      slow.close(); p.close();
      return { order: first, most, x, y, calls, cancelled, stoppedTicks: ticks === t1, stoppedFrames: frames === f1, fired, hadFrames: f1 > 0 };
    `);
    ok(r.most === 2, 'never more than the limit at once (' + r.most + ')');
    ok(r.order === 'abdec', 'NOW work moves ahead of LATER work (' + r.order + ')');
    ok(r.x === 7 && r.y === 7 && r.calls === 1, 'the same key twice = one piece of work, shared (' + r.calls + ' calls)');
    ok(r.cancelled.join() === 'AbortError,AbortError', 'cancel stops running and waiting work (' + r.cancelled.join() + ')');
    ok(r.hadFrames && r.stoppedTicks && r.stoppedFrames && !r.fired, 'an owner stops its timers, frame loops and timeouts together');
  });

  await test('5.0 lifecycle: a lock notice stops every owner and pool, and old work knows it is too late', async () => {
    const r = await run(`
      const L = await import('/app/js/core/lifecycle.js'), T = await import('/app/js/core/tasks.js');
      const g0 = L.generation();
      const o = T.owned('test-lock'); let ticks = 0; o.interval(() => ticks++, 15);
      const p = T.pool({ limit: 1, name: 'test-lockpool' });
      const running = p.run(sig => new Promise((ok, no) => sig.addEventListener('abort', () => no(new DOMException('x', 'AbortError'))))).catch(e => e.name);
      const waiting = p.run(() => 1).catch(e => e.name);
      let heard = 0; const off = L.on('locked', () => heard++);
      await new Promise(r => setTimeout(r, 40));
      L.signal('locked', { reason: 'test' });
      const t1 = ticks; await new Promise(r => setTimeout(r, 80)); off(); p.close();
      return { late: L.current(g0), newer: L.generation() > g0, heard, ownerStopped: o.stopped && ticks === t1, running: await running, waiting: await waiting };
    `);
    ok(r.heard === 1, 'listeners heard the lock');
    ok(r.newer && r.late === false, 'work that started before the lock sees it is too late (generation moved on)');
    ok(r.ownerStopped, 'owned timers stopped at the lock');
    ok(r.running === 'AbortError' && r.waiting === 'AbortError', 'running and waiting work was cancelled (' + r.running + ', ' + r.waiting + ')');
  });

  await test('5.0 diagnostics: counts and times only - names, paths and keys are refused', async () => {
    const r = await run(`
      const D = await import('/app/js/core/diagnostics.js');
      const before = D.snapshot().refused;
      D.count('image-hub', 'fetch'); D.count('image-hub', 'fetch'); D.time('image-hub', 'fetch-ms', 120); D.time('image-hub', 'fetch-ms', 80);
      D.count('Aespa', 'open'); D.count('image-hub', 'E:\\\\Photos\\\\Karina'); D.count('image-hub', 'a1b2c3d4e5f6'); D.time('vault', 'password secret', 5);
      await D.measure('test', 'wait-ms', new Promise(r => setTimeout(r, 30)));
      const s = D.snapshot();
      return { s: JSON.stringify(s), fetch: s.counters['image-hub:fetch'], avg: s.timings['image-hub:fetch-ms'].avg, refused: s.refused - before, waited: s.timings['test:wait-ms'].max };
    `);
    ok(r.fetch >= 2 && r.avg === 100, 'counts and average time kept');
    ok(r.refused === 4, 'four unsafe labels refused (' + r.refused + ')');
    ok(!/Aespa|Photos|Karina|secret|password/.test(r.s), 'no name, path or password in the record');
    ok(r.waited >= 25, 'measure() times a promise');
  });

  await test('5.0 Resource Manager + Phone Assist: budgets, slow frames step down and back (hysteresis), slow link, calm', async () => {
    const r = await run(`
      const R = await import('/app/js/core/resources.js'), A = await import('/app/js/core/phone-assist.js'), U = await import('/app/js/core/ui.js');
      R.resetForTests();
      const start = R.budget();
      const seen = []; const off = R.onChange(b => seen.push(b.level));
      R.judge(30); R.judge(30); const after2 = R.budget().level;
      R.judge(30); const after3 = R.budget().level;
      R.judge(30); R.judge(30); R.judge(30); const calm = R.budget();
      for (let i = 0; i < 9; i++) R.judge(10); const after9 = R.budget().level;
      R.judge(10); const after10 = R.budget().level;
      R.resetForTests();
      for (let i = 0; i < 6; i++) R.reportFetch(400, 65536); const slow = R.budget();
      for (let i = 0; i < 20; i++) R.reportFetch(20, 65536); const fast = R.budget();
      R.limit('test', 'calm'); const limited = R.budget().level; R.limit('test', null); const lifted = R.budget().level;
      const saved = localStorage.getItem('velora.prefs');
      U.setPref('motion', 'off'); const motionOff = R.budget().level; U.setPref('motion', JSON.parse(saved || '{}').motion || 'system');
      A.simulate({ battery: .1, charging: false }); const pcAssist = R.budget().level;     // the rule itself (start() only runs it on a phone)
      A.simulate({ battery: .9, charging: true });
      off(); R.resetForTests();
      R.limit('gpu', document.documentElement.dataset.gpu === 'off' ? 'lite' : null);      // resetForTests wipes the graphics limit too: put back what the engine had asked for, so later tests see the real window
      return { start, after2, after3, calm, after9, after10, slow, fast, limited, lifted, motionOff, pcAssist, seen, status: A.status() };
    `);
    ok(r.start.profile === 'pc' && r.start.fetch === 8 && r.start.shelfMB === 200 && r.start.level === 'full' || r.start.weak, 'PC starts with 8 downloads, 200 MB, full effects (' + JSON.stringify(r.start) + ')');
    ok(r.after2 === 'full' && r.after3 === 'lite', 'two slow seconds change nothing, the third steps down (' + r.after2 + ', ' + r.after3 + ')');
    ok(r.calm.level === 'calm' && r.calm.next === 3, 'still slow: calm, fewer photos ahead');
    ok(r.after9 === 'calm' && r.after10 === 'lite', 'back up only after ten smooth seconds (' + r.after9 + ', ' + r.after10 + ')');
    ok(r.slow.link === 'slow' && r.slow.fetch <= 6 && r.slow.next === 3, 'a slow link: fewer downloads at once, fewer ahead');
    ok(r.fast.link === 'good' && r.fast.next === 6, 'link good again');
    ok(r.limited === 'calm' && r.lifted === 'full', 'a helper can ask for calm and lift it');
    ok(r.motionOff === 'calm', 'Motion Off = calm');
    ok(r.pcAssist === 'calm', 'low battery and not charging = calm');
    ok(r.status.phone === false, 'Phone Assist knows this is not a phone');
  });

  await test('5.0 a REAL lock reaches the lifecycle (gallery open -> Lock all)', async () => {
    await b.eval(`location.hash = '#/vault'`); await sleep(600);
    await b.eval(`(() => { const x = [...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open')); if (x) x.click(); })()`);
    for (let i = 0; i < 80; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse')`)) break; if (i === 12) await b.eval(`location.hash = '#/gallery'`); }   // already open: go to the gallery
    ok(await b.eval(`!!document.querySelector('.mgrid .muse')`), 'a folder is open in the gallery');
    const before = await run(`const L = await import('/app/js/core/lifecycle.js'); window.__lk = 0; L.on('locked', d => { window.__lk++; window.__lkReason = d.reason; }); return L.stats();`);
    await b.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`);
    for (let i = 0; i < 60; i++) { await sleep(250); if (await b.eval(`window.__lk > 0`)) break; }
    const after = await run(`const L = await import('/app/js/core/lifecycle.js'); return { n: window.__lk, reason: window.__lkReason, stats: L.stats(), photos: document.querySelectorAll('img[data-photo][src]').length };`);
    ok(after.n === 1, 'the lock notice arrived once (' + after.n + ')');
    ok(after.stats.generation > before.generation, 'generation moved on');
    ok(after.photos === 0, 'no photo left on the page');
    // a photo request still on its way when the folder locked is REFUSED by the server (401): that is the lock working.
    // (4.x pages start some downloads outside the page, e.g. new Image() prefetch; the 5.0 Image Hub stops them before they leave.)
    const all = errorsExceptPhone(b), refused = all.filter(e => /401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));
    const errs = all.filter(e => !refused.includes(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
    if (refused.length) console.log('        (' + refused.length + ' photo request(s) refused by the server after the lock - by design)');
  });
}
