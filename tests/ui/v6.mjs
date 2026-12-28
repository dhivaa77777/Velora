// Velora - tests/ui/v6.mjs (6.0): static and in-page checks of the 6.0 web parts. WRITTEN, NOT RUN until the owner says "run the tests".
// Wire-up: in run.mjs add `import { v6Tests } from './v6.mjs';` and `await v6Tests(b, test, ok, BASE);` next to imagesTests.
export async function v6Tests(b, test, ok, BASE) {
  const text = async path => b.eval(`fetch(${JSON.stringify(path)}).then(r => r.text())`);

  await test('6.0 WP-50: no line of the gallery code is swallowed by a // comment', async () => {
    const src = await text('/app/js/gallery/saveadd.js');
    ok(!/\/\/[^\n]*;\s*x\.filter\s*=/.test(src), 'the look filter and drawImage are real code, not comment text');
    ok(/x\.filter = LOOK_FILTER\[lk\]; x\.drawImage\(im, 0, 0\);/.test(src), 'the look is drawn onto the saved copy');
  });

  await test('6.0 WP-80: the feature registry and Settings groups', async () => {
    const r = await b.eval(`import('/app/js/core/features.js').then(m => JSON.stringify({ n: m.all().length, groups: Object.keys(m.GROUPS), ids: m.all().map(f => f.id) }))`);
    const d = JSON.parse(r);
    ok(d.n >= 20, d.n + ' switches are registered');
    ok(new Set(d.ids).size === d.ids.length, 'every switch id is unique');
    ok(['find', 'memories', 'effects', 'protect', 'phone', 'tools'].every(g => d.groups.includes(g)), 'the six groups exist');
    ok(['sketch', 'judge', 'boards', 'beatreel', 'datedet'].every(i => d.ids.includes(i)), '6.1: the five photo tools each have a switch');
    ok(await b.eval(`import('/app/js/core/features.js').then(m => m.featOn('datedet') === false && m.featOn('sketch') === true && m.hereOk('sketch') === true)`), '6.1: the Date detective is off at first, the other tools are on (PC)');
    ok(await b.eval(`import('/app/js/core/features.js').then(m => m.featOn('rediscover') === false && m.featOn('places') === false && m.featOn('room') === false)`), 'the history, location and room functions are off by default');
  });

  await test('6.0: the Settings search finds a setting', async () => {
    await b.eval(`location.hash = '#/settings'`);
    ok(await b.eval(`new Promise(r => setTimeout(() => r(!!document.querySelector('.set-find')), 600))`), 'the search box is on the Settings home');
  });

  await test('6.0: speed layer reports numbers only', async () => {
    const r = JSON.parse(await b.eval(`import('/app/js/core/speed.js').then(m => JSON.stringify(m.report()))`));
    ok(typeof r.tier === 'string' && Array.isArray(r.pages), 'the report has the tier and the pages');
    ok(!JSON.stringify(r).includes('/t/'), 'it holds no photo address');
  });

  // (the cross-site refusal is tested in tests/core/V6Tests.cs: a page cannot set the headers that prove it)

  const sleep = ms => new Promise(r => setTimeout(r, ms));
  const setFeat = (id, v) => b.eval(`import('/app/js/core/prefs.js').then(P => P.set(${JSON.stringify('feat_' + id)}, ${JSON.stringify(v)}))`);

  let openedHere = false;
  await test('6.0 setup: a folder is open for the gallery checks', async () => {
    const open = () => b.eval(`import('/app/js/gallery/lib.js').then(l => !!l.S.lib && !l.S.locked)`);
    if (await open()) return;
    await b.eval(`location.hash = '#/vault'`); await sleep(600);
    await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open')).click()`);
    for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`location.hash`) === '#/gallery') break; }
    openedHere = true; await sleep(1500);
    ok(await open(), 'the folder opened');
  });

  await test('6.0 marks: a rating is saved by the laptop, comes back after a reload, and the filter uses it', async () => {
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1500);
    const r = JSON.parse(await b.eval(`(async () => {
      const L = await import('/app/js/gallery/lib.js'), K = await import('/app/js/gallery/marks.js'), F = await import('/app/js/gallery/filters.js');
      const m = L.S.byName.get('Karina'), p = m.photos[0], q = m.photos[1];
      await K.setMark(p, 'r', 4); await K.setMark(p, 'l', 'red'); await K.setMark(p, 't', 'trip');
      const a = { rating: K.rating(p), label: K.label(p), tags: K.tagsOf(p).join() };
      F.setFilter({ stars: 4 }); const some = L.photosOf(m).length; F.clearFilter(); const all = L.photosOf(m).length;
      const lib = await fetch('/api/library').then(x => x.json()); const saved = lib.marks.filter(x => x[0] === p.key).map(x => x[1] + '=' + x[2]).sort().join();
      return JSON.stringify({ a, some, all, saved });
    })()`));
    ok(r.a.rating === 4 && r.a.label === 'red' && r.a.tags === 'trip', 'the marks show at once: ' + JSON.stringify(r.a));
    ok(r.some === 1 && r.all === 14, 'the 4-star filter keeps only that photo (' + r.some + '), clearing it brings all back (' + r.all + ')');
    ok(r.saved === 'l=red,r=4,t=trip', 'the laptop saved all three: ' + r.saved);
    await b.eval(`(async () => { const L = await import('/app/js/gallery/lib.js'), K = await import('/app/js/gallery/marks.js'); const p = L.S.byName.get('Karina').photos[0]; await K.setMark(p, 'r', '', false); await K.setMark(p, 'l', '', false); await K.setMark(p, 't', 'trip', false); })()`);
    ok(await b.eval(`fetch('/api/library').then(x => x.json()).then(l => l.marks.length === 0)`), 'taking them off clears them in the folder too');
  });

  await test('6.3.3 viewer: every Look changes the photo even with the glow on; the marks are a grouped side panel and still work', async () => {
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1500);
    const r = JSON.parse(await b.eval(`(async () => {
      const wait = ms => new Promise(x => setTimeout(x, ms));
      const L = await import('/app/js/gallery/lib.js'), V = await import('/app/js/gallery/viewer.js');
      try { localStorage.setItem('velora.viewer.side', '1'); } catch {}
      document.documentElement.setAttribute('data-fx-glow', '');             // the glow effect is on: it used to hide every Look
      V.openViewer(L.photosOf(L.S.byName.get('Karina')), 0, null); await wait(900);
      const out = { filters: {} };
      for (const name of ['Vivid', 'Film', 'Noir', 'Glow', 'Dream', 'Cool', 'Warm', 'Fade']) {
        [...document.querySelectorAll('.v-looks button')].find(x => x.textContent.trim() === name).click(); await wait(120);
        out.filters[name] = getComputedStyle(document.querySelector('.v-img')).filter;
      }
      [...document.querySelectorAll('.v-looks button')].find(x => x.textContent.trim() === 'Original').click(); await wait(120);
      out.original = getComputedStyle(document.querySelector('.v-img')).filter;
      out.sections = [...document.querySelectorAll('.v-extras .v-sec h4')].map(x => x.textContent.split(' ')[0]);
      const side = document.querySelector('.v-extras').getBoundingClientRect(), stage = document.querySelector('.v-stage').getBoundingClientRect();
      out.apart = side.left >= stage.right - 1; out.visible = side.width > 150;
      out.button = !!document.querySelector('.v-marks-btn');
      document.querySelector('.v-stars button:nth-child(2)').click(); await wait(900);
      out.stars = [...document.querySelectorAll('.v-stars button')].map(x => x.getAttribute('aria-pressed')).join();
      document.querySelector('.v-stars button:nth-child(2)').click(); await wait(600);          // taking it off again
      document.querySelector('.v-marks-btn').click(); await wait(200); out.closed = !document.querySelector('.viewer').classList.contains('side-open');
      document.querySelector('.v-marks-btn').click(); await wait(200); out.reopened = document.querySelector('.viewer').classList.contains('side-open');
      V.close(); document.documentElement.removeAttribute('data-fx-glow');
      return JSON.stringify(out);
    })()`));
    for (const [name, f] of Object.entries(r.filters)) ok(/saturate|grayscale|sepia|brightness|contrast|hue-rotate/.test(f) && /drop-shadow/.test(f), name + ' changes the photo and keeps the glow: ' + f.slice(0, 80));
    ok(!/grayscale|sepia|hue-rotate/.test(r.original), 'Original adds no look: ' + r.original.slice(0, 60));
    ok(r.sections.join() === 'Rate,Flag,Sort,On,Hide', 'the marks are grouped: ' + r.sections.join());
    ok(r.apart && r.visible, 'the panel sits beside the photo, not over it');
    ok(r.button && r.closed && r.reopened, 'the Marks button closes and opens it');
    ok(r.stars.startsWith('true,true,false'), 'two stars were set by clicking in the panel: ' + r.stars);
  });

  await test('6.6 viewer: the X only hides the Marks panel (a tab brings it back), buttons keep their shape, typing a date does not change the Look', async () => {
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1500);
    const r = JSON.parse(await b.eval(`(async () => {
      const wait = ms => new Promise(x => setTimeout(x, ms));
      const L = await import('/app/js/gallery/lib.js'), V = await import('/app/js/gallery/viewer.js');
      try { localStorage.setItem('velora.viewer.side', '1'); } catch {}
      V.openViewer(L.photosOf(L.S.byName.get('Karina')), 0, null); await wait(900);
      const out = {}, box = () => document.querySelector('.viewer');
      const btns = [...document.querySelectorAll('.v-extras .v-row button')].filter(x => x.textContent.trim());
      out.tidy = btns.every(x => x.getBoundingClientRect().height <= 44 && getComputedStyle(x).flexDirection === 'row' && x.scrollWidth <= x.clientWidth + 1);
      out.count = btns.length;
      const date = document.querySelector('.v-extras .v-date'), before = box().dataset.look;
      if (date) { date.focus(); for (const k of ['2', '3', '1', 'f', 'i']) date.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true })); }
      out.lookKept = box().dataset.look === before && !box().classList.contains('show-info');
      document.querySelector('.v-side-x').click(); await wait(250);
      out.viewerStillOpen = !!box(); out.hidden = !box().classList.contains('side-open');
      const tab = document.querySelector('.v-side-tab'); out.tab = !!tab && !tab.hidden && tab.getBoundingClientRect().width > 20;
      tab.click(); await wait(300);
      out.back = box().classList.contains('side-open') && document.querySelector('.v-side-tab').hidden;
      V.close();
      return JSON.stringify(out);
    })()`));
    ok(r.count >= 5 && r.tidy, 'every panel button is one row and fits its pill (' + r.count + ' buttons)');
    ok(r.lookKept, 'typing 2, 3, 1, f, i in the date box does not change the Look or open the info');
    ok(r.viewerStillOpen && r.hidden, 'the X hides the panel and leaves the viewer open');
    ok(r.tab && r.back, 'a small Marks tab stays and brings the panel back');
  });
  await test('6.4 songs: the analyser finds tempo, beats and key of a song; Settings > My songs lets the PC choose folders', async () => {
    const r = JSON.parse(await b.eval(`(async () => {
      const A = await import('/app/js/sound/analyser.js');
      const rate = 22050, n = rate * 30, a = new Float32Array(n);
      for (let i = 0; i < n; i++) { const t = i / rate; a[i] = .12 * (Math.sin(2*Math.PI*220*t) + Math.sin(2*Math.PI*261.63*t) + Math.sin(2*Math.PI*329.63*t)); }      // an A minor chord
      for (let k = 0; k < 60; k++) { const s0 = Math.floor(k * .5 * rate); for (let j = 0; j < 400 && s0 + j < n; j++) a[s0 + j] += (((k * 7919 + j * 104729) % 2000) / 1000 - 1) * Math.exp(-j / 60) * .8; }   // 120 beats a minute
      const d = A.describe([a], rate), back = A.fromKept(d);
      const f = await fetch('/api/v1/music/folders').then(x => x.json());
      location.hash = '#/settings/songs'; await new Promise(x => setTimeout(x, 1800));
      const add = document.querySelector('[data-songs-add]'), findRow = !!document.querySelector('[data-find="songsanalyse"]');
      return JSON.stringify({ d: { bpm: d.bpm, key: d.key, feel: d.feel, beats: d.beats.length }, cuts: back.cuts(2).length, kept: back.kept === true, folders: Array.isArray(f.folders) && typeof f.max === 'number', add: !!add, findRow });
    })()`));
    ok(Math.abs(r.d.bpm - 120) <= 2, 'the tempo of a 120 bpm song is found: ' + r.d.bpm);
    ok(r.d.key === 'A minor', 'the key is found: ' + r.d.key);
    ok(r.d.beats >= 55 && r.cuts >= 25 && r.kept, 'beats and cut times come back from the kept result (' + r.d.beats + ' beats, ' + r.cuts + ' cuts)');
    ok(r.folders, 'the laptop answers with its songs folders');
    ok(r.add && r.findRow, 'Settings shows My songs with an Add a songs folder button and the analyser row');
  });
  await test('6.0 stacks: look-alike shots fold into one tile (switch on), and everything is back when it is off', async () => {
    for (let i = 0; i < 40 && !await b.eval(`import('/app/js/gallery/lib.js').then(l => l.S.dups.length > 0)`); i++) await sleep(500);   // the look-alike groups arrive when the warm-up is done
    const g = JSON.parse(await b.eval(`import('/app/js/gallery/lib.js').then(l => { const grp = l.S.dups[0], m = grp[0].muse; return JSON.stringify({ muse: m, n: l.photosOf(l.S.byName.get(m)).length, inMuse: grp.filter(p => p.muse === m).length }); })`));
    ok(g.inMuse >= 1, 'the library found a look-alike group: ' + JSON.stringify(g));
    await b.eval(`location.hash = '#/gallery/wall'`); await sleep(800);          // (a page is drawn again only when the address changes)
    await setFeat('stacks', 'on'); await b.eval(`location.hash = '#/gallery/muse/${g.muse}'`); await sleep(1500);
    const on = await b.eval(`({ tiles: document.querySelectorAll('.gm').length, badges: document.querySelectorAll('.stack-badge').length })`);
    ok(on.tiles === g.n - g.inMuse + 1 && on.badges === 1, 'the look-alikes became one tile: ' + JSON.stringify(on) + ' of ' + g.n);
    await setFeat('stacks', 'off'); await b.eval(`location.hash = '#/gallery/wall'`); await sleep(800); await b.eval(`location.hash = '#/gallery/muse/${g.muse}'`); await sleep(1500);
    ok(await b.eval(`document.querySelectorAll('.gm').length`) === g.n && await b.eval(`!document.querySelector('.stack-badge')`), 'off: all ' + g.n + ' photos, no badge');
  });

  await test('6.0 pages: Events, Stats and Places open without an error when switched on, and are gone when off', async () => {
    for (const id of ['events', 'stats', 'places']) await setFeat(id, 'on');
    const seen = [];
    for (const id of ['events', 'stats', 'places']) {
      await b.eval(`location.hash = '#/gallery/${id}'`); await sleep(1400);
      seen.push(id + ':' + await b.eval(`document.querySelector('main').innerText.trim().length > 20 && !document.querySelector('.mgrid .muse')`));
    }
    ok(seen.every(s => s.endsWith(':true')), 'each page shows something: ' + seen.join(' '));
    ok(!b.errors().some(e => /Uncaught|TypeError|ReferenceError/.test(e)), 'no script error: ' + b.errors().slice(-2).join(' | '));
    for (const id of ['events', 'stats', 'places']) await setFeat(id, 'off');
    await b.eval(`location.hash = '#/gallery/stats'`); await sleep(900);
    ok(await b.eval(`!!document.querySelector('.mgrid .muse')`), 'switched off: the address opens the gallery home');
  });

  const noScriptError = what => ok(!b.errors().some(e => /Uncaught|TypeError|ReferenceError|SyntaxError/.test(e)), what + ': ' + b.errors().slice(-2).join(' | '));
  const go = async (hash, ms = 1300) => { await b.eval(`location.hash = '#/gallery'`); await sleep(300); await b.eval(`location.hash = '${hash}'`); await sleep(ms); };

  await test('6.1 tools: the door lists the tools that are on (Date detective is off at first) and each opens', async () => {
    for (const id of ['sketch', 'judge', 'boards', 'beatreel']) await setFeat(id, 'on');
    await setFeat('datedet', 'off');
    await go('#/gallery/tools');
    const names = await b.eval(`[...document.querySelectorAll('.tl-card b')].map(x => x.textContent).join('|')`);
    ok(names === 'Sketch search|Best shot judge|Boards|Beat reel', 'the door lists four tools, not Date detective: ' + names);
    ok(/Tools/.test(await b.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent).join(',')`)), 'one Tools tab in the gallery menu');
    await go('#/gallery/dates', 900);
    ok(await b.eval(`!!document.querySelector('.mgrid .muse')`), 'Date detective is off: its address opens the gallery home');
    await setFeat('datedet', 'on'); await go('#/gallery/tools');
    ok(await b.eval(`document.querySelectorAll('.tl-card').length`) === 5, 'switched on: five tools');
    for (const [pg, sel] of [['sketch', '.sk-board'], ['judge', '.jd-tabs'], ['boards', '.bd-body'], ['beatreel', '.br-stage'], ['dates', '.dd-body, main p']]) {
      await go('#/gallery/' + pg, 1200);
      ok(await b.eval(`!!document.querySelector(${JSON.stringify(sel)}) && !!document.querySelector('main h1')`), pg + ' opens');
    }
    noScriptError('no script error on any tool page');
    await setFeat('datedet', 'off');
  });

  await test('6.1 Sketch search: a ready-made sketch finds photos, each with a match strength, and Undo / Clear work', async () => {
    await go('#/gallery/sketch', 800);
    ok(await b.eval(`document.querySelectorAll('.sk-cell').length`) === 64, 'the board has 64 cells');
    ok(await b.eval(`!!document.querySelector('.sk-empty')`), 'nothing painted: it says to paint a block');
    await b.eval(`[...document.querySelectorAll('.sk-presets button')].find(x => x.textContent === 'Sky and grass').click()`);
    let n = 0; for (let i = 0; i < 40 && !n; i++) { await sleep(500); n = await b.eval(`document.querySelectorAll('.sk-hit').length`); }
    ok(n > 0, 'photos were found: ' + n);
    ok(await b.eval(`[...document.querySelectorAll('.sk-pct')].every(x => /^[0-9]+%$/.test(x.textContent))`), 'every result shows a match strength');
    ok(await b.eval(`document.querySelectorAll('.sk-cell.on').length`) === 48, 'the sketch has 48 painted cells');
    // 7.1.0 (owner): like the Spectrum - Everyone is the start; the picker narrows the search to one person (one folder)
    ok(await b.eval(`document.querySelector('[data-sk-who]').value === '' && document.querySelector('[data-sk-who]').options[0].textContent === 'Everyone' && document.querySelector('[data-sk-who]').options.length > 2`), 'a "Whose photos" picker starts on Everyone and lists the people');
    await b.eval(`(() => { const s = document.querySelector('[data-sk-who]'); s.value = 'Karina'; s.dispatchEvent(new Event('change')); })()`); await sleep(700);
    const one = await b.eval(`({ n: document.querySelectorAll('.sk-hit').length, line: [...document.querySelectorAll('.sk-results p.small')].map(x => x.textContent).join(' ') })`);
    ok(one.n > 0 && one.n <= n && /in Karina/.test(one.line), 'choosing a person searches only her photos: ' + JSON.stringify(one));
    await b.eval(`(() => { const s = document.querySelector('[data-sk-who]'); s.value = ''; s.dispatchEvent(new Event('change')); })()`); await sleep(600);
    ok(await b.eval(`document.querySelectorAll('.sk-hit').length`) >= one.n, 'back on Everyone the whole folder is searched again');
    await b.eval(`[...document.querySelectorAll('.sk-tools button')].find(x => x.textContent.includes('Clear')).click()`); await sleep(500);
    ok(await b.eval(`document.querySelectorAll('.sk-cell.on').length`) === 0 && await b.eval(`!!document.querySelector('.sk-empty')`), 'Clear empties the board');
    await b.eval(`[...document.querySelectorAll('.sk-tools button')].find(x => x.textContent.includes('Undo')).click()`); await sleep(500);
    ok(await b.eval(`document.querySelectorAll('.sk-cell.on').length`) === 48, 'Undo brings the sketch back');
    await b.eval(`document.querySelector('.sk-like').click()`); await sleep(600);
    ok(await b.eval(`document.querySelectorAll('.sk-cell.on').length`) === 64, '"Sketch from this photo" fills the whole board from that photo');
    noScriptError('no script error in Sketch search');
  });

  await test('6.1 Boards: add photos, see the board with its collage, rename, merge, take one off, undo a removal', async () => {
    await b.eval(`(async () => { const L = await import('/app/js/gallery/lib.js'), K = await import('/app/js/gallery/marks.js'); const ps = L.S.byName.get('Karina').photos; await K.addToBoard(ps.slice(0, 3), 'Trip'); await K.addToBoard(ps.slice(2, 4), 'Best'); })()`);
    ok(await b.eval(`fetch('/api/library').then(x => x.json()).then(l => l.marks.filter(m => m[1] === 'b').length === 5)`), 'the laptop saved five board marks');
    await go('#/gallery/boards', 1200);
    ok(await b.eval(`[...document.querySelectorAll('.bd-card b')].map(x => x.textContent).sort().join()`) === 'Best,Trip', 'two board cards');
    ok(await b.eval(`!!document.querySelector('.bd-card .bd-mosaic.m3')`), 'the Trip card shows a three-photo collage');
    await b.eval(`[...document.querySelectorAll('.bd-card')].find(x => x.textContent.includes('Trip')).click()`); await sleep(700);
    ok(await b.eval(`document.querySelectorAll('.bd-cell').length`) === 3 && await b.eval(`document.querySelector('.bd-title').textContent`) === 'Trip', 'the board opens with its three photos');
    await b.eval(`document.querySelector('.bd-x').click()`); await sleep(900);
    ok(await b.eval(`document.querySelectorAll('.bd-cell').length`) === 2, 'taking one off removes it from the page at once');
    ok(await b.eval(`fetch('/api/library').then(x => x.json()).then(l => l.marks.filter(m => m[1] === 'b' && m[2] === 'Trip').length === 2)`), 'and in the folder');
    await b.eval(`(async () => { const K = await import('/app/js/gallery/marks.js'); await K.deleteBoard('Trip'); await K.deleteBoard('Best'); })()`);
    ok(await b.eval(`fetch('/api/library').then(x => x.json()).then(l => l.marks.length === 0)`), 'removing the boards leaves no mark behind');
    noScriptError('no script error in Boards');
  });

  await test('6.1 Best shot judge and Date detective: measure on this PC, show a clear result, and write nothing by themselves', async () => {
    await go('#/gallery/judge', 800);
    let t = ''; for (let i = 0; i < 40; i++) { await sleep(500); t = await b.eval(`document.querySelector('.jd-learn') && !document.querySelector('.jd-learn').hidden ? 'learning' : 'done'`); if (t === 'done') break; }
    ok(t === 'done', 'every photo was measured');
    ok(await b.eval(`!!document.querySelector('.jd-row, .card.empty')`), 'it shows groups, or says there are none');
    await b.eval(`document.querySelectorAll('.jd-tabs button')[1].click()`); await sleep(600);
    ok(await b.eval(`!!document.querySelector('.jd-sec, .card.empty')`), 'the review list shows sections, or says nothing stands out');
    ok(await b.eval(`fetch('/api/library').then(x => x.json()).then(l => l.marks.length === 0)`), 'looking at it wrote no mark');
    const hints = JSON.parse(await b.eval(`fetch('/api/datehints').then(r => r.text())`));
    ok(Array.isArray(hints.hints) && !JSON.stringify(hints).match(/\.(jpe?g|png|webp)/i), 'the date endpoint answers with guesses and no file names');
    await setFeat('datedet', 'on'); await go('#/gallery/dates', 1500);
    ok(await b.eval(`!!document.querySelector('.dd-chart, .card.empty')`), 'Date detective shows its chart, or says no clue was found');
    await setFeat('datedet', 'off');
    noScriptError('no script error in Judge / Date detective');
  });

  await test('6.1 Date detective: guesses show with chart, Apply saves one date per photo, Undo puts exactly the old state back', async () => {
    await setFeat('datedet', 'on');
    await b.eval(`(async () => {
      const L = await import('/app/js/gallery/lib.js'), ps = L.S.byName.get('Karina').photos.slice(0, 6), real = window.fetch;
      window.__hints = ps.map((p, i) => [p.key, Date.UTC(2023, 5 + (i % 3), 10 + i), i < 4 ? 'name' : 'near']);
      window.fetch = (u, o) => String(u).includes('/api/datehints') ? Promise.resolve(new Response(JSON.stringify({ hints: window.__hints, untrusted: 6, total: 14 }), { headers: { 'Content-Type': 'application/json' } })) : real(u, o);
      window.__realFetch = real;
    })()`);
    await go('#/gallery/dates', 1500);
    ok(await b.eval(`document.querySelectorAll('.dd-cell').length`) === 6 && await b.eval(`!!document.querySelector('.dd-bars i')`), 'six suggestions and the chart');
    ok(await b.eval(`document.querySelectorAll('.dd-cell.on').length`) === 4, 'the four file-name guesses are ticked, the two neighbour guesses are not');
    ok(/months|years|days|same day/.test(await b.eval(`document.querySelector('.dd-pick').textContent`)), 'each card says how far off the guess is');
    await b.eval(`[...document.querySelectorAll('.dd-chips button')].find(x => x.textContent.startsWith('From neighbours')).click()`); await sleep(400);
    ok(await b.eval(`document.querySelectorAll('.dd-cell').length`) === 2, 'the neighbours chip shows only those two');
    await b.eval(`[...document.querySelectorAll('.dd-chips button')][0].click()`); await sleep(300);
    await b.eval(`[...document.querySelectorAll('.dd-bar button')].find(x => x.textContent.startsWith('Apply')).click()`); await sleep(1200);
    ok(await b.eval(`fetch('/api/library').then(x => x.json()).then(l => l.marks.filter(m => m[1] === 'd').length === 4)`), 'the laptop saved four dates');
    ok(await b.eval(`document.querySelectorAll('.dd-cell.done').length`) === 4, 'the four cards are marked done');
    await b.eval(`[...document.querySelectorAll('.dd-bar button')].find(x => x.textContent.includes('Undo')).click()`); await sleep(1200);
    ok(await b.eval(`fetch('/api/library').then(x => x.json()).then(l => l.marks.length === 0)`), 'Undo leaves no date mark behind');
    await b.eval(`window.fetch = window.__realFetch`);
    await setFeat('datedet', 'off');
    noScriptError('no script error while applying and undoing dates');
  });

  await test('6.1 Beat reel: opens with its choices, never starts a song by itself, and leaves nothing playing', async () => {
    await go('#/gallery/beatreel', 1200);
    ok(await b.eval(`document.querySelectorAll('.br-pick select').length`) === 5 && await b.eval(`!!document.querySelector('.br-pick input[type=range]')`), 'five choices and a volume');
    ok(await b.eval(`[...document.querySelectorAll('.br-pick select')][0].textContent.includes('Favourites')`), 'Favourites is a source');
    ok(await b.eval(`!document.querySelector('.br-stage').classList.contains('on')`), 'nothing plays until Play is pressed');
    noScriptError('no script error in Beat reel');
  });

  await test('6.0 Settings: every registered switch is listed in its group and can be turned on and off', async () => {
    const r = JSON.parse(await b.eval(`(async () => {
      const F = await import('/app/js/core/features.js'), P = await import('/app/js/core/prefs.js');
      const out = [];
      for (const f of F.all()) {
        if (f.group === 'protect' || !F.hereOk(f.id)) continue;
        const was = F.featOn(f.id); P.set('feat_' + f.id, was ? 'off' : 'on'); const flipped = F.featOn(f.id) !== was;
        P.set('feat_' + f.id, was ? 'on' : 'off'); if (!flipped || F.featOn(f.id) !== was) out.push(f.id);
      }
      return JSON.stringify(out);
    })()`));
    ok(r.length === 0, 'these switches did not turn on and off: ' + r.join());
  });

  await test('6.1 Connection check: every reason a phone may not connect is named, a healthy setup shows no red, the 5 GHz tip is always there', async () => {
    const r = JSON.parse(await b.eval(`import('/app/js/views/devices.js').then(m => JSON.stringify({
      bad: m.preflight({ enabled: false, addresses: [], publicNets: ['Pixel 8a 57'], phones: [], reconnect: false, shared: [] }),
      good: m.preflight({ enabled: true, addresses: ['192.168.43.1'], publicNets: [], phones: [{}], reconnect: false, shared: [{}] }),
      stale: m.preflight({ enabled: true, addresses: ['192.168.43.1'], publicNets: [], phones: [{}], reconnect: true, shared: [{}] }) }))`));
    ok(r.bad.filter(x => x[0] === 'bad').length === 2, 'phone access off and no address are both marked as stopping a phone');
    ok(/Pixel 8a/.test(r.bad.map(x => x[2]).join(' ')) && /Private/i.test(r.bad.map(x => x[2]).join(' ')), 'a hotspot Windows calls Public is named, with the way to fix it');
    ok(r.good.every(x => x[0] !== 'bad' && x[0] !== 'warn'), 'a healthy setup shows no red or amber line');
    ok(r.stale.some(x => x[0] === 'warn' && /Reconnect/i.test(x[2])), 'a phone that has not met this address yet points at the Reconnect code');
    ok([r.bad, r.good, r.stale].every(l => l.some(x => x[0] === 'hint' && /5 GHz/.test(x[2]))), 'the 5 GHz speed tip is always shown');
    ok(await b.eval(`import('/app/js/core/features.js').then(m => m.featOn('preflight') === true && m.get('preflight').group === 'phone')`), 'the check has its own switch (on) in the Phone group of Settings');
  });

  await test('6.1 gallery comforts: the size button cycles Compact / Comfortable / Large and remembers it; type-to-jump moves focus and leaves text boxes alone', async () => {
    const d = JSON.parse(await b.eval(`import('/app/js/core/effects.js').then(m => { const a = m.cycleDensity(), c = m.cycleDensity(), e = m.cycleDensity(); return JSON.stringify({ names: m.DENSITIES.map(x => x[0]), seq: [a, c, e], tile: document.documentElement.style.getPropertyValue('--tile-min') }); })`));
    ok(d.names.join() === 'Compact,Comfortable,Large' && d.seq.length === 3 && new Set(d.seq).size === 3, 'three sizes, one step each press: ' + d.seq.join(' > '));
    ok(/^[0-9]+px$/.test(d.tile), 'the tile width follows (' + d.tile + ')');
    await b.eval(`localStorage.removeItem('velora.gridmin'); document.documentElement.style.removeProperty('--tile-min')`);
    ok(await b.eval(`import('/app/js/core/features.js').then(m => m.featOn('typejump') === true && m.get('typejump').group === 'effects')`), 'type-to-jump has its own switch (on)');
    await b.eval(`location.hash = '#/gallery'`); await sleep(1500);
    const first = await b.eval(`(() => { const a = [...document.querySelectorAll('main a.muse, main .g-tile a, main a.person')].find(x => !'hwoctvsrbp['.includes(((x.textContent || '').trim().toLowerCase())[0])); return a ? (a.textContent || '').trim().toLowerCase().slice(0, 2) : ''; })()`);       // a name that does not start with a shortcut letter (h w o c t v s r b p)
    if (!first) { ok(true, 'no tiles on this page in this run - skipped'); return; }
    await b.eval(`document.activeElement && document.activeElement.blur(); document.body.dispatchEvent(new KeyboardEvent('keydown', { key: ${JSON.stringify(first[0])}, bubbles: true }))`); await sleep(300);
    ok(await b.eval(`!!document.activeElement && document.activeElement.matches('main a')`), 'typing the first letter of a name puts the focus on that tile (' + await b.eval(`JSON.stringify({ key: ${JSON.stringify(first[0])}, active: document.activeElement && (document.activeElement.tagName + '.' + document.activeElement.className), hash: location.hash, blocked: !!document.querySelector('.scrim, .viewer'), tiles: [...document.querySelectorAll('main a.muse, main .g-tile a, main a.person')].slice(0, 3).map(a => (a.textContent || '').trim().slice(0, 20)) })`) + ')');
    await b.eval(`document.activeElement.blur(); (() => { const i = document.createElement('input'); i.id = 'tj'; document.body.append(i); i.focus(); i.dispatchEvent(new KeyboardEvent('keydown', { key: ${JSON.stringify(first[0])}, bubbles: true })); })()`); await sleep(300);
    ok(await b.eval(`document.activeElement.id === 'tj'`), 'typing in a text box does not steal the focus');
    await b.eval(`document.getElementById('tj').remove()`);
  });

  await test('6.1 fix: the Size button (Compact / Comfortable / Large) also sizes the photos INSIDE a muse, and the S / M / L inside a muse moves the button', async () => {
    await b.eval(`sessionStorage.removeItem('velora.size'); localStorage.removeItem('velora.gridmin'); location.hash = '#/gallery'`); await sleep(1500);
    const href = await b.eval(`(document.querySelector('main a.muse') || {}).getAttribute && document.querySelector('main a.muse').getAttribute('href')`);
    if (!href) { ok(true, 'no muse on this page in this run - skipped'); return; }
    await b.eval(`location.hash = ${JSON.stringify(href)}`); await sleep(1800);
    const size = () => b.eval(`(document.querySelector('.masonry') || document.querySelector('[data-size]') || {}).dataset ? (document.querySelector('.masonry') || document.querySelector('[data-size]')).dataset.size : 'none'`);
    const label = () => b.eval(`(document.querySelector('.f-dens') || { textContent: 'none' }).textContent.trim()`);
    ok(await b.eval(`!!document.querySelector('.f-dens')`), 'the Size button is on the muse page');
    const seen = [];
    for (let i = 0; i < 3; i++) { await b.eval(`document.querySelector('.f-dens').click()`); await sleep(500); seen.push((await label()) + '=' + (await size())); }
    ok(new Set(seen.map(x => x.split('=')[1])).size === 3, 'three presses give three different tile sizes inside the muse: ' + seen.join(', '));
    ok(seen.some(x => x === 'Compact=s') && seen.some(x => x === 'Comfortable=m') && seen.some(x => x === 'Large=l'), 'Compact = S, Comfortable = M, Large = L');
    await b.eval(`[...document.querySelectorAll('.seg[aria-label="Tile size"] button')].find(x => x.dataset.v === 's').click()`); await sleep(500);
    ok(await label() === 'Compact', 'pressing S in the muse changes the button to Compact (' + await label() + ')');
    await b.eval(`sessionStorage.removeItem('velora.size'); localStorage.removeItem('velora.gridmin'); document.documentElement.style.removeProperty('--tile-min')`);
  });

  await test('6.1 fix: an accent colour changes the WHOLE app - surfaces, side bar, logo - not only buttons; Veil stays exactly as it was', async () => {
    await b.eval(`location.hash = '#/settings/look'`); await sleep(1200);
    const probe = `(() => { const r = getComputedStyle(document.documentElement), a = document.querySelector('.nav a[aria-current="page"]'), m = document.querySelector('.rail .brand .mark, .brand .mark'); return JSON.stringify({ accent: document.documentElement.dataset.accent || 'veil', surf: r.getPropertyValue('--surface-1').trim(), bg: r.getPropertyValue('--bg').trim(), navBg: a ? getComputedStyle(a).backgroundColor : '', navBar: a ? getComputedStyle(a).boxShadow : '', logo: m ? getComputedStyle(m).filter : '' }); })()`;
    const setAcc = async v => { await b.eval(`document.querySelector('.accent-pick [data-accent=${JSON.stringify(v).slice(1, -1)}]').click()`); await sleep(700); return JSON.parse(await b.eval(probe)); };
    const veil = await setAcc('veil');
    try {
    ok(veil.accent === 'veil' && /^#14111c$/i.test(veil.surf) && veil.logo === 'none', 'Veil: the surfaces and the logo are exactly the old ones (' + veil.surf + ')');
    const seen = new Set([veil.surf]);
    for (const a of ['jade', 'red', 'blue', 'amber', 'pink']) {
      const r = await setAcc(a);
      ok(r.accent === a && !seen.has(r.surf), a + ': the surfaces are tinted (' + r.surf + ')'); seen.add(r.surf);
      ok(/3px 0px 0px 0px inset|inset 3px/.test(r.navBar) && r.navBg !== veil.navBg, a + ': the side bar marks the page in the accent');
      ok(/hue-rotate/.test(r.logo), a + ': the logo is turned to the accent (' + r.logo + ')');
    }
    } finally { await setAcc('veil'); }
    const back = JSON.parse(await b.eval(probe));
    ok(back.accent === 'veil' && /^#14111c$/i.test(back.surf) && back.logo === 'none' && back.navBar === 'none', 'back to Veil: everything is as before');
  });

  await test('6.0 cleanup: the folder is locked again if the checks opened it', async () => {
    if (openedHere) { await b.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`); await sleep(600); }
  });
}
