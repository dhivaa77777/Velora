// Velora - tests/ui/agents.mjs (7.3.0): the agents on the PC window - their switches, what they say on Home, and the Atelier queue.
import { sleep } from './cdp.mjs';

export async function agentTests(b, test, ok) {
  const until = async (expr, what, tries = 80) => { for (let i = 0; i < tries; i++) { if (await b.eval(expr)) return; await sleep(250); } throw new Error('never appeared: ' + what); };
  const click = sel => b.eval(`document.querySelector('${sel}').click()`);

  await test('Agents: a notice on Home with its buttons, and nine switches in Settings', async () => {
    await b.eval(`location.hash = '#/home'`);
    await until(`!!document.querySelector('.dash-agents:not([hidden]) [data-b="move0"]')`, 'the Beam notice');
    await click('.dash-agents [data-b="move0"]');
    await until(`/Moved 2 files/.test((document.querySelector('.dash-agents') || {}).textContent || '')`, 'what it did');
    await until(`!!document.querySelector('.dash-agents [data-b="dismiss"]')`, 'a way to close it');
    await click('.dash-agents [data-b="dismiss"]');
    await until(`document.querySelector('.dash-agents').hidden`, 'nothing left to say');
    await b.eval(`location.hash = '#/settings/agents'`);
    await until(`document.querySelectorAll('button.sw[data-agent]').length === 9`, 'nine switches');
    await click('button.sw[data-agent="atelier"]');
    await until(`document.querySelector('button.sw[data-agent="atelier"]').getAttribute('aria-checked') === 'false'`, 'off');
    ok(await b.eval(`fetch('/api/v1/agents').then(r => r.json()).then(d => d.agents.find(a => a.id === 'atelier').on === false)`), 'the laptop keeps it off');
    await click('button.sw[data-agent="atelier"]');
    await until(`document.querySelector('button.sw[data-agent="atelier"]').getAttribute('aria-checked') === 'true'`, 'on again');
  });

  await test('Atelier queue: several photos, waits on battery, one video after another, waits when you leave', async () => {
    if (!await b.eval(`fetch('/api/v1/hello').then(r => r.json()).then(d => !!d.atelier)`)) return;
    await b.eval(`window.__bat = Object.assign(new EventTarget(), { charging: false }); Object.defineProperty(navigator, 'getBattery', { configurable: true, value: () => Promise.resolve(window.__bat) })`);
    await b.eval(`location.hash = '#/atelier'`);
    await until(`!!document.querySelector('.atelier .mgrid .muse, .atelier .fcard button')`, 'the people or the folders');
    await b.eval(`document.querySelector('.atelier .fcard button')?.click()`);
    await until(`!!document.querySelector('.atelier .mgrid .muse')`, 'the people');
    await click('.atelier .mgrid .muse');
    await until(`!!document.querySelector('[data-at="several"]')`, '"Make several videos"');
    await click('[data-at="several"]');
    await b.eval(`[...document.querySelectorAll('.at-pick')].slice(0, 2).forEach(a => a.click())`);
    ok(await b.eval(`/2 videos waiting/.test(document.querySelector('.at-queuebar').textContent)`), 'two are waiting, and nothing is drawn yet');
    ok(await b.eval(`!document.querySelector('.at-canvas')`), 'no drawing while choosing');
    await b.eval(`window.atelierVideoSeconds = 30`);                        // a shorter video, for the test
    await click('.at-queuebar [data-at="make"]');
    await until(`/Video 1 of 2/.test((document.querySelector('.atelier h2.section-title') || {}).textContent || '')`, 'the first of two');
    await until(`/Waiting for the charger/.test(document.querySelector('.atelier').textContent)`, 'it waits on battery', 200);
    await b.eval(`window.__bat.charging = true; window.__bat.dispatchEvent(new Event('chargingchange'))`);
    await until(`/Video 2 of 2/.test((document.querySelector('.atelier h2.section-title') || {}).textContent || '')`, 'the first made, the second started', 260);
    ok(await b.eval(`!document.querySelector('.at-made [data-at="keep"]') && !/Saved as/.test(document.querySelector('.atelier').textContent)`), 'nothing is saved by itself, and nothing to choose until all are done');
    await b.eval(`location.hash = '#/home'`); await sleep(800);
    ok(await b.eval(`!document.querySelector('.at-canvas')`), 'leaving stops the drawing');
    await b.eval(`location.hash = '#/atelier'`);
    await until(`/1 video waiting/.test((document.querySelector('.at-queuebar') || {}).textContent || '')`, 'the other one still waits');
    await click('.at-queuebar [data-at="clear"]');
    await until(`!!document.querySelector('.at-queuebar [data-at="choose"]')`, 'the made one still waits to be chosen');
    await click('.at-queuebar [data-at="choose"]');
    await until(`!!document.querySelector('.at-made [data-at="drop"]')`, 'it is listed');
    // 7.6.1: one tap never throws the made videos away
    const press = text => b.eval(`[...document.querySelectorAll('.dialog button')].find(x => x.textContent === '${text}').click()`);
    await click('.at-made [data-at="drop"]');
    await until(`/Discard this video/.test((document.querySelector('.dialog') || {}).textContent || '')`, 'discarding asks first');
    await press('Keep'); await sleep(500);
    ok(await b.eval(`!!document.querySelector('.at-made video')`), 'Keep keeps it');
    await click('.at-made [data-at="drop"]');
    await until(`/Discard this video/.test((document.querySelector('.dialog') || {}).textContent || '')`, 'asked again');
    await press('Discard'); await sleep(500);
    ok(await b.eval(`!document.querySelector('.at-made video')`), 'Discard discards it');
    await b.eval(`delete navigator.getBattery; location.hash = '#/home'`); await sleep(300);
  });

  await test('Atelier queue: the videos are chosen at the end, all or some, saved with one press', async () => {
    if (!await b.eval(`fetch('/api/v1/hello').then(r => r.json()).then(d => !!d.atelier)`)) return;
    await b.eval(`window.atelierVideoSeconds = 8; location.hash = '#/atelier'`);
    await until(`!!document.querySelector('.atelier .mgrid .muse, .atelier .fcard button')`, 'the people or the folders');
    await b.eval(`document.querySelector('.atelier .fcard button')?.click()`);
    await until(`!!document.querySelector('.atelier .mgrid .muse')`, 'the people');
    await click('.atelier .mgrid .muse');
    await until(`!!document.querySelector('[data-at="several"]')`, '"Make several videos"');
    await click('[data-at="several"]');
    await b.eval(`[...document.querySelectorAll('.at-pick')].slice(0, 2).forEach(a => a.click())`);
    await click('.at-queuebar [data-at="make"]');
    await until(`document.querySelectorAll('.at-made [data-at="pick"]').length === 2`, 'both listed when all are finished', 220);
    ok(await b.eval(`document.querySelector('.at-made [data-at="keep"]').disabled && !/Saved as/.test(document.querySelector('.at-made').textContent)`), 'none ticked, none saved');
    // 7.6.1: each video is shown by its finished painting, not by the blank first frame (they all looked the same)
    const shades = await b.eval(`Promise.all([...document.querySelectorAll('.at-made video')].map(async v => {
      const i = new Image(); i.src = v.poster || ''; try { await i.decode(); } catch { return 0; }
      const c = document.createElement('canvas'); c.width = c.height = 24; const x = c.getContext('2d'); x.drawImage(i, 0, 0, 24, 24);
      const d = x.getImageData(0, 0, 24, 24).data, seen = new Set(); for (let k = 0; k < d.length; k += 4) seen.add((d[k] >> 4) + ',' + (d[k + 1] >> 4) + ',' + (d[k + 2] >> 4));
      return seen.size; }))`);
    ok(shades.length === 2 && shades.every(n => n > 6), 'both show a painting with colour in it: ' + shades.join(' and '));
    await click('.at-made [data-at="all"]');
    ok(await b.eval(`/Save 2 videos/.test(document.querySelector('.at-made [data-at="keep"]').textContent)`), 'Select all ticks both');
    await click('.at-made [data-at="pick"]');
    ok(await b.eval(`/Save 1 video$/.test(document.querySelector('.at-made [data-at="keep"]').textContent)`), 'one unticked: one to save');
    await click('.at-made [data-at="keep"]');
    await until(`!!document.querySelector('.at-where [data-at="here"]')`, 'where to save is asked');
    await click('.at-where [data-at="here"]');
    await until(`(document.querySelector('.at-made').textContent.match(/Saved as/g) || []).length === 1`, 'only the ticked one is saved', 40);
    // the other one goes into a folder of one's own choosing: a path that is not there is refused, Browse fills a real one
    await click('.at-made [data-at="all"]');
    await click('.at-made [data-at="keep"]');
    await until(`!!document.querySelector('.at-where [data-at="here"]')`, 'asked where again');
    await b.eval(`(() => { const i = document.querySelector('.at-where input[type="text"]'); i.value = 'Q:\\\\not\\\\there'; i.dispatchEvent(new Event('input')); })()`);
    await click('.at-where [data-at="here"]');
    await until(`!!document.querySelector('.at-where .at-wrong').textContent`, 'a wrong path is said at once');
    await click('.at-where [data-at="browse"]');
    await until(`/velora-dev-atelier/.test(document.querySelector('.at-where input[type="text"]').value)`, 'Browse fills the path');
    await click('.at-where [data-at="here"]');
    await until(`/not protected/.test(document.querySelector('.at-made').textContent)`, 'saved outside, and it says so', 40);
    await click('.at-made [data-at="drop"]');
    await b.eval(`location.hash = '#/home'`); await sleep(300);
  });
}
