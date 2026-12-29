/* Velora - views/settings/network.js (6.8.6): the Settings topic "Network" with the Wi-Fi rejector (laptop only).
   The owner says which networks Velora must never use (a college, an office, a hostel ...). A blocked network gets no phone door, no
   Beam and no gallery on the phone: Velora sends nothing on it. "Block" works at once; "Unblock" is a question in a native Velora
   window on this PC (an Open password), so this page alone can never take a block off. The list stays on this PC only.
   6.8.10: the Home network card (the judge). It shows what Velora can read about each network this PC is on and says in plain words whether it
   could be your home. "This is my home network" only STARTS a question in a native Velora window on this PC (this page cannot mark anything);
   Forget and the notice switch are the only things the page changes itself. Nothing here opens a door or sends anything. */
import { h, icon } from '../../core/dom.js';
import { get, post } from '../../core/api.js';
import { toast, confirm, nativeAsk } from '../../core/ui.js';
import { row } from './shared.js';

const BY = { 'built-in': 'Blocked by the installer’s list (cannot be changed here)', owner: 'Blocked by you', learned: 'Blocked (learned from a network you blocked)' };

async function act(path, params, okText) {
  try { await post('/api/v1/phone/rejector/' + path, params); if (okText) toast(okText); return true; }
  catch (e) { toast(e.message, true); return false; }
}

function card() {
  const box = h('section.card.nw-card');
  const load = async () => {
    let s;
    try { s = await get('/api/v1/phone/rejector'); } catch { box.replaceChildren(row('Wi-Fi rejector', 'Velora could not read the list just now.', h('span.muted', ''))); return; }
    if (!box.isConnected && box.dataset.drawn) return;
    box.dataset.drawn = '1';
    const again = () => load();

    const now = (s.now || []).map(n => {
      const status = n.blocked ? h('span.nw-tag.bad', BY[n.by] || 'Blocked')
        : h('button.btn.sm', { type: 'button', 'data-rejector-block': n.name, onclick: async () => {
            if (!await confirm({ title: 'Block this network?', text: '“' + n.name + '” will be blocked. Velora will open no phone door on it and send nothing on it, so a phone connected there loses Velora until you unblock it (that needs the master password, or the Open password of any folder you protect, on this PC).', ok: 'Block it' })) return;
            if (await act('block-net', { name: n.name }, 'Blocked. Velora does not use that network.')) again();
          } }, icon('shield'), 'Block this network');
      return h('div.nw-now', { 'data-nw-now': n.name },
        h('span.nw-name', h('b', n.name), h('span.muted', ' · ' + (n.kind === 'wifi' ? 'Wi-Fi' : 'cable') + (n.marked ? ' · marked (trusted hotspot)' : ''))), status);
    });

    const word = h('input.set-find', { type: 'text', placeholder: 'Part of a network name, e.g. a college name', 'aria-label': 'Block networks with this in their name', maxlength: '60', autocomplete: 'off', 'data-rejector-word': '' });
    const add = async () => {
      const w = word.value.trim();
      if (!w) return;
      if (await act('block-word', { word: w }, 'Blocked.')) { word.value = ''; again(); }
    };
    word.addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); add(); } });

    const mine = (s.entries || []).map(e => h('div.nw-entry', { 'data-nw-entry': e.id },
      h('span.nw-name', h('b', e.label), h('span.muted', e.kind === 'net' ? ' · this network' : ' · any network with this in its name')),
      h('button.btn.ghost.sm', { type: 'button', 'data-rejector-unblock': e.id, onclick: async () => {
        const a = await nativeAsk('rejector-unblock', null, 'Unblock a network', { entry: e.id });
        if (a.state === 'allowed') toast('Unblocked.');
        again();
      } }, 'Unblock')));

    const only = h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(!!s.only), 'aria-label': 'Only my marked networks', 'data-rejector-only': '', onclick: async () => {
      if (!s.only && !await confirm({ title: 'Use only your marked networks?', text: 'Velora will open its phone door only on phone hotspots you marked as trusted (Devices > Make it Private, “always”) and on your home network (marked above). Every other network, even a private one, is left alone. You can switch this off here at any time.', ok: 'Turn it on' })) return;
      if (await act('only', { on: s.only ? '0' : '1' }, s.only ? 'Velora may use any private network again.' : 'Velora uses only your marked networks.')) again();
    } });

    box.replaceChildren(
      row('Wi-Fi rejector', 'Never use Velora’s phone door on a school, college, office or public network. A network you block gets no phone door, no Beam and no gallery on the phone, and Velora sends nothing on it. Everything here is kept on this PC only.', h('span.muted', ''), 'rejector'),
      h('div.nw-block', h('h3', 'Networks this PC is on now'), now.length ? h('div.nw-list', now) : h('p.muted', 'This PC is not on any network right now.')),
      row('Block by a word in the name', 'Any network with this word in its name is never used (at least 3 letters). Use it for a college or an office: its other Wi-Fi names are caught too.',
        h('div.row', { style: { gap: '8px', flexWrap: 'wrap' } }, word, h('button.btn.sm', { type: 'button', 'data-rejector-add': '', onclick: add }, 'Block')), 'rejectorword'),
      h('div.nw-block', h('h3', 'Blocked by you'), mine.length ? h('div.nw-list', mine) : h('p.muted', 'Nothing yet. Velora blocks only what the installer’s list and you name.')),
      (s.builtin || s.learned) ? h('p.small.muted', (s.builtin ? s.builtin + ' network rule' + (s.builtin === 1 ? '' : 's') + ' from the installer (cannot be removed here). ' : '') + (s.learned ? s.learned + ' learned by Velora (the same network under another name).' : '')) : null,
      row('Only my marked networks', s.only ? 'On. Velora works only on phone hotspots you marked as trusted and on your home network; every other network is left alone.' : 'Off (the default). Velora may use any Private network Windows lists, except the blocked ones. Turn it on if you want to be sure it never runs anywhere new: only your trusted hotspots and your home network (marked above) are used.', only, 'rejectoronly'));
  };
  load();
  return box;
}

