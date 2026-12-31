// Velora - tests/ui/v62.mjs (6.2): the new gallery functions on the PC window - the logic of each (pure maths), the switches, Photo Shoot playing for real, the Birthday card and the Cast door.
// The phone side (Sorter, Pocket Moments, Bedside frame, Cast from a phone) is in phone.mjs. Wire-up in run.mjs: `await v62Tests(b, test, ok, BASE);` after v6Tests.
import { sleep } from './cdp.mjs';

export async function v62Tests(b, test, ok, BASE) {
  const mod = (path, expr) => b.eval(`import('/app/js/${path}').then(m => ${expr})`);

  await test('6.2 logic: targets fly, bounce out of the stage, are hit fairly; photos never repeat in a round; cards fit', async () => {
    const r = JSON.parse(await mod('gallery/shoot.js', `(() => {
      let s = 7; const rnd = () => (s = (s * 16807) % 2147483647) / 2147483647;
      const out = {};
      for (const k of m.KINDS) { const t = m.launch(k, 800, 500, rnd); let alive = true, n = 0; while (alive && n < 4000) { alive = m.advance(t, 1 / 60, 800, 500); n++; } out[k] = { gone: !alive, secs: n / 60, size: t.size }; }
      const t = m.launch('orb', 800, 500, rnd); t.x = 400; t.y = 250;
      out.hitIn = m.hit(t, 400 + t.size * .9, 250, 0); out.hitOut = m.hit(t, 400 + t.size * 1.2, 250, 0); out.hitPad = m.hit(t, 400 + t.size * 1.2, 250, 30);
      const b = m.launch('bottle', 800, 500, rnd); b.x = 300; b.y = 200; b.rot = 0; out.bottleAlong = m.hit(b, 300 + b.size * .7, 200, 0); out.bottleAcross = m.hit(b, 300, 200 + b.size * .9, 0);
      const photos = Array.from({ length: 5 }, (_, i) => ({ key: 'k' + i })), used = new Set(), seen = [];
      for (let i = 0; i < 5; i++) seen.push(m.deal(photos, used, rnd).key);
      out.unique = new Set(seen).size; out.again = !!m.deal(photos, used, rnd);
      out.box = [m.fitBox(1.5, 600, 600), m.fitBox(.5, 600, 600), m.fitBox(0, 600, 300)];
      out.golden = m.pickKind(rnd, true);
      return JSON.stringify(out);
    })()`));
    for (const k of ['bird', 'bottle', 'orb', 'plane']) ok(r[k].gone && r[k].secs > 1.2 && r[k].secs < 40, k + ' leaves the stage by itself after ' + (r[k] && r[k].secs.toFixed(1)) + ' s');
    ok(r.hitIn && !r.hitOut && r.hitPad, 'a hit inside counts, a miss does not, a finger (padding) forgives a near miss');
    ok(r.bottleAlong && !r.bottleAcross, 'the bottle is long: a hit along it counts, far across it does not');
    ok(r.unique === 5 && r.again, 'every photo is dealt once, then the round starts over');
    ok(r.box[0].w === 600 && r.box[0].h === 400 && r.box[1].w === 300 && r.box[1].h === 600 && r.box[2].w > 0 && r.box[2].h <= 300, 'photo cards keep the picture shape: ' + JSON.stringify(r.box));
    ok(r.golden === 'orb', 'a golden target is an orb');
  });

  await test('7.6.3 logic: Jigsaw shuffles solvably and swaps correctly; Memory deals real pairs and matches fairly', async () => {
    const r = JSON.parse(await mod('gallery/jigsaw.js', `(() => {
      const out = {};
      out.solved3 = m.isSolved([0, 1, 2]); out.unsolved3 = m.isSolved([1, 0, 2]);
      const orig = [0, 1, 2, 3]; out.swap = m.swapped(orig, 0, 3); out.origUnchanged = JSON.stringify(orig);
      let s = 11; const rnd = () => (s = (s * 16807) % 2147483647) / 2147483647;
      let everSolved = false; const perms = new Set();
      for (let i = 0; i < 40; i++) { const b = m.shuffleBoard(9, rnd); if (m.isSolved(b)) everSolved = true; perms.add(b.slice().sort().join(',')); }
      out.neverSolved = !everSolved; out.alwaysFullSet = [...perms].every(p => p === '0,1,2,3,4,5,6,7,8');
      out.single = m.shuffleBoard(1, rnd);
      const photos = Array.from({ length: 10 }, (_, i) => ({ key: 'p' + i }));
      const cards = m.dealPairs(photos, 4, rnd);
      out.count = cards.length; out.everyPairTwice = [0, 1, 2, 3].every(k => cards.filter(c => c.pair === k).length === 2);
      const byPair = {}; for (const c of cards) (byPair[c.pair] = byPair[c.pair] || []).push(c);
      out.matchSame = m.isMatch(byPair[0][0], byPair[0][1]); out.matchDiff = m.isMatch(byPair[0][0], byPair[1][0]); out.matchSelf = m.isMatch(byPair[0][0], byPair[0][0]);
      out.short = m.dealPairs(photos.slice(0, 2), 5, rnd).length;
      return JSON.stringify(out);
    })()`));
    ok(r.solved3 && !r.unsolved3, 'isSolved reads a board correctly');
    ok(JSON.stringify(r.swap) === '[3,1,2,0]' && r.origUnchanged === '[0,1,2,3]', 'swapped gives a new order and never touches the one it was given');
    ok(r.neverSolved, 'a shuffled jigsaw board is never handed back already solved');
    ok(r.alwaysFullSet, 'every shuffle is still every piece exactly once, just in a different order');
    ok(JSON.stringify(r.single) === '[0]', 'a one-piece board has nothing to shuffle');
    ok(r.count === 8 && r.everyPairTwice, 'Memory deals exactly two cards of each of the chosen photos');
    ok(r.matchSame && !r.matchDiff && !r.matchSelf, 'a pair matches each other, never a different pair, and never a card against itself');
    ok(r.short === 4, 'Memory never asks for more pairs than there are photos to make them from');
  });

  await test('6.2 logic: Sorter verdicts, Pocket story, Bedside dimming, Thumb wheel speed, Birthday dates', async () => {
    const r = JSON.parse(await b.eval(`Promise.all([import('/app/js/gallery/sorter.js'), import('/app/js/gallery/pocket.js'), import('/app/js/gallery/bedside.js'), import('/app/js/gallery/wheel.js'), import('/app/js/gallery/birthday.js')]).then(([so, pk, bd, wh, bh]) => {
      const o = {};
      o.v = [so.verdict(0, -120), so.verdict(0, 120), so.verdict(-120, 10), so.verdict(120, -20), so.verdict(30, 30)];
      const P = (key, t, flag) => ({ key, t, muse: 'M', flag });
      o.sort = so.toSort([P('a', 3), P('b', 9), P('c', 5, 'pick'), P('d', 1)], p => p.flag, () => true).map(p => p.key).join('');
      const photos = Array.from({ length: 60 }, (_, i) => ({ key: 'p' + i, muse: 'M' + (i % 4), t: new Date(2020 + (i % 5), 11, 10 + (i % 3)).getTime(), c: '#445566' }));
      const st = pk.storySet(photos, 20261210, () => false), st2 = pk.storySet(photos, 20261210, () => false);
      o.story = { n: st.length, same: JSON.stringify(st.map(x => x.p.key)) === JSON.stringify(st2.map(x => x.p.key)), uniq: new Set(st.map(x => x.p.key)).size === st.length, firstYears: st.filter(x => x.years).map(x => x.years), why: st[0].why };
      o.dim = [bd.autoDim(12), bd.autoDim(20), bd.autoDim(23), bd.autoDim(3), bd.autoDim(6)];
      const fo = bd.frameOrder(photos, 20261210, p => p.key < 'p2'); o.order = { n: fo.length, all: bd.frameOrder(photos, 20261210).length, sameSet: new Set(fo.map(p => p.key)).size === fo.length };
      o.wheel = [wh.speedFor(0, 9000), wh.speedFor(wh.REACH, 9000), wh.speedFor(-wh.REACH, 9000), Math.abs(wh.speedFor(30, 9000)) < Math.abs(wh.speedFor(80, 9000))];
      o.bday = { p1: bh.parseBirthday('2001-03-14'), p2: bh.parseBirthday('02-29'), p3: bh.parseBirthday('02-30'), p4: bh.parseBirthday('x'),
        d0: bh.daysUntil('12-10', new Date(2026, 11, 10)), d1: bh.daysUntil('12-11', new Date(2026, 11, 10)), d364: bh.daysUntil('12-09', new Date(2026, 11, 10)), leap: bh.daysUntil('02-29', new Date(2026, 1, 27)),
        age: bh.turning('2001-12-10', new Date(2026, 11, 10)), noAge: bh.turning('12-10', new Date(2026, 11, 10)),
        ago: bh.yearsAgo(photos, '12-10', new Date(2026, 11, 10)).map(p => new Date(p.t).getFullYear()), best: bh.bestOf(photos, 20261210, p => p.key === 'p7' ? 1 : 0, () => 0).map(p => p.key)[0] };
      return JSON.stringify(o);
    })`));
    ok(r.v.join() === 'pick,reject,skip,label,' && r.sort === 'bad', 'Sorter: up = pick, down = reject, left = later, right = colour, short = nothing; newest first, flagged ones skipped (' + r.v.join() + ' / ' + r.sort + ')');
    ok(r.story.n === 10 && r.story.same && r.story.uniq && r.story.firstYears.length > 0 && r.story.firstYears.every((y, i, a) => !i || y <= a[i - 1]), 'Pocket: ten different photos, the same all day, earlier years first (' + JSON.stringify(r.story) + ')');
    ok(r.dim[0] === 1 && r.dim[1] < 1 && r.dim[2] < r.dim[1] && r.dim[3] < 1 && r.order.n === 12 && r.order.all === 60 && r.order.sameSet, 'Bedside: full by day, softer in the evening, dim at night; hearted photos only when there are 8 or more, else everyone, each once (' + r.dim.join() + ' / ' + r.order.n + ',' + r.order.all + ')');
    ok(r.wheel[0] === 0 && r.wheel[1] > 1000 && r.wheel[2] < -1000 && r.wheel[3], 'Thumb wheel: still at rest, fast at the end of its reach, light push creeps');
    const d = r.bday;
    ok(d.p1.y === 2001 && d.p1.m === 3 && d.p2.d === 29 && d.p3 === null && d.p4 === null, 'Birthday: real dates parse, 29 Feb is allowed, 30 Feb and nonsense are not');
    ok(d.d0 === 0 && d.d1 === 1 && d.d364 === 364 && d.leap === 1 && d.age === 25 && d.noAge === null, 'Birthday: today = 0 days, tomorrow = 1, 29 Feb falls on 28 Feb in a normal year, the age needs the year (' + JSON.stringify([d.d0, d.d1, d.d364, d.leap, d.age]) + ')');
    ok(d.ago.length >= 3 && d.ago.every(y => y < 2026) && d.ago.every((y, i, a) => !i || y >= a[i - 1]) && d.best === 'p7', 'Birthday: years-ago photos are from earlier years, oldest first; hearted photos lead her best');
  });

  await test('6.2 switches: four new pages, four new functions; the phone-only ones are not offered on the PC', async () => {
    const r = JSON.parse(await b.eval(`Promise.all([import('/app/js/gallery/modes.js'), import('/app/js/core/features.js')]).then(([mo, fe]) => JSON.stringify({
      modes: Object.fromEntries(mo.MODES.filter(x => ['shoot', 'sorter', 'pocket', 'bedside'].includes(x[0])).map(x => [x[0], [x[4], x[3]]])),
      on: ['shoot', 'sorter', 'pocket', 'bedside'].map(p => mo.viewOn(p)), feats: Object.fromEntries(fe.all().filter(f => ['peek', 'wheel', 'cast', 'birthday'].includes(f.id)).map(f => [f.id, [f.where, f.group, f.def]])),
      here: ['peek', 'wheel', 'cast', 'birthday'].map(i => fe.hereOk(i)) }))`));
    ok(r.modes.shoot[0] === 'all' && r.modes.sorter[0] === 'phone' && r.modes.pocket[0] === 'phone' && r.modes.bedside[0] === 'phone', 'Shoot is for both, the other three for the phone (' + JSON.stringify(r.modes) + ')');
    ok(r.on.join() === 'true,false,false,false', 'on the PC only Photo Shoot is offered (' + r.on.join() + ')');
    ok(r.feats.peek[0] === 'phone' && r.feats.wheel[0] === 'phone' && r.feats.cast[0] === 'all' && r.feats.birthday[0] === 'all' && Object.values(r.feats).every(f => f[2] === true), 'Peek and Wheel for the phone, Cast and Birthday for both, all on at first');
    ok(r.here.join() === 'false,false,true,true', 'the PC lists Cast and Birthday, not Peek or Wheel');
    await b.eval(`location.hash = '#/gallery'`); await sleep(1200);
    const tabs = await b.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent.trim())`);
    ok(tabs.includes('Shoot') && !tabs.includes('Sorter') && !tabs.includes('Pocket') && !tabs.includes('Bedside'), 'the gallery bar shows Shoot, not the phone-only tabs: ' + tabs.join(', '));
    await b.eval(`location.hash = '#/gallery/sorter'`); await sleep(900);
    ok(!!(await b.eval(`document.querySelector('.so-stage')`)) === false, 'the Sorter address opens the gallery home on a PC');
  });

  await test('6.2 Photo Shoot (PC): start, targets fly, a shot reveals a sharp, uncropped photo card, it goes to the tray, Esc pauses', async () => {
    await b.eval(`localStorage.setItem('velora.shoot.sound', '0'); localStorage.setItem('velora.shoot.secs', '3'); localStorage.setItem('velora.shoot.level', 'normal')`);
    await b.eval(`location.hash = '#/gallery/shoot'`); await sleep(1800);
    ok(!!(await b.eval(`document.querySelector('.sh-screen .btn.primary')`)), 'the start screen is up');
    const box = JSON.parse(await b.eval(`(() => { const r = document.querySelector('.sh-stage').getBoundingClientRect(); return JSON.stringify([r.width, r.height, innerHeight, r.bottom]); })()`));
    ok(box[0] > 500 && box[1] >= 340 && box[3] <= box[2] + 2, 'the stage fills the window without running off the bottom (' + box.map(Math.round).join(' x ') + ')');
    await b.eval(`document.querySelector('.sh-screen .btn.primary').click()`);
    let st = null;
    for (let i = 0; i < 30; i++) { await sleep(250); st = JSON.parse(await b.eval(`JSON.stringify(document.querySelector('.sh-canvas').velora.state())`)); if (st.targets.length >= 2) break; }
    ok(st.running && st.targets.length >= 2, 'targets are flying (' + st.targets.map(t => t.kind).join(', ') + ')');
    const sheet = await b.eval(`Promise.all([import('/app/js/gallery/lib.js')]).then(([L]) => ${JSON.stringify(st.targets.map(t => t.key))}.every(k => { const p = L.S.byKey.get(k); return p && !/^contact[ _-]*sheets?$/i.test(p.muse); }))`);
    ok(sheet, 'no target carries a Contact Sheet photo');
    // miss first (far from everything), then hit
    await b.eval(`(() => { const c = document.querySelector('.sh-canvas'); c.velora.fire(5, 5); })()`); await sleep(120);
    const miss = JSON.parse(await b.eval(`JSON.stringify(document.querySelector('.sh-canvas').velora.state())`));
    ok(miss.shots === 1 && miss.hits === 0, 'a miss only counts a shot');
    await b.eval(`(() => { const c = document.querySelector('.sh-canvas'), s = c.velora.state(), t = s.targets.find(t => t.x > 40 && t.x < c.velora.W() - 40 && t.y > 40 && t.y < c.velora.H() - 40) || s.targets[0]; c.velora.fire(t.x, t.y); })()`);
    for (let i = 0; i < 20; i++) { await sleep(200); if (await b.eval(`!!document.querySelector('.sh-card img.in')`)) break; }
    await sleep(750);                                              // the card flies in for about half a second (and turns a little): measure it when it has landed
    const hit = JSON.parse(await b.eval(`(() => { const s = document.querySelector('.sh-canvas').velora.state(), c = document.querySelector('.sh-card'), im = c && c.querySelector('img'), st = document.querySelector('.sh-stage').getBoundingClientRect(), r = c && c.getBoundingClientRect(); return JSON.stringify({ hits: s.hits, found: s.found, card: !!c, loaded: !!(im && im.naturalWidth), ratio: im && im.naturalWidth ? [im.naturalWidth / im.naturalHeight, r.width / r.height] : null, inside: r ? r.left >= st.left - 1 && r.right <= st.right + 1 && r.top >= st.top - 1 && r.bottom <= st.bottom + 1 : false, fit: im ? getComputedStyle(im).objectFit : '' }); })()`));
    ok(hit.hits === 1 && hit.found === 1 && hit.card && hit.loaded, 'the shot hit: a photo card opened with its picture (' + JSON.stringify(hit) + ')');
    ok(hit.inside && hit.fit === 'contain' && Math.abs(hit.ratio[0] / hit.ratio[1] - 1) < .04, 'the card is inside the stage, the picture is never cropped and the card has the picture\'s own shape (' + hit.ratio.map(x => x.toFixed(3)).join(' vs ') + ')');
    const going = JSON.parse(await b.eval(`JSON.stringify(document.querySelector('.sh-canvas').velora.state())`));
    ok(going.running && going.targets.length >= 1, 'the game keeps flying while the card is open');
    await sleep(4200);
    ok(await b.eval(`!document.querySelector('.sh-card') && document.querySelectorAll('.sh-th').length === 1`), 'after 3 seconds the card flew to the tray (one thumbnail)');
    await b.eval(`dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }))`); await sleep(400);
    ok(await b.eval(`!!document.querySelector('.sh-screen .small') && !document.querySelector('.sh-canvas').velora.state().running`), 'Escape pauses with a screen');
    await b.eval(`[...document.querySelectorAll('.sh-screen .btn')].find(x => /Finish/.test(x.textContent)).click()`); await sleep(500);
    ok(/1 photo found/.test(await b.eval(`document.querySelector('.sh-glass h2').textContent`)) && !!(await b.eval(`document.querySelector('.sh-coll button')`)), 'Finish shows the round: 1 photo found, with the collection');
    ok(!b.errors().some(e => /shoot|Uncaught|TypeError/i.test(e)), 'no script error: ' + b.errors().slice(-3).join(' | ').slice(0, 200));
    await b.eval(`location.hash = '#/gallery'`); await sleep(500);
  });

  await test('6.2 Birthday card: a birthday today opens her page with a card; three days ahead only a small line; none = nothing', async () => {
    const m = await b.eval(`import('/app/js/gallery/lib.js').then(L => L.S.muses.filter(x => !/^contact/i.test(x.name))[0].name)`);
    const ref = await b.eval(`import('/app/js/gallery/lib.js').then(L => L.ref(${JSON.stringify(m)}))`);
    // 7.0.0: the birthday is the Birthday column of People info (one table, kept inside the folder by the laptop), no longer a list in this browser - so the test sets it through the table
    const set = v => b.eval(`import('/app/js/gallery/people.js').then(P => P.ensure(true).then(() => P.setCells([{ who: ${JSON.stringify(m)}, col: 'birthday', value: ${JSON.stringify(v || '')} }])).then(() => 1))`);
    const md = d => String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0');
    const now = new Date(), plus3 = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 3);
    await set(md(now)); await b.eval(`location.hash = '#/gallery/muse/${ref}'`); await sleep(1500);
    ok(/Happy birthday/.test(await b.eval(`(document.querySelector('.bh-card') || {}).textContent || ''`)) && !!(await b.eval(`document.querySelector('.bh-tile')`)), 'today: the birthday card with her photos');
    ok(!!(await b.eval(`[...document.querySelectorAll('.m-copy .btn')].find(x => x.querySelector('svg') && /\\d|birthday/i.test(x.textContent))`)), 'the Birthday button shows the date');
    await set(md(plus3)); await b.eval(`location.hash = '#/gallery'`); await sleep(300); await b.eval(`location.hash = '#/gallery/muse/${ref}'`); await sleep(1500);
    ok(/in 3 days/.test(await b.eval(`(document.querySelector('.bh-soon') || {}).textContent || ''`)) && !(await b.eval(`document.querySelector('.bh-card')`)), 'three days ahead: only the small countdown');
    await set(''); await b.eval(`location.hash = '#/gallery'`); await sleep(300); await b.eval(`location.hash = '#/gallery/muse/${ref}'`); await sleep(1500);
    ok(!(await b.eval(`document.querySelector('.bh-card, .bh-soon')`)) && !!(await b.eval(`[...document.querySelectorAll('.m-copy .btn')].find(x => /Set birthday/.test(x.textContent))`)), 'no birthday: nothing on her page, a "Set birthday" button');
    await b.eval(`location.hash = '#/gallery'`); await sleep(400);
  });

  await test('6.2 Cast door: the laptop reads an empty cast; a laptop cannot cast; a wrong or Contact Sheet key is refused', async () => {
    const get = path => b.eval(`fetch('${path}').then(async r => [r.status, await r.text()])`);
    const post = path => b.eval(`fetch('${path}', { method: 'POST', headers: { 'X-Velora': '1', 'X-Muse': '1' } }).then(async r => [r.status, await r.text()])`);
    const g = await get('/api/cast'); ok(g[0] === 200 && /"n":0/.test(g[1]), 'GET /api/cast: nothing cast yet (' + g.join(' ') + ')');
    const key = await b.eval(`import('/app/js/gallery/lib.js').then(L => L.S.muses.flatMap(m => m.photos).find(p => !/^contact/i.test(p.muse)).key)`);
    const p1 = await post('/api/cast?key=' + key); ok(p1[0] === 403 || p1[0] === 404, 'a laptop cannot cast to itself (' + p1[0] + ')');
    const p2 = await post('/api/cast?key=zzzzzzzzzzzz'); ok(p2[0] >= 400, 'a made-up key is refused (' + p2[0] + ')');
    const g2 = await get('/api/cast'); ok(/"n":0/.test(g2[1]), 'refused casts leave nothing behind');
  });
}
