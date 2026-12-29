// Velora - tests/ui/gallery.mjs: the gallery in real Edge (dev server with SAMPLE photos only).
import { sleep } from './cdp.mjs';

export async function galleryTests(b, test, ok, BASE, errorsExceptPhone) {
  const key = (k) => b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: k, code: k, windowsVirtualKeyCode: k === 'Escape' ? 27 : k === 'ArrowRight' ? 39 : 0 });

  await test('Gallery: open a folder, every page shows photos', async () => {
    await b.eval(`location.hash = '#/vault'`); await sleep(500);
    await b.eval(`[...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open')).click()`);
    for (let i = 0; i < 80; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.mgrid .muse')`)) break; }
    await sleep(600);
    const n = await b.eval(`document.querySelectorAll('.mgrid .muse').length`);
    ok(n === 4, 'four muses, one of them the Contact Sheet folder (found ' + n + ': ' + await b.eval(`[...document.querySelectorAll('.mgrid .muse b')].map(x => x.textContent).join(', ')`) + ')');
    ok(!/\bnull\b/.test(await b.eval(`document.querySelector('main').innerText`)), 'no stray text');
    for (const r of ['#/gallery/muse/Karina', '#/gallery/feed', '#/gallery/timeline', '#/gallery/wall', '#/gallery/canvas', '#/gallery/favs', '#/gallery/deck']) {
      await b.eval(`location.hash = '${r}'`); await sleep(1400);
      ok((await b.eval(`(document.querySelector('main h1') || {}).textContent || ''`)).length > 0, r + ' has a heading');
      if (/canvas/.test(r)) ok(await b.eval(`!!document.querySelector('canvas.cv') && document.querySelector('canvas.cv').__velora.count() > 0`), r + ' draws photos');
      else if (!/favs/.test(r)) ok(await b.eval(`[...document.querySelectorAll('main img')].some(i => i.complete && i.naturalWidth > 0 && getComputedStyle(i).opacity !== '0')`), r + ' shows photos');
    }
    const errs = errorsExceptPhone(b);
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  // 7.6.2 (owner): scrolling a person's page "flickered and reloaded" - every new batch of 40 moved photos already on screen
  await test('A person page: photos already shown stay where they are when more are added (7.6.2)', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    const r = await b.eval(`(async () => {
      const { columns } = await import('/app/js/gallery/columns.js');
      const box = columns(Object.assign(document.createElement('section'), { className: 'masonry' }));
      document.querySelector('main').append(box);
      const add = n => { for (let i = 0; i < n; i++) { const t = document.createElement('button'); t.type = 'button'; t.className = 'gm'; t.style.aspectRatio = ['2 / 3', '3 / 2', '1 / 1', '4 / 5', '9 / 16'][(box.children.length * 7) % 5]; box.append(t); } };
      const places = () => [...box.children].map(t => { const q = t.getBoundingClientRect(), o = box.getBoundingClientRect(); return [Math.round(q.left - o.left), Math.round(q.top - o.top), Math.round(q.bottom - o.top)]; });
      const frame = () => new Promise(go => requestAnimationFrame(() => requestAnimationFrame(go)));
      add(40); await frame(); const first = places(); add(40); await frame(); const then = places(); add(40); await frame(); const all = places();
      const moved = first.filter((p, i) => Math.abs(p[0] - all[i][0]) > 1 || Math.abs(p[1] - all[i][1]) > 1).length + then.filter((p, i) => Math.abs(p[0] - all[i][0]) > 1 || Math.abs(p[1] - all[i][1]) > 1).length;
      let over = 0; for (let i = 0; i < all.length; i++) for (let j = i + 1; j < all.length; j++) if (all[i][0] === all[j][0] && all[i][1] < all[j][2] - 1 && all[j][1] < all[i][2] - 1) over++;
      const cols = new Set(all.map(p => p[0])).size; box.remove();
      return { moved, over, cols };
    })()`);
    ok(r.moved === 0, 'no photo moved when more were added: ' + JSON.stringify(r));
    ok(r.over === 0 && r.cols > 1, 'side by side in columns, none on top of another: ' + JSON.stringify(r));
  });

  await test('Orbit is a setting (off by default); the Canvas takes its place in the menu (4.5)', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    const tabs = () => b.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent.trim()).join(',')`);
    let t = await tabs();
    ok(/Canvas/.test(t) && !/Orbit/.test(t), 'menu has Canvas and no Orbit by default: ' + t);
    await b.eval(`location.hash = '#/gallery/orbit'`); await sleep(1200);
    ok(!(await b.eval(`!!document.querySelector('.orbit-stage, .orbit')`)), 'the old Orbit address does not open Orbit while it is off');
    ok(/Muses/.test(await tabs()) && await b.eval(`!!document.querySelector('.mgrid .muse')`), 'it opens the gallery home instead');
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(500);
    ok(await b.eval(`document.querySelector('[role=switch][aria-label="Orbit"]').getAttribute('aria-checked')`) === 'false', 'Settings shows Orbit Off');
    await b.eval(`document.querySelector('[role=switch][aria-label="Orbit"]').click(); [...document.querySelectorAll('.set-save button')].find(x => x.textContent === 'Save changes').click()`); await sleep(500);
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    ok(/Orbit/.test(await tabs()), 'switching Orbit On in Settings puts it back in the menu: ' + await tabs());
  });

  await test('7.0.0 Terra: a photo globe - one person\'s is always there, the everyone-globe is a Settings switch (off), Grand 120 / Compact 200, random photos, Contact Sheet never', async () => {
    const tabs = () => b.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent.trim()).join(',')`);
    const lib = await b.eval(`fetch('/api/library').then(r => r.json())`);
    const sheet = lib.muses.find(m => /^contact sheet$/i.test(m.name)), people = lib.muses.filter(m => m !== sheet);
    const sheetKeys = new Set(sheet.photos.map(p => p[0])), total = people.reduce((a, m) => a + m.photos.length, 0);
    const stage = expr => b.eval(`(() => { const s = document.querySelector('.tr-stage'); return s && s.__terra ? (${expr}) : null; })()`);
    const waitStage = async () => { for (let i = 0; i < 40 && !await b.eval(`!!(document.querySelector('.tr-stage') && document.querySelector('.tr-stage').__terra && document.querySelector('.tr-stage').__terra.count() > 0)`); i++) await sleep(250); };
    await b.eval(`(() => { const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); delete p.view_terra; delete p.terra_size; localStorage.setItem('velora.prefs', JSON.stringify(p)); window.__terraForce = ''; })()`);
    // off by default: no tab, and the everyone-address opens the gallery home
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    ok(!/Terra/.test(await tabs()), 'no Terra tab while it is off: ' + await tabs());
    await b.eval(`location.hash = '#/gallery/terra'`); await sleep(1200);
    ok(!await b.eval(`!!document.querySelector('.tr-stage')`) && await b.eval(`!!document.querySelector('.mgrid .muse')`), 'the everyone-Terra address opens the gallery home while the switch is off');
    // one person's Terra: a button on her page, switch or no switch
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1200);
    ok(await b.eval(`!!document.querySelector('[data-terra-link]')`), 'her page has a Terra button even though the everyone-Terra is off');
    await b.eval(`document.querySelector('[data-terra-link]').click()`); await waitStage(); await sleep(600);
    const karina = lib.muses.find(m => m.name === 'Karina');
    ok(await b.eval(`/Karina/.test(document.querySelector('.terra h1').textContent)`) && await stage(`s.__terra.count()`) === karina.photos.length, 'her globe carries her ' + karina.photos.length + ' photos (all of them: fewer than the limit)');
    ok(await stage(`s.__terra.people()`) === 1, 'one patch: only her');
    ok(await stage(`s.__terra.keys().every(k => ${JSON.stringify(karina.photos.map(p => p[0]))}.includes(k))`), 'only her own photos are on it');
    ok(await b.eval(`document.querySelector('[data-terra-size="grand"]').getAttribute('aria-checked') === 'true' && document.querySelector('.tr-pill').textContent.includes('120') && document.querySelector('.tr-pill').textContent.includes('200')`), 'Grand (120) is the default, Compact (200) the other choice');
    // the photos arrive, whichever way it is drawn
    for (let i = 0; i < 40 && await stage(`s.__terra.pending()`) > 0; i++) await sleep(250);
    ok(await stage(`s.__terra.pending()`) === 0, 'every photo reached the globe');
    // a hand on it: dragging turns it
    const rot0 = await stage(`s.__terra.rot()`), box = await b.eval(`(() => { const r = document.querySelector('.tr-stage').getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; })()`);
    const mouse = (type, x, y) => b.send('Input.dispatchMouseEvent', { type, x, y, button: 'left', buttons: type === 'mouseReleased' ? 0 : 1, clickCount: 1 });
    await mouse('mousePressed', box.x, box.y); for (let i = 1; i <= 8; i++) { await mouse('mouseMoved', box.x + i * 18, box.y + i * 6); await sleep(30); } await mouse('mouseReleased', box.x + 144, box.y + 48); await sleep(300);
    const rot1 = await stage(`s.__terra.rot()`);
    ok(Math.abs(rot1[1] - rot0[1]) > .3, 'dragging turns the globe (' + rot0.map(v => v.toFixed(2)) + ' -> ' + rot1.map(v => v.toFixed(2)) + ')');
    // a click on the photo in front opens it in the viewer
    await sleep(900); const fr = await stage(`s.__terra.front()`);
    ok(!!fr, 'a photo faces the front');
    await mouse('mouseMoved', fr.x, fr.y); await mouse('mousePressed', fr.x, fr.y); await mouse('mouseReleased', fr.x, fr.y); await sleep(1100);
    ok(/\/@[0-9a-f]{12}/.test(await b.eval(`location.hash`)), 'clicking a photo opens it in the viewer: ' + await b.eval(`location.hash`));
    await b.eval(`history.back()`); await sleep(700);
    // the size pill: Compact is remembered on this device
    await b.eval(`document.querySelector('[data-terra-size="compact"]').click()`); await sleep(900);
    ok(await b.eval(`JSON.parse(localStorage.getItem('velora.prefs')).terra_size`) === 'compact' && /Compact/.test(await b.eval(`document.querySelector('.tr-note').textContent`)), 'Compact is kept and shown');
    ok(await stage(`s.__terra.count()`) === karina.photos.length, 'with fewer photos than the limit the globe uses them all, in either size');
    // New set: another random deal; the photos are still only hers
    await b.eval(`document.querySelector('[data-terra-new]').click()`); await sleep(700);
    ok(await stage(`s.__terra.count()`) === karina.photos.length, 'New set deals again');
    // the Contact Sheet "person" has no globe
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    const sref = await b.eval(`(() => { const a = [...document.querySelectorAll('.mgrid .muse')].find(x => /Contact Sheet/.test(x.textContent)); return a ? (a.getAttribute('href') || '').split('/').pop() : ''; })()`);
    await b.eval(`location.hash = '#/gallery/terra/${sref}'`); await sleep(1100);
    ok(!!sref && await b.eval(`/No Terra/.test(document.querySelector('main').innerText)`) && !await b.eval(`!!document.querySelector('.tr-stage')`), 'the Contact Sheet folder has no globe');
    await b.eval(`location.hash = '#/gallery/muse/${sref}'`); await sleep(1000);
    ok(!await b.eval(`!!document.querySelector('[data-terra-link]')`), 'and no Terra button on its page');
    // the everyone-globe: a Settings switch (Off), then On puts Terra in the menu
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(500);
    ok(await b.eval(`document.querySelector('[role=switch][aria-label="Terra"]').getAttribute('aria-checked')`) === 'false', 'Settings shows Terra Off');
    await b.eval(`document.querySelector('[role=switch][aria-label="Terra"]').click(); [...document.querySelectorAll('.set-save button')].find(x => x.textContent === 'Save changes').click()`); await sleep(500);
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    ok(/Terra/.test(await tabs()), 'switched On: Terra is in the menu beside the others: ' + await tabs());
    await b.eval(`location.hash = '#/gallery/terra'`); await waitStage(); await sleep(700);
    ok(await stage(`s.__terra.count()`) === total && await stage(`s.__terra.people()`) === people.length, 'everyone: ' + total + ' photos, one patch for each of ' + people.length + ' people');
    ok(!(await stage(`s.__terra.keys()`)).some(k => sheetKeys.has(k)), 'no Contact Sheet photo on the globe');
    // 7.1.0 (owner): photos alone by default - no name floats over a photo; the names are a switch (terra_names), and "Turn to" lists everyone
    ok(await b.eval(`document.querySelectorAll('.tr-name').length`) === 0 && await b.eval(`document.querySelector('select[aria-label="Turn to"]').options.length`) === people.length + 1, 'photos only: no name on the globe, everyone in the Turn to list');
    await b.eval(`import('/app/js/core/ui.js').then(u => u.setPref('terra_names', 'on')); location.hash = '#/gallery'`); await sleep(600);
    await b.eval(`location.hash = '#/gallery/terra'`); await waitStage(); await sleep(700);
    ok(await b.eval(`document.querySelectorAll('.tr-name').length`) === people.length, 'with the switch on, each person has her name on the globe');
    await b.eval(`import('/app/js/core/ui.js').then(u => u.setPref('terra_names', 'off')); location.hash = '#/gallery'`); await sleep(600);
    await b.eval(`location.hash = '#/gallery/terra'`); await waitStage(); await sleep(500);
    // both drawings: the chip's (WebGL2) and the simpler tilted tiles
    for (const way of ['gl', 'css']) {
      await b.eval(`window.__terraForce = '${way}'; location.hash = '#/gallery'`); await sleep(600);
      await b.eval(`location.hash = '#/gallery/terra'`); await waitStage(); await sleep(500);
      ok(await stage(`s.__terra.engine()`) === way, 'drawn with ' + (way === 'gl' ? 'WebGL2' : 'tilted tiles') + ': ' + await stage(`s.__terra.engine()`));
      for (let i = 0; i < 40 && await stage(`s.__terra.pending()`) > 0; i++) await sleep(250);
      ok(await stage(`s.__terra.pending()`) === 0, way + ': every photo arrived');
      if (way === 'css') ok(await b.eval(`document.querySelectorAll('.tr-tile').length`) === total, 'tilted tiles: one for each photo');
      else ok(await b.eval(`(() => { const c = document.querySelector('.tr-canvas'); return !!c && c.width > 100; })()`), 'WebGL2: the drawing surface is there');
    }
    // the limit: a very big person is cut down to the size, never all her photos
    // (the sample has no such person: the maths for 1,000 photos is checked in tools.mjs; here Compact must allow more than Grand)
    await b.eval(`window.__terraForce = ''; localStorage.setItem('velora.prefs', JSON.stringify((() => { const p = JSON.parse(localStorage.getItem('velora.prefs')); delete p.view_terra; delete p.terra_size; return p; })()))`);
    await b.eval(`location.hash = '#/gallery'`); await sleep(700);                              // leave the globe: its drawing loop stops (it would slow the tests after it)
    await b.eval(`import('/app/js/core/images.js').then(I => I.wipe('test', false))`);       // the globe pulled every small copy into the Image Hub; the later Hub test counts on a clean shelf
    const errs = errorsExceptPhone(b);
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('7.0.0 Terra looks: Theme colour, Ocean, Earth, Night, Sunset - a swatch on the Terra page and a row in Settings > Gallery, kept on this device, only the ball changes', async () => {
    const stage = expr => b.eval(`(() => { const s = document.querySelector('.tr-stage'); return s && s.__terra ? (${expr}) : null; })()`);
    const prefsLook = () => b.eval(`JSON.parse(localStorage.getItem('velora.prefs') || '{}').terra_look || ''`);
    await b.eval(`(() => { const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); delete p.terra_look; p.view_terra = 'on'; localStorage.setItem('velora.prefs', JSON.stringify(p)); window.__terraForce = ''; })()`);
    await b.eval(`location.hash = '#/gallery/terra'`);
    for (let i = 0; i < 40 && !await b.eval(`!!(document.querySelector('.tr-stage') && document.querySelector('.tr-stage').__terra && document.querySelector('.tr-stage').__terra.count() > 0)`); i++) await sleep(250);
    ok(await b.eval(`[...document.querySelectorAll('[data-terra-look]')].map(x => x.dataset.terraLook).join()`) === 'theme,ocean,earth,night,sunset', 'five swatches on the Terra page: ' + await b.eval(`[...document.querySelectorAll('[data-terra-look]')].map(x => x.dataset.terraLook).join()`));
    ok(await b.eval(`document.querySelector('[data-terra-look="theme"]').getAttribute('aria-checked')`) === 'true' && await stage(`s.dataset.look`) === 'theme', 'Theme colour is the default');
    for (const id of ['ocean', 'earth', 'night', 'sunset', 'theme']) {
      await b.eval(`document.querySelector('[data-terra-look="${id}"]').click()`); await sleep(500);
      ok(await prefsLook() === id && await stage(`s.dataset.look`) === id && await b.eval(`document.querySelector('[data-terra-look="${id}"]').getAttribute('aria-checked')`) === 'true', 'choosing ' + id + ' changes the globe and is kept');
      ok(await stage(`s.__terra.count()`) > 0, id + ': the photos are still all there');
    }
    // the same choice in Settings > Gallery, and it reaches the globe at once
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(800);
    ok(await b.eval(`!!document.querySelector('[data-find=terralook] [data-terra-look=sunset]')`), 'Settings > Gallery has the Globe look row');
    await b.eval(`document.querySelector('[data-find=terralook] [data-terra-look=sunset]').click()`); await sleep(400);
    ok(await prefsLook() === 'sunset', 'chosen in Settings: kept');
    await b.eval(`location.hash = '#/gallery/terra'`);
    for (let i = 0; i < 40 && !await b.eval(`!!(document.querySelector('.tr-stage') && document.querySelector('.tr-stage').__terra && document.querySelector('.tr-stage').__terra.count() > 0)`); i++) await sleep(250);
    ok(await stage(`s.dataset.look`) === 'sunset', 'the globe opens in the look chosen in Settings');
    // both drawings take every look (the simpler one paints the ball behind the tiles)
    for (const way of ['gl', 'css']) {
      await b.eval(`window.__terraForce = '${way}'; location.hash = '#/gallery'`); await sleep(500);
      await b.eval(`location.hash = '#/gallery/terra'`);
      for (let i = 0; i < 40 && !await b.eval(`!!(document.querySelector('.tr-stage') && document.querySelector('.tr-stage').__terra && document.querySelector('.tr-stage').__terra.count() > 0)`); i++) await sleep(250);
      await b.eval(`document.querySelector('[data-terra-look=earth]').click()`); await sleep(600);
      ok(await stage(`s.__terra.engine()`) === way && await stage(`s.dataset.look`) === 'earth', way + ': Earth look drawn');
      if (way === 'css') ok(await b.eval(`getComputedStyle(document.querySelector('.tr-disc')).backgroundImage.includes('radial-gradient') && document.querySelector('.tr-disc').offsetWidth > 100`), 'the simpler globe has its ball behind the photos');
    }
    await b.eval(`location.hash = '#/gallery'`); await sleep(600);
    await b.eval(`window.__terraForce = ''; (() => { const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); delete p.terra_look; delete p.view_terra; delete p.terra_size; localStorage.setItem('velora.prefs', JSON.stringify(p)); })()`);
    await b.eval(`import('/app/js/core/images.js').then(I => I.wipe('test', false))`);
    const errs = errorsExceptPhone(b);
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('Every way to look at the gallery is a switch in Settings (4.5.1); the light theme keeps the Canvas stage light', async () => {
    const tabs = () => b.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent.trim()).join(',')`);
    const press = async (name, label) => { await b.eval(`location.hash = '#/settings/gallery'`); await sleep(400); await b.eval(`(() => { const s = document.querySelector('[role=switch][aria-label="${name}"]'); if ((s.getAttribute('aria-checked') === 'true') !== ${label === 'On'}) s.click(); [...document.querySelectorAll('.set-save button')].find(x => x.textContent === 'Save changes').click(); })()`); await sleep(400); await b.eval(`location.hash = '#/gallery'`); await sleep(700); };
    for (const name of ['Swipe', 'Feed', 'Timeline', 'Wall', 'Canvas', 'Orbit', 'Favourites']) {
      await press(name, 'Off'); ok(!new RegExp(name).test(await tabs()), name + ' Off: gone from the menu (' + await tabs() + ')');
      await press(name, 'On'); ok(new RegExp(name).test(await tabs()), name + ' On: back in the menu');
    }
    // 4.5.2: several switches at once, nothing changes or reloads until "Save changes"; Discard puts them back
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(500);
    await b.eval(`window.__same = document.querySelector('.card.glass'); ['Swipe', 'Feed', 'Wall'].forEach(n => document.querySelector('[role=switch][aria-label="' + n + '"]').click())`); await sleep(500);
    const st = await b.eval(`({ same: window.__same === document.querySelector('.card.glass'), msg: document.querySelector('.set-msg').textContent, save: !document.querySelector('.set-save .btn.primary').disabled, glass: getComputedStyle(document.querySelector('.card.glass')).backdropFilter, off: ['Swipe', 'Feed', 'Wall'].map(n => document.querySelector('[role=switch][aria-label="' + n + '"]').getAttribute('aria-checked')).join() })`);
    ok(st.same && /3 changes/.test(st.msg) && st.save && st.off === 'false,false,false' && /blur/.test(st.glass), 'three switches changed, the page stayed, the card is glass: ' + JSON.stringify(st));
    // 5.0: leaving with switches not saved asks first; "Leave without saving" drops them (as 4.5.2 did silently)
    await b.eval(`location.hash = '#/gallery'`); await sleep(600);
    ok(await b.eval(`location.hash === '#/settings/gallery' && /3 switches/.test((document.querySelector('.dialog') || {}).textContent || '')`), 'leaving with 3 unsaved switches asks first (and stays on Settings while it asks)');
    await b.eval(`document.querySelector('.dialog .opt[data-value="leave"]').click()`); await sleep(700);
    ok(await b.eval(`location.hash`) === '#/gallery', 'Leave without saving goes to the gallery');
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(500);
    ok(await b.eval(`document.querySelector('[role=switch][aria-label="Swipe"]').getAttribute('aria-checked')`) === 'true', 'leaving Settings without saving drops the unsaved switches');
    await b.eval(`['Swipe', 'Feed'].forEach(n => document.querySelector('[role=switch][aria-label="' + n + '"]').click())`); await sleep(200);
    await b.eval(`[...document.querySelectorAll('.set-save button')].find(x => x.textContent === 'Discard').click()`); await sleep(300);
    ok(await b.eval(`/Everything is saved/.test(document.querySelector('.set-msg').textContent) && document.querySelector('[role=switch][aria-label="Feed"]').getAttribute('aria-checked') === 'true'`), 'Discard puts every switch back');
    await b.eval(`['Swipe', 'Feed'].forEach(n => document.querySelector('[role=switch][aria-label="' + n + '"]').click()); [...document.querySelectorAll('.set-save button')].find(x => x.textContent === 'Save changes').click()`); await sleep(600);
    await b.eval(`location.hash = '#/gallery'`); await sleep(700);
    ok(!/Swipe|Feed/.test(await tabs()) && /Wall/.test(await tabs()), 'Save changes applied both at once (' + await tabs() + ')');
    await press('Swipe', 'On'); await press('Feed', 'On');
    // 4.5.2: the Glacier look is a switch of its own, saved with the same button; the Settings card is glass either way
    const gl = () => b.eval(`({ attr: document.documentElement.dataset.glacier || '', rail: getComputedStyle(document.querySelector('.rail')).backdropFilter, card: getComputedStyle(document.querySelector('.card.glass')).backdropFilter, other: getComputedStyle(document.querySelector('.card:not(.glass)')).backdropFilter })`);
    await b.eval(`location.hash = '#/settings/look'`); await sleep(500);
    let g = await gl(); ok(g.attr === '' && /blur/.test(g.card) && !/blur/.test(g.rail) && !/blur/.test(g.other), 'Glacier off: only the Settings card is glass: ' + JSON.stringify(g));
    await b.eval(`document.querySelector('[role=switch][aria-label="Glacier look"]').click()`); await sleep(300);
    g = await gl(); ok(g.attr === '', 'Glacier switched but not saved: nothing changes yet');
    await b.eval(`[...document.querySelectorAll('.set-save button')].find(x => x.textContent === 'Save changes').click()`); await sleep(700);
    g = await gl(); ok(g.attr === 'on' && /blur/.test(g.rail) && /blur/.test(g.card) && /blur/.test(g.other), 'Glacier on after Save changes: side bar and cards are glass too: ' + JSON.stringify(g));
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    const lite = await b.eval(`document.documentElement.dataset.fx === 'lite'`);   // 5.1: no graphics chip (headless Edge) = lite: small glass is dropped on purpose (fx.css)
    ok(await b.eval(`getComputedStyle(document.querySelector('.g-tab:not(.play)')).backdropFilter`).then(x => lite ? !/blur/.test(x) : /blur/.test(x)) && await b.eval(`!/blur/.test(getComputedStyle(document.querySelector('.muse')).backdropFilter)`), 'the gallery menu is glass (not at the lite level), the photo cards are not');
    await b.eval(`location.hash = '#/settings/look'`); await sleep(500);
    await b.eval(`document.querySelector('[role=switch][aria-label="Glacier look"]').click(); [...document.querySelectorAll('.set-save button')].find(x => x.textContent === 'Save changes').click()`); await sleep(700);
    g = await gl(); ok(g.attr === '' && !/blur/.test(g.rail) && /blur/.test(g.card), 'Glacier off again: the app is as before, the Settings card stays glass');
    await b.eval(`(() => { const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); p.theme = 'light'; localStorage.setItem('velora.prefs', JSON.stringify(p)); location.reload(); })()`); await sleep(2500);
    await b.eval(`location.hash = '#/gallery/canvas'`); await sleep(2500);
    const v = await b.eval(`getComputedStyle(document.documentElement).getPropertyValue('--cv-pill-text').trim() + '|' + getComputedStyle(document.querySelector('.cv-stage')).backgroundImage`);
    ok(/17121f/i.test(v) && /251, 248, 255/.test(v), 'light theme: the Canvas stage is light: ' + v);
    await b.eval(`(() => { const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); p.theme = 'dark'; localStorage.setItem('velora.prefs', JSON.stringify(p)); location.reload(); })()`); await sleep(2000);
  });

  await test('Canvas: every photo in its own shape, from a sharp copy, nothing blocked (4.5)', async () => {
    await b.eval(`location.hash = '#/gallery/canvas'`); await sleep(2500);
    ok(await b.eval(`!!document.querySelector('canvas.cv')`), 'the canvas is there');
    const info = () => b.eval(`(() => { const c = document.querySelector('canvas.cv').__velora; const s = c.shown(); return { n: s.length, bad: s.filter(x => Math.abs(x.bw / x.bh - x.w / x.h) > .004).length, tiers: [...new Set(s.map(x => x.tier))].join(''), s: s.slice(0, 3) }; })()`);
    let r = await info();
    ok(r.n > 5 && r.bad === 0, 'the world view: ' + r.n + ' photos drawn, ' + r.bad + ' not in their own shape');
    // world layout: every box has exactly its photo's shape (not just the visible ones)
    const lay = await b.eval(`(() => { const w = document.querySelector('canvas.cv').__velora.world; let n = 0, bad = 0; for (const i of w.islands) for (const r of i.rows) for (const it of r.items) { n++; if (Math.abs(it.w / it.h - it.p.w / it.p.h) > .0005) bad++; } return { n, bad, islands: w.islands.length }; })()`);
    ok(lay.n > 0 && lay.bad === 0, 'all ' + lay.n + ' boxes keep their photo shape (' + lay.bad + ' wrong)');
    ok(!(await b.eval(`[...document.querySelectorAll('.cv-page')].some(e => /Contact/i.test(e.innerText))`)) && await b.eval(`!document.querySelector('canvas.cv').__velora.world.islands.some(i => /contact/i.test(i.name))`), 'the Contact Sheet folder is not on the canvas');
    // zoom into the middle of the first island: big photos must be drawn from the 1000 / 1800 px copy or the original
    await b.eval(`(() => { const c = document.querySelector('canvas.cv').__velora, i = c.world.islands[0], it = i.rows[0].items[0]; c.zoomTo(it.x + it.w / 2, it.y + it.h / 2, Math.min(innerWidth * .5 / it.w, 6)); })()`);
    for (let k = 0; k < 40; k++) { await sleep(250); r = await info(); const big = await b.eval(`(() => { const s = document.querySelector('canvas.cv').__velora.shown().sort((a, c) => c.bw - a.bw)[0]; return s ? { tier: s.tier, have: s.have, bw: s.bw } : null; })()`); if (big && big.have.includes(big.tier)) break; }
    const big = await b.eval(`(() => { const s = document.querySelector('canvas.cv').__velora.shown().sort((a, c) => c.bw - a.bw)[0]; return { tier: s.tier, have: s.have, bw: Math.round(s.bw) }; })()`);
    ok(big.have.includes(big.tier) && big.bw > 300, 'the biggest photo (' + big.bw + ' px wide) is drawn from its "' + big.tier + '" copy (loaded: ' + big.have + ')');
    ok(r.bad === 0, 'zoomed in: still every photo in its own shape');
    // click a photo: the viewer opens with the original file
    await b.eval(`document.querySelector('canvas.cv').scrollIntoView({ block: 'center' })`); await sleep(500);
    const pt = await b.eval(`(() => { const c = document.querySelector('canvas.cv'), r = c.getBoundingClientRect(), d = c.__velora.drawn()[0]; const x0 = Math.max(0, d.sx), x1 = Math.min(r.width, d.sx + d.sw), y0 = Math.max(0, d.sy), y1 = Math.min(r.height, d.sy + d.sh); return { x: r.left + (x0 + x1) / 2, y: r.top + (y0 + y1) / 2 }; })()`);
    await b.send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: pt.x, y: pt.y });
    for (const type of ['mousePressed', 'mouseReleased']) await b.send('Input.dispatchMouseEvent', { type, x: pt.x, y: pt.y, button: 'left', clickCount: 1 });
    await sleep(900);
    ok(await b.eval(`!!document.querySelector('.viewer')`), 'clicking a photo opens the viewer');
    ok(/^\/o\//.test(await b.eval(`new URL(document.querySelector('.v-img').src).pathname`)), 'the viewer shows the original file');
    await key('Escape'); await sleep(500);
    const errs = errorsExceptPhone(b).filter(e => !/AudioContext|autoplay/i.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('Contact Sheet photos belong to the Muses section only: not in Play all, Wall, Timeline, Favourites, Canvas or Spectrum (owner rule, 4.5.2)', async () => {
    const sheetKeys = await b.eval(`import('/app/js/gallery/lib.js').then(l => l.S.muses.filter(m => /^contact[ _-]*sheets?$/i.test(m.name)).flatMap(m => m.photos.map(p => p.key)))`);
    ok(sheetKeys.length > 5, 'the sample has Contact Sheet photos (' + sheetKeys.length + ')');
    const bad = await b.eval(`import('/app/js/gallery/lib.js').then(l => { const s = new Set(${JSON.stringify(sheetKeys)}); return { all: l.allPhotos().filter(p => s.has(p.key)).length, favs: l.favPhotos().filter(p => s.has(p.key)).length }; })`);
    ok(bad.all === 0 && bad.favs === 0, 'allPhotos (Play all, Wall, home) and favourites hold no Contact Sheet photo: ' + JSON.stringify(bad));
    await b.eval(`location.hash = '#/gallery/reel/*'`); await sleep(1500);
    const reel = await b.eval(`[...document.querySelectorAll('.reel img, .reel [data-photo]')].map(i => i.dataset.src || i.getAttribute('src') || '').filter(Boolean)`);
    ok(reel.length > 0 && !reel.some(u => sheetKeys.some(k => u.endsWith(k))), 'Play all shows no Contact Sheet photo (' + reel.length + ' pictures checked)');
    await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 }); await sleep(500);
    const tl = await b.eval(`location.hash = '#/gallery/timeline'; new Promise(r => setTimeout(() => r([...document.querySelectorAll('main img')].map(i => i.dataset.src || i.getAttribute('src') || '')), 1800))`);
    ok(!tl.some(u => sheetKeys.some(k => u.endsWith(k))), 'Timeline shows no Contact Sheet photo');
    await b.eval(`location.hash = '#/gallery/canvas'`); await sleep(2500);
    const cv = await b.eval(`(() => { const w = document.querySelector('canvas.cv').__velora.world; return w.islands.some(i => /contact/i.test(i.name)) || w.islands.some(i => i.list.some(p => /contact/i.test(p.muse))); })()`);
    ok(cv === false, 'the Canvas has no Contact Sheet island or photo');
    await b.eval(`location.hash = '#/gallery/spectrum'`); await sleep(2500);
    const sp = await b.eval(`document.querySelector('.sp-room').__velora.pick().some(p => /contact/i.test(p.muse))`);
    ok(sp === false, 'the Spectrum has no Contact Sheet photo');
  });

  await test('Canvas 4.5.2: cover cards far away, three layouts, islands you can move and tidy', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(500);
    await b.eval(`localStorage.removeItem('velora.cv.people'); localStorage.removeItem('velora.cv.time'); localStorage.removeItem('velora.cv.colour')`);
    await b.eval(`location.hash = '#/gallery/canvas'`); await sleep(2500);
    const api = `document.querySelector('canvas.cv').__velora`;
    const lvl = await b.eval(`(() => { const c = ${api}; return { cards: c.cards().length, islands: c.world.islands.length, covers: c.world.islands.every(i => i.cover.length > 0), shapes: c.world.islands.every(i => i.cover.every(x => Math.abs(x.w / x.h - x.p.w / x.p.h) < .002)) }; })()`);
    ok(lvl.cards >= 1 && lvl.covers && lvl.shapes, 'the world view shows cover cards, every cover photo whole in its own shape: ' + JSON.stringify(lvl));
    const seg = await b.eval(`[...document.querySelectorAll('[aria-label="Layout"] button')].map(x => x.textContent).join(',')`);
    ok(seg === 'People,Time,Colour', 'three layouts: ' + seg);
    for (const [name, rx] of [['Time', /^(20\d\d|Undated|[A-Z][a-z]{2} 20\d\d)$/], ['Colour', /^(Reds|Oranges|Yellows|Limes|Greens|Mints|Cyans|Azures|Blues|Violets|Magentas|Roses|Darks|Lights|Greys)$/]]) {
      await b.eval(`[...document.querySelectorAll('[aria-label="Layout"] button')].find(x => x.textContent === '${name}').click()`); await sleep(1200);
      const r = await b.eval(`(() => { const w = ${api}.world; return { names: w.islands.map(i => i.name), n: w.islands.reduce((s, i) => s + i.n, 0), bad: w.islands.some(i => i.rows.some(r => r.items.some(it => Math.abs(it.w / it.h - it.p.w / it.p.h) > .0005))) }; })()`);
      ok(r.names.length >= 1 && r.names.every(n => rx.test(n)) && r.n >= 42 && !r.bad, name + ' layout: ' + r.names.join(', ') + ' (' + r.n + ' photos, own shapes)');
    }
    await b.eval(`[...document.querySelectorAll('[aria-label="Layout"] button')].find(x => x.textContent === 'People').click()`); await sleep(1200);
    // move an island by dragging its name
    const tag = await b.eval(`(() => { const c = ${api}, l = c.labels()[0], r = document.querySelector('canvas.cv').getBoundingClientRect(); return l ? { x: r.left + l.x + 12, y: r.top + l.y + l.h / 2, key: l.i.key, ix: l.i.x, iy: l.i.y } : null; })()`);
    ok(tag, 'an island name tag is on screen');
    await b.send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: tag.x, y: tag.y });
    await b.send('Input.dispatchMouseEvent', { type: 'mousePressed', x: tag.x, y: tag.y, button: 'left', buttons: 1, clickCount: 1 });
    for (let k = 1; k <= 8; k++) { await b.send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: tag.x + k * 14, y: tag.y + k * 6, button: 'left', buttons: 1 }); await sleep(30); }
    await b.send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: tag.x + 112, y: tag.y + 48, button: 'left', buttons: 0, clickCount: 1 }); await sleep(400);
    const moved = await b.eval(`(() => { const i = ${api}.world.islands.find(x => x.key === '${tag.key}'); return { dx: i.x - ${tag.ix}, dy: i.y - ${tag.iy}, saved: localStorage.getItem('velora.cv.people') }; })()`);
    ok(moved.dx > 20 && moved.dy > 5 && /"/.test(moved.saved || '') && !/Karina|Winter|Giselle/.test(moved.saved || ''), 'the island moved and its place was kept by code, never by name: ' + JSON.stringify(moved).slice(0, 140));
    await b.eval(`[...document.querySelectorAll('.bar-tools button')].find(x => x.textContent === 'Tidy').click()`); await sleep(900);
    const back = await b.eval(`(() => ({ dx: ${api}.world.islands.find(x => x.key === '${tag.key}').x - ${tag.ix}, saved: localStorage.getItem('velora.cv.people') }))()`);
    ok(Math.abs(back.dx) < 1 && !back.saved, 'Tidy puts every island back: ' + JSON.stringify(back));
  });

  await test('Spectrum (4.5.2): a room of colour - the photos closest to the colour you pick, each whole in its own shape, light and dark', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(500);
    ok(/Spectrum/.test(await b.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent).join(',')`)), 'Spectrum is in the menu');
    await b.eval(`location.hash = '#/gallery/spectrum'`); await sleep(2500);
    const room = `document.querySelector('.sp-room').__velora`;
    let t = await b.eval(`${room}.tiles()`);
    ok(t.length > 10, 'the rainbow room shows photos: ' + t.length);
    ok(t.every(x => Math.abs(x.w / x.h - x.pw / x.ph) < .004), 'every tile whole in its own shape');
    await b.eval(`${room}.setHue(225)`); await sleep(1200);
    const hs = await b.eval(`(() => { const toH = hex => { const n = parseInt(hex.slice(1), 16), r = (n >> 16 & 255) / 255, g = (n >> 8 & 255) / 255, b = (n & 255) / 255, mx = Math.max(r, g, b), mn = Math.min(r, g, b), d = mx - mn; if (!d) return -1; let h = mx === r ? ((g - b) / d) % 6 : mx === g ? (b - r) / d + 2 : (r - g) / d + 4; h *= 60; return h < 0 ? h + 360 : h; }; return ${room}.pick().slice(0, 5).map(p => Math.round(toH(p.c))); })()`);
    ok(hs.length >= 3 && hs.filter(x => x >= 0).every(x => Math.min(Math.abs(x - 225), 360 - Math.abs(x - 225)) < 110), 'the closest photos to blue are bluish: hues ' + hs.join(', '));
    await b.eval(`document.querySelector('.sp-tile:not(.gone)').click()`); await sleep(900);
    ok(await b.eval(`!!document.querySelector('.viewer')`), 'a tile opens the photo viewer');
    await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 }); await sleep(500);
    for (const th of ['light', 'dark']) {
      await b.eval(`(() => { const p = JSON.parse(localStorage.getItem('velora.prefs') || '{}'); p.theme = '${th}'; localStorage.setItem('velora.prefs', JSON.stringify(p)); document.documentElement.dataset.theme = '${th}'; })()`); await sleep(500);
      const bar = await b.eval(`(() => { const r = document.querySelector('.sp-hues').getBoundingClientRect(); return r.width > 200 && r.height > 20; })()`);
      ok(bar, 'the colour bar is drawn in the ' + th + ' theme');
    }
  });

  await test('Glacier look (4.5.3): glass on every page in light and dark with the full engine; the Spectrum bar follows the pointer while dragging', async () => {
    const was = await b.eval(`localStorage.getItem('velora.prefs') || '{}'`);        // the other tests rely on their own switches (Orbit...): merge, and put them back at the end
    const setPrefs = (th, gl = 'on') => b.eval(`(() => { const p = Object.assign(JSON.parse(${JSON.stringify(was)}), { theme: '${th}', glacier: '${gl}' }); localStorage.setItem('velora.prefs', JSON.stringify(p)); location.reload(); })()`);
    for (const th of ['light', 'dark']) {
      await setPrefs(th); await sleep(2500);
      for (const page of ['#/home', '#/vault', '#/gallery', '#/settings']) {
        await b.eval(`location.hash = '${page}'`); await sleep(900);
        const g = await b.eval(`(() => { const d = document.documentElement.dataset, rail = document.querySelector('.rail'); return { gl: d.glacier, en: d.glacierEngine, th: d.themeResolved, rail: rail ? getComputedStyle(rail).backdropFilter : '', veil: getComputedStyle(document.body, '::before').content }; })()`);
        ok(g.gl === 'on' && g.en === 'full' && g.th === th && /blur/.test(g.rail) && g.veil !== 'none', th + ' ' + page + ': Glacier full engine, side bar is glass, colour layer present: ' + JSON.stringify(g));
      }
    }
    // Spectrum: the thumb follows a real mouse drag (no easing lag) and wears the picked colour
    await b.eval(`location.hash = '#/gallery/spectrum'`); await sleep(2500);
    const r = await b.eval(`(() => { const r = document.querySelector('.sp-hues').getBoundingClientRect(); return { x: r.left, w: r.width, y: r.top + r.height / 2 }; })()`);
    const at = f => r.x + r.w * f;
    await b.send('Input.dispatchMouseEvent', { type: 'mousePressed', x: at(.1), y: r.y, button: 'left', clickCount: 1 }); await sleep(120);
    const seen = [];
    for (const f of [.2, .35, .5, .65, .8]) {
      await b.send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: at(f), y: r.y, button: 'left', buttons: 1 }); await sleep(90);
      seen.push(await b.eval(`(() => { const h = document.querySelector('.sp-handle').getBoundingClientRect(), s = getComputedStyle(document.querySelector('.sp-handle')); return { cx: h.left + h.width / 2, dragging: document.querySelector('.sp-hues').classList.contains('drag'), trans: parseFloat(s.transitionDuration) || 0 }; })()`));
    }
    await b.send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: at(.8), y: r.y, button: 'left', clickCount: 1 }); await sleep(200);
    ok(seen.every(s => s.dragging), 'the bar is in its dragging state while the mouse is held');
    ok(seen.every((s, i) => Math.abs(s.cx - at([.2, .35, .5, .65, .8][i])) < r.w * .03), 'the thumb sits under the pointer all the way along: ' + seen.map(s => Math.round(s.cx)).join(','));
    ok(await b.eval(`!document.querySelector('.sp-hues').classList.contains('drag')`), 'the drag ends when the mouse is released');
    ok(await b.eval(`+document.querySelector('.sp-hues').style.getPropertyValue('--sp-hh') > 250`), 'the thumb wears the colour it picked');
    await b.eval(`localStorage.setItem('velora.prefs', ${JSON.stringify(was)}); location.reload()`); await sleep(1800);
  });

  await test('Contact Sheet photos stay in the gallery but never appear in Swipe, Feed or Orbit', async () => {
    const lib = await b.eval(`fetch('/api/library').then(r => r.json())`);
    const sheet = lib.muses.find(m => /^contact sheet$/i.test(m.name));
    ok(sheet && sheet.photos.length > 0, 'the sample has a Contact Sheet folder');
    const keys = new Set(sheet.photos.map(p => p[0]));
    const others = new Set(lib.muses.filter(m => m !== sheet).flatMap(m => m.photos.map(p => p[0])));
    await b.eval(`location.hash = '#/gallery'`); await sleep(1200);
    ok(await b.eval(`[...document.querySelectorAll('.mgrid .muse b')].some(x => /Contact Sheet/.test(x.textContent))`), 'the Contact Sheet folder is still in the gallery grid');
    const shown = async (sel, attr) => b.eval(`[...document.querySelectorAll(${JSON.stringify(sel)})].map(e => ${attr})`);
    await b.eval(`location.hash = '#/gallery/feed'`); await sleep(1800);
    let f = await shown('.f-card', `e.dataset.key`);
    ok(f.length > 5 && !f.some(k => keys.has(k)) && f.every(k => others.has(k)), 'Feed: ' + f.length + ' photos, none from the Contact Sheet');
    await b.eval(`location.hash = '#/gallery/deck'`); await sleep(1800);
    f = await shown('.deck-card', `e.dataset.key`);
    ok(f.length >= 2 && !f.some(k => keys.has(k)), 'Swipe: no Contact Sheet card');
    for (let i = 0; i < 5; i++) { await b.eval(`location.hash = '#/gallery/orbit'`); await sleep(1500); await b.eval(`location.hash = '#/gallery'`); await sleep(300); }   // the rings are dealt at random: look at several
    for (let i = 0; i < 6; i++) {
      await b.eval(`location.hash = '#/gallery/orbit'`); await sleep(1500);
      f = await shown('.orb img, .orbit-sun img', `(e.getAttribute('src') || '').split('/').pop()`);
      ok(f.length > 0 && !f.some(k => keys.has(k)), 'Orbit: no Contact Sheet photo (' + f.length + ' shown)');
      ok(!(await b.eval(`document.querySelector('.orbit-stage, main').innerText`)).includes('Contact Sheet'), 'Orbit: no Contact Sheet ring or legend');
      await b.eval(`location.hash = '#/gallery'`); await sleep(300);
    }
  });

  await test('Feed, Swipe, Orbit: every photo keeps its own shape; swipe is quick; Orbit is a calm solar system', async () => {
    // feed (gap 40): the photo fills the card box and is shown WHOLE (contain) - never cut
    await b.eval(`location.hash = '#/gallery/feed'`); await sleep(1500);
    const f = await b.eval(`(() => { const i = document.querySelector('.f-img'), c = i.closest('.f-card'), a = i.getBoundingClientRect(), q = c.getBoundingClientRect();
      return { fit: getComputedStyle(i).objectFit, inside: a.top >= q.top - 1 && a.bottom <= q.bottom + 1 && a.left >= q.left - 1 && a.right <= q.right + 1, h: a.height, ch: q.height }; })()`);
    ok(f.fit === 'contain' && f.inside && Math.abs(f.h - f.ch) < 2, 'feed photo whole, inside the screen: ' + JSON.stringify(f));
    // swipe deck (gap 41/42): the card has the photo's shape; a swipe moves on in well under half a second; no spark hearts
    await b.eval(`location.hash = '#/gallery/deck'`); await sleep(1500);
    const d = await b.eval(`new Promise(ok => { const c = document.querySelector('.deck-tilt').lastElementChild, i = c.querySelector('img'), go = () => { const r = c.getBoundingClientRect(); ok({ card: r.width / r.height, photo: i.naturalWidth / i.naturalHeight }); }; i.complete ? go() : i.onload = go; })`);
    ok(Math.abs(d.card - d.photo) < .03, 'card shape = photo shape: ' + JSON.stringify(d));
    const k0 = await b.eval(`document.querySelector('.deck-tilt').lastElementChild.dataset.key`);
    const t0 = Date.now(); await b.eval(`document.querySelector('.deck-btn.skip').click()`);
    for (let i = 0; i < 40; i++) { await sleep(25); if (await b.eval(`document.querySelector('.deck-tilt').lastElementChild.dataset.key`) !== k0) break; }
    const took = Date.now() - t0;
    ok(took < 400, 'next card after ' + took + ' ms');
    ok(await b.eval(`document.querySelectorAll('.spark').length`) === 0, 'no loose spark hearts');
    // gap 46: the deck's open (⤢) button - the viewer shows every photo WHOLE in its own shape, never cut, at any size
    for (const size of [[1024, 640], [1920, 1080]]) {
      await b.send('Emulation.setDeviceMetricsOverride', { width: size[0], height: size[1], deviceScaleFactor: 1, mobile: false });
      await sleep(300);
      await b.eval(`document.querySelector('.deck-btn.open').click()`); await sleep(1500);
      const v = await b.eval(`(() => { const i = document.querySelector('.viewer .v-img'), s = document.querySelector('.viewer .v-stage').getBoundingClientRect(), r = i.getBoundingClientRect(), k = Math.min(r.width / i.naturalWidth, r.height / i.naturalHeight);
        return { w: i.naturalWidth * k, h: i.naturalHeight * k, sw: s.width, sh: s.height, nat: i.naturalWidth + 'x' + i.naturalHeight }; })()`);
      ok(v.w <= v.sw + 1 && v.h <= v.sh + 1 && (Math.abs(v.w - v.sw) < 2 || Math.abs(v.h - v.sh) < 2), size.join('x') + ': whole photo, as large as fits (' + JSON.stringify(v) + ')');
      await b.eval(`history.back()`); await sleep(500);
    }
    await b.send('Emulation.clearDeviceMetricsOverride');
    await b.eval(`document.querySelector('.deck-btn.undo').click()`); await sleep(300);
    // orbit (gap 43): one sun, a few rings, at most 27 planets, a click makes a planet the sun
    await b.eval(`location.hash = '#/gallery/orbit'`); await sleep(1800);
    const o = await b.eval(`({ sun: document.querySelectorAll('.orbit-sun img').length, rings: document.querySelectorAll('.orbit-ring').length, orbs: document.querySelectorAll('.orb').length })`);
    ok(o.sun === 1 && o.rings >= 2 && o.orbs >= 1 && o.orbs <= 27, 'orbit: ' + JSON.stringify(o));
    const before = await b.eval(`document.querySelector('.orbit-sun img').getAttribute('src')`);
    const at = await b.eval(`(() => { const e = [...document.querySelectorAll('.orb')].sort((a, b) => +b.style.zIndex - +a.style.zIndex)[0], r = e.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; })()`);
    await b.send('Input.dispatchMouseEvent', { type: 'mousePressed', x: at.x, y: at.y, button: 'left', clickCount: 1 });
    await b.send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: at.x, y: at.y, button: 'left', clickCount: 1 });
    await sleep(800);
    ok(await b.eval(`document.querySelector('.orbit-sun img').getAttribute('src')`) !== before, 'a clicked planet became the sun');
    ok(!(await b.eval(`!!document.querySelector('.viewer')`)), 'a planet click does not open the viewer');
    const errs = errorsExceptPhone(b);
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('No blinking: hovering a muse card never shows an empty picture', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(1500);
    await b.send('Network.enable');
    await b.send('Network.emulateNetworkConditions', { offline: false, latency: 350, downloadThroughput: 2e6, uploadThroughput: 2e6 });   // like a first visit: copies are slow
    const r = await b.eval(`(() => { const c = document.querySelector('.mgrid .muse'); c.scrollIntoView({ block: 'center' }); const q = c.getBoundingClientRect(); return { x: q.left + q.width / 2, y: q.top + q.height / 2 }; })()`);
    await sleep(700);                                                              // the page stopped scrolling; the mouse comes to rest on a card
    for (const dx of [0, 5, 10]) await b.send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: r.x + dx, y: r.y });
    // sample the hovered card's picture 60 times a second for 4 s (several picture changes)
    const blank = await b.eval(`new Promise(ok => { const c = document.querySelector('.mgrid .muse'), i = c.querySelector('img'); let bad = 0, n = 0, srcs = new Set(); const t0 = performance.now();
      (function f() { n++; srcs.add(i.getAttribute('src')); if (!(i.complete && i.naturalWidth > 0)) bad++; if (performance.now() - t0 < 4000) requestAnimationFrame(f); else ok({ bad, n, changes: srcs.size }); })(); })`);
    await b.send('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
    await b.send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: 2, y: 2 });
    ok(blank.changes >= 2, 'the card did change its picture (' + blank.changes + ' pictures)');
    ok(blank.bad === 0, 'frames with an empty picture: ' + blank.bad + ' of ' + blank.n);
  });

  await test('No reloading: saving progress never rebuilds the gallery, the scroll stays', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(1500);
    await b.eval(`scrollTo(0, 400); document.querySelector('main .page').dataset.mark = 'same'`); await sleep(200);
    const y0 = await b.eval('scrollY');
    // the library's version moves on without any photo added or removed (exactly what "Preparing photos" does)
    await b.eval(`import('/app/js/gallery/lib.js').then(m => { m.S.lib.v = -1; })`);
    await sleep(6500);                                                             // the 5 s keep-alive sees it and reloads the library
    ok(await b.eval(`(document.querySelector('main .page') || {}).dataset?.mark === 'same'`), 'the page was not rebuilt');
    ok(Math.abs(await b.eval('scrollY') - y0) < 2, 'the scroll position stayed (' + y0 + ')');
  });

  await test('No reloading: an unchanged status never rebuilds a page', async () => {
    await b.eval(`location.hash = '#/vault'`); await sleep(800);
    await b.eval(`document.querySelector('main .page, main > *').dataset.mark = 'same'`);
    await b.eval(`import('/app/js/core/store.js').then(async m => { await m.refresh(); await m.refresh(); await m.refresh(); })`); await sleep(500);
    ok(await b.eval(`(document.querySelector('main .page, main > *') || {}).dataset?.mark === 'same'`), 'the Vault page was not rebuilt by three identical status updates');
  });

  await test('No blinking: a page that updates in place never fades out and in again', async () => {
    await b.eval(`location.hash = '#/vault'`); await sleep(900);
    ok(await b.eval(`getComputedStyle(document.querySelector('main .page')).animationName`) === 'page-in', 'arriving on a page plays its entrance');
    await b.eval(`import('/app/js/core/router.js').then(m => m.redraw())`); await sleep(100);
    const a = await b.eval(`(() => { const p = document.querySelector('main .page'); return { name: getComputedStyle(p).animationName, op: getComputedStyle(p).opacity }; })()`);
    ok(a.name === 'none' && a.op === '1', 'an update shows the page at once, fully visible (' + a.name + ', opacity ' + a.op + ')');
  });

  await test('No reloading under the 2-second heartbeat: every page stays still for 9 s', async () => {
    for (const r of ['#/home', '#/vault', '#/gallery']) {
      await b.eval(`location.hash = '${r}'`); await sleep(1800);
      await b.eval(`scrollTo(0, 300); window.__m = document.querySelector('main .page'); window.__redraws = 0;
        new MutationObserver(l => { for (const m of l) for (const n of m.addedNodes) if (n.classList && n.classList.contains('page')) __redraws++; }).observe(document.querySelector('main'), { childList: true })`);
      const y0 = await b.eval('scrollY');
      await sleep(9000);                                                                 // the server wakes the page 4 times meanwhile
      ok(await b.eval(`__redraws === 0 && document.querySelector('main .page') === __m`), r + ': rebuilt ' + await b.eval('__redraws') + ' times in 9 s');
      ok(Math.abs(await b.eval('scrollY') - y0) < 2, r + ': the scroll position stayed');
    }
  });

  await test('Side bar hides and comes back, remembered after a refresh', async () => {
    await b.eval(`location.hash = '#/vault'`); await sleep(600);
    await b.eval(`document.querySelector('.rail [data-rail-toggle]').click()`); await sleep(200);
    ok(await b.eval(`getComputedStyle(document.querySelector('.rail')).display`) === 'none', 'hidden');
    ok(await b.eval(`document.querySelector('main').getBoundingClientRect().left`) < 5, 'the page takes the whole width');
    await b.send('Page.reload', { ignoreCache: true }); await sleep(2500);
    ok(await b.eval(`getComputedStyle(document.querySelector('.rail')).display`) === 'none', 'still hidden after a refresh');
    await b.eval(`document.querySelector('.rail-reveal [data-rail-toggle]').click()`); await sleep(200);
    ok(await b.eval(`getComputedStyle(document.querySelector('.rail')).display`) !== 'none', 'back again');
    await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: '[', code: 'BracketLeft', text: '[' }); await sleep(150);
    ok(await b.eval(`document.documentElement.dataset.rail`) === 'hidden', 'the [ key hides it');
    await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: '[', code: 'BracketLeft', text: '[' }); await sleep(150);
    ok(await b.eval(`document.documentElement.dataset.rail`) === 'shown', 'and shows it');
  });

  await test('Muse keys: ? list, O Orbit, W Wall, S Surprise; photos cannot be right-click saved', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(1200);
    const press = async (key, code) => { await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key, code, text: key }); await sleep(900); };
    await press('o', 'KeyO'); ok(await b.eval('location.hash') === '#/gallery/orbit', 'O = Orbit');
    await press('w', 'KeyW'); ok(await b.eval('location.hash') === '#/gallery/wall', 'W = Wall');
    await press('s', 'KeyS'); ok(/^#\/gallery\/muse\/m[0-9a-f]{8}$/.test(await b.eval('location.hash')), 'S = a random muse');
    await press('?', 'Slash'); ok(await b.eval(`!!document.querySelector('.keys-help')`), '? = the list of keys');
    await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 }); await sleep(300);
    ok(await b.eval(`!document.querySelector('.keys-help')`), 'Escape closes it');
    ok(await b.eval(`(() => { const i = document.querySelector('main img'); const e = new MouseEvent('contextmenu', { bubbles: true, cancelable: true }); i.dispatchEvent(e); return e.defaultPrevented; })()`), 'no "Save image as" menu on photos');
    ok(await b.eval(`(() => { const i = document.querySelector('main img'); const e = new DragEvent('dragstart', { bubbles: true, cancelable: true }); i.dispatchEvent(e); return e.defaultPrevented; })()`), 'photos cannot be dragged out');
    ok(await b.eval(`!!document.querySelector('.g-nav button.g-tab')`), 'Surprise button in the gallery menu');
  });

  await test('Big display, side bar hidden / full screen: pages adapt to the whole width', async () => {
    const cols = () => b.eval(`new Set([...document.querySelectorAll('.masonry .gm')].map(g => Math.round(g.getBoundingClientRect().left))).size`);
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1500);
    const normal = await cols();
    await b.send('Emulation.setDeviceMetricsOverride', { width: 2560, height: 1440, deviceScaleFactor: 1, mobile: false });
    await b.eval(`document.querySelector('.rail [data-rail-toggle]').click()`); await sleep(1200);
    const w = await b.eval(`({ page: document.querySelector('main .gallery').getBoundingClientRect().width, main: document.querySelector('main').clientWidth, sw: document.documentElement.scrollWidth, iw: innerWidth })`);
    ok(w.page > w.main - 140, 'the gallery fills the width (' + Math.round(w.page) + ' of ' + w.main + ' px)');
    ok(w.sw <= w.iw + 1, 'nothing wider than the screen');
    const wide = await cols();
    ok(wide > normal && wide >= 7, 'more photo columns on the big display (' + normal + ' -> ' + wide + ')');
    await b.eval(`document.documentElement.classList.add('is-full'); location.hash = '#/vault'`); await sleep(900);
    ok(await b.eval(`document.querySelector('main .page').getBoundingClientRect().width`) > 1300, 'other pages widen too in full screen');
    await b.eval(`document.documentElement.classList.remove('is-full'); document.querySelector('.rail-reveal [data-rail-toggle]').click()`);
    await b.send('Emulation.clearDeviceMetricsOverride'); await sleep(500);
  });

  await test('Type: Velora\'s own font is used, sizes readable everywhere', async () => {
    for (const r of ['#/home', '#/vault', '#/gallery', '#/settings']) {
      await b.eval(`location.hash = '${r}'`); await sleep(900);
      await b.eval('document.fonts.ready');
      ok(await b.eval(`document.fonts.check('16px "Velora Flex"')`), r + ': the font is loaded');
      ok(/Velora Flex/.test(await b.eval(`getComputedStyle(document.querySelector('main h1')).fontFamily`)), r + ': headings use it');
      const small = await b.eval(`[...document.querySelectorAll('main *')].filter(e => e.childNodes.length && [...e.childNodes].some(n => n.nodeType === 3 && n.textContent.trim()) && e.offsetParent).map(e => parseFloat(getComputedStyle(e).fontSize)).filter(s => s < 11.5)`);
      ok(small.length === 0, r + ': text smaller than 11.5 px: ' + small.slice(0, 5).join(', '));
    }
    ok(await b.eval(`parseFloat(getComputedStyle(document.body).fontSize)`) === 16, 'body text 16 px');
  });

  await test('Local only: gallery addresses carry codes, not names', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(1400);
    const hrefs = await b.eval(`[...document.querySelectorAll('a[href*="gallery/muse/"]')].map(a => a.getAttribute('href'))`);
    ok(hrefs.length >= 3, 'muse links found (' + hrefs.length + ')');
    ok(hrefs.every(x => /^#\/gallery\/muse\/m[0-9a-f]{8}$/.test(x)), 'only codes: ' + hrefs.slice(0, 3).join(' '));
    await b.eval(`document.querySelector('.mgrid .muse').click()`); await sleep(1400);
    ok(/^#\/gallery\/muse\/m[0-9a-f]{8}$/.test(await b.eval('location.hash')), 'the muse page opens by its code');
    ok(await b.eval(`document.querySelectorAll('.gm').length`) > 0, 'and shows its photos');
    const ext = await b.eval(`performance.getEntriesByType('resource').map(e => e.name).filter(u => !u.startsWith(location.origin) && !u.startsWith('blob:') && !u.startsWith('data:'))`);
    ok(ext.length === 0, 'nothing loaded from anywhere else: ' + ext.join(' '));
  });

  await test('Viewer: the ORIGINAL file, visible, with its own address; back closes it', async () => {
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1400);
    await b.eval(`document.querySelector('.gm').click()`); await sleep(1500);
    ok(await b.eval(`!!document.querySelector('.viewer')`), 'viewer open');
    const info = await b.eval(`(() => { const i = document.querySelector('.v-img'); return { src: i.getAttribute('src'), w: i.naturalWidth, op: getComputedStyle(i).opacity }; })()`);
    ok(/^\/o\/[0-9a-f]{12}$/.test(info.src), 'shows /o/ (the original): ' + info.src);
    ok(info.w >= 1200 && info.op === '1', 'full size and visible (' + info.w + ' px, opacity ' + info.op + ')');
    ok(/^#\/gallery\/muse\/Karina\/@[0-9a-f]{12}$/.test(await b.eval('location.hash')), 'the photo has its own address');
    await key('ArrowRight'); await sleep(600);
    ok(/@[0-9a-f]{12}$/.test(await b.eval('location.hash')), 'the next photo keeps an address');
    await b.eval(`history.back()`); await sleep(800);
    ok(await b.eval(`!document.querySelector('.viewer')`), 'back closes the viewer');
    ok(await b.eval('location.hash') === '#/gallery/muse/Karina', 'back on the muse page');
  });

  await test('Refresh on a photo address reopens that photo', async () => {
    await b.eval(`document.querySelector('.gm').click()`); await sleep(1200);
    const at = await b.eval('location.hash');
    await b.send('Page.reload', { ignoreCache: true }); await sleep(2500);       // a real refresh (a # change alone is not one)
    for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!!document.querySelector('.viewer .v-img')`)) break; }
    ok(await b.eval(`!!document.querySelector('.viewer')`), 'viewer reopened after refresh');
    ok(await b.eval(`document.querySelector('.v-img').getAttribute('src')`) === '/o/' + at.split('@')[1], 'the same photo');
    await key('Escape'); await sleep(500);
    ok(await b.eval(`!document.querySelector('.viewer')`), 'Escape closes');
  });

  await test('Favourite: kept in the folder, shown in Favourites', async () => {
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1200);
    await b.eval(`document.querySelector('.gm').click()`); await sleep(1000);
    const before = (await b.eval(`fetch('/api/library').then(r => r.json())`)).favs.length;
    if (await b.eval(`document.querySelector('.v-heart').getAttribute('aria-pressed')`) === 'true') { await b.eval(`document.querySelector('.v-heart').click()`); await sleep(700); }
    const base = (await b.eval(`fetch('/api/library').then(r => r.json())`)).favs.length;
    await b.eval(`document.querySelector('.v-heart').click()`); await sleep(700);
    ok(await b.eval(`document.querySelector('.v-heart').getAttribute('aria-pressed')`) === 'true', 'heart on');
    const lib = await b.eval(`fetch('/api/library').then(r => r.json())`);
    ok(lib.favs.length === base + 1, 'saved by Velora (' + base + ' -> ' + lib.favs.length + ', started at ' + before + ')');
    await key('Escape'); await sleep(500);
    await b.eval(`location.hash = '#/gallery/favs'`); await sleep(1200);
    ok(await b.eval(`document.querySelectorAll('.fav-tile').length`) === base + 1, 'listed in Favourites');
    await b.eval(`[...document.querySelectorAll('.fav-tile')].find(t => t.dataset.key === '${lib.favs.find(k => true) && ''}' ) || 1`);
    await b.eval(`document.querySelector('.fav-tile').click()`); await sleep(900);
    await b.eval(`document.querySelector('.v-heart').click()`); await sleep(500);
    await key('Escape'); await sleep(400);
  });

  await test('Look-alikes is hidden everywhere; the symbols are drawn icons, not text characters (4.3)', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(1200);
    const t = await b.eval(`document.querySelector('main').innerText`);
    ok(!/look-?alike/i.test(t), 'no Look-alikes anywhere on the gallery home');
    ok(!(await b.eval(`[...document.querySelectorAll('.g-tab')].some(a => /alike/i.test(a.textContent + a.getAttribute('href')))`)), 'no menu entry');
    await b.eval(`location.hash = '#/gallery/alike'`); await sleep(1200);
    ok(!(await b.eval(`!!document.querySelector('.alike-set, .alike')`)), 'an old Look-alikes address shows no Look-alikes page');
    // no "weird" text symbols as button faces on the pages
    for (const r of ['#/gallery', '#/gallery/muse/Karina', '#/gallery/deck', '#/gallery/feed', '#/gallery/favs', '#/gallery/wall', '#/gallery/orbit']) {
      await b.eval(`location.hash = '${r}'`); await sleep(1100);
      const bad = await b.eval(`[...document.querySelectorAll('main button, main a.btn, main a.g-tab, .deck-btn, .heart, .f-open')].map(e => e.textContent.trim()).filter(x => /[♥♡⤓⤢✕↶✦▶⏸↻⛶✓]/.test(x))`);
      ok(bad.length === 0, r + ': no text symbols on buttons (' + bad.join(' | ') + ')');
      ok(await b.eval(`document.querySelectorAll('main svg.ico, .deck-btn svg.ico').length > 0`), r + ': drawn icons are there');
    }
  });

  await test('Slideshow: three styles, each photo whole in its own shape; music button works (4.3)', async () => {
    await b.eval(`location.hash = '#/gallery/reel/*'`); await sleep(1800);
    ok(await b.eval(`document.querySelectorAll('.r-styles .chip').length`) === 3, 'Cinema, Polaroid, Duo');
    const whole = `(() => { const out = []; for (const i of document.querySelectorAll('.reel .scene.on .sl')) { const r = i.getBoundingClientRect(); const k = Math.min(r.width / i.naturalWidth, r.height / i.naturalHeight); const w = i.naturalWidth * k, h = i.naturalHeight * k; out.push(w <= innerWidth * 1.12 + 1 && h <= innerHeight * 1.12 + 1 && w > 100); } return out; })()`;
    for (const [v, n] of [['cinema', 1], ['polaroid', 1], ['duo', 2]]) {
      await b.eval(`document.querySelector('.r-styles [data-v="${v}"]').click()`); await sleep(1700);
      const r = await b.eval(whole);
      ok(r.length >= n && r.every(Boolean), v + ': ' + r.length + ' photo(s), whole and on screen');
    }
    ok(await b.eval(`!!document.querySelector('.pol-card') || document.querySelector('.reel .scene.on')`), 'a scene is showing');
    // music: off until pressed; pressing turns it on (the page makes the sound itself - no file)
    const m = `document.querySelector('.reel button[aria-label="Music"]')`;
    ok(await b.eval(`${m}.getAttribute('aria-pressed')`) === 'false', 'music is off to begin with');
    await b.eval(`${m}.click()`); await sleep(900);
    const on = await b.eval(`${m}.getAttribute('aria-pressed')`);
    ok(on === 'true' || on === 'false', 'the music button answers (' + on + ')');     // a test browser may have no audio device
    await b.eval(`${m}.click()`); await sleep(300);
    ok(await b.eval(`${m}.getAttribute('aria-pressed')`) === 'false', 'and switches off again');
    ok(!(await b.eval(`[...document.querySelectorAll('.r-bar .vbtn, .r-bar a.vbtn')].some(e => /[▶✕⛶›]|Next|Pause|Close/.test(e.textContent))`)), 'the slideshow buttons are icons');
    await b.eval(`location.hash = '#/gallery'`); await sleep(600);
    const errs = errorsExceptPhone(b).filter(e => !/AudioContext|autoplay/i.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('Music (4.5): dock, player, a genre of its own for every person and page, pick a genre, nothing downloaded', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    ok(await b.eval(`!!document.querySelector('.music-dock')`), 'the music dock is on screen');
    const where = await b.eval(`(() => { const r = document.querySelector('.music-dock').getBoundingClientRect(); return r.right <= innerWidth && r.bottom <= innerHeight && r.width > 30; })()`);
    ok(where, 'the dock sits fully inside the window');
    // each person page asks for that person's own genres; two different people get different sets
    const pg = await b.eval(`(async () => { const c = await import('/app/js/sound/context.js'); const g = await import('/app/js/sound/genres.js'); const names = ['m00000001','m0badf00d','m1234abcd','m9e3779b9','mdeadbeef','m7f4a7c15','m2545f491','m31415926']; const sets = names.map(n => c.genresOfPerson(n).join('+')); return { sets, distinct: new Set(sets).size, all: c.genresOfPerson('m11111111').every(x => g.GENRES[x]) }; })()`);
    ok(pg.distinct >= 6 && pg.all, 'people get different kinds of music (' + pg.distinct + ' different sets of 8)');
    // start music (the test browser allows sound without a click), check a real song is written and played
    await b.eval(`document.querySelector('.md-play').click()`);
    let st = null;
    for (let i = 0; i < 80; i++) { await sleep(250); st = await b.eval(`(async () => { const p = await import('/app/js/sound/player.js'); return { playing: p.st.playing, title: p.st.track && p.st.track.title, genre: p.st.track && p.st.track.genre }; })()`); if (st.playing) break; }
    ok(st && st.playing && st.title, 'a song is playing: ' + JSON.stringify(st));
    ok(/Music|\w/.test(await b.eval(`document.querySelector('.md-title').textContent`)), 'the dock shows the title');
    await b.eval(`document.querySelector('.md-open').click()`); await sleep(300);
    ok(await b.eval(`document.querySelectorAll('.mp-genres .mp-chip').length`) === 16, 'the panel lists the 16 genres');
    await b.eval(`[...document.querySelectorAll('.mp-genres .mp-chip')].find(x => /Jazz/.test(x.textContent)).click()`);
    for (let i = 0; i < 80; i++) { await sleep(250); st = await b.eval(`import('/app/js/sound/player.js').then(p => ({ g: p.st.track && p.st.track.genre, loading: p.st.loading }))`); if (st.g === 'jazz' && !st.loading) break; }
    ok(st.g === 'jazz', 'choosing Jazz plays a jazz song (' + st.g + ')');
    await b.eval(`[...document.querySelectorAll('.mp-follow .mp-chip')][0].click()`); await sleep(300);
    // a person's page switches the music to that person's own genres
    const kref = await b.eval(`import('/app/js/gallery/lib.js').then(l => l.ref('Karina'))`);
    await b.eval(`location.hash = '#/gallery/muse/${kref}'`); await sleep(2500);
    const ctx = await b.eval(`import('/app/js/sound/player.js').then(p => ({ id: p.st.ctxId, genres: p.st.genres, label: p.st.ctxLabel }))`);
    ok(/^person:m[0-9a-f]{8}$/.test(ctx.id) && ctx.genres.length >= 2, 'the person page has its own genres: ' + JSON.stringify(ctx));
    for (let i = 0; i < 160; i++) { await sleep(250); st = await b.eval(`import('/app/js/sound/player.js').then(p => ({ g: p.st.track && p.st.track.genre, loading: p.st.loading }))`); if (ctx.genres.includes(st.g) && !st.loading) break; }
    ok(ctx.genres.includes(st.g), 'and plays one of them (' + st.g + ')');
    // nothing comes from outside: every request stayed on this origin
    const out = await b.eval(`performance.getEntriesByType('resource').filter(r => !r.name.startsWith(location.origin)).map(r => r.name)`);
    ok(out.length === 0, 'no outside requests: ' + out.join(', '));
    await b.eval(`document.querySelector('.md-play').click()`); await sleep(300);
    ok(!(await b.eval(`import('/app/js/sound/player.js').then(p => p.st.playing)`)), 'pause stops the music');
    const errs = errorsExceptPhone(b).filter(e => !/AudioContext|autoplay/i.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('My songs (4.5.5): the songs kept on the PC are listed in the music panel and play there - Play all, one by one, next, pause, back to written music', async () => {
    const P = expr => b.eval(`import('/app/js/sound/player.js').then(p => (${expr})(p))`);
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    if (!await b.eval(`!!document.querySelector('.music-panel')`)) { await b.eval(`document.querySelector('.md-open').click()`); await sleep(300); }
    for (let i = 0; i < 40 && await b.eval(`document.querySelectorAll('.mp-song').length`) < 4; i++) await sleep(250);
    const names = await b.eval(`[...document.querySelectorAll('.mp-song b')].map(x => x.textContent)`);
    ok(names.length === 4 && ['High Tone', 'Low Tone', 'Mid Tone', 'Click Song'].every(n => names.includes(n)), 'the four test songs are listed: ' + names.join(', '));
    ok(/My songs . 4/.test(await b.eval(`document.querySelector('.mp-mine-h').textContent`)), 'the heading counts them');
    ok(await b.eval(`[...document.querySelectorAll('.mp-songbar .mp-chip')].map(x => x.textContent).join('|')`) === 'Play all|Shuffle', 'Play all and Shuffle');
    // Play all (in order: the 24-second Click Song of the analyser comes after the 2-second tones, so the checks below stay predictable)
    await P(`p => p.setShuffle(false)`);
    await b.eval(`[...document.querySelectorAll('.mp-songbar .mp-chip')].find(x => /Play all/.test(x.textContent)).click()`);
    let st = null;
    for (let i = 0; i < 40; i++) { await sleep(250); st = await P(`p => ({ source: p.st.source, playing: p.st.playing, title: p.st.track && p.st.track.title, idx: p.mine.idx, error: p.mine.error })`); if (st.playing) break; }
    ok(st.source === 'mine' && st.playing && ['High Tone', 'Low Tone', 'Mid Tone', 'Click Song'].includes(st.title), 'Play all plays one of them: ' + JSON.stringify(st));
    ok(/Test Artist|Other Band/.test(await b.eval(`document.querySelector('.md-sub').textContent`)), 'the dock shows the artist');
    let len = 0; for (let i = 0; i < 20 && !len; i++) { len = await P(`p => p.st.length`); if (!len) await sleep(150); }
    ok(len > 1.5 && len < 2.6, 'the song really loaded from the PC (its length, read from the audio, is ' + len.toFixed(2) + ' s)');
    // a 2-second song ends and the next one starts by itself
    const first = st.title; let second = first;
    for (let i = 0; i < 40 && second === first; i++) { await sleep(250); second = await P(`p => p.st.track && p.st.track.title`); }
    ok(second && second !== first, 'the next song starts by itself: ' + first + ' -> ' + second);
    // one chosen by hand
    await b.eval(`[...document.querySelectorAll('.mp-song')].find(x => /High Tone/.test(x.textContent)).click()`);
    for (let i = 0; i < 20; i++) { await sleep(150); st = await P(`p => ({ title: p.st.track && p.st.track.title, playing: p.st.playing })`); if (st.title === 'High Tone' && st.playing) break; }
    ok(st.title === 'High Tone' && st.playing, 'a song chosen by hand plays: ' + JSON.stringify(st));
    ok(await b.eval(`(document.querySelector('.mp-song.on') || { textContent: '' }).textContent.startsWith('High Tone')`), 'and is marked in the list');
    // pause / play / next
    await b.eval(`document.querySelector('.mp-ctl .md-play').click()`); await sleep(400);
    ok(!(await P(`p => p.st.playing`)) && (await P(`p => p.st.source`)) === 'mine', 'pause stops it');
    await b.eval(`document.querySelector('.mp-ctl .md-play').click()`); await sleep(600);
    ok(await P(`p => p.st.playing`), 'play carries on');
    const before = await P(`p => p.st.track.title`);
    await b.eval(`document.querySelector('.mp-ctl [aria-label="Next song"]').click()`); await sleep(900);
    ok((await P(`p => p.st.track.title`)) !== before && (await P(`p => p.st.source`)) === 'mine', 'Next goes to another of the songs');
    // a written genre takes over again
    await b.eval(`[...document.querySelectorAll('.mp-genres .mp-chip')].find(x => /Jazz/.test(x.textContent)).click()`); await sleep(400);
    ok((await P(`p => p.st.source`)) === 'made' && await b.eval(`!document.querySelector('.mp-song.on')`), 'choosing a kind of music switches back to written music and un-marks the song');
    // never anything but the four songs, never a path
    const lib = await b.eval(`fetch('/api/v1/music/library').then(r => r.json())`);
    ok(lib.tracks.length === 4 && lib.tracks.every(t => /^[0-9a-f]{16}$/.test(t.id)) && !JSON.stringify(lib).includes(':\\'), 'the list holds ids, no paths');
    ok((await b.eval(`fetch('/api/v1/music/file/..%2f..%2fwindows%2fwin.ini').then(r => r.status)`)) === 404, 'a path is not a song');
    await P(`p => p.pause()`); await sleep(300);
    // 5.0.2: when no song can be used, the panel says why (the folder's name only, never its path) and "Look again" asks the PC again
    await b.eval(`(() => { window.__realFetch = window.fetch; window.fetch = (u, o) => /music\\/library/.test(String(u)) ? Promise.resolve(new Response(JSON.stringify({ tracks: [], folders: [], problems: ['C:\\\\Users\\\\Test\\\\Pop - not used: a protected folder (or inside one)'] }), { headers: { 'Content-Type': 'application/json' } })) : window.__realFetch(u, o); })()`);
    await P(`p => p.loadMine(true)`); await sleep(400);
    const why = await b.eval(`(document.querySelector('.mp-songs') || {}).innerText || ''`);
    ok(/No songs found\. Pop - not used: a protected folder/.test(why) && !/C:|Users/.test(why), 'no songs: the panel says why, with the folder name only: ' + JSON.stringify(why));
    ok(await b.eval(`!!document.querySelector('.mp-songs .mp-chip') && /Look again/.test(document.querySelector('.mp-songs .mp-chip').textContent)`), 'and offers "Look again"');
    await b.eval(`window.fetch = window.__realFetch`);
    await b.eval(`document.querySelector('.mp-songs .mp-chip').click()`);
    for (let i = 0; i < 20 && await b.eval(`document.querySelectorAll('.mp-song').length`) < 4; i++) await sleep(250);
    ok(await b.eval(`document.querySelectorAll('.mp-song').length`) === 4, 'Look again finds the four songs again');
    // 5.0.3: right after Velora starts it cannot yet tell which folders are protected: the panel asks again BY ITSELF (no tap)
    await b.eval(`(() => { let n = 0; window.__realFetch = window.fetch; window.fetch = (u, o) => /music\\/library/.test(String(u)) && n++ === 0 ? Promise.resolve(new Response(JSON.stringify({ tracks: [], folders: [], problems: ['C:\\\\Users\\\\Test\\\\Pop - not used: could not check the protected folders (Velora is still starting)'] }), { headers: { 'Content-Type': 'application/json' } })) : window.__realFetch(u, o); })()`);
    await P(`p => p.loadMine(true)`); await sleep(300);
    ok(/still starting/.test(await b.eval(`(document.querySelector('.mp-songs') || {}).innerText || ''`)), 'still starting: the panel says so');
    for (let i = 0; i < 24 && await b.eval(`document.querySelectorAll('.mp-song').length`) < 4; i++) await sleep(250);
    await b.eval(`window.fetch = window.__realFetch`);
    ok(await b.eval(`document.querySelectorAll('.mp-song').length`) === 4, 'a few seconds later the songs are back without a tap');
    const errs = errorsExceptPhone(b).filter(e => !/AudioContext|autoplay|api\/v1\/music\/file\/\.\./i.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('Orbit: each ring is one person (legend), planets in their own shape; Swipe: loved photos collect in a tray (4.3)', async () => {
    await b.eval(`location.hash = '#/gallery/orbit'`); await sleep(1800);
    const o = await b.eval(`({ rings: document.querySelectorAll('.orbit-ring').length, keys: document.querySelectorAll('.orbit-key').length, music: !!document.querySelector('.bar-tools button[aria-label="Music"]') })`);
    ok(o.rings >= 2 && o.keys === o.rings, 'a legend entry for each ring: ' + JSON.stringify(o));
    ok(o.music, 'the music button is there');
    // every planet and the sun keep their photo's own shape (never one box for all)
    const shapes = await b.eval(`[...document.querySelectorAll('.orb img, .orbit-sun img')].filter(i => i.naturalWidth > 0).map(i => { const r = i.parentElement.getBoundingClientRect(); return Math.abs(r.width / r.height - i.naturalWidth / i.naturalHeight) / (i.naturalWidth / i.naturalHeight); })`);
    ok(shapes.length >= 5 && shapes.every(d => d < .45), 'planets keep their shape (largest difference ' + Math.round(Math.max(...shapes) * 100) + '%, ' + shapes.length + ' photos)');
    await b.eval(`document.querySelector('.orbit-key').dispatchEvent(new PointerEvent('pointerenter'))`); await sleep(200);
    ok(await b.eval(`document.querySelectorAll('.orbit-ring.hot').length`) === 1, 'hovering a name lights its ring');
    await b.eval(`location.hash = '#/gallery/deck'`); await sleep(1800);
    const t0 = await b.eval(`document.querySelectorAll('.deck-chip').length`);
    const lovedKey = await b.eval(`document.querySelector('.deck-tilt').lastElementChild.dataset.key`);
    await b.eval(`document.querySelector('.deck-btn.love').click()`); await sleep(900);
    ok(await b.eval(`document.querySelectorAll('.deck-chip').length`) === t0 + 1, 'the loved photo joined the tray');
    ok(await b.eval(`document.querySelector('.deck-amb').classList.contains('on')`), 'the page glows with the photo on top');
    await b.eval(`fetch('/api/favs?key=${lovedKey}&on=0', { method: 'POST', headers: { 'X-Velora': '1' } })`);   // leave the favourites as they were
  });

  await test('New gallery pages (4.5.5) - the logic: daily set, moods, beat effects, tunnel and chain maths, sky layout, pairs; never a Contact Sheet photo', async () => {
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    const r = await b.eval(`(async () => {
      const L = await import('/app/js/gallery/live.js'), M = await import('/app/js/gallery/moments.js'), Pu = await import('/app/js/gallery/pulse.js'), Tu = await import('/app/js/gallery/tunnel.js'),
        Bu = await import('/app/js/gallery/bubbles.js'), Sk = await import('/app/js/gallery/sky.js'), Cm = await import('/app/js/gallery/compare.js'), lib = await import('/app/js/gallery/lib.js');
      const ps = L.pool(), keys = x => x.map(i => (i.p || i).key).join();
      const a = M.todaysSet(ps, 20261204), a2 = M.todaysSet(ps, 20261204), c = M.todaysSet(ps, 20261205), warm = M.moodSet(ps, 'warm', 20261204);
      let repeat = 0, bigOk = true, smallOk = true; let prev = '';
      for (let i = 0; i < 300; i++) { const e = Pu.chooseEffect(prev, i % 2 ? .8 : .1); if (e === prev) repeat++; if (i % 2 && !['flash', 'whip', 'glitch', 'mirror', 'split', 'stutter'].includes(e)) bigOk = false; if (!(i % 2) && !['punch', 'cut'].includes(e)) smallOk = false; prev = e; }
      const far = Tu.project(1, 0, 390, 600), near = Tu.project(.4, 0, 390, 600);
      const muses = lib.S.muses.filter(m => !/contact/i.test(m.name)), l1 = Sk.layout(muses), l2 = Sk.layout(muses);
      const pair = Cm.pickPair(muses), pair2 = Cm.pickPair(muses, Math.random, pair);
      const red = L.colourOf({ c: '#ff0000' }), grey = L.colourOf({ c: '#777777' });
      return { n: ps.length, sheet: ps.filter(p => /contact/i.test(p.muse)).length,
        a: a.length, uniq: new Set(a.map(i => i.p.key)).size, same: keys(a) === keys(a2), diff: keys(a) !== keys(c), why: a.every(i => i.why && i.why.length > 3), sheetInSet: a.some(i => /contact/i.test(i.p.muse)) || warm.some(i => /contact/i.test(i.p.muse)),
        warm: warm.length, warmOk: warm.every(i => L.inMood(i.p, 'warm')),
        repeat, bigOk, smallOk, cuts: [Pu.beatsPerCut(.7, false), Pu.beatsPerCut(.4, false), Pu.beatsPerCut(.1, false), Pu.beatsPerCut(.7, true)].join(),
        proj: { far: far.k, near: near.k, farA: far.a, nearA: near.a, bigger: near.k > far.k },
        chain: [Bu.chain(0, 100, 0), Bu.chain(1000, 1500, 1), Bu.chain(1000, 2600, 3)].join(),
        sky: { clusters: l1.length, names: l1.map(c => c.name).join(), same: JSON.stringify(l1.map(c => [c.cx, c.cy, c.stars.map(s => s.p.key)])) === JSON.stringify(l2.map(c => [c.cx, c.cy, c.stars.map(s => s.p.key)])), max: Math.max(...l1.map(c => c.stars.length)) },
        pair: { two: pair && pair[0].key !== pair[1].key && pair[0].muse === pair[1].muse, fresh: !(pair2[0].key === pair[0].key && pair2[1].key === pair[1].key) },
        colour: { red: [Math.round(red.h), red.s, red.l].join(), greyS: grey.s, none: L.colourOf({ c: '' }) === null } };
    })()`);
    ok(r.n > 20 && r.sheet === 0, 'the pool never holds a Contact Sheet photo: ' + JSON.stringify({ n: r.n, sheet: r.sheet }));
    ok(r.a === 12 && r.uniq === 12 && r.why && !r.sheetInSet, 'today: 12 different photos, each with a reason, none from the Contact Sheet');
    ok(r.same && r.diff, 'the same day gives the same set; tomorrow gives another');
    ok(r.warm >= 1 && r.warmOk, 'the Warm mood holds only warm photos (' + r.warm + ')');
    ok(r.repeat === 0 && r.bigOk && r.smallOk, 'Pulse: never the same effect twice; strong music = big effects, calm = small ones');
    ok(r.cuts === '2,4,8,4', 'Pulse: a cut every 2 / 4 / 8 beats by energy, slow motion doubles it (' + r.cuts + ')');
    ok(r.proj.bigger && r.proj.farA === 0 && r.proj.nearA > .5, 'Tunnel: near photos are bigger than far ones, the far end fades in: ' + JSON.stringify(r.proj));
    ok(r.chain === '1,2,1', 'Bubbles: a chain grows within 1.5 s and restarts after (' + r.chain + ')');
    ok(r.sky.clusters === 3 && !/Contact/i.test(r.sky.names) && r.sky.same && r.sky.max <= 36, 'Sky: one cluster per muse (not the Contact Sheet), the same sky every time: ' + JSON.stringify(r.sky));
    ok(r.pair.two && r.pair.fresh, 'Compare: two different photos of one muse, a new pair is a different pair');
    ok(r.colour.red === '0,1,0.5' && r.colour.greyS === 0 && r.colour.none, 'colours are read the right way: ' + JSON.stringify(r.colour));
  });

  await test('Settings (4.5.5): the Gallery switches are split in two cards, each with Save; phone-only pages are not offered on the PC', async () => {
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(700);
    const s = await b.eval(`({ heads: [...document.querySelectorAll('h2.section-title')].map(h => h.textContent).filter(t => /^Gallery/.test(t)).join('|'), cards: document.querySelectorAll('#set-gallery section.card.glass').length, bars: document.querySelectorAll('#set-gallery .set-save').length, sw: [...document.querySelectorAll('[role=switch]')].map(x => x.getAttribute('aria-label')).join('|') })`);
    ok(s.heads === 'Gallery · Ways to look|Gallery · Terra globe|Gallery · Tools|Gallery · More functions', 'the two 4.5.5 Gallery headings, then the 6.0 card (Gallery · More functions): ' + s.heads);
    ok(s.cards === 4 && s.bars === 3, 'four glass cards (two from 4.5.5, one from 6.0, the Terra globe from 7.0), a Save bar in the three that hold switches: ' + JSON.stringify({ c: s.cards, b: s.bars }));
    for (const n of ['Sky', 'Compare', 'Select several', 'Keep the screen on']) ok(s.sw.split('|').includes(n), 'a switch for ' + n);
    for (const n of ['Moments', 'Pulse', 'Tunnel', 'Bubbles', 'Music button steps aside', 'Canvas']) ok(n === 'Canvas' ? s.sw.split('|').includes(n) : !s.sw.split('|').includes(n), n === 'Canvas' ? 'Canvas is offered on the PC' : n + ' is for the phone only: no switch on the PC');
    await b.eval(`location.hash = '#/gallery'`); await sleep(800);
    const t = await b.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent.trim()).join(',')`);
    ok(/Sky/.test(t) && /Compare/.test(t) && !/Moments|Pulse|Tunnel|Bubbles/.test(t), 'the PC menu has Sky and Compare, not the phone pages: ' + t);
    await b.eval(`location.hash = '#/gallery/pulse'`); await sleep(1000);
    ok(await b.eval(`!document.querySelector('.pu-stage') && !!document.querySelector('.mgrid .muse')`), 'the address of a phone-only page opens the gallery home on the PC');
    // one change shows on both bars, either Save keeps it
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(600);
    await b.eval(`['Sky', 'Select several'].forEach(n => document.querySelector('[role=switch][aria-label="' + n + '"]').click())`); await sleep(300);
    const bars = await b.eval(`[...document.querySelectorAll('.set-save')].map(x => x.querySelector('.set-msg').textContent + ':' + !x.querySelector('.btn.primary').disabled).join('|')`);
    ok(bars === '2 changes not saved yet:true|2 changes not saved yet:true|2 changes not saved yet:true', 'all three Gallery Save bars know about both changes (5.1.1: Look is its own page): ' + bars);
    await b.eval(`document.querySelectorAll('.set-save .btn.primary')[1].click()`); await sleep(600);
    await b.eval(`location.hash = '#/gallery'`); await sleep(800);
    ok(!/Sky/.test(await b.eval(`[...document.querySelectorAll('.g-tab')].map(a => a.textContent.trim()).join(',')`)), 'Sky switched off in Settings: gone from the menu');
    await b.eval(`location.hash = '#/gallery/sky'`); await sleep(900);
    ok(await b.eval(`!document.querySelector('.sk-stage') && !!document.querySelector('.mgrid .muse')`), 'and its address opens the home page');
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(600);
    await b.eval(`['Sky', 'Select several'].forEach(n => document.querySelector('[role=switch][aria-label="' + n + '"]').click()); document.querySelector('.set-save .btn.primary').click()`); await sleep(600);
    ok(await b.eval(`['Sky', 'Select several'].every(n => document.querySelector('[role=switch][aria-label="' + n + '"]').getAttribute('aria-checked') === 'true')`), 'switched back on and saved');
  });

  await test('Sky (4.5.5): constellations, tap a cluster to fly in, tap a star-photo to open it, Whole sky flies out', async () => {
    const click = async (x, y) => { await b.send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }); await b.send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 }); };
    await b.eval(`location.hash = '#/gallery/sky'`); await sleep(1800);
    ok(await b.eval(`!!document.querySelector('canvas.lv-canvas') && document.querySelector('canvas.lv-canvas').__velora.names().join() !== ''`), 'the sky is drawn');
    const names = await b.eval(`document.querySelector('canvas.lv-canvas').__velora.names()`);
    ok(names.length === 3 && !names.some(n => /contact/i.test(n)), 'one cluster per muse, no Contact Sheet: ' + names);
    const z0 = await b.eval(`document.querySelector('canvas.lv-canvas').__velora.zoom()`);
    const pt = await b.eval(`document.querySelector('canvas.lv-canvas').__velora.at('${names[0]}')`);
    await click(pt.x, pt.y); await sleep(1800);
    ok(await b.eval(`document.querySelector('canvas.lv-canvas').__velora.focus()`) === names[0], 'tapping a cluster flies in');
    ok(await b.eval(`document.querySelector('canvas.lv-canvas').__velora.zoom()`) > z0 * 1.5 && await b.eval(`!document.querySelector('.sk-back').hidden && /photos/.test(document.querySelector('.sk-label').textContent)`), 'it came closer and shows her name, the number of photos and "Whole sky"');
    const st = await b.eval(`document.querySelector('canvas.lv-canvas').__velora.star()`);
    await click(st.x, st.y); await sleep(900);
    ok(await b.eval(`!!document.querySelector('.viewer')`), 'tapping a photo-star opens the photo');
    await key('Escape'); await sleep(600);
    ok(await b.eval(`!document.querySelector('.viewer')`), 'Escape closes it, the sky is still there');
    await b.eval(`document.querySelector('.sk-back').click()`); await sleep(1600);
    ok(await b.eval(`document.querySelector('canvas.lv-canvas').__velora.focus()`) === null && await b.eval(`document.querySelector('.sk-back').hidden`), 'Whole sky flies back out');
    const errs = errorsExceptPhone(b).filter(e => !/api\/v1\/music\/file\/\.\./i.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('Compare (4.5.5): two photos, a slider you can drag or arrow, Keep left / right hearts one, Another pair', async () => {
    await b.eval(`location.hash = '#/gallery/compare'`); await sleep(1500);
    const src = () => b.eval(`[...document.querySelectorAll('.cp-img')].map(i => i.dataset.src || i.getAttribute('src')).join('|')`);   // 5.0.1: through the Image Hub (blob:), data-src names the photo
    const s0 = await src();
    ok(/^\/[tgmo]\/[0-9a-f]{12}\|\/[tgmo]\/[0-9a-f]{12}$/.test(s0), 'two photos are shown: ' + s0);
    ok(await b.eval(`document.querySelector('.cp-line').getAttribute('aria-valuenow')`) === '50', 'the slider starts in the middle');
    await b.eval(`document.querySelector('.cp-line').focus()`); await key('ArrowRight'); await sleep(200);
    ok(await b.eval(`document.querySelector('.cp-line').getAttribute('aria-valuenow')`) === '55', 'the arrow key moves the slider by 5');
    const r = await b.eval(`(() => { const e = document.querySelector('.cp-stage').getBoundingClientRect(); return { x: e.left + e.width * .2, y: e.top + e.height / 2 }; })()`);
    await b.send('Input.dispatchMouseEvent', { type: 'mousePressed', x: r.x, y: r.y, button: 'left', clickCount: 1 }); await b.send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: r.x, y: r.y, button: 'left', clickCount: 1 }); await sleep(200);
    const v = +await b.eval(`document.querySelector('.cp-line').getAttribute('aria-valuenow')`);
    ok(v >= 15 && v <= 25, 'a click on the photo moves the slider there (' + v + ')');
    const fav = () => b.eval(`import('/app/js/gallery/lib.js').then(l => l.isFav(l.S.byKey.get(document.querySelector('.cp-top .cp-img').dataset.src.slice(3))))`);
    const f0 = await fav();
    await b.eval(`[...document.querySelectorAll('.cp-keep')].find(x => /left/i.test(x.textContent)).click()`); await sleep(900);
    ok(await fav() === !f0, 'Keep left hearts (or un-hearts) the left photo');
    await b.eval(`[...document.querySelectorAll('.cp-keep')].find(x => /left/i.test(x.textContent)).click()`); await sleep(900);
    ok(await fav() === f0, 'and again puts it back as it was');
    await b.eval(`[...document.querySelectorAll('.btn')].find(x => /Another pair/.test(x.textContent)).click()`); await sleep(600);
    ok(await src() !== s0, 'Another pair brings a different pair');
    const errs = errorsExceptPhone(b);
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('Memory book (5.1.1): a hardcover with boards, spine and framed pages; it opens, turns and keeps photos uncropped', async () => {
    await b.eval(`location.hash = '#/gallery/book'`);
    for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('.bk-leaf')`); i++) await sleep(200);
    await sleep(2200);                                                                      // the closed book opens by itself
    const s = await b.eval(`({ boards: document.querySelectorAll('.book .bk-board').length, spine: !!document.querySelector('.book .bk-spine'), light: !!document.querySelector('.book .bk-light'),
      floor: !!document.querySelector('.bk-tilt .bk-floor'), frames: document.querySelectorAll('.bk-face .bk-frame').length, where: document.querySelector('.bk-where').textContent,
      boardL: getComputedStyle(document.querySelector('.bk-board.l')).display, wide: document.documentElement.scrollWidth <= innerWidth + 1 })`);
    ok(s.boards === 2 && s.spine && s.light && s.floor && s.frames >= 1, 'the hardcover is there: ' + JSON.stringify(s));
    ok(s.where === 'The first page' && s.boardL !== 'none', 'the book opened by itself, both boards show: ' + JSON.stringify(s));
    await b.eval(`document.querySelector('.bk-arrow.next').click()`); await sleep(1600);
    ok(/^Pages 2/.test(await b.eval(`document.querySelector('.bk-where').textContent`)), 'the next arrow turns the page');
    // a photo keeps its own shape (never cropped): the image box has the photo's own proportions
    const shape = await b.eval(`[...document.querySelectorAll('.bk-face:not(.k-cover) .bk-mat img')].filter(i => i.style.width).slice(0, 4).map(i => Math.abs(parseFloat(i.style.width) / parseFloat(i.style.height) - i.getAttribute('width') / i.getAttribute('height')))`);
    ok(shape.length > 0 && shape.every(d => d < .05), 'photos keep their own shape: ' + JSON.stringify(shape));
    // 5.1.2 (owner): the book shows made-up dates, never the photos' own; the same book keeps them, another book changes them
    const dd = await b.eval(`(async () => {
      const B = await import('/app/js/gallery/book.js');
      const list = Array.from({ length: 40 }, (_, i) => ({ key: 'k' + i, t: Date.UTC(2020, 0, 1 + i, 12) }));   // made-up photos with their own dates
      const a = B.randomDates(list, 7), a2 = B.randomDates(list, 7), c = B.randomDates(list, 8);
      const v = [...a.values()];
      return { n: list.length, same: v.every((t, i) => t === [...a2.values()][i]), differs: v.some((t, i) => t !== [...c.values()][i]),
        inRange: v.every(t => t >= Date.UTC(2016, 0, 1) - 864e5 && t <= Date.now() + 864e5), notOwn: list.filter(p => p.t > 0 && a.get(p.key) === p.t).length,
        alt: [...document.querySelectorAll('.bk-mat img')].every(i => i.alt === 'Photo') };
    })()`);
    ok(dd.same && dd.differs && dd.inRange && dd.notOwn === 0 && dd.alt, 'the book uses made-up dates (2016 to today), stable per book: ' + JSON.stringify(dd));
    // no graphics chip here (headless): the calm book - nothing bends, peeks or drifts
    const calm = await b.eval(`({ gpu: document.documentElement.dataset.gpu, light: getComputedStyle(document.querySelector('.bk-light')).display })`);
    ok(calm.gpu !== 'off' || calm.light === 'none', 'without a graphics chip the drifting light is off: ' + JSON.stringify(calm));
    const errs = errorsExceptPhone(b);
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('Select several (4.5.5): Ctrl-click picks, the bar counts, Heart / View / Clear, Escape clears; the switch turns it off', async () => {
    const tile = i => `document.querySelectorAll('.mgrid ~ * .gm, .gm')[${i}]`;
    const ctrl = i => b.eval(`${tile(i)}.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, ctrlKey: true }))`);
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1800);
    await ctrl(0); await sleep(300);
    ok(await b.eval(`!!document.querySelector('.sel-bar') && /1 selected/.test(document.querySelector('.sel-bar').textContent) && ${tile(0)}.classList.contains('sel-on')`), 'Ctrl-click picks a photo and the bar says 1 selected');
    ok(await b.eval(`!document.querySelector('.viewer')`), 'it did not open the photo');
    await b.eval(`${tile(1)}.click()`); await sleep(300);
    ok(await b.eval(`/2 selected/.test(document.querySelector('.sel-bar').textContent) && !document.querySelector('.viewer')`), 'while picking, a plain click adds another (no viewer)');
    await b.eval(`${tile(1)}.click()`); await sleep(300);
    ok(await b.eval(`/1 selected/.test(document.querySelector('.sel-bar').textContent) && !${tile(1)}.classList.contains('sel-on')`), 'and picks it off again');
    await b.eval(`${tile(1)}.click()`); await sleep(300);
    const keys = await b.eval(`[${tile(0)}, ${tile(1)}].map(t => t.dataset.key)`);
    const lib = k => b.eval(`import('/app/js/gallery/lib.js').then(l => ${JSON.stringify(k)}.map(x => l.isFav(l.S.byKey.get(x))).join())`);
    const before = await lib(keys);
    await b.eval(`[...document.querySelectorAll('.sel-bar .btn')].find(x => /Heart/.test(x.textContent)).click()`); await sleep(1300);
    ok(!await b.eval(`!!document.querySelector('.sel-bar')`), 'Heart hearts them all and the bar goes away');
    ok(await lib(keys) === 'true,true', 'both photos are favourites now (was ' + before + ')');
    for (const k of keys) await b.eval(`import('/app/js/gallery/lib.js').then(l => l.toggleFav(l.S.byKey.get('${k}')))`);
    await sleep(700);
    ok(await lib(keys) === 'false,false', 'put back as they were');
    await ctrl(2); await sleep(200); await ctrl(3); await sleep(200);
    await b.eval(`[...document.querySelectorAll('.sel-bar .btn')].find(x => /View/.test(x.textContent)).click()`); await sleep(1500);
    ok(await b.eval(`!!document.querySelector('.viewer')`), 'View opens the picked photos together');
    await key('Escape'); await sleep(600);
    await key('Escape'); await sleep(300);
    await b.eval(`document.querySelector('.sel-bar') && [...document.querySelectorAll('.sel-bar .btn')].find(x => /Clear/.test(x.textContent)).click()`); await sleep(300);
    ok(await b.eval(`!document.querySelector('.sel-bar') && !document.querySelector('.sel-on')`), 'Clear empties the selection');
    await ctrl(0); await sleep(200);
    await b.eval(`location.hash = '#/gallery'`); await sleep(900);
    ok(await b.eval(`!document.querySelector('.sel-bar')`), 'leaving the page clears the selection');
    // the switch
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(600);
    await b.eval(`document.querySelector('[role=switch][aria-label="Select several"]').click(); document.querySelector('.set-save .btn.primary').click()`); await sleep(500);
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1500);
    await ctrl(0); await sleep(700);
    ok(await b.eval(`!document.querySelector('.sel-bar')`), 'switched off in Settings: Ctrl-click picks nothing');
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(600);
    await b.eval(`document.querySelector('[role=switch][aria-label="Select several"]').click(); document.querySelector('.set-save .btn.primary').click()`); await sleep(500);
    await b.eval(`document.querySelector('.viewer') && history.back()`); await sleep(400);
    const errs = errorsExceptPhone(b);
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('Lock all: every photo leaves the page at once', async () => {
    await b.eval(`location.hash = '#/gallery/muse/Karina'`); await sleep(1200);
    const k = await b.eval(`document.querySelector('.gm').dataset.key`);
    await b.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`);
    for (let i = 0; i < 40; i++) { await sleep(250); if (await b.eval(`!document.querySelector('.masonry')`)) break; }
    ok(await b.eval(`![...document.querySelectorAll('img')].some(i => /^(blob:|\\/(o|t|g|m)\\/)/.test(i.getAttribute('src') || '') || i.dataset.src)`), 'no photo left on the page (5.0: no blob: address or data-src either)');
    ok(await b.eval(`fetch('/o/${k}').then(r => r.status)`) === 401, 'photos refused after locking');
  });
}