/* ---------- 6.8.10: Home network (the judge) ---------- */
const HSTATE = { refused: 'Not a home network', unsure: 'Cannot tell yet', public: 'Windows says Public', wait: 'Looking at the router', new: 'Could be your home', router: 'Router looks different', home: 'Your home network' };

function homeCard() {
  const box = h('section.card.nw-card.hn-card');
  const load = async () => {
    let s;
    try { s = await get('/api/v1/phone/home'); } catch { box.replaceChildren(row('Home network', 'Velora could not read the networks just now.', h('span.muted', ''))); return; }
    if (!box.isConnected && box.dataset.drawn) return;
    box.dataset.drawn = '1';
    const again = () => load();

    const nets = (s.nets || []).map(n => {
      const facts = [n.kind === 'wifi' ? 'Wi-Fi' : 'cable', n.authText, n.routerEnd ? 'router address ends in ' + n.routerEnd : '', n.subnet].filter(Boolean).join(' · ');
      let act = null;
      if (n.canMark) act = h('button.btn.sm', { type: 'button', 'data-home-mark': n.name, onclick: async () => {
        const a = await nativeAsk('home-mark', null, n.state === 'router' ? 'Still your home network?' : 'Is this your home network?', { name: n.name });
        if (a.state === 'allowed') toast('Marked. Velora remembers it on this PC only.');
        again();
      } }, icon('home'), n.state === 'router' ? 'Yes, still my home' : 'This is my home network');
      else if (n.canPrivate) act = h('button.btn.sm', { type: 'button', 'data-home-private': n.name, onclick: async () => {
        try { await post('/api/v1/phone/private', { name: n.name }); toast('Windows now calls it Private.'); } catch (e) { toast(e.message, true); }
        again();
      } }, icon('shield'), 'Make it Private');
      else if (n.state === 'home') act = h('span.nw-tag', 'Marked');
      else if (n.state === 'refused') act = h('span.nw-tag.bad', HSTATE.refused);
      return h('div.hn-net', { 'data-home-net': n.name, 'data-home-state': n.state },
        h('div.hn-top', h('span.nw-name', h('b', n.name), h('span.muted', ' · ' + (HSTATE[n.state] || ''))), act),
        h('p.small.muted', facts), h('p.small', n.text), n.notice ? h('p.small.muted', n.notice) : null);
    });

    const marked = (s.marked || []).map(e => h('div.nw-entry', { 'data-home-entry': e.id },
      h('span.nw-name', h('b', e.name), h('span.muted', ' · ' + (e.routerEnd ? 'router ends in ' + e.routerEnd + ' · ' : '') + e.subnet + (e.here ? ' · here now' : '') +
        (e.expired ? ' · not seen for over a year: Velora asks again' : ' · trusted ' + e.daysLeft + ' more day' + (e.daysLeft === 1 ? '' : 's') + ' without being seen'))),
      h('button.btn.ghost.sm', { type: 'button', 'data-home-forget': e.id, onclick: async () => {
        if (!await confirm({ title: 'Forget this home network?', text: 'Velora will no longer trust it as your home. You can mark it again any time you are on it.', ok: 'Forget it' })) return;
        try { await post('/api/v1/phone/home/forget', { id: e.id }); toast('Forgotten.'); } catch (x) { toast(x.message, true); }
        again();
      } }, 'Forget')));

    const notice = h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(!!s.notice), 'aria-label': 'Tell me when my home router looks different', 'data-home-notice': '', onclick: async () => {
      try { await post('/api/v1/phone/home/notice', { on: s.notice ? '0' : '1' }); toast(s.notice ? 'No notice any more. Settings still shows it.' : 'Velora will tell you.'); } catch (x) { toast(x.message, true); }
      again();
    } });

    box.replaceChildren(
      row('Home network', 'Says whether a network could be your home. A college, office, hotel, cafe or open Wi-Fi never is. It only judges: nothing is opened and nothing is sent. Kept on this PC only.',
        h('button.btn.ghost.sm', { type: 'button', 'data-home-look': '', onclick: again }, 'Look again'), 'homenet'),
      h('div.nw-block', h('h3', 'Networks this PC is on now'), nets.length ? h('div.nw-list', nets) : h('p.muted', 'This PC is not on any network right now.')),
      h('div.nw-block', h('h3', 'Your home networks'), marked.length ? h('div.nw-list', marked) : h('p.muted', 'None yet. A marked home network stays trusted for about a year without being seen. It is asked about again only when its router really looks different.')),
      row('Tell me when my home router looks different', s.notice ? 'On. If a network looks like your home but its router is not the one you marked, Velora shows one notice on this PC and asks you here. It changes nothing by itself.' : 'Off. Settings still shows the question here when you look.', notice, 'homenotice'));
  };
  load();
  return box;
}

