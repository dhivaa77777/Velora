// Velora - tests/ui/settings.mjs (5.0 Phase 3): Settings organised by topic on the PC (two panes) - nothing from 4.5.5 lost.
import { sleep } from './cdp.mjs';

export async function settingsTests(b, test, ok, BASE, errorsExceptPhone) {
  await test('5.0 Settings (PC): topics on the left, one topic per page (5.1.1), every 4.5.5 setting still there', async () => {
    await b.eval(`location.hash = '#/settings'`); await sleep(600);
    for (let i = 0; i < 30 && !await b.eval(`!!document.querySelector('.set-nav')`); i++) await sleep(200);
    const topics = await b.eval(`[...document.querySelectorAll('.set-nav a')].map(a => ({ id: a.dataset.topic, t: a.querySelector('b').textContent }))`);
    ok(topics.map(x => x.t).join('|') === 'Look|Gallery|Gallery folders|Music|My songs|This window|Beam|Security & backup|Policy|About & updates', 'the topics, in order: ' + topics.map(x => x.t).join('|'));
    const first = await b.eval(`({ h1: document.querySelector('main h1').textContent, n: document.querySelectorAll('.set-pane .set-topic').length, cur: document.querySelector('.set-nav a[aria-current]')?.dataset.topic,
      sticky: getComputedStyle(document.querySelector('.set-nav')).position, wide: document.documentElement.scrollWidth <= innerWidth + 1 })`);
    ok(first.h1 === 'Look' && first.n === 1 && first.cur === 'look', 'Settings opens on its first topic alone: ' + JSON.stringify(first));
    ok(first.sticky === 'sticky' && first.wide, 'the topic list stays in view, nothing wider than the window');
    const rows = [], sw = [];
    for (const x of topics) {
      await b.eval(`document.querySelector('.set-nav a[data-topic="${x.id}"]').click()`); await sleep(800);
      const p = await b.eval(`({ hash: location.hash, h1: document.querySelector('main h1').textContent, ids: [...document.querySelectorAll('.set-pane .set-topic')].map(s => s.id),
        cur: document.querySelector('.set-nav a[aria-current]')?.dataset.topic, top: scrollY,
        rows: [...document.querySelectorAll('.set-pane .setting .what b, .set-pane dt')].map(e => e.textContent), sw: [...document.querySelectorAll('.set-pane [role=switch]')].map(e => e.getAttribute('aria-label')) })`);
      ok(p.hash === '#/settings/' + x.id && p.h1 === x.t && p.ids.join() === 'set-' + x.id && p.cur === x.id && p.top < 4, x.t + ': its own page, alone, at the top: ' + JSON.stringify({ hash: p.hash, h1: p.h1, ids: p.ids, cur: p.cur, top: p.top }));
      rows.push(...p.rows); sw.push(...p.sw);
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
    ok(await b.eval(`document.querySelector('main h1').textContent === 'About & updates' && !!document.getElementById('set-about') && !document.getElementById('set-look')`), 'an address opens its topic alone');
    // a switch not saved yet survives going to another topic; its count shows on its own topic; Discard clears it
    await b.eval(`location.hash = '#/settings/gallery'`); await sleep(800);
    await b.eval(`document.querySelector('.set-pane [role=switch][aria-label="Swipe"]').click()`); await sleep(200);
    await b.eval(`document.querySelector('.set-nav a[data-topic="music"]').click()`); await sleep(800);
    const badge = await b.eval(`(() => { const g = document.querySelector('.set-badge[data-for="gallery"]'), l = document.querySelector('.set-badge[data-for="look"]'); return { g: g && !g.hidden ? g.textContent : '', l: l && !l.hidden ? l.textContent : '' }; })()`);
    ok(badge.g === '1' && badge.l === '', 'the unsaved switch is counted on Gallery only: ' + JSON.stringify(badge));
    await b.eval(`document.querySelector('.set-nav a[data-topic="gallery"]').click()`); await sleep(800);
    ok(await b.eval(`document.querySelector('.set-pane [role=switch][aria-label="Swipe"]').classList.contains('changed')`), 'back on Gallery the switch is still waiting for Save');
    await b.eval(`document.querySelector('.set-save .btn.ghost').click()`); await sleep(200);
    ok(await b.eval(`document.querySelector('.set-badge[data-for="gallery"]').hidden`), 'Discard clears the count at once');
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
}
