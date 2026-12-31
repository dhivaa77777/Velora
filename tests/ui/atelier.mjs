// Velora - tests/ui/atelier.mjs (7.2.0): Atelier on the PC window - in the side bar below Gallery, a person, a photo, and the drawing
// itself at three moments (blank paper, pencil, the finished photo). A PC without a graphics card of its own has no Atelier at all.
import { sleep } from './cdp.mjs';

export async function atelierTests(b, test, ok, BASE) {
  const until = async (expr, what, tries = 80) => { for (let i = 0; i < tries; i++) { if (await b.eval(expr)) return; await sleep(250); } throw new Error('never appeared: ' + what + ' | ' + await b.eval(`(document.querySelector('.at-note') || {}).textContent + ' / ' + (document.querySelector('.at-progress b') || {}).textContent`)); };

  await test('Atelier: below Gallery, a person then a photo, drawn from blank paper to the photo', async () => {
    const has = await b.eval(`fetch('/api/v1/hello').then(r => r.json()).then(d => !!d.atelier)`);
    const nav = await b.eval(`[...document.querySelectorAll('.rail .nav a')].map(a => a.textContent).join(',')`);
    if (!has) { ok(!/Atelier/.test(nav), 'no card for it here: not in the side bar'); return; }
    ok(/Gallery,Atelier,Vault/.test(nav), 'it sits below Gallery: ' + nav);

    await b.eval(`location.hash = '#/atelier'`);
    await until(`!!document.querySelector('.atelier .mgrid .muse, .atelier .fcard button')`, 'the people or the folders');
    await b.eval(`document.querySelector('.atelier .fcard button')?.click()`);
    await until(`!!document.querySelector('.atelier .mgrid .muse')`, 'the people');
    await b.eval(`document.querySelector('.atelier .mgrid .muse').click()`);
    await until(`!!document.querySelector('.at-pick')`, 'their photos');
    await b.eval(`document.querySelector('.at-pick').click()`);
    await until(`!!(document.querySelector('.at-canvas') || {}).atelier`, 'the drawing');
    const reader = await b.eval(`document.querySelector('.at-reader').textContent`);
    ok(/^Picture reader: (no face found|one face|\d+ faces|a crowd)/.test(reader), 'the picture reader says what it saw: ' + reader);

    // how much of the sheet at this moment is dark, coloured, or different from the photo
    const look = f => b.eval(`(async () => {
      const c = document.querySelector('.at-canvas'), o = document.createElement('canvas'); o.width = 120; o.height = 90;
      const x = o.getContext('2d', { willReadFrequently: true });
      const img = await createImageBitmap(await (await fetch('/o/' + location.hash.split('/').pop())).blob());
      c.atelier.pause(); c.atelier.seek(${f}); x.drawImage(c, 0, 0, 120, 90); const d = x.getImageData(0, 0, 120, 90).data;
      x.drawImage(img, 0, 0, 120, 90); const p = x.getImageData(0, 0, 120, 90).data;
      let paper = 0, colour = 0, off = 0;
      for (let i = 0; i < d.length; i += 4) {
        if (Math.min(d[i], d[i + 1], d[i + 2]) > 225) paper++;
        colour += Math.max(d[i], d[i + 1], d[i + 2]) - Math.min(d[i], d[i + 1], d[i + 2]);
        off += Math.abs(d[i] - p[i]) + Math.abs(d[i + 1] - p[i + 1]) + Math.abs(d[i + 2] - p[i + 2]);
      }
      const n = d.length / 4;
      return { paper: paper / n, colour: colour / n, off: off / n / 3, ratio: c.width / c.height, photo: img.width / img.height };
    })()`);

    const blank = await look(0), pencil = await look(0.49), done = await look(1);
    ok(Math.abs(blank.ratio - blank.photo) < 0.02, 'the sheet has the shape of the photo');
    ok(blank.paper > 0.97, 'it starts as blank paper: ' + blank.paper.toFixed(2));
    ok(pencil.colour < 20, 'the first half is pencil, without colour: ' + pencil.colour.toFixed(1));
    ok(done.off < 6, 'it ends as the photo: ' + done.off.toFixed(1));
    await b.eval(`document.querySelector('.at-tools [data-at="skip"]').click()`); await sleep(300);
    ok(await b.eval(`!document.querySelector('.at-tools [data-at="save"]').disabled`), 'after "Finish now" the video can be saved');
    // another style: its own sheet; "Pencil only" never gets colour
    await b.eval(`window.__old = document.querySelector('.at-canvas'); document.querySelector('.at-styles [data-style="pencil"]').click()`);
    await until(`(() => { const c = document.querySelector('.at-canvas'); return !!(c && c !== window.__old && c.atelier); })()`, 'the pencil-only drawing');
    const only = await look(1);
    ok(only.colour < 20 && only.paper > 0.05, 'pencil only ends as a drawing in graphite: colour ' + only.colour.toFixed(1) + ', paper ' + only.paper.toFixed(3));
    // 7.6.3: Linocut - flat ink and bare paper, never the soft watery colour the other painted styles have
    await b.eval(`window.__old = document.querySelector('.at-canvas'); document.querySelector('.at-styles [data-style="lino"]').click()`);
    await until(`(() => { const c = document.querySelector('.at-canvas'); return !!(c && c !== window.__old && c.atelier); })()`, 'the linocut drawing');
    const cut = await look(1);
    ok(cut.colour < 20, 'linocut has no hue either - flat black ink or bare paper, never a tint: ' + cut.colour.toFixed(1));
    ok(cut.paper > 0.1, 'a carved block leaves real paper bare, not just a lighter wash: ' + cut.paper.toFixed(3));
  });

  await test('Atelier ("Finish It Yourself"): a hand stroke paints the live picture, locks the video save, and Start over undoes it', async () => {
    if (!await b.eval(`fetch('/api/v1/hello').then(r => r.json()).then(d => !!d.atelier)`)) return;
    await b.eval(`location.hash = '#/atelier'`);
    await until(`!!document.querySelector('.atelier .mgrid .muse, .atelier .fcard button')`, 'the people or the folders');
    await b.eval(`document.querySelector('.atelier .fcard button')?.click()`);
    await until(`!!document.querySelector('.atelier .mgrid .muse')`, 'the people');
    await b.eval(`document.querySelector('.atelier .mgrid .muse').click()`);
    await until(`!!document.querySelector('.at-pick')`, 'their photos');
    await b.eval(`document.querySelector('.at-pick').click()`);
    await until(`!!(document.querySelector('.at-canvas') || {}).atelier`, 'the drawing');
    await b.eval(`document.querySelector('.at-tools [data-at="skip"]').click()`);
    await until(`!document.querySelector('.at-tools [data-at="finish"]').disabled`, '"Finish it yourself" becomes free once the hand is done');
    await b.eval(`document.querySelector('.at-tools [data-at="finish"]').click()`);
    ok(await b.eval(`!document.querySelector('.at-finish').hidden`), 'the panel opens');

    const stat = () => b.eval(`(() => {
      const c = document.querySelector('.at-canvas'), o = document.createElement('canvas'); o.width = 60; o.height = 60;
      const x = o.getContext('2d', { willReadFrequently: true }); x.drawImage(c, 0, 0, 60, 60);
      const d = x.getImageData(0, 0, 60, 60).data; let sum = 0; for (let i = 0; i < d.length; i++) sum += d[i];
      return sum;
    })()`);
    const before = await stat();
    await b.eval(`(() => { const c = document.querySelector('.at-canvas'); c.atelier.handPaint(10, 10, c.width - 10, c.height - 10, { color: [0, 0, 0], width: Math.max(c.width, c.height) * .6 }); })()`);
    const painted = await stat();
    ok(painted !== before, 'a hand stroke changes the picture on screen: ' + before + ' -> ' + painted);
    ok(await b.eval(`document.querySelector('.at-tools [data-at="save"]').disabled && document.querySelector('.at-scrub').disabled`), 'a hand stroke locks the video save and the scrubber, so neither silently throws it away');
    ok(await b.eval(`!document.querySelector('.at-tools [data-at="picture"]').disabled`), 'a picture can still be saved');

    await b.eval(`[...document.querySelectorAll('.at-finish button')].find(x => /Start over/.test(x.textContent)).click()`);
    const reset = await stat();
    ok(Math.abs(reset - before) < Math.abs(painted - before), 'Start over undoes the hand stroke, back toward the finished picture');
    ok(await b.eval(`!document.querySelector('.at-tools [data-at="save"]').disabled`), 'Start over frees the video save again');

    await b.eval(`[...document.querySelectorAll('.at-finish button')].find(x => x.textContent.trim() === 'Done').click()`);
    ok(await b.eval(`document.querySelector('.at-finish').hidden`), 'Done closes the panel');
    await b.eval(`location.hash = '#/home'`); await sleep(300);
  });

  await test('Atelier: the saved video has its own music and one pace, whatever speed is watched', async () => {
    if (!await b.eval(`!!(document.querySelector('.at-canvas') || {}).atelier`)) return;
    // the video: its own music in it, one pace whatever speed is being watched
    await b.eval(`window.atelierVideoSeconds = 8; window.__sent = null; window.__fetch = window.fetch;
      window.fetch = (u, o) => { if (String(u).startsWith('/api/atelier?')) window.__sent = { url: String(u), body: o.body }; return window.__fetch(u, o); };
      document.querySelector('.at-tools [data-s="30"]').click(); document.querySelector('.at-tools [data-at="skip"]').click()`);
    await until(`!document.querySelector('.at-tools [data-at="save"]').disabled`, 'save is ready');
    await b.eval(`document.querySelector('.at-tools [data-at="save"]').click()`);
    await until(`!!document.querySelector('.at-where [data-at="here"]')`, 'where to save is asked first');
    await b.eval(`document.querySelector('.at-where [data-at="here"]').click()`);
    await until(`/Saved as/.test(document.querySelector('.at-note').textContent)`, 'the video is saved', 480);
    const video = await b.eval(`(async () => { const blob = window.__sent.body, bytes = await blob.arrayBuffer(), ctx = new AudioContext();
      const sound = await ctx.decodeAudioData(bytes); const d = sound.getChannelData(0); let e = 0; for (let i = 0; i < d.length; i++) e += d[i] * d[i]; ctx.close(); window.fetch = window.__fetch;
      return { type: blob.type, seconds: sound.duration, loud: Math.sqrt(e / d.length), mb: blob.size / 1e6 }; })()`);
    console.log('      video: ' + video.type + ', ' + video.seconds.toFixed(1) + ' s, ' + video.mb.toFixed(1) + ' MB, sound level ' + video.loud.toFixed(3));
    ok(video.loud > 0.02, 'the video has its music');
    ok(video.seconds > 8 && video.seconds < 14, 'it has the video pace, not the Quick one being watched: ' + video.seconds.toFixed(1));
    ok(await b.eval(`[...document.querySelectorAll('.at-tools [data-s]')].every(x => !x.disabled)`), 'the speeds are free again');
    await b.eval(`delete window.atelierVideoSeconds; document.querySelector('.at-tools [data-s="75"]').click()`);
    await b.eval(`document.querySelector('.at-styles [data-style="natural"]').click(); location.hash = '#/home'`); await sleep(500);
  });
  await test('Atelier: its own Settings, apart from the Gallery; it adapts by itself and says how', async () => {
    if (!await b.eval(`fetch('/api/v1/hello').then(r => r.json()).then(d => !!d.atelier)`)) return;
    await b.eval(`location.hash = '#/settings/atelier'`);
    await until(`document.querySelectorAll('button.sw[data-agent]').length === 3`, 'the three Atelier agents');
    ok(await b.eval(`document.querySelectorAll('[data-paint]').length === 6 && !!document.querySelector('[data-at-music]') && !document.querySelector('[data-palette]')`), 'paint and music; no colour system to choose');
    await b.eval(`document.querySelector('[data-paint="oil"]').click()`);
    ok(await b.eval(`localStorage.getItem('velora.atelier.style') === 'oil'`), 'the choice is kept');
    await b.eval(`location.hash = '#/atelier'`);
    await until(`!!document.querySelector('.atelier .mgrid .muse, .atelier .fcard button')`, 'the people or the folders');
    await b.eval(`document.querySelector('.atelier .fcard button')?.click()`);
    await until(`!!document.querySelector('.atelier .mgrid .muse')`, 'the people');
    await b.eval(`document.querySelector('.atelier .mgrid .muse').click()`);
    await until(`!!document.querySelector('.at-pick')`, 'their photos');
    await b.eval(`document.querySelector('.at-pick').click()`);
    await until(`!!(document.querySelector('.at-canvas') || {}).atelier`, 'the drawing', 120);
    ok(await b.eval(`document.querySelector('.at-styles [data-style="oil"]').getAttribute('aria-pressed') === 'true'`), 'it starts with the paint chosen in Settings');
    ok(await b.eval(`/^Adapted to this picture: /.test(document.querySelector('.at-colours').textContent) && document.querySelectorAll('.at-colours i').length === 8`), 'it says how it adapted and shows its colours');
    await b.eval(`localStorage.removeItem('velora.atelier.style'); location.hash = '#/home'`); await sleep(400);
  });
}