/* ---------- 6.8.11: Ways to connect (the Conductor) + the Home Wi-Fi way (the home engine) ---------- */
const MODES = [['Automatic', 'Automatic'], ['HomeOnly', 'Home only'], ['HotspotOnly', 'Hotspot only'], ['Both', 'Both']];
const MODE_TEXT = {
  Automatic: 'Velora picks by itself: home Wi-Fi on your marked home network, the phone hotspot anywhere else. A switch waits about 20 seconds, and a running Beam transfer is not cut.',
  HomeOnly: 'Only the home Wi-Fi way. The hotspot way rests (no door open) even on a phone hotspot.',
  HotspotOnly: 'Only the phone-hotspot way, exactly as before. The home Wi-Fi way rests.',
  Both: 'Both ways at once (for a laptop with two Wi-Fi adapters on two networks). There is still only one Beam transfer at a time across both.'
};
const STATE_WORD = { active: 'Active', resting: 'Resting', off: 'Off' };
const BEAM_HOME = [[0, 'Off'], [1, 'Gentle'], [2, 'Very gentle']];

/* 7.0.0: the engine slider. Left = the phone-hotspot engine, right = the Home Wi-Fi engine.
   In Automatic it only SHOWS which engine the conductor has awake and moves by itself when the conductor switches.
   A manual move is never silent: a dialog says what it changes and the owner must accept; "Cancel" puts the slider back. */
