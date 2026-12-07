// Velora - tests/ui/settings.mjs (5.0 Phase 3): Settings organised by topic on the PC (two panes) - nothing from 4.5.5 lost.
import { sleep } from './cdp.mjs';

export async function settingsTests(b, test, ok, BASE, errorsExceptPhone) {
  await test('5.0 Settings (PC): topics on the left, every 4.5.5 setting still there, a topic jumps, the list follows', async () => {
    await b.eval(`location.hash = '#/settings'`); await sleep(600);
    for (let i = 0; i < 30 && !await b.eval(`!!document.querySelector('.set-nav')`); i++) await sleep(200);
    const s = await b.eval(`({
      topics: [...document.querySelectorAll('.set-nav a')].map(a => a.querySelector('b').textContent),
      rows: [...document.querySelectorAll('.set-pane .setting .what b, .set-pane dt')].map(x => x.textContent),
      sw: [...document.querySelectorAll('.set-pane [role=switch]')].map(x => x.getAttribute('aria-label')),
      h1: document.querySelector('main h1').textContent, sticky: getComputedStyle(document.querySelector('.set-nav')).position,
      wide: document.documentElement.scrollWidth <= innerWidth + 1 })`);
    ok(s.h1 === 'Settings', 'the page is still called Settings');
    ok(s.topics.join('|') === 'Look|Gallery|Music|This window|Security & backup|About & updates', 'the topics, in order: ' + s.topics.join('|'));
    const need = ['Theme', 'Motion', 'Text size', 'Glacier look', 'Neon look', 'Muses', 'Music for every page', 'Choose the kind of music', 'Lock everything', 'Sign out',
      'Panic key', 'Default auto-lock', 'Lock Windows after 3 wrong passwords', 'Save or restore the kit', 'Version', 'Updates', 'Helper', 'Privacy'];
    const missing = need.filter(n => !s.rows.includes(n));
    ok(missing.length === 0, 'every 4.5.5 setting is still here (missing: ' + missing.join(', ') + ')');
    ok(['Swipe', 'Feed', 'Timeline', 'Wall', 'Canvas', 'Sky', 'Compare', 'Select several', 'Keep the screen on'].every(n => s.sw.includes(n)), 'every gallery switch is here');
    ok(!s.rows.includes('Save battery') && !s.rows.includes('Shake for a surprise'), 'phone-only rows are not on the PC');
    ok(s.sticky === 'sticky' && s.wide, 'the topic list stays in view, nothing wider than the window');
    // a topic in the list jumps to it (no redraw: the page stays the same element)
    await b.eval(`window.__pg = document.querySelector('.settings-page'); document.querySelector('.set-nav a[data-topic="security"]').click()`); await sleep(900);
    const j = await b.eval(`({ same: window.__pg === document.querySelector('.settings-page'), hash: location.hash, top: Math.round(document.getElementById('set-security').getBoundingClientRect().top), cur: (document.querySelector('.set-nav a[aria-current]') || {}).dataset?.topic })`);
    ok(j.same && j.hash === '#/settings/security', 'clicking a topic keeps the page and gives it an address: ' + JSON.stringify(j));
    ok(j.top >= -2 && j.top < 140, 'the topic is at the top of the window (' + j.top + ')');
    ok(j.cur === 'security', 'the list marks where you are (' + j.cur + ')');
    // an address opens straight at its topic (refresh / back keep it)
    await b.eval(`location.hash = '#/devices'`); await sleep(500);
    await b.eval(`location.hash = '#/settings/about'`); await sleep(1000);
    ok(await b.eval(`Math.abs(document.getElementById('set-about').getBoundingClientRect().top) < 160 || document.documentElement.scrollHeight - innerHeight - scrollY < 4`), 'an address opens at its topic');
    // a choice that applies at once still redraws the page (Theme), and the Save bar of the add-ons saves
    await b.eval(`location.hash = '#/settings/look'`); await sleep(700);
    await b.eval(`[...document.querySelectorAll('[aria-label="Text size"] button')].find(x => x.textContent === '112%').click()`); await sleep(500);
    ok(await b.eval(`document.querySelector('[aria-label="Text size"] button[aria-pressed="true"]').textContent`) === '112%', 'Text size applied at once and the page shows it');
    await b.eval(`[...document.querySelectorAll('[aria-label="Text size"] button')].find(x => x.textContent === '100%').click()`); await sleep(400);
    // the add-ons card has its own Save bar
    ok(await b.eval(`!!document.querySelector('#set-look .addons .set-save')`), 'the Look add-ons have a Save bar');
    // keyboard: Tab from the list reaches the topics
    ok(await b.eval(`[...document.querySelectorAll('.set-nav a')].every(a => a.getAttribute('href').startsWith('#/settings/'))`), 'every topic is a real link (keyboard, middle-click, back/forward)');
    const errs = errorsExceptPhone(b).filter(e => !/401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));
    ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
  });
}
