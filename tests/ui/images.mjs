// Velora - tests/ui/images.mjs (5.0 step 4): the Image Hub (core/images.js) in the real app page, sample photos only.
// Security rules it proves: same site only, memory only, a lock wipes everything and stops new requests, the Contact
// Sheet rule, originals never through the Hub.
import { sleep } from './cdp.mjs';

export async function imagesTests(b, test, ok, BASE, errorsExceptPhone) {
  const run = async js => { const r = await b.eval(`(async () => { try { return JSON.stringify(await (async () => { ${js} })()); } catch (e) { return JSON.stringify({ thrown: String(e && e.stack || e) }); } })()`); const v = JSON.parse(r); if (v && v.thrown) throw new Error(v.thrown); return v; };
  const hub = () => run(`return (await import('/app/js/core/images.js')).stats()`);
  const photoReqs = `performance.getEntriesByType('resource').filter(e => /\\/(t|g|m|l|o)\\/[0-9a-f]{12}$/.test(new URL(e.name).pathname))`;

  await test('5.0 Image Hub: photos fetched once, kept in memory, same site only', async () => {
    const e0 = errorsExceptPhone(b).length;
    await b.eval(`location.hash = '#/vault'`); await sleep(500);
    await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open')).click()`);
    for (let i = 0; i < 80; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse img')`)) break; }
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(2000);
    const r = await run(`const vis = [...document.querySelectorAll('main img[data-src]')].filter(i => { const r = i.getBoundingClientRect(); return r.bottom > 0 && r.top < innerHeight && r.width > 4; });
      return { n: vis.length, shapes: vis.every(i => /^\\/(t|g|m)\\/[0-9a-f]{12}$/.test(i.dataset.src)), blob: vis.every(i => (i.getAttribute('src') || '').startsWith('blob:' + location.origin + '/')), shown: vis.every(i => i.complete && i.naturalWidth > 0) }`);
    ok(r.n > 0 && r.shapes, 'muse tiles carry data-src "/<size>/<key>" (' + r.n + ' on screen)');
    ok(r.blob, 'their pictures come from memory (blob: of this page only)');
    ok(r.shown, 'every tile on screen shows its photo');
    const s1 = await hub();
    ok(s1.fetched > 0 && s1.shelf > 0 && s1.mb <= s1.capMB, 'the shelf holds ' + s1.shelf + ' copies, ' + s1.mb + ' MB of ' + s1.capMB + ' MB');
    ok(await b.eval(`${photoReqs}.every(e => new URL(e.name).origin === location.origin)`), 'every photo request went to this same server');
    // come back: what is on the shelf shows at once, without downloading again
    const before = await b.eval(`${photoReqs}.length`);
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(250);
    const back = await run(`const vis = [...document.querySelectorAll('main img[data-src]')].filter(i => { const r = i.getBoundingClientRect(); return r.bottom > 0 && r.top < innerHeight && r.width > 4; });
      return { n: vis.length, blob: vis.filter(i => (i.getAttribute('src') || '').startsWith('blob:')).length }`);
    ok(back.n > 0 && back.blob === back.n, 'coming back: all ' + back.n + ' tiles on screen were shown from memory at once (' + back.blob + ')');
    await sleep(1200);
    const again = await b.eval(`${photoReqs}.length`) - before;
    const s2 = await hub();
    ok(s2.hits > s1.hits, 'memory answered ' + (s2.hits - s1.hits) + ' times; new downloads: ' + again);
    // memory only: no photo in any browser cache store
    const stores = await run(`const out = []; for (const n of await caches.keys()) { const c = await caches.open(n); for (const q of await c.keys()) if (/\\/(t|g|m|l|o)\\/[0-9a-f]{12}$/.test(new URL(q.url).pathname)) out.push(n); } return out`);
    ok(stores.length === 0, 'no photo in the service worker / Cache Storage (' + stores.length + ')');
    ok(errorsExceptPhone(b).length === e0, 'no console errors: ' + errorsExceptPhone(b).slice(e0).join(' | '));
  });

  await test('5.0 Image Hub: Contact Sheet rule, originals never through the Hub, sharper copy reused', async () => {
    const r = await run(`
      const I = await import('/app/js/core/images.js'), L = await import('/app/js/gallery/lib.js');
      const sheet = L.S.muses.find(m => L.isSheet(m));
      const sp = sheet.photos.filter(p => !I.ready('t', p)).slice(0, 2);
      const op = L.S.muses.filter(m => !L.isSheet(m) && m.name !== 'Karina').flatMap(m => m.photos).filter(p => !I.ready('t', p)).slice(0, 2);
      I.prefetch(sp, 'g');                                   // outside the Muses section: must be skipped
      await new Promise(r => setTimeout(r, 1500));
      const skipped = sp.every(p => !I.ready('g', p));
      I.prefetch(sp, 'g', { sheet: true });                  // the Muses section may
      I.prefetch(op, 'm');
      await new Promise(r => setTimeout(r, 2500));
      const allowed = sp.every(p => !!I.ready('g', p));
      const upgrade = op.every(p => I.ready('t', p) && I.ready('t', p) === I.ready('m', p));   // a smaller tile gets the sharper copy
      let origRefused = false; try { await I.want('o', op[0]); } catch { origRefused = true; }
      const el = document.createElement('img'); I.attach(el, 'o', op[0]);
      return { skipped, allowed, upgrade, origRefused, ready: I.ready('o', op[0]), oSrc: el.getAttribute('src'), key: op[0].key }`);
    ok(r.skipped, 'Contact Sheet photos are never fetched ahead outside the Muses section');
    ok(r.allowed, 'the Muses section may fetch them');
    ok(r.upgrade, 'a sharper copy already in memory is used for a smaller tile');
    ok(r.origRefused && r.ready === null, 'originals are never kept in memory by the Hub');
    ok(r.oSrc === '/o/' + r.key, 'an original <img> loads the file itself (byte for byte)');
  });

  await test('5.0 Image Hub: leaving a page drops the downloads it no longer needs', async () => {
    await b.send('Network.enable');
    await b.send('Network.emulateNetworkConditions', { offline: false, latency: 300, downloadThroughput: 150000, uploadThroughput: 150000 });
    try {
      const s0 = await hub();
      await b.eval(`location.hash = '#/gallery/timeline'`); await sleep(350);
      await b.eval(`location.hash = '#/vault'`); await sleep(900);
      const s1 = await hub();
      ok((s1.dropped + s1.aborted) > (s0.dropped + s0.aborted), 'dropped ' + (s1.dropped - s0.dropped) + ', aborted ' + (s1.aborted - s0.aborted) + ' after leaving');
      ok(s1.queued === 0, 'nothing left waiting for the page that was left (' + s1.queued + ')');
    } finally { await b.send('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 }); }
    for (let i = 0; i < 20 && (await hub()).running; i++) await sleep(250);
    ok((await hub()).running === 0, 'no download still running');
  });

  await test('5.0 Image Hub: a lock wipes memory and stops every photo request', async () => {
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1800);
    const urls = await b.eval(`[...document.querySelectorAll('img')].map(i => i.getAttribute('src') || '').filter(u => u.startsWith('blob:')).slice(0, 3)`);
    ok(urls.length > 0, 'photos in memory before the lock (' + urls.length + ')');
    const lockAns = await b.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } }).then(r => r.status)`);
    for (let i = 0; i < 60; i++) { await sleep(250); if (await b.eval(`!document.querySelector('.masonry')`)) break; }
    ok(await b.eval(`!document.querySelector('.masonry')`), 'the page noticed the lock (lock-all ' + lockAns + ', ping ' + await b.eval(`fetch('/api/ping').then(r => r.status)`) + ')');
    const left = await b.eval(`[...document.querySelectorAll('img')].filter(i => /^(blob:|\\/(o|t|g|m)\\/)/.test(i.getAttribute('src') || '') || i.dataset.src).length`);
    ok(left === 0, 'no photo, blob: address or data-src left on the page (' + left + ')');
    const s = await hub();
    ok(s.shelf === 0 && s.mb === 0 && s.stopped, 'the shelf is empty and new work is refused: ' + JSON.stringify(s) + ' ' + await b.eval(`import('/app/js/core/lifecycle.js').then(l => JSON.stringify(l.stats()))`) + ' ' + await b.eval(`location.hash`));
    // (an <img>, not fetch(): the page's own rules allow fetch() to this server only, never to a blob: address)
    const gone = await run(`const out = []; for (const u of ${JSON.stringify(urls)}) out.push(await new Promise(r => { const i = new Image(); i.onload = () => r('kept'); i.onerror = () => r('gone'); i.src = u; })); return out`);
    ok(gone.every(x => x === 'gone'), 'the old blob: addresses no longer open (' + gone.join() + ')');
    const refused = await run(`const I = await import('/app/js/core/images.js'); try { await I.want('t', { key: '000000000000' }); return false } catch (e) { return e.name === 'AbortError' }`);
    ok(refused, 'asking for a photo after the lock is refused at once');
    const n0 = await b.eval(`${photoReqs}.length`); await sleep(2500);
    ok(await b.eval(`${photoReqs}.length`) === n0, 'no photo request at all after the lock');
  });
}