const MODE_NAME = { Automatic: 'Automatic', HomeOnly: 'Home only', HotspotOnly: 'Hotspot only', Both: 'Both' };
function enginePos(s) {
  if (s.mode === 'HomeOnly') return 1;
  if (s.mode === 'HotspotOnly') return 0;
  const home = (s.ways || []).find(w => w.id === 'home');
  return home && home.state === 'active' ? 1 : 0;
}
function engineSig(s) { return s.mode + '|' + (s.ways || []).map(w => w.id + ':' + w.state).join(','); }
function engineWords(s) {
  const act = (s.ways || []).filter(w => w.state === 'active').map(w => w.id);
  const now = act.length === 0 ? 'Neither engine is open right now.' : act.length > 1 ? 'Both engines are open.' : act[0] === 'home' ? 'The Home Wi-Fi engine is in charge now.' : 'The phone-hotspot engine is in charge now.';
  if (s.mode === 'Automatic') return 'Automatic is moving this slider for you. ' + now;
  if (s.mode === 'Both') return 'Both engines are switched on together, so there is nothing to slide. Choose Automatic, Home only or Hotspot only above to use the slider.';
  return 'You set this by hand (' + MODE_NAME[s.mode] + '). Velora will not move it until you press Automatic above. ' + now;
}
/* 7.1.1 (owner): "Home only" with the Home Wi-Fi way switched off closed BOTH ways - no phone could connect and none could be added,
   and nothing said why. So picking a way that needs the home door offers to turn it on in the same step, and the card says plainly
   when nothing can open. */
const DOOR_TEXT = 'Velora will open one encrypted door (TLS 1.3 only) on your home Wi-Fi, only on a network you marked as your home and only for phones you paired. You can turn it off here at any time.';
const needsDoor = (s, m) => (m === 'HomeOnly' || m === 'Both') && !s.door;

function engineSlider(s, run, hold) {
  const pos = enginePos(s);
  const input = h('input', { type: 'range', 'data-engine-slider': '', 'aria-label': 'Engine: phone hotspot on the left, Home Wi-Fi on the right' });
  input.min = '0'; input.max = '1'; input.step = '1'; input.value = String(pos);
  input.disabled = s.mode === 'Both';
  input.setAttribute('aria-valuetext', pos ? 'Home Wi-Fi' : 'Phone hotspot');
  const back = () => { input.value = String(pos); };
  input.addEventListener('pointerdown', () => hold(true));
  input.addEventListener('change', async () => {
    const want = Number(input.value);
    if (want === pos) { hold(false); return; }
    const toHome = want === 1;
    const from = MODE_NAME[s.mode] || s.mode;
    const to = toHome ? 'Home only' : 'Hotspot only';
    const homeOff = needsDoor(s, toHome ? 'HomeOnly' : 'HotspotOnly');
    const ok = await confirm({
      title: toHome ? 'Move to the Home Wi-Fi engine?' : 'Move to the phone-hotspot engine?',
      text: 'Doing this changes “Which way to connect” from ' + from + ' to ' + to + '. ' +
        (toHome ? 'The phone-hotspot engine will rest: its door closes. ' : 'The Home Wi-Fi engine will rest: its door closes. ') +
        'Velora will stop switching by itself until you press Automatic again. The change is instant; a transfer already moving on the other engine gets up to 2 minutes to finish, then it stops.' +
        (homeOff ? ' The Home Wi-Fi way is switched off, so this also turns it on: ' + DOOR_TEXT : '') +
        (toHome ? ' It still opens only on a network you marked as home, and only for paired phones.' : '') +
        ' Do you accept?',
      ok: 'Yes, change it'
    });
    hold(false);
    if (!ok) { back(); return; }
    if (homeOff && !await run('door', { on: '1' })) return;
    await run('mode', { m: toHome ? 'HomeOnly' : 'HotspotOnly' }, toHome ? 'Now using the Home Wi-Fi engine only.' : 'Now using the phone-hotspot engine only.');
  });
  input.addEventListener('keydown', () => hold(true));
  const release = () => { if (input.value === String(pos)) hold(false); };
  input.addEventListener('pointerup', release); input.addEventListener('keyup', release); input.addEventListener('blur', release);
  return h('div.wy-engine', { 'data-engine': pos ? 'home' : 'hotspot', 'data-engine-mode': s.mode },
    h('span.wy-end' + (pos ? '' : '.on'), 'Phone hotspot'), input, h('span.wy-end' + (pos ? '.on' : ''), 'Home Wi-Fi'));
}

