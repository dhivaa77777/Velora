// Velora - tests/ui/look.mjs (5.0 Phase 2): the Theme Engine, the Neon add-on, Glacier + Neon mixed, the effects level.
import { sleep } from './cdp.mjs';

export async function lookTests(b, test, ok, BASE, errorsExceptPhone) {
  const run = async js => { const r = await b.eval(`(async () => { try { return JSON.stringify(await (async () => { ${js} })()); } catch (e) { return JSON.stringify({ thrown: String(e && e.stack || e) }); } })()`); const v = JSON.parse(r); if (v && v.thrown) throw new Error(v.thrown); return v; };
  const was = await b.eval(`localStorage.getItem('velora.prefs')`);
  const setLook = async (o) => { await b.eval(`(async () => { const U = await import('/app/js/core/ui.js'); const p = Object.assign(JSON.parse(${JSON.stringify(was || '{}')}), ${JSON.stringify(o)}); localStorage.setItem('velora.prefs', JSON.stringify(p)); U.applyPrefs(); })()`); await sleep(250); };
  const restore = async () => { await b.eval(`(async () => { const U = await import('/app/js/core/ui.js'); ${was == null ? `localStorage.removeItem('velora.prefs')` : `localStorage.setItem('velora.prefs', ${JSON.stringify(was)})`}; U.applyPrefs(); })()`); await sleep(200); };
  const read = () => run(`
    const d = document.documentElement.dataset, cs = getComputedStyle(document.documentElement), card = document.querySelector('.card:not(.glass)') || document.querySelector('.fcard'), c = card && getComputedStyle(card);
    const nav = document.querySelector('.nav a[aria-current="page"]'), h1 = document.querySelector('.page-head h1, .hero h1');
    return { theme: d.theme || 'system', resolved: d.themeResolved, glacier: d.glacier || '', gEngine: d.glacierEngine || '', neon: d.neon || '', nEngine: d.neonEngine || '', fx: d.fx || '',
      bg: cs.getPropertyValue('--bg').trim(), acc: cs.getPropertyValue('--acc').trim(), neA: cs.getPropertyValue('--ne-a').trim(),
      cardShadow: c ? c.boxShadow : '', cardBlur: c ? c.backdropFilter : '', cardBorder: c ? c.borderTopColor : '',
      navAnim: nav ? getComputedStyle(nav).animationName : '', h1Shadow: h1 ? getComputedStyle(h1).textShadow : '',
      imgFilters: [...document.querySelectorAll('main img')].slice(0, 20).map(i => getComputedStyle(i).filter + '|' + getComputedStyle(i).boxShadow).filter(x => x !== 'none|none') }`);

  await test('5.0 Theme Engine: the 4.x looks are unchanged (Dark, Light, System, Glacier) - only System / Dark / Light', async () => {
    try {
      await b.eval(`location.hash = '#/home'`); await sleep(500);
      await setLook({ theme: 'dark', glacier: 'off', neon: 'off' }); const dark = await read();
      await setLook({ theme: 'light', glacier: 'off', neon: 'off' }); const light = await read();
      await setLook({ theme: 'dark', glacier: 'on', neon: 'off' }); const glass = await read();
      await setLook({ theme: 'midnight', glacier: 'off' }); const wrong = await read();
      ok(dark.resolved === 'dark' && dark.bg === '#0b0910' && dark.acc === '#b89cff', 'Dark colours as in 4.x (' + dark.bg + ', ' + dark.acc + ')');
      ok(light.resolved === 'light' && light.bg === '#f6f2fa', 'Light colours as in 4.x (' + light.bg + ')');
      ok(glass.glacier === 'on' && glass.gEngine === 'full' && /blur/.test(glass.cardBlur), 'Glacier: same attributes and frosted cards as 4.5.3 (' + glass.cardBlur + ')');
      const noChip = await b.eval(`document.documentElement.dataset.gpu === 'off'`);   // 5.1: a browser drawing in software (headless Edge) gets the lite level from the GPU engine
      ok(!dark.neon && (noChip ? dark.fx === 'lite' : !dark.fx), 'no Neon, and no effects level unless asked (or lite with no graphics chip: fx=' + dark.fx + ' neon=' + dark.neon + ' noChip=' + noChip + ')');
      ok(wrong.theme === 'system', 'a theme that is not System / Dark / Light becomes System (' + wrong.theme + ')');
    } finally { await restore(); }
  });

  await test('5.0 Neon add-on: glows in Dark, deeper ink in Light, photos never touched', async () => {
    try {
      await b.eval(`location.hash = '#/home'`); await sleep(500);
      await setLook({ theme: 'dark', glacier: 'off', neon: 'on' }); const dn = await read();
      ok(dn.neon === 'on' && dn.nEngine === 'full', 'Neon on, full engine on the PC');
      ok(/rgb/.test(dn.cardShadow) && dn.cardShadow.split('rgb').length > 3, 'cards have a neon glow (' + dn.cardShadow.slice(0, 80) + ')');
      ok(dn.neA === '#22e6ff', 'bright cyan at night');
      ok(dn.navAnim === 'ne-breathe', 'the current section breathes (the one moving light)');
      ok(/rgb/.test(dn.h1Shadow), 'the page title glows at night');
      await setLook({ theme: 'light', glacier: 'off', neon: 'on' }); const ln = await read();
      ok(ln.resolved === 'light' && ln.neA === '#087ea6', 'deeper cyan by day (' + ln.neA + ')');
      ok(ln.h1Shadow === 'none', 'no glow on dark text by day');
      // contrast of the deeper ink on white (WCAG): at least 4.5 : 1
      const ratio = await b.eval(`(() => { const L = h => { const c = [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16) / 255).map(v => v <= .03928 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4); return .2126 * c[0] + .7152 * c[1] + .0722 * c[2]; }; return (1.05) / (L('#087ea6') + .05); })()`);
      ok(ratio >= 4.5, 'Light Neon accent readable on white (' + ratio.toFixed(2) + ' : 1)');
      // photos: open the gallery and look at the pictures
      await b.eval(`location.hash = '#/gallery'`); await sleep(1500);
      const g = await read();
      ok(g.imgFilters.length === 0, 'no filter or glow on any photo (' + g.imgFilters.slice(0, 2).join(', ') + ')');
    } finally { await restore(); }
  });

  await test('5.0 Glacier + Neon mix: frosted glass with neon edges, softer glow, one moving layer, both themes', async () => {
    try {
      await b.eval(`location.hash = '#/home'`); await sleep(500);
      await setLook({ theme: 'dark', glacier: 'on', neon: 'on' }); const both = await read();
      await setLook({ theme: 'dark', glacier: 'off', neon: 'on' }); const neonOnly = await read();
      await setLook({ theme: 'light', glacier: 'on', neon: 'on' }); const bothLight = await read();
      ok(both.glacier === 'on' && both.neon === 'on', 'both add-ons on');
      ok(/blur/.test(both.cardBlur), 'the glass stays (Glacier owns the surfaces)');
      ok(/rgb/.test(both.cardShadow) && both.cardShadow.split('rgb').length >= 4, 'neon edge glow on the glass');
      ok(both.navAnim === 'none' || both.navAnim === '', 'only Glacier\'s colour moves (Neon\'s breathing is off when mixed)');
      const p = await run(`return getComputedStyle(document.documentElement).getPropertyValue('--ne-p').trim()`);
      ok(+p < 62, 'the glow is softer when mixed (' + p + ')');
      ok(/blur/.test(bothLight.cardBlur) && bothLight.neA === '#087ea6', 'the mix follows Light too');
      ok(neonOnly.navAnim === 'ne-breathe', 'Neon alone keeps its breathing light');
    } finally { await restore(); }
  });

  await test('5.0 effects level: a struggling device calms the optional effects, then they come back', async () => {
    try {
      await setLook({ theme: 'dark', glacier: 'on', neon: 'on' });
      const r = await run(`
        const R = await import('/app/js/core/resources.js');
        const before = document.documentElement.dataset.fx || '';          // '' on a chip, 'lite' on a browser drawing in software (headless Edge)
        R.limit('test-look', 'calm'); await new Promise(r => setTimeout(r, 50));
        const calm = document.documentElement.dataset.fx || '', drift = getComputedStyle(document.body, '::before').animationName;
        R.limit('test-look', null); await new Promise(r => setTimeout(r, 50));
        return { calm, drift, before, after: document.documentElement.dataset.fx || '' }`);
      ok(r.calm === 'calm', 'data-fx calm while the device asks for it');
      ok(r.drift === 'none', 'the drifting colour stops at calm');
      ok(r.after === r.before, 'back to what it was (' + (r.before || 'full') + ') when lifted');
      await setLook({ theme: 'dark', glacier: 'off', neon: 'off', motion: 'off' });
      ok(await b.eval(`(document.documentElement.dataset.fx || '') === ${JSON.stringify(r.before)}`), 'Motion Off alone does not change the look (as in 4.x)');
    } finally { await restore(); }
  });

  await test('5.0 Settings: a Neon look switch beside Glacier, saved with the same Save bar', async () => {
    try {
      await setLook({ neon: 'off' });
      await b.eval(`location.hash = '#/settings/look'`); await sleep(800);
      ok(await b.eval(`!!document.querySelector('[role=switch][aria-label="Neon look"]') && !!document.querySelector('[role=switch][aria-label="Glacier look"]')`), 'both switches shown');
      await b.eval(`document.querySelector('[role=switch][aria-label="Neon look"]').click()`); await sleep(200);
      ok(await b.eval(`!document.documentElement.dataset.neon`), 'nothing changes before Save');
      ok(await b.eval(`[...document.querySelectorAll('.set-save')].some(x => x.classList.contains('dirty'))`), 'the Save bar shows the change');
      await b.eval(`[...document.querySelectorAll('.set-save .btn.primary')].find(x => !x.disabled).click()`); await sleep(500);
      ok(await b.eval(`document.documentElement.dataset.neon === 'on' && JSON.parse(localStorage.getItem('velora.prefs')).neon === 'on'`), 'saved: Neon on');
      ok(await b.eval(`document.querySelector('[role=switch][aria-label="Neon look"]').getAttribute('aria-checked') === 'true'`), 'the switch shows on');
      // a photo request refused by the server after the earlier lock test (the lock working) can arrive late: not a Settings error
      const errs = errorsExceptPhone(b).filter(e => !/401.*\/(t|g|m|l|o)\/[0-9a-f]{12}/.test(e));
      ok(errs.length === 0, 'console errors: ' + errs.join(' | '));
    } finally { await restore(); }
  });
}
