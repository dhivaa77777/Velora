// Velora - tests/ui/settings.mjs (5.0 Phase 3): Settings organised by topic on the PC (two panes) - nothing from 4.5.5 lost.
import { sleep } from './cdp.mjs';

export async function settingsTests(b, test, ok, BASE, errorsExceptPhone) {
  await test('5.0 Settings (PC): topics on the left, one topic per page (5.1.1), every 4.5.5 setting still there', async () => {
    await b.eval(`location.hash = '#/settings'`); await sleep(600);
    for (let i = 0; i < 30 && !await b.eval(`!!document.querySelector('.set-nav')`); i++) await sleep(200);
    // 7.0.0: SIX groups (it was twelve topics, taller than the window); a group with several topics shows them as tabs
    const groups = await b.eval(`[...document.querySelectorAll('.set-nav a')].map(a => ({ id: a.dataset.topic, t: a.querySelector('b').textContent }))`);
    ok(groups.map(x => x.t).join('|') === 'Appearance|Gallery|Music|Phone & network|Agents|Security|About', 'the seven groups, in order: ' + groups.map(x => x.t).join('|'));
    const first = await b.eval(`({ h1: document.querySelector('main h1').textContent, n: document.querySelectorAll('.set-pane .set-topic').length, cur: document.querySelector('.set-nav a[aria-current]')?.dataset.topic,
      sticky: getComputedStyle(document.querySelector('.set-nav')).position, wide: document.documentElement.scrollWidth <= innerWidth + 1,
      fits: (() => { const n = document.querySelector('.set-nav'); return n.scrollHeight <= n.clientHeight + 1; })(), tabs: [...document.querySelectorAll('.set-tabs a')].map(a => a.childNodes[0].textContent) })`);
    ok(first.h1 === 'Appearance' && first.n === 1 && first.cur === 'appearance' && first.tabs.join('|') === 'Look|This window', 'Settings opens on its first group, one topic alone: ' + JSON.stringify(first));
    ok(first.sticky === 'sticky' && first.wide, 'the list stays in view, nothing wider than the window');
    ok(first.fits, 'all seven groups fit in the list without scrolling it');
    const rows = [], sw = [];
    const tabsOf = { appearance: ['look', 'device'], gallery: ['gallery', 'folders', 'people'], music: ['music', 'songs'], connect: ['network', 'beam'], agents: ['agents'], security: ['security'], about: ['about', 'policy'] };
    for (const g of groups) {
      await b.eval(`document.querySelector('.set-nav a[data-topic="${g.id}"]').click()`); await sleep(800);
      for (const id of tabsOf[g.id]) {
        if (await b.eval(`!document.querySelector('.set-pane .set-topic') || document.querySelector('.set-pane .set-topic').id !== 'set-${id}'`)) { await b.eval(`document.querySelector('.set-tabs a[data-tab="${id}"]').click()`); await sleep(800); }
        const p = await b.eval(`({ hash: location.hash, ids: [...document.querySelectorAll('.set-pane .set-topic')].map(s => s.id), cur: document.querySelector('.set-nav a[aria-current]')?.dataset.topic,
          tab: document.querySelector('.set-tabs a[aria-current]')?.dataset.tab || '', top: scrollY, navTop: document.querySelector('.set-nav').scrollTop,
          rows: [...document.querySelectorAll('.set-pane .setting .what b, .set-pane dt')].map(e => e.textContent), sw: [...document.querySelectorAll('.set-pane [role=switch]')].map(e => e.getAttribute('aria-label')) })`);
        ok(p.hash === '#/settings/' + id && p.ids.join() === 'set-' + id && p.cur === g.id && (tabsOf[g.id].length === 1 || p.tab === id) && p.top < 4, g.t + ' > ' + id + ': its own page, alone, at the top: ' + JSON.stringify({ hash: p.hash, ids: p.ids, cur: p.cur, tab: p.tab, top: p.top }));
        rows.push(...p.rows); sw.push(...p.sw);
      }
    }
    const need = ['Theme', 'Motion', 'Text size', 'Glacier look', 'Neon look', 'Muses', 'Music for every page', 'Choose the kind of music', 'Lock everything', 'Sign out',
      'Panic key', 'Default auto-lock', 'Lock Windows after 3 wrong passwords', 'Save or restore the kit', 'Version', 'Updates', 'Helper', 'Privacy'];
    const missing = need.filter(n => !rows.includes(n));
    ok(missing.length === 0, 'every 4.5.5 setting is still here (missing: ' + missing.join(', ') + ')');
    ok(['Swipe', 'Feed', 'Timeline', 'Wall', 'Canvas', 'Sky', 'Compare', 'Select several', 'Keep the screen on'].every(n => sw.includes(n)), 'every gallery switch is here');
    ok(!rows.includes('Save battery') && !rows.includes('Shake for a surprise'), 'phone-only rows are not on the PC');
    // an address opens straight at its topic (refresh / back keep it)
    await b.eval(`location.hash = '#/devices'`); await sleep(500);
    await b.eval(`location.hash = '#/settings/about'`); await sleep(1000);
    ok(await b.eval(`document.querySelector('main h1').textContent === 'About' && !!document.getElementById('set-about') && !document.getElementById('set-look') && document.querySelector('.set-tabs a[aria-current]').dataset.tab === 'about'`), 'an address opens its topic alone, on its tab');
    await b.eval(`location.hash = '#/settings/people'`); await sleep(900);
    ok(await b.eval(`document.querySelector('.set-nav a[aria-current]').dataset.topic === 'gallery' && document.querySelector('.set-tabs a[aria-current]').dataset.tab === 'people' && !!document.getElementById('set-people')`), 'an old address (#/settings/people) opens the Gallery group on its People info tab');
    await b.eval(`location.hash = '#/settings/connect'`); await sleep(700);
    ok(await b.eval(`document.getElementById('set-network') && document.querySelector('.set-nav a[aria-current]').dataset.topic === 'connect'`), 'a group address opens its first tab');
    // a switch not saved yet survives going to another topic; its count shows on its own topic; Discard clears it
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(800);
    await b.eval(`document.querySelector('.set-pane [role=switch][aria-label="Swipe"]').click()`); await sleep(200);
    await b.eval(`document.querySelector('.set-nav a[data-topic="music"]').click()`); await sleep(800);
    const badge = await b.eval(`(() => { const g = document.querySelector('.set-badge[data-for="gallery"]'), l = document.querySelector('.set-badge[data-for="look"]'); return { g: g && !g.hidden ? g.textContent : '', l: l && !l.hidden ? l.textContent : '' }; })()`);
    ok(badge.g === '1' && badge.l === '', 'the unsaved switch is counted on Gallery only: ' + JSON.stringify(badge));
    await b.eval(`document.querySelector('.set-nav a[data-topic="gallery"]').click()`); await sleep(800);
    ok(await b.eval(`document.querySelector('.set-pane [role=switch][aria-label="Swipe"]').classList.contains('changed')`), 'back on Gallery the switch is still waiting for Save');
    await b.eval(`document.querySelector('.set-save .btn.ghost').click()`); await sleep(200);
    ok(await b.eval(`document.querySelector('.set-nav .set-badge[data-for="gallery"]').hidden`), 'Discard clears the count at once');
    // a choice that applies at once still redraws the page (Text size), and the add-ons have a Save bar
    await b.eval(`location.hash = '#/settings/look'`); await sleep(700);
    await b.eval(`[...document.querySelectorAll('[aria-label="Text size"] button')].find(x => x.textContent === '112%').click()`); await sleep(500);
    ok(await b.eval(`document.querySelector('[aria-label="Text size"] button[aria-pressed="true"]').textContent`) === '112%', 'Text size applied at once and the page shows it');
    await b.eval(`[...document.querySelectorAll('[aria-label="Text size"] button')].find(x => x.textContent === '100%').click()`); await sleep(400);
    ok(await b.eval(`!!document.querySelector('#set-look .addons .set-save')`), 'the Look add-ons have a Save bar');
    // 5.1.1 Gallery folders: every folder with a switch; an open one lists its subfolders, all ticked; unticking one leaves it out of the gallery
    await b.eval(`location.hash = '#/settings/folders'`);
    for (let i = 0; i < 30 && !await b.eval(`!!document.querySelector('.gf-item')`); i++) await sleep(200);
    const gf = await b.eval(`({ n: document.querySelectorAll('.gf-item').length, sw: document.querySelectorAll('.gf-item [role=switch][aria-checked=true]').length })`);
    ok(gf.n >= 1 && gf.sw === gf.n, 'Gallery folders lists every folder, all in the gallery: ' + JSON.stringify(gf));
    const before = await b.eval(`fetch('/api/v1/gallery-folders', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
    const shown = await b.eval(`fetch('/api/v1/status', { headers: { 'X-Velora': '1' } }).then(r => r.json()).then(j => j.gallery)`);
    const open = before.folders.find(f => f.id === shown && f.subs && f.subs.length);     // the folder the gallery shows now
    if (open) {
      const sub = open.subs[open.subs.length - 1];
      ok(open.subs.every(x => x.on), 'an open folder lists its subfolders, all ticked');
      const code = await b.eval(`fetch('/api/v1/gallery-folders?id=${open.id}&sub=${sub.key}&on=0', { method: 'POST', headers: { 'X-Velora': '1' } }).then(r => r.status)`);
      ok(code === 200, 'unticking is accepted: ' + code);
      let lib = '';
      for (let i = 0; i < 40; i++) { lib = await b.eval(`fetch('/api/library', { headers: { 'X-Velora': '1' } }).then(r => r.text())`); if (!lib.includes('"' + sub.name + '"')) break; await sleep(500); }
      const at = lib.indexOf('"' + sub.name + '"');
      ok(at < 0, 'an unticked subfolder leaves the gallery: ' + open.name + '/' + sub.name + ' ' + (at < 0 ? '' : lib.slice(Math.max(0, at - 120), at + 40)));
      await b.eval(`fetch('/api/v1/gallery-folders?id=${open.id}&sub=${sub.key}&on=1', { method: 'POST', headers: { 'X-Velora': '1' } }).then(r => r.status)`);
      for (let i = 0; i < 40; i++) { lib = await b.eval(`fetch('/api/library', { headers: { 'X-Velora': '1' } }).then(r => r.text())`); if (lib.includes('"' + sub.name + '"')) break; await sleep(500); }
      ok(lib.includes('"' + sub.name + '"'), 'ticked again, it is back');
      // 5.1.2: each subfolder shows its picture count; Tick all / Untick all are there (Tick all is off while all are ticked)
      for (let i = 0; i < 30 && !await b.eval(`!!document.querySelector('.gf-all')`); i++) await sleep(200);
      const more = await b.eval(`({ counts: [...document.querySelectorAll('.gf-count')].map(x => x.textContent), all: [...document.querySelectorAll('.gf-all:first-of-type button, .gf-subs .gf-all button')].slice(0, 2).map(x => x.textContent + (x.disabled ? ':off' : '')) })`);
      ok(more.counts.length === before.folders.reduce((n, f) => n + (f.show && f.subs ? f.subs.length : 0), 0) && more.counts.every(t => /^[\d,]+\+? pictures?$/.test(t)) && open.subs.every(x => typeof x.photos === 'number'), 'each subfolder shows how many pictures it holds: ' + JSON.stringify(more.counts));
      ok(more.all.join('|') === 'Tick all:off|Untick all', 'Tick all / Untick all: ' + more.all.join('|'));
    }
    // 5.1.1 Policy: only the head (All holding + Check again) and the PDF; the rules are in the PDF, not on the page
    await b.eval(`location.hash = '#/settings/policy'`);
    for (let i = 0; i < 30 && !await b.eval(`!!document.querySelector('.plc-head')`); i++) await sleep(200);
    const pc = await b.eval(`({ head: !!document.querySelector('.plc-head .plc-state.ok') && !!document.querySelector('.plc-head button'), folds: document.querySelectorAll('.plc-card details').length,
      pdf: document.querySelector('.plc-card a[download]')?.getAttribute('href'), txt: document.querySelector('.plc-card').textContent.includes('null') })`);
    ok(pc.head && pc.folds === 0 && pc.pdf === '/app/docs/velora-policy.pdf' && !pc.txt, 'Policy: All holding, Check again and the PDF only: ' + JSON.stringify(pc));
    const pdf = await b.eval(`fetch('/app/docs/velora-policy.pdf').then(async r => ({ s: r.status, t: r.headers.get('content-type'), head: new TextDecoder().decode((await r.arrayBuffer()).slice(0, 5)) }))`);
    ok(pdf.s === 200 && pdf.t === 'application/pdf' && pdf.head === '%PDF-', 'the policy PDF is served: ' + JSON.stringify(pdf));
    ok(await b.eval(`[...document.querySelectorAll('.set-nav a')].every(a => a.getAttribute('href').startsWith('#/settings/'))`), 'every topic is a real link (keyboard, middle-click, back/forward)');
    // 5.1.1 (owner): scrolling up past the top never pulls the page down (no elastic bounce, no empty band at the top)
    ok(await b.eval(`getComputedStyle(document.documentElement).overscrollBehaviorY === 'none' && getComputedStyle(document.body).overscrollBehaviorY === 'none'`), 'the page does not bounce past its top');
    const errs = errorsExceptPhone(b).filter(e => !/401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  // the owner's own add-ons have their own tests (tests/local, never published): run when they are here
  { const extra = await import('../local/map-ui.mjs').catch(e => { if (e.code !== 'ERR_MODULE_NOT_FOUND') throw e; return null; }); if (extra) await extra.mapUiTests(b, test, ok, BASE, errorsExceptPhone); }

  await test('7.1.1 Settings > Network: a way that needs the home door offers to switch it on, and a closed-both-ways setting says so', async () => {
    const api = () => b.eval(`fetch('/api/v1/phone/network', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
    const send = (path, p) => b.eval(`import('/app/js/core/api.js').then(a => a.post('/api/v1/phone/network/${path}', ${JSON.stringify(p)}))`);
    const open = async () => { await b.eval(`location.hash = '#/devices'`); await sleep(300); await b.eval(`location.hash = '#/settings/network'`); for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('[data-way-mode]')`); i++) await sleep(200); await sleep(300); };
    const answer = async yes => { for (let i = 0; i < 20 && !await b.eval(`!!document.querySelector('.dialog')`); i++) await sleep(150); const t = await b.eval(`document.querySelector('.dialog').textContent`); await b.eval(`[...document.querySelectorAll('.dialog .btn')].find(x => ${yes ? "/Turn it on/.test(x.textContent)" : "/Cancel/.test(x.textContent)"}).click()`); await sleep(1200); return t; };
    await send('door', { on: '0' }); await send('mode', { m: 'Automatic' }); await open();
    await b.eval(`document.querySelector('[data-way-mode="HomeOnly"]').click()`);
    ok(/needs the Home Wi-Fi way/.test(await answer(false)), 'choosing Home only with the home way off asks first');
    let s = await api(); ok(s.mode === 'Automatic' && !s.door, 'Cancel changes nothing: ' + s.mode + ' ' + s.door);
    await b.eval(`document.querySelector('[data-way-mode="HomeOnly"]').click()`); await answer(true);
    s = await api(); ok(s.mode === 'HomeOnly' && s.door, 'accepting turns the home way on and chooses Home only: ' + s.mode + ' ' + s.door);
    await send('door', { on: '0' }); await open();
    ok(await b.eval(`/No phone can connect/.test((document.querySelector('[data-way-stuck]') || {}).textContent || '')`), '“Home only” with the home way off is said in words');
    await b.eval(`document.querySelector('[data-way-fix]').click()`); await answer(true);
    s = await api(); ok(s.mode === 'Automatic' && s.door, 'one button fixes it: ' + s.mode + ' ' + s.door);
    await send('door', { on: '0' });
  });

  await test('6.8.6 Settings > Network: the Wi-Fi rejector - block by word, Unblock (native window), the marked-only switch, nothing on the phone', async () => {
    const api = path => b.eval(`fetch('${path}', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
    await b.eval(`location.hash = '#/settings/network'`); await sleep(600);
    for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('[data-rejector-word]')`); i++) await sleep(200);
    ok(await b.eval(`document.querySelector('main h1').textContent === 'Phone & network' && !!document.getElementById('set-network') && !!document.querySelector('[data-rejector-only]')`), 'the Network topic is there with the rejector');
    ok(await b.eval(`document.querySelector('[data-rejector-only]').getAttribute('aria-checked') === 'false'`), 'Only my marked networks is OFF by default');
    ok(await b.eval(`/Never use Velora/.test(document.querySelector('.nw-card:not(.hn-card)').textContent)`), 'the plain rule is written on the page');
    // block by a word: refused when too short, kept when fine
    await b.eval(`(() => { const i = document.querySelector('[data-rejector-word]'); i.value = 'ab'; document.querySelector('[data-rejector-add]').click(); })()`); await sleep(500);
    ok((await api('/api/v1/phone/rejector')).entries.length === 0, 'two letters are refused (nothing was added)');
    await b.eval(`(() => { const i = document.querySelector('[data-rejector-word]'); i.value = 'Examplehostel'; document.querySelector('[data-rejector-add]').click(); })()`);
    for (let i = 0; i < 30 && !await b.eval(`!!document.querySelector('[data-nw-entry]')`); i++) await sleep(200);
    ok(await b.eval(`/examplehostel/.test(document.querySelector('[data-nw-entry]').textContent)`), 'the word is listed under "Blocked by you"');
    const j = await api('/api/v1/phone/rejector');
    ok(j.entries.length === 1 && j.entries[0].kind === 'word' && j.entries[0].label === 'examplehostel', 'and kept by the laptop: ' + JSON.stringify(j.entries));
    // a network this PC is on (if the machine has one): Block asks first, then it is listed as blocked by you
    const hasNet = await b.eval(`!!document.querySelector('[data-rejector-block]')`);
    if (hasNet) {
      await b.eval(`document.querySelector('[data-rejector-block]').click()`); await sleep(400);
      ok(await b.eval(`/Block this network/.test(document.querySelector('.dialog h2').textContent)`), 'Block asks first');
      await b.eval(`document.querySelector('.dialog .btn.primary').click()`);
      for (let i = 0; i < 30 && (await api('/api/v1/phone/rejector')).entries.length < 2; i++) await sleep(200);
      const k = await api('/api/v1/phone/rejector');
      ok(k.entries.length === 2 && k.entries.some(e => e.kind === 'net'), 'the network is on the list by what it is: ' + JSON.stringify(k.entries.map(e => e.kind)));
    }
    // the marked-only switch asks first, then stays on; off again at once
    await b.eval(`document.querySelector('[data-rejector-only]').click()`); await sleep(400);
    ok(await b.eval(`/only your marked networks/i.test(document.querySelector('.dialog h2').textContent)`), 'turning it on asks first');
    await b.eval(`document.querySelector('.dialog .btn.primary').click()`);
    for (let i = 0; i < 30 && !(await api('/api/v1/phone/rejector')).only; i++) await sleep(200);
    ok((await api('/api/v1/phone/rejector')).only === true, 'the laptop kept it ON');
    for (let i = 0; i < 30 && !await b.eval(`document.querySelector('[data-rejector-only]').getAttribute('aria-checked') === 'true'`); i++) await sleep(200);
    await b.eval(`document.querySelector('[data-rejector-only]').click()`);
    for (let i = 0; i < 30 && (await api('/api/v1/phone/rejector')).only; i++) await sleep(200);
    ok((await api('/api/v1/phone/rejector')).only === false, 'and off again without asking');
    // Unblock is a question in a native window (the dev server answers it like a typed password); the entries go one by one
    for (let n = (await api('/api/v1/phone/rejector')).entries.length; n > 0; n--) {
      for (let i = 0; i < 30 && !await b.eval(`!!document.querySelector('[data-rejector-unblock]')`); i++) await sleep(200);
      await b.eval(`document.querySelector('[data-rejector-unblock]').click()`); await sleep(500);
      ok(await b.eval(`/Unblock a network/.test((document.querySelector('.waiting h2') || {}).textContent || '')`), 'Unblock hands over to the Velora window (the page never types the password)');
      for (let i = 0; i < 40 && (await api('/api/v1/phone/rejector')).entries.length >= n; i++) await sleep(250);
      ok((await api('/api/v1/phone/rejector')).entries.length === n - 1, 'unblocked: ' + (n - 1) + ' left');
      await sleep(400);
    }
    ok(await b.eval(`!document.querySelector('[data-nw-entry]')`), 'the list is empty again');
    const errs = errorsExceptPhone(b).filter(e => !/401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('6.8.10 Settings > Network: Home network - the judge, mark (native window), forget, the notice switch, nothing opened', async () => {
    const api = path => b.eval(`fetch('${path}', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
    await b.eval(`location.hash = '#/settings/network'`); await sleep(600);
    for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('[data-home-net]')`); i++) await sleep(200);
    ok(await b.eval(`!!document.querySelector('.hn-card') && !!document.querySelector('[data-home-notice]')`), 'the Home network card is in the Network topic');
    ok(await b.eval(`document.querySelector('[data-home-notice]').getAttribute('aria-checked') === 'true'`), 'the router-looks-different notice is ON by default (it only tells, never changes)');
    const card = await b.eval(`document.querySelector('.hn-card').textContent`);
    ok(/only judges|It only judges/.test(card) || /nothing is opened and nothing is sent/.test(card), 'the card says it only judges');
    ok(!/aabbccddee01|aa:bb:cc/i.test(await b.eval(`document.body.innerHTML`)), 'the router’s full hardware address is never on the page');
    // the three made-up networks of the dev server: a good home Wi-Fi may be marked; an open one is refused; a Public one is offered Make it Private
    const good = await b.eval(`(() => { const n = document.querySelector('[data-home-net="Dev Home Wifi"]'); return { state: n.dataset.homeState, mark: !!n.querySelector('[data-home-mark]'), text: n.textContent }; })()`);
    ok(good.state === 'new' && good.mark && /router address ends in EE:01/.test(good.text) && /192\.168\.1\.0\/24/.test(good.text), 'a good Wi-Fi: could be home, with the router ending and the range: ' + good.text);
    const open = await b.eval(`(() => { const n = document.querySelector('[data-home-net="Dev Cafe Open"]'); return { state: n.dataset.homeState, mark: !!n.querySelector('[data-home-mark]'), text: n.textContent }; })()`);
    ok(open.state === 'refused' && !open.mark && /no password/.test(open.text), 'an open Wi-Fi is refused and no mark button is offered: ' + open.text);
    const pub = await b.eval(`(() => { const n = document.querySelector('[data-home-net="Dev Public Wifi"]'); return { state: n.dataset.homeState, mark: !!n.querySelector('[data-home-mark]'), priv: !!n.querySelector('[data-home-private]') }; })()`);
    ok(pub.state === 'public' && !pub.mark && pub.priv, 'a Public network is offered Make it Private, not a question');
    ok((await api('/api/v1/phone/home')).marked.length === 0, 'nothing is marked by looking');
    // mark: the page only hands over to the Velora window (the dev server answers it like the Yes button)
    await b.eval(`document.querySelector('[data-home-mark="Dev Home Wifi"]').click()`); await sleep(500);
    ok(await b.eval(`/home network/i.test((document.querySelector('.waiting h2') || {}).textContent || '')`), 'This is my home network hands over to the Velora window (this page cannot mark)');
    for (let i = 0; i < 40 && (await api('/api/v1/phone/home')).marked.length === 0; i++) await sleep(250);
    const j = await api('/api/v1/phone/home');
    ok(j.marked.length === 1 && j.marked[0].name === 'Dev Home Wifi' && j.marked[0].here === true && j.marked[0].daysLeft === 365 && j.marked[0].routerEnd === 'EE:01', 'marked on the laptop, here, a year left: ' + JSON.stringify(j.marked));
    for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('[data-home-entry]')`); i++) await sleep(200);
    ok(await b.eval(`document.querySelector('[data-home-net="Dev Home Wifi"]').dataset.homeState === 'home' && !document.querySelector('[data-home-mark="Dev Home Wifi"]')`), 'the network now shows as your home, with no question left');
    ok(await b.eval(`/trusted 365 more days/.test(document.querySelector('[data-home-entry]').textContent)`), 'the list says how long it stays trusted without being seen');
    // the notice switch
    await b.eval(`document.querySelector('[data-home-notice]').click()`);
    for (let i = 0; i < 30 && (await api('/api/v1/phone/home')).notice; i++) await sleep(200);
    ok((await api('/api/v1/phone/home')).notice === false, 'the switch is kept by the laptop');
    for (let i = 0; i < 30 && !await b.eval(`document.querySelector('[data-home-notice]').getAttribute('aria-checked') === 'false'`); i++) await sleep(200);
    await b.eval(`document.querySelector('[data-home-notice]').click()`);
    for (let i = 0; i < 30 && !(await api('/api/v1/phone/home')).notice; i++) await sleep(200);
    ok((await api('/api/v1/phone/home')).notice === true, 'and on again');
    // forget asks first, then removes it
    await b.eval(`document.querySelector('[data-home-forget]').click()`); await sleep(400);
    ok(await b.eval(`/Forget this home network/.test(document.querySelector('.dialog h2').textContent)`), 'Forget asks first');
    await b.eval(`document.querySelector('.dialog .btn.primary').click()`);
    for (let i = 0; i < 30 && (await api('/api/v1/phone/home')).marked.length > 0; i++) await sleep(200);
    ok((await api('/api/v1/phone/home')).marked.length === 0, 'forgotten');
    for (let i = 0; i < 30 && !await b.eval(`document.querySelector('[data-home-net="Dev Home Wifi"]').dataset.homeState === 'new'`); i++) await sleep(200);
    ok(await b.eval(`!!document.querySelector('[data-home-mark="Dev Home Wifi"]')`), 'and it is only a possible home again');
    // the strict-mode and the rejector texts mention the home network
    ok(await b.eval(`/your home network/.test(document.querySelector('[data-find="rejectoronly"]').textContent)`), 'Only my marked networks now says it counts the home network');
    const errs = errorsExceptPhone(b).filter(e => !/401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });
  // needs the dev server's pretend radio (VELORA_DEV_HOTSPOT=1); without it the row is rightly not there
  await test('7.6.2 Settings > Network: the laptop hotspot is switched on and off there', async () => {
    const lap = () => b.eval(`fetch('/api/v1/phone', { headers: { 'X-Velora': '1' } }).then(r => r.json()).then(p => p.laptop || {})`);
    if (!(await lap()).capable) return;
    await b.eval(`location.hash = '#/devices'`); await sleep(300); await b.eval(`location.hash = '#/settings/network'`);
    const sw = `document.querySelector('[data-set-laptop-hotspot]')`;
    const shows = async on => { for (let i = 0; i < 60; i++) { await sleep(250); if (await b.eval(`!!${sw} && ${sw}.getAttribute('aria-checked') === '${on}' && !${sw}.disabled`)) return true; } return false; };
    ok(await shows(false), 'the switch is in the Network settings, off');
    await b.eval(`${sw}.click()`);
    ok(await shows(true) && (await lap()).on === true, 'on: the laptop keeps it, and the switch shows it');
    ok(await b.eval(`/Your phone joins the Wi-Fi/.test(document.querySelector('.wy-card').textContent)`), 'it says what to join');
    await b.eval(`${sw}.click()`);
    ok(await shows(false) && (await lap()).on === false, 'and off again');
  });

  await test('6.8.11 Settings > Network: Ways to connect - the home door is OFF by default, the choices, each way Active/Resting/Off in plain words, the self-test button', async () => {
    const api = path => b.eval(`fetch('${path}', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
    const post = path => b.eval(`fetch('${path}', { method: 'POST', headers: { 'X-Velora': '1', 'X-Muse': '1' } }).then(r => r.status)`);
    await b.eval(`location.hash = '#/settings/network'`); await sleep(600);
    for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('[data-home-door]')`); i++) await sleep(200);
    ok(await b.eval(`!!document.querySelector('.wy-card') && !!document.querySelector('[data-way-mode]')`), 'the Ways to connect card is the first group of the Network topic');
    ok(await b.eval(`[...document.querySelectorAll('[data-way-mode]')].map(x => x.textContent).join('|')`) === 'Automatic|Home only|Hotspot only|Both', 'the four choices: Automatic, Home only, Hotspot only, Both');
    ok(await b.eval(`document.querySelector('[data-way-mode="Automatic"]').getAttribute('aria-pressed') === 'true'`), 'Automatic (one at a time, home first) is the default');
    ok(await b.eval(`document.querySelector('[data-home-door]').getAttribute('aria-checked') === 'false'`), 'the Home Wi-Fi way switch is OFF by default (nothing listens on the home Wi-Fi)');
    const home0 = await b.eval(`(() => { const w = document.querySelector('[data-way="home"]'); return w ? { state: w.dataset.wayState, text: w.textContent } : null; })()`);
    ok(home0 && home0.state === 'off' && /Off/.test(home0.text) && /switched off/.test(home0.text), 'the home way says Off, and why, in plain words: ' + (home0 && home0.text));
    ok(await b.eval(`!!document.querySelector('[data-way="hotspot"]')`), 'the hotspot way is listed too');
    ok(await b.eval(`document.querySelector('[data-home-test]').disabled === true`), 'the Wi-Fi test button waits for an open home door');
    ok(await b.eval(`document.querySelector('[data-home-beam="1"]').getAttribute('aria-pressed') === 'true'`), 'Beam speed on the home Wi-Fi starts at Gentle');
    ok((await api('/api/v1/phone/network')).door === false, 'the laptop agrees: door off');
    // turning it on asks first; the choice is kept by the laptop (not by the page)
    await b.eval(`document.querySelector('[data-home-door]').click()`); await sleep(400);
    ok(await b.eval(`/Turn on the home Wi-Fi way/.test(document.querySelector('.dialog h2').textContent) && /TLS 1\\.3/.test(document.querySelector('.dialog').textContent)`), 'it asks first and says what it opens');
    await b.eval(`document.querySelector('.dialog .btn.primary').click()`);
    for (let i = 0; i < 30 && !(await api('/api/v1/phone/network')).door; i++) await sleep(200);
    ok((await api('/api/v1/phone/network')).door === true, 'on: kept by the laptop');
    // with the switch on but no marked home network the door stays shut, and says why
    for (let i = 0; i < 30 && !await b.eval(`/not marked/.test((document.querySelector('[data-way="home"]') || {}).textContent || '')`); i++) await sleep(200);
    ok(await b.eval(`/not marked as your home network/.test(document.querySelector('[data-way="home"]').textContent)`), 'no marked home network: still no door, and it says so');
    // mark the made-up home Wi-Fi (the dev server answers the Velora window), choose Home only: the door opens, the hotspot way rests
    for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('[data-home-mark="Dev Home Wifi"]')`); i++) await sleep(200);
    await b.eval(`document.querySelector('[data-home-mark="Dev Home Wifi"]').click()`); await sleep(500);
    for (let i = 0; i < 40 && (await api('/api/v1/phone/home')).marked.length === 0; i++) await sleep(250);
    await b.eval(`location.hash = '#/settings/network'`); await sleep(300);
    for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('[data-way-mode="HomeOnly"]')`); i++) await sleep(200);
    await b.eval(`document.querySelector('[data-way-mode="HomeOnly"]').click()`);
    for (let i = 0; i < 60 && (await api('/api/v1/phone/network')).mode !== 'HomeOnly'; i++) await sleep(200);
    let net = null;
    for (let i = 0; i < 60; i++) { net = await api('/api/v1/phone/network'); if (net.home && net.home.listening) break; await sleep(250); }
    ok(net.home && net.home.listening && /^127\./.test(net.home.address) && net.home.tls === 'TLS 1.3 only' && net.home.port !== 0, 'Home only: the home door is open on ONE address, TLS 1.3 only: ' + JSON.stringify(net.home));
    ok(net.ways.find(w => w.id === 'home').state === 'active' && net.ways.find(w => w.id === 'hotspot').state === 'resting', 'the home way is Active and the hotspot way Resting');
    for (let i = 0; i < 40 && !await b.eval(`document.querySelector('[data-way="home"]')?.dataset.wayState === 'active'`); i++) await sleep(250);
    ok(await b.eval(`document.querySelector('[data-way="home"]')?.dataset.wayState === 'active' && document.querySelector('[data-way="hotspot"]')?.dataset.wayState === 'resting' && /Resting/.test(document.querySelector('[data-way="hotspot"]')?.textContent)`), 'the page shows Active / Resting');
    ok(await b.eval(`document.querySelector('[data-home-test]').disabled === false`), 'the Wi-Fi test button is ready now');
    // the self-test starts only on the button; with no phone it just waits (and can be cancelled)
    ok((await api('/api/v1/phone/network')).selftest.state === 'idle', 'no test runs by itself');
    await b.eval(`document.querySelector('[data-home-test]').click()`);
    for (let i = 0; i < 30 && !await b.eval(`!!document.querySelector('[data-home-test-state="waiting"]')`); i++) await sleep(200);
    ok(await b.eval(`/Waiting for a paired phone on your home Wi-Fi/.test(document.querySelector('[data-home-test-state="waiting"]').textContent)`), 'the test waits for a phone (the laptop connects to nothing)');
    await b.eval(`document.querySelector('[data-home-test-cancel]').click()`);
    for (let i = 0; i < 30 && (await api('/api/v1/phone/network')).selftest.state !== 'idle'; i++) await sleep(200);
    ok((await api('/api/v1/phone/network')).selftest.state === 'idle', 'cancelled');
    // Beam speed at home, and back to the defaults (so the other tests find the server as it was)
    await b.eval(`document.querySelector('[data-home-beam="2"]').click()`);
    for (let i = 0; i < 30 && (await api('/api/v1/phone/network')).beam !== 2; i++) await sleep(200);
    ok((await api('/api/v1/phone/network')).beam === 2, 'Very gentle is a choice the laptop keeps');
    await post('/api/v1/phone/network/beam?level=1');
    ok(await post('/api/v1/phone/network/mode?m=Banana') === 400, 'a way that does not exist is refused');
    await post('/api/v1/phone/network/mode?m=Automatic'); await post('/api/v1/phone/network/door?on=0');
    for (let i = 0; i < 40 && (await api('/api/v1/phone/network')).home.listening; i++) await sleep(250);
    ok((await api('/api/v1/phone/network')).home.listening === false, 'switched off again: the door closes');
    const hid = (await api('/api/v1/phone/home')).marked[0];
    if (hid) await post('/api/v1/phone/home/forget?id=' + hid.id);
    const errs = errorsExceptPhone(b).filter(e => !/401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('7.0.0 Settings > Network: the engine slider - follows Automatic by itself, a manual move needs an accepted dialog, Cancel puts it back', async () => {
    const api = path => b.eval(`fetch('${path}', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
    const post = path => b.eval(`fetch('${path}', { method: 'POST', headers: { 'X-Velora': '1', 'X-Muse': '1' } }).then(r => r.status)`);
    const slide = v => b.eval(`(() => { const i = document.querySelector('[data-engine-slider]'); i.value = '${v}'; i.dispatchEvent(new Event('change')); })()`);
    await post('/api/v1/phone/network/mode?m=Automatic'); await post('/api/v1/phone/network/door?on=0');
    await b.eval(`location.hash = '#/settings/network'`); await sleep(500);
    for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('[data-engine-slider]')`); i++) await sleep(200);
    ok(await b.eval(`!!document.querySelector('[data-engine-slider]') && document.querySelector('.wy-engine').textContent.includes('Phone hotspot') && document.querySelector('.wy-engine').textContent.includes('Home Wi-Fi')`), 'the slider is there: Phone hotspot on the left, Home Wi-Fi on the right');
    ok(await b.eval(`document.querySelector('[data-engine-slider]').value === '0' && document.querySelector('.wy-engine').dataset.engine === 'hotspot'`), 'Automatic with no home network: the slider shows the hotspot engine');
    ok(await b.eval(`/Automatic is moving this slider/.test(document.querySelector('[data-engine-slider]')?.closest('.setting').textContent)`), 'it says Automatic is moving it');
    // a manual move asks first; Cancel puts the slider back and changes nothing
    await slide(1); await sleep(400);
    ok(await b.eval(`!!document.querySelector('.dialog') && /Doing this changes/.test(document.querySelector('.dialog').textContent) && /Automatic to Home only/.test(document.querySelector('.dialog').textContent) && /Do you accept/.test(document.querySelector('.dialog').textContent)`), 'a dialog says what changes (Automatic to Home only) and asks if you accept');
    ok((await api('/api/v1/phone/network')).mode === 'Automatic', 'nothing changed while the dialog is open');
    await b.eval(`document.querySelector('.dialog .btn.ghost').click()`); await sleep(300);
    ok(await b.eval(`document.querySelector('[data-engine-slider]').value === '0'`) && (await api('/api/v1/phone/network')).mode === 'Automatic', 'Cancel: the slider goes back and the mode is still Automatic');
    // accept: the laptop keeps Home only, and the slider says it was set by hand
    await slide(1); await sleep(400);
    await b.eval(`document.querySelector('.dialog .btn.primary').click()`);
    for (let i = 0; i < 40 && (await api('/api/v1/phone/network')).mode !== 'HomeOnly'; i++) await sleep(200);
    ok((await api('/api/v1/phone/network')).mode === 'HomeOnly', 'accepted: the laptop keeps Home only');
    for (let i = 0; i < 40 && !await b.eval(`/set this by hand/.test(document.querySelector('[data-engine-slider]')?.closest('.setting').textContent)`); i++) await sleep(200);
    ok(await b.eval(`document.querySelector('[data-engine-slider]').value === '1' && /set this by hand/.test(document.querySelector('[data-engine-slider]')?.closest('.setting').textContent)`), 'the slider sits on Home Wi-Fi and says it was set by hand: ' + await b.eval(`(() => { const i = document.querySelector('[data-engine-slider]'); return i.value + ' / ' + i.closest('.setting').textContent; })()`));
    // back by hand to the hotspot engine: again a dialog (Home only to Hotspot only)
    await slide(0); await sleep(400);
    ok(await b.eval(`/Home only to Hotspot only/.test(document.querySelector('.dialog').textContent)`), 'moving back also asks (Home only to Hotspot only)');
    await b.eval(`document.querySelector('.dialog .btn.primary').click()`);
    for (let i = 0; i < 40 && (await api('/api/v1/phone/network')).mode !== 'HotspotOnly'; i++) await sleep(200);
    ok((await api('/api/v1/phone/network')).mode === 'HotspotOnly', 'accepted: Hotspot only');
    // the conductor takes over again: the slider follows by itself (no click on the slider)
    await post('/api/v1/phone/network/mode?m=Automatic');
    for (let i = 0; i < 50 && !await b.eval(`/Automatic is moving this slider/.test(document.querySelector('[data-engine-slider]')?.closest('.setting').textContent)`); i++) await sleep(250);
    ok(await b.eval(`/Automatic is moving this slider/.test(document.querySelector('[data-engine-slider]')?.closest('.setting').textContent) && document.querySelector('[data-engine-slider]').value === '0'`), 'Automatic again: the page notices by itself and the slider follows');
    // Both: nothing to slide
    await post('/api/v1/phone/network/mode?m=Both');
    for (let i = 0; i < 50 && !await b.eval(`document.querySelector('[data-engine-slider]').disabled`); i++) await sleep(250);
    ok(await b.eval(`document.querySelector('[data-engine-slider]').disabled === true`), 'Both: the slider is switched off (both engines are on)');
    await post('/api/v1/phone/network/mode?m=Automatic');
    for (let i = 0; i < 50 && (await api('/api/v1/phone/network')).mode !== 'Automatic'; i++) await sleep(200);
    const errs = errorsExceptPhone(b).filter(e => !/401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('7.0.0 upgrade: birthdays an older Velora kept in this browser move into People info, and their names are then forgotten there (someone of another folder stays until that folder is open)', async () => {
    const api = path => b.eval(`fetch('${path}', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
    const post = (path, body) => b.eval(`fetch('${path}', { method: 'POST', headers: { 'X-Velora': '1', 'X-Muse': '1' }, body: ${JSON.stringify(body)} }).then(r => r.status)`);
    const lib = await api('/api/library'), n = lib.muses.map(m => m.name).filter(x => !/^contact/i.test(x)), a = n[0], c = n[1];
    await post('/api/people/cells', a + '\tbirthday\t\n' + c + '\tbirthday\t1999-09-09');
    await b.eval(`localStorage.setItem('velora.birthdays', JSON.stringify({ ${JSON.stringify(a)}: '03-14', ${JSON.stringify(c)}: '2001-05-06', 'Someone Elsewhere': '01-01' }))`);
    await b.eval(`import('/app/js/gallery/people.js').then(P => P.forget())`);
    await b.eval(`import('/app/js/gallery/people.js').then(P => P.ensure(true))`);
    let t = null; for (let i = 0; i < 30; i++) { t = await api('/api/people'); if ((t.rows[a] || {}).birthday === '03-14') break; await sleep(200); }
    ok((t.rows[a] || {}).birthday === '03-14', 'a birthday kept in the old list moves into the table (03-14)');
    ok((t.rows[c] || {}).birthday === '1999-09-09', 'one the table already has is not overwritten: the table wins');
    const left = JSON.parse(await b.eval(`localStorage.getItem('velora.birthdays') || 'null'`) || 'null');
    ok(left && Object.keys(left).join() === 'Someone Elsewhere', 'the names of the moved people are forgotten in this browser; one from another folder stays: ' + JSON.stringify(left));
    await post('/api/people/cells', a + '\tbirthday\t\n' + c + '\tbirthday\t');
    await b.eval(`localStorage.removeItem('velora.birthdays')`);
  });

  await test('7.0.0 Settings > Security: the Velora master password card - its own password, separate from every folder\'s; the page never asks for one', async () => {
    await b.eval(`location.hash = '#/settings/security'`); await sleep(600);
    for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('.ms-card [data-master-set]')`); i++) await sleep(200);
    const st = await b.eval(`fetch('/api/v1/master', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
    ok(typeof st.set === 'boolean' && typeof st.folders === 'number' && Object.keys(st).sort().join() === 'folders,helper,locked,set', 'the laptop answers yes / no, how many folders and nothing else: ' + JSON.stringify(st));
    const text = await b.eval(`document.querySelector('.ms-card').textContent`);
    ok(/Velora master password/.test(text) && /ANY folder|any folder/i.test(text) && /never open a folder|can never open a folder/.test(text) && /own password/.test(text), 'the card says it is separate, that any folder\'s password also works, and that it never opens a folder');
    ok(await b.eval(`!document.querySelector('.ms-card input, .ms-card textarea')`), 'there is no password field on the page: passwords are typed only in Velora\'s own window');
    await b.eval(`document.querySelector('.ms-card [data-master-set]').click()`); await sleep(400);
    ok(await b.eval(`!!document.querySelector('.waiting')`), 'pressing it hands over to Velora\'s own window (the page waits)');
    for (let i = 0; i < 30 && await b.eval(`!!document.querySelector('.waiting')`); i++) await sleep(250);
    ok(!await b.eval(`!!document.querySelector('.waiting')`), 'and the page comes back when the window is answered');
    ok(await b.eval(`!!document.querySelector('.ms-card [data-master-set]')`), 'the card is drawn again');
    await b.eval(`location.hash = '#/settings/search'`); await sleep(200);
    const errs = errorsExceptPhone(b).filter(e => !/401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });

  await test('7.0.0 Settings > People info: a table of the open folder\'s people - typed and pasted cells, every type, a whole Excel sheet, rows that follow the gallery tick boxes, details on her page', async () => {
    const api = path => b.eval(`fetch('${path}', { headers: { 'X-Velora': '1' } }).then(r => r.json())`);
    const post = (path, body) => b.eval(`fetch('${path}', { method: 'POST', headers: { 'X-Velora': '1', 'X-Muse': '1' }, body: ${JSON.stringify(body)} }).then(r => r.status)`);
    const lib = await api('/api/library'), names = lib.muses.map(m => m.name).sort((a, c) => a.localeCompare(c));
    const reset = async () => {                                   // the sample gallery lives in %TEMP% between runs: leave it as it was found
      await post('/api/people/columns', ['birthday\tdate\tBirthday\t', 'c1\ttext\tBorn place\t', 'c2\tlongtext\tNotes\t'].join('\n'));
      const t0 = await api('/api/people'); const lines = [];
      for (const w of t0.people) { for (const c of t0.columns) lines.push(w + '\t' + c.id + '\t'); lines.push(w + '\t_on\t1'); }
      await post('/api/people/cells', lines.join('\n'));
    };
    await reset();
    await b.eval(`location.hash = '#/settings/people'`);
    for (let i = 0; i < 40 && !await b.eval(`!!document.querySelector('.pi-grid')`); i++) await sleep(200);
    ok(await b.eval(`[...document.querySelectorAll('.pi-grid tbody th.pi-name')].map(x => x.textContent).join('|')`) === names.join('|'), 'one row for every person the gallery shows from this folder (' + names.join(', ') + ') - nothing is left out by name');
    ok(await b.eval(`[...document.querySelectorAll('.pi-grid thead th[data-col] .pi-h span')].map(x => x.textContent).join('|')`) === 'Birthday|Born place|Notes', 'three plain columns to start: Birthday, Born place, Notes');
    const cell = (who, col) => 'document.querySelector(\'td[data-who=' + JSON.stringify(who) + '][data-col=' + JSON.stringify(col) + '] [data-pi-cell]\')';
    const typeIn = (who, col, v) => b.eval(`(() => { const el = ${cell(who, col)}; el.value = ${JSON.stringify(v)}; el.dispatchEvent(new Event('change', { bubbles: true })); })()`);
    const waitCell = async (who, col, want) => { for (let i = 0; i < 30; i++) { const r = (await api('/api/people')).rows[who]; if (((r && r[col]) || '') === want) return true; await sleep(200); } return false; };
    const w1 = names[0], w2 = names[1], w3 = names[2];
    // a cell saves at once; a date is understood in many writings; something that is not a date is refused and not kept
    await typeIn(w1, 'c1', 'Seoul'); ok(await waitCell(w1, 'c1', 'Seoul'), 'a typed text cell is saved in the folder');
    await typeIn(w1, 'birthday', '3 Feb 2001'); ok(await waitCell(w1, 'birthday', '2001-02-03'), 'a date written as 3 Feb 2001 is kept as 2001-02-03');
    // 7.0.0 (owner): dates are shown and typed dd-mm-yyyy - 04-05-2001 is the 4th of May, on any computer
    await sleep(500);
    ok(await b.eval(`${cell(w1, 'birthday')}.value === '03-02-2001' && ${cell(w1, 'birthday')}.placeholder === 'dd-mm-yyyy'`), 'the birthday is shown dd-mm-yyyy: ' + await b.eval(`${cell(w1, 'birthday')}.value + ' / ' + ${cell(w1, 'birthday')}.placeholder`));
    await typeIn(w3, 'birthday', '04-05-2001'); ok(await waitCell(w3, 'birthday', '2001-05-04'), 'typing 04-05-2001 means the 4th of May 2001 (day first)');
    await typeIn(w3, 'birthday', ''); await waitCell(w3, 'birthday', '');
    await typeIn(w2, 'birthday', 'soon'); await sleep(900);
    ok(!((await api('/api/people')).rows[w2] || {}).birthday && await b.eval(`!!document.querySelector('.toast, [role=status]')`), 'something that is not a date is not kept');
    // a new Choice column, made in the box
    await b.eval(`document.querySelector('[data-pi-add]').click()`); await sleep(400);
    await b.eval(`(() => { const d = document.querySelector('.pi-colbox'); const n = d.querySelector('input[aria-label=\"Column name\"]'); n.value = 'Group'; const t = d.querySelector('select[aria-label=\"Column type\"]'); t.value = 'choice'; t.dispatchEvent(new Event('change')); d.querySelector('form').requestSubmit(); })()`);
    let gid = null; for (let i = 0; i < 30 && !gid; i++) { const c = (await api('/api/people')).columns.find(x => x.name === 'Group'); gid = c && c.id; await sleep(200); }
    ok(!!gid && (await api('/api/people')).columns.find(x => x.id === gid).type === 'choice', 'a column is added from the box, as a Choice');
    for (let i = 0; i < 30 && !await b.eval(`!!(${cell(w1, gid)})`); i++) await sleep(200);
    ok(await b.eval(`/Column .Group. added/.test((document.querySelector('.pi-status') || {}).textContent || '')`), 'the page says in words that the column was added: ' + await b.eval(`(document.querySelector('.pi-status') || {}).textContent`));
    // Excel: copy some cells and press Ctrl+V on a cell - the block fills from there
    const paste = (who, col, text) => b.eval(`(() => { const el = ${cell(who, col)}; const dt = new DataTransfer(); dt.setData('text/plain', ${JSON.stringify(text)}); el.dispatchEvent(new ClipboardEvent('paste', { clipboardData: dt, bubbles: true, cancelable: true })); })()`);
    await paste(w1, gid, 'IVE\naespa\nive'); await sleep(900);
    const t1 = await api('/api/people');
    ok(t1.rows[w1] && t1.rows[w1][gid] === 'IVE' && t1.rows[w2][gid] === 'aespa' && t1.rows[w3][gid] === 'IVE', 'pasting a block from Excel fills the cells from the one clicked: ' + [w1, w2, w3].map(w => (t1.rows[w] || {})[gid]).join(','));
    ok(t1.columns.find(c => c.id === gid).options.join() === 'IVE,aespa', 'the choices it met are learned (IVE written again as ive is the same choice): ' + t1.columns.find(c => c.id === gid).options);
    await paste(w1, 'c1', 'Busan\tx'); await sleep(700);
    // a whole sheet with its headings: columns are made and their types guessed
    await b.eval(`document.querySelector('[data-pi-sheet]').click()`); await sleep(500);
    const sheet = 'Name\tBirthday\tActive\tDebut\tPage\n' + w1.toLowerCase() + '\t14/7/1999\tYes\t2021-12-01\thttps://example.org/a\n' + w2.toUpperCase() + '\t2000-01-30\tNo\t2022-05-10\twww.example.org/b\n' + w3 + '\t3 Feb 2003\tYes\t2019\t\nNobody Here\t1/1/2000\tYes\t2020\t';
    await b.eval(`(() => { const a = document.querySelector('.pi-paste'); a.value = ${JSON.stringify(sheet)}; a.dispatchEvent(new Event('input', { bubbles: true })); })()`); await sleep(500);
    const plan = await b.eval(`document.querySelector('.pi-plan').textContent`);
    ok(/3 people matched/.test(plan) && /1 name not in this folder/.test(plan) && /Nobody Here/.test(plan), 'the plan says who matched and who did not: ' + plan.slice(0, 160));
    ok(await b.eval(`document.querySelectorAll('.pi-maprow').length`) === 4 && /existing column/.test(await b.eval(`document.querySelector('.pi-maprow').textContent`)), 'known headings join existing columns, new headings are new columns');
    await b.eval(`[...document.querySelectorAll('.pi-sheetbox .btn.primary')].find(x => /Bring it in/.test(x.textContent)).click()`); await sleep(1500);
    ok(await b.eval(`/Brought in \\d+ cells? and 3 new columns/.test((document.querySelector('.pi-status') || {}).textContent || '')`), 'the page says what the whole-sheet paste brought in: ' + await b.eval(`(document.querySelector('.pi-status') || {}).textContent`));
    const t2 = await api('/api/people'), col = n => t2.columns.find(c => c.name === n);
    ok(col('Active') && col('Active').type === 'yesno' && col('Debut') && col('Debut').type === 'date' && col('Page') && col('Page').type === 'link', 'the new columns got the types their values look like: ' + t2.columns.map(c => c.name + ':' + c.type).join(', '));
    ok(t2.rows[w1].birthday === '1999-07-14' && t2.rows[w2].birthday === '2000-01-30' && t2.rows[w3].birthday === '2003-02-03', 'dates in different writings are all kept in one form');
    ok(t2.rows[w1][col('Active').id] === '1' && t2.rows[w2][col('Active').id] === '0' && t2.rows[w2][col('Page').id] === 'https://www.example.org/b' && t2.rows[w3][col('Debut').id] === '2019', 'yes / no, links and a debut that is only a year');
    ok(!JSON.stringify(t2.rows).includes('Nobody') && !JSON.stringify(t2.people).includes('Nobody'), 'a name that is not in this folder is never added');
    // Copy as text: it copies (or, when this window will not, shows the text to copy) and always says what happened
    await b.eval(`document.querySelector('[data-pi-copy]').click()`); await sleep(900);
    const cp = await b.eval(`({ say: (document.querySelector('.pi-status') || {}).textContent || '', shown: !!document.querySelector('.pi-sheetbox textarea[readonly]') })`);
    ok(/Copied \d+ (person|people)/.test(cp.say) || (cp.shown && /would not copy/.test(cp.say)), 'Copy as text says what it did: ' + JSON.stringify(cp));
    if (cp.shown) { ok(await b.eval(`document.querySelector('.pi-sheetbox textarea[readonly]').value.split('\\n')[0].includes('Name')`), 'the shown text has the heading row'); await b.eval(`[...document.querySelectorAll('.pi-sheetbox .btn')].find(x => /Done/.test(x.textContent)).click()`); await sleep(300); }
    // her own page shows what was written; the row\'s On box takes it away without deleting anything
    const ref = await b.eval(`import('/app/js/gallery/lib.js').then(L => L.ref(${JSON.stringify(w1)}))`);
    await b.eval(`location.hash = '#/gallery/muse/${ref}'`); await sleep(1800);
    const card = await b.eval(`(document.querySelector('[data-pi-card]') || {}).textContent || ''`);
    ok(/Group/.test(card) && /IVE/.test(card) && /Busan/.test(card) && /14 July 1999|July 14, 1999|1999/.test(card) && /Yes/.test(card) && /Edit/.test(card), 'her page has a Details card with what was written: ' + card.slice(0, 140));
    await b.eval(`location.hash = '#/settings/people'`); await sleep(1200);
    await b.eval(`document.querySelector('tr[data-person=${JSON.stringify(w1)}] [data-pi-on]').click()`); await sleep(900);
    ok((await api('/api/people')).rows[w1]._on === '0' && (await api('/api/people')).rows[w1].c1 === 'Busan', 'the On box is kept and nothing she had is deleted');
    await b.eval(`location.hash = '#/gallery/muse/${ref}'`); await sleep(1800);
    ok(!await b.eval(`!!document.querySelector('[data-pi-card]')`), 'a row switched off has no Details card');
    // the gallery tick boxes decide who is listed: leave a subfolder out and it is not listed or sent; tick it again and everything is back
    const before = await api('/api/v1/gallery-folders'), shown = (await api('/api/v1/status')).gallery, open = before.folders.find(f => f.id === shown && f.subs && f.subs.length);
    if (open) {
      const sub = open.subs[open.subs.length - 1];
      await post('/api/v1/gallery-folders?id=' + open.id + '&sub=' + sub.key + '&on=0', '');
      let gone = false; for (let i = 0; i < 40 && !gone; i++) { gone = !(await api('/api/people')).people.includes(sub.name); await sleep(400); }
      ok(gone && !JSON.stringify(await api('/api/people')).includes('\ + sub.name + \:'), 'a subfolder left out of the gallery (' + sub.name + ') is not listed and nothing about it is sent');
      await b.eval(`location.hash = '#/settings/people'`); await sleep(1200);
      ok(!await b.eval(`!!document.querySelector('tr[data-person=${JSON.stringify(sub.name)}]')`), 'and it has no row in the table');
      await post('/api/v1/gallery-folders?id=' + open.id + '&sub=' + sub.key + '&on=1', '');
      let back = false; for (let i = 0; i < 40 && !back; i++) { back = (await api('/api/people')).people.includes(sub.name); await sleep(400); }
      ok(back, 'ticked again: the row is back');
    }
    // a phone cannot change anything: the laptop says so (checked in the core tests too); here: an unknown change address is refused
    ok(await post('/api/people/nothing', '') === 404, 'an unknown change address is refused');
    ok((await api('/api/people')).canEdit === true, 'the laptop is told it may edit');
    await reset();
    await b.eval(`location.hash = '#/gallery'`); await sleep(500);
    const errs = errorsExceptPhone(b).filter(e => !/api\/people\/nothing/.test(e) && !/401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });
}