let advOpen = false;                   // 7.2.0: "Advanced" stays as the owner left it while the card is drawn again

function waysCard() {
  const box = h('section.card.wy-card');
  let timer = null, held = false, sig = '', seen = '';
  // the slider follows the conductor: while the owner is not touching it, look every 3 s and redraw once two looks in a row
  // agree that the conductor has switched (a moment of change in between does not make the card blink)
  const watch = setInterval(async () => {
    if (!box.isConnected && box.dataset.drawn) { clearInterval(watch); return; }
    if (held || document.hidden || !box.dataset.drawn) return;
    try {
      const s = await get('/api/v1/phone/network'), now = engineSig(s);
      if (held) return;
      if (now === sig) { seen = ''; return; }
      if (now === seen) { seen = ''; load(); } else seen = now;
    } catch { /* the next look tries again */ }
  }, 3000);
  const load = async () => {
    clearTimeout(timer);
    let s, p = null;
    try { p = await get('/api/v1/phone'); } catch { /* the hotspot's row is then left out */ }
    try { s = await get('/api/v1/phone/network'); } catch { box.replaceChildren(row('Ways to connect', 'Velora could not read this just now.', h('span.muted', ''))); return; }
    if (!box.isConnected && box.dataset.drawn) return;
    box.dataset.drawn = '1';
    sig = engineSig(s); held = false;
    const again = () => load();
    const run = async (path, params, okText) => { let done = false; try { await post('/api/v1/phone/network/' + path, params); done = true; if (okText) toast(okText); } catch (e) { toast(e.message, true); } again(); return done; };
    const useMode = async m => {
      if (needsDoor(s, m)) {
        if (!await confirm({ title: 'Turn on the home Wi-Fi way too?', text: '“' + MODE_NAME[m] + '” needs the Home Wi-Fi way, which is switched off. Without it nothing opens on your home Wi-Fi and no phone can connect there. ' + DOOR_TEXT, ok: 'Turn it on' })) return;
        if (!await run('door', { on: '1' })) return;
      }
      await run('mode', { m }, 'Saved.');
    };

    const mode = h('div.seg', { role: 'group', 'aria-label': 'Which way to connect' }, MODES.map(([v, t]) =>
      h('button', { type: 'button', 'data-way-mode': v, 'aria-pressed': String(s.mode === v), onclick: () => useMode(v) }, t)));

    const door = h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(!!s.door), 'aria-label': 'Home Wi-Fi way', 'data-home-door': '', onclick: async () => {
      if (!s.door && !await confirm({ title: 'Turn on the home Wi-Fi way?', text: 'Velora will open ONE encrypted door (TLS 1.3 only) on your home Wi-Fi, but only while this PC is on a network you marked as your home, and only for phones you paired. Everyone else gets no answer at all. Windows Firewall gets one rule for it (made by Velora’s helper, only while the door is open). You can turn it off here at any time.', ok: 'Turn it on' })) return;
      run('door', { on: s.door ? '0' : '1' }, s.door ? 'The home Wi-Fi way is off. Nothing listens on your home Wi-Fi.' : 'The home Wi-Fi way is on.');
    } });

    // 7.6.2 (owner): the PC's own hotspot, switched on and off here too (Devices shows the codes to join it)
    const lap = p && p.laptop && p.laptop.capable ? p.laptop : null;
    const lapSwitch = lap ? h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(!!lap.on), 'aria-label': 'Laptop hotspot', 'data-set-laptop-hotspot': '', disabled: !p.enabled && !lap.on, onclick: async e => {
      e.currentTarget.disabled = true;                               // Windows takes some seconds to start it
      try { await post('/api/v1/phone/laptop', { on: lap.on ? '0' : '1' }); toast(lap.on ? 'This PC’s hotspot is off.' : 'This PC’s hotspot is on.'); } catch (x) { toast(x.message, true); }
      again();
    } }) : null;

    const ways = (s.ways || []).map(w => h('div.wy-way', { 'data-way': w.id, 'data-way-state': w.state },
      h('div.hn-top', h('span.nw-name', h('b', w.label), h('span.muted', ' · ' + (w.present ? 'its network is here' : 'its network is not here') + (w.busy ? ' · a transfer is moving' : ''))), h('span.nw-tag' + (w.state === 'active' ? '.ok' : ''), STATE_WORD[w.state] || w.state)),
      h('p.small', w.why || '')));

    const beam = h('div.seg', { role: 'group', 'aria-label': 'Beam speed on the home Wi-Fi' }, BEAM_HOME.map(([v, t]) =>
      h('button', { type: 'button', 'data-home-beam': String(v), 'aria-pressed': String(s.beam === v), onclick: () => run('beam', { level: String(v) }, 'Saved.') }, t)));

    // the self-test: only when the owner presses the button; a paired phone on the home Wi-Fi measures
    const t = s.selftest || { state: 'idle' };
    const open = !!(s.home && s.home.listening);
    let testControl = h('button.btn.sm', { type: 'button', 'data-home-test': '', disabled: !open, onclick: () => run('selftest', {}, 'Waiting for a phone. Open Velora on a paired phone that is on your home Wi-Fi.') }, icon('wifi'), 'Test the home Wi-Fi');
    let testBody = null;
    if (t.state === 'waiting') {
      testControl = h('button.btn.ghost.sm', { type: 'button', 'data-home-test-cancel': '', onclick: () => run('selftest/cancel', {}) }, 'Cancel');
      testBody = h('p.small.wy-wait', { 'data-home-test-state': 'waiting' }, 'Waiting for a paired phone on your home Wi-Fi (' + t.left + ' s left). Open Velora on the phone: it measures by itself, about 2 MB each way.');
      timer = setTimeout(again, 2500);
    } else if ((t.state === 'done' || t.state === 'timeout') && t.result) {
      testBody = h('div.wy-result', { 'data-home-test-state': t.state, 'data-home-test-level': t.result.level },
        h('b', t.result.title), t.result.phone ? h('span.muted', ' · ' + t.result.phone) : null, h('p.small.wy-text', t.result.text));
    }

    // said in words, with the one button that fixes it
    const none = !(s.ways || []).some(w => w.state === 'active' && w.present);
    const stuck = !s.door && (s.mode === 'HomeOnly' || (none && s.mode !== 'HotspotOnly'))
      ? h('div.nw-block.wy-stuck', { role: 'status', 'data-way-stuck': '' },
        h('b', s.mode === 'HomeOnly' ? 'No phone can connect right now' : 'On your home Wi-Fi? Phones cannot reach this PC there yet'),
        h('p.small', s.mode === 'HomeOnly' ? '“Home only” is chosen but the Home Wi-Fi way is switched off, so both ways are closed. Adding a phone does not work either.' : 'The Home Wi-Fi way is switched off, and no phone hotspot is here. Turn it on to connect over your home Wi-Fi.'),
        h('button.btn.sm.primary', { type: 'button', 'data-way-fix': '', onclick: async () => {
          if (!await confirm({ title: 'Turn on the home Wi-Fi way?', text: DOOR_TEXT, ok: 'Turn it on' })) return;
          if (await run('door', { on: '1' }, 'The home Wi-Fi way is on. Open Devices and scan the Reconnect code with your phone once.') && s.mode === 'HomeOnly') await run('mode', { m: 'Automatic' });
        } }, icon('wifi'), 'Turn on Home Wi-Fi way'))
      : null;

    const advanced = h('details.nw-adv', { open: advOpen || null, ontoggle: e => { advOpen = e.target.open; } },
      h('summary', h('b', 'Advanced'), h('span.muted.small', ' - the engine slider and Beam speed')),
      row('Engine', engineWords(s), engineSlider(s, run, v => { held = v; }), 'engine'),
      row('Beam speed on the home Wi-Fi', 'A home Wi-Fi is shared with the family, so Beam starts gentle there: Gentle is 10 MB/s, Very gentle 4 MB/s, Off = as fast as the Wi-Fi allows. The hotspot way keeps your Beam setting.', beam, 'homebeam'));

    box.replaceChildren(
      ...(stuck ? [stuck] : []),
      h('div.nw-block', h('h3', 'The two ways right now'), h('div.nw-list', ways.length ? ways : [h('p.muted', 'Nothing to show yet.')]),
        h('p.small.muted.nw-note', 'A phone with the Velora app finds this laptop by itself, whichever way is open.')),
      row('Which way to connect', MODE_TEXT[s.mode] || '', mode, 'ways'),
      row('Home Wi-Fi way', s.door
        ? 'On. It opens only on a network you marked as your home (below) and only for paired phones, encrypted (TLS 1.3).'
        : 'Off (the default). Nothing listens on your home Wi-Fi, whatever the home network below says. Phones keep using your phone’s hotspot as before.', door, 'homedoor'),
      ...(lap ? [row('Laptop hotspot', !lap.on
        ? (p.enabled ? 'Off. For routers that keep the phone and this PC apart: this PC stays on its Wi-Fi and makes a small one of its own for the phone, with no internet in it.' : 'Phones are switched off (Devices).')
        : lap.why || 'On. Your phone joins the Wi-Fi “' + lap.name + '”. The codes to join it are in Devices.', lapSwitch, 'laptophotspot')] : []),
      advanced,
      row('Test the home Wi-Fi', open ? 'Checks that a paired phone reaches this laptop through your router, and how fast. No internet is used. If it fails it says why.' : 'Available while the home door is open: ' + ((s.home && s.home.why) || 'turn the home Wi-Fi way on and be on your marked home network.'), testControl, 'hometest'),
      ...(testBody ? [testBody] : []));                      // 7.0.0: no result yet = nothing (a bare null was drawn as the word "null")
  };
  load();
  return box;
}

/* 7.2.0 (owner): the three parts are closed headings - a part's settings appear only when it is clicked (one open at a time). */
let openPart = 'ways';
function part(id, title, hint, content) {
  return h('details.nw-sec', { 'data-nw-sec': id, name: 'nw-sec', open: openPart === id || null, ontoggle: e => { if (e.target.open) openPart = id; else if (openPart === id && e.target.isConnected) openPart = ''; } },
    h('summary', h('span.nw-sec-text', h('b', title), h('small', hint)), icon('chevron')), content);
}

export const network = {
  id: 'network', title: 'Network', icon: 'wifi', where: 'pc',
  summary: () => 'Ways to connect, block networks, mark your home network',
  cards: () => [part('ways', 'Ways to connect', 'Home Wi-Fi and phone hotspot: which one, and is it ready', waysCard()),
    part('home', 'Home network', 'Mark your own Wi-Fi as home', homeCard()),
    part('reject', 'Wi-Fi rejector', 'Networks Velora must never use', card())]
};
