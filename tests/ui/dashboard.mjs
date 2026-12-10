// Velora - tests/ui/dashboard.mjs (5.0 step 3b): the PC dashboard (Home of cards), the side bar's health line and the ONE
// dialog system (a box in the middle on the PC) - nothing from 4.5.5 lost, and a lock closes every box.
import { sleep } from './cdp.mjs';

export async function dashboardTests(b, test, ok, BASE, errorsExceptPhone) {
  const errs = () => errorsExceptPhone(b).filter(e => !/401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));

  await test('5.0 Dashboard (PC): top card, Needs you, Folders with Open/Lock, Phones, Safety, Recently, Music; health line', async () => {
    await b.eval(`location.hash = '#/devices'`); await sleep(400);
    await b.eval(`location.hash = '#/home'`); await sleep(1200);
    const d = await b.eval(`({
      h1: (document.querySelector('.hero h1') || {}).textContent, cards: [...document.querySelectorAll('.dash-grid > section')].map(c => c.className),
      heads: [...document.querySelectorAll('.dash-head h2')].map(x => x.textContent),
      links: [...document.querySelectorAll('.dash-more')].map(a => a.getAttribute('href')),
      openBtns: [...document.querySelectorAll('.dash-folders .fcard button')].map(x => x.textContent.trim()),
      heroBtns: [...document.querySelectorAll('.hero .btn')].map(x => x.textContent.trim()),
      safety: (document.querySelector('.dash-safety') || {}).innerText || '',
      health: (document.querySelector('.rail .rail-health') || {}).innerText || '',
      wide: document.documentElement.scrollWidth <= innerWidth + 1,
      text: document.querySelector('main').innerText })`);
    ok(/locked|open/i.test(d.h1), 'the top card says what is open: ' + d.h1);
    ok(['Your folders', 'Phones', 'Safety', 'Recently', 'Music'].every(x => d.heads.includes(x)), 'the cards: ' + d.heads.join(', '));
    ok(d.openBtns.length > 0 && d.openBtns.every(x => /Open|Lock|Gallery/.test(x)), 'the folder cards keep their Open / Lock buttons (4.x): ' + d.openBtns.join(','));
    ok(d.heroBtns.includes('Protect a folder') && d.heroBtns.includes('Open the gallery'), 'the top card: Protect a folder, Open the gallery: ' + d.heroBtns.join(','));
    ok(d.links.every(h => /^#\/(vault|devices|settings\/security|activity)$/.test(h)), 'every card opens its full page: ' + d.links.join(','));
    ok(/Helper running/.test(d.safety) && /Auto-lock/.test(d.safety) && /Backup kit/.test(d.safety), 'Safety: helper, auto-lock, backup kit: ' + d.safety.replace(/\n/g, ' / '));
    ok(/Helper/.test(d.health) && /locked|open/i.test(d.health), 'the side bar shows the health line: ' + d.health.replace(/\n/g, ' / '));
    ok(!/password[^s]*:|dev-password/i.test(d.text), 'no password anywhere on the dashboard');
    ok(d.wide, 'nothing wider than the window');
    // Needs you: the same warnings as 4.x when there is one (the made-up data has a repaired folder and wrong passwords)
    const n = await b.eval(`({ needs: !!document.querySelector('.needs .alerts .alert'), outside: !!document.querySelector('.dash-grid > .alerts') })`);
    ok(n.needs && !n.outside, 'the warnings are in the Needs you card');
    // the Music card plays / pauses through the one music dock
    ok(await b.eval(`!!document.querySelector('.dash-music button') && !!document.querySelector('.music-dock')`), 'Music card and the dock are both there');
    // narrower window: two columns, then one - still nothing wider than the window
    for (const w of [1000, 700]) {
      await b.send('Emulation.setDeviceMetricsOverride', { width: w, height: 800, deviceScaleFactor: 1, mobile: false }); await sleep(500);
      ok(await b.eval(`document.documentElement.scrollWidth <= innerWidth + 1`), 'at ' + w + ' px nothing is wider than the window');
    }
    await b.send('Emulation.clearDeviceMetricsOverride'); await sleep(400);
    ok(errs().length === 0, 'console errors: ' + errs().join(' | '));
  });

  await test('5.0 Dialogs (PC): one look - a box in the middle, focus kept, Escape / outside close, choose, input, must-answer', async () => {
    await b.eval(`location.hash = '#/home'`); await sleep(600);
    await b.eval(`window.__before = document.querySelector('.hero .btn'); window.__before.focus(); import('/app/js/core/ui.js').then(u => { window.__r = 'open'; u.confirm({ title: 'Forget this phone?', text: 'Made-up.', ok: 'Forget', danger: true }).then(v => { window.__r = v; }); })`); await sleep(500);
    const c = await b.eval(`(() => { const d = document.querySelector('.dialog'), r = d.getBoundingClientRect(), s = document.querySelector('.scrim').getBoundingClientRect(); return { mid: Math.abs((r.left + r.right) / 2 - (s.left + s.right) / 2) < 4 && r.top > 40 && r.bottom < s.bottom - 40, at: [Math.round(r.left), Math.round(r.top), Math.round(r.right), Math.round(r.bottom), Math.round(s.right), Math.round(s.bottom)], grab: getComputedStyle(d.querySelector('.grab')).display, danger: !!d.querySelector('.btn.danger'), role: d.getAttribute('role'), modal: d.getAttribute('aria-modal'), focus: document.activeElement.textContent }; })()`);
    ok(c.mid && c.grab === 'none', 'a box in the middle of the screen (no sheet handle on the PC): ' + JSON.stringify(c));
    ok(c.danger && c.role === 'dialog' && c.modal === 'true' && c.focus === 'Forget', 'red button for forget, a real dialog, focus on the answer ' + JSON.stringify(c));
    for (let i = 0; i < 4; i++) await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Tab', code: 'Tab', windowsVirtualKeyCode: 9 });
    ok(await b.eval(`document.querySelector('.dialog').contains(document.activeElement)`), 'Tab stays inside the box');
    await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 }); await sleep(300);
    ok(await b.eval(`window.__r === false && !document.querySelector('.scrim') && document.activeElement === window.__before`), 'Escape = Cancel, and the focus goes back where it was');
    // tapping outside closes; choose; input
    await b.eval(`import('/app/js/core/ui.js').then(u => { window.__c = 'open'; u.choose({ title: 'Pick', options: [{ value: 'x', label: 'One' }, { value: 'y', label: 'Two', hint: 'second' }] }).then(v => { window.__c = v; }); })`); await sleep(400);
    await b.eval(`document.querySelector('.dialog .opt[data-value="y"]').click()`); await sleep(300);
    ok(await b.eval(`window.__c`) === 'y', 'choose gives the picked value');
    await b.eval(`import('/app/js/core/ui.js').then(u => { window.__c = 'open'; u.choose({ title: 'Pick', options: [{ value: 'x', label: 'One' }] }).then(v => { window.__c = v; }); })`); await sleep(400);
    await b.eval(`(() => { const s = document.querySelector('.scrim'); s.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true })); s.click(); })()`); await sleep(300);
    ok(await b.eval(`window.__c === null && !document.querySelector('.scrim')`), 'a click outside closes it (= Cancel)');
    await b.eval(`import('/app/js/core/ui.js').then(u => { window.__i = 'open'; u.input({ title: 'Name this phone', value: 'Pixel' }).then(v => { window.__i = v; }); })`); await sleep(400);
    await b.eval(`(() => { const i = document.querySelector('.dialog input'); i.value = '  Tablet  '; i.form.requestSubmit(); })()`); await sleep(300);
    ok(await b.eval(`window.__i`) === 'Tablet', 'input gives the typed text (trimmed)');
    // a box that must be answered (waiting for the Velora window): Escape and outside do nothing
    await b.eval(`import('/app/js/core/dialogs.js').then(d => { const el = document.createElement('div'); el.innerHTML = '<h2>Answer the Velora window</h2>'; window.__w = d.show(el, { mustAnswer: true, focus: el }); })`); await sleep(400);
    await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 }); await sleep(200);
    await b.eval(`document.querySelector('.scrim').click()`); await sleep(200);
    ok(await b.eval(`!!document.querySelector('.scrim.must')`), 'a must-answer box stays until it is answered');
    await b.eval(`window.__w.close()`); await sleep(200);
    // the keys list (?) is a box of the same system
    await b.eval(`document.body.focus()`);
    await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: '?', code: 'Slash', text: '?', windowsVirtualKeyCode: 191, modifiers: 8 }); await sleep(400);
    const k = await b.eval(`!!document.querySelector('.scrim.keys-help .dialog')`);
    await b.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 }); await sleep(300);
    ok(k && await b.eval(`!document.querySelector('.scrim')`), 'the keys list opens as a box and Escape closes it');
    ok(await b.eval(`import('/app/js/core/dialogs.js').then(d => d.stats().open)`) === 0, 'no box left open');
    ok(errs().length === 0, 'console errors: ' + errs().join(' | '));
  });

  await test('5.0 Security: locking the folders (Lock all / panic key) closes every open box and clears what was typed', async () => {
    await b.eval(`location.hash = '#/home'`); await sleep(700);
    await b.eval(`(() => { const x = [...document.querySelectorAll('.fcard button')].find(x => x.textContent.includes('Open')); if (x) x.click(); })()`);
    for (let i = 0; i < 30 && !await b.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.host.folders.some(f => f.state === 'open'))`); i++) await sleep(300);
    await sleep(800);
    ok(await b.eval(`fetch('/api/v1/status').then(r => r.json()).then(s => s.host.folders.some(f => f.state === 'open'))`), 'a folder is open (made-up data)');
    await b.eval(`import('/app/js/core/ui.js').then(u => { window.__i = 'open'; u.input({ title: 'Typing…', value: '' }).then(v => { window.__i = v; }); })`); await sleep(400);
    await b.eval(`window.__inp = document.querySelector('.dialog input'); window.__inp.value = 'typed-secret'`);
    const before = await b.eval(`import('/app/js/core/dialogs.js').then(d => d.stats().lockCloses)`);
    await b.eval(`fetch('/api/v1/lock-all', { method: 'POST', headers: { 'X-Velora': '1' } })`);
    for (let i = 0; i < 25 && await b.eval(`!!document.querySelector('.scrim')`); i++) await sleep(200);
    const r = await b.eval(`(async () => { const d = await import('/app/js/core/dialogs.js'); return { open: !!document.querySelector('.scrim'), typed: window.__inp.value, result: window.__i, st: d.stats() }; })()`);
    ok(!r.open && r.typed === '' && r.result === null && r.st.lockCloses > before, 'the lock closed the box and cleared the typing: ' + JSON.stringify(r));
    ok(errs().length === 0, 'console errors: ' + errs().join(' | '));
  });
}
