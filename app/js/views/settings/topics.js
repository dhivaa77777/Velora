/* Velora - views/settings/topics.js (5.0): the Settings topics. Each topic is { id, title, icon, where, summary(), cards() }:
   cards() returns the section's headings + cards; the same cards are used on the PC (all topics on one page, a topic list
   beside them) and on the phone (a list of topics, each opening its own page). Nothing from 4.5.5 is left out - every
   row is still here, grouped by what it is about. */
import { h, icon } from '../../core/dom.js';
import { folders, host, state, isPhone, checkUpdateNow } from '../../core/store.js';
import { MODES, TOOLS } from '../../gallery/modes.js';
import { post } from '../../core/api.js';
import { nativeAsk, prefs, setPref, toast, confirm } from '../../core/ui.js';
import { autoLock } from '../../core/format.js';
import { describe } from '../../core/theme.js';
import { row, seg, switchRow, saveBar, refreshView } from './shared.js';
import { lockAll } from '../../core/lock.js';                       // 5.0: on a phone this locks the folders open for it (lock-all is refused from a phone)

const okHere = (w, phone) => w === 'all' || (w === 'phone') === phone;
const withClass = (el, ...c) => { el.classList.add(...c); return el; };

/* ---------- Look: theme (System / Dark / Light only) + the add-ons + motion + text ---------- */
const look = {
  id: 'look', title: 'Look', icon: 'sun', where: 'all',
  summary: () => describe() + ' · text ' + Math.round(+prefs().text * 100) + '%',
  cards: phone => [
    h('h2.section-title', 'Look · this ' + (phone ? 'phone' : 'device')),
    h('section.card',
      row('Theme', 'Dark suits photos best. System follows ' + (phone ? 'the phone.' : 'Windows.'), seg('theme', [['system', 'System'], ['dark', 'Dark'], ['light', 'Light']], 'Theme')),
      row('Motion', 'Animations. System follows ' + (phone ? 'the phone.' : 'Windows.'), seg('motion', [['system', 'System'], ['on', 'On'], ['off', 'Off']], 'Motion')),
      row('Text size', 'Makes words larger.', seg('text', [['1', '100%'], ['1.125', '112%'], ['1.25', '125%']], 'Text size'))),
    h('h2.section-title', 'Look · add-ons'),
    h('section.card.glass.addons',
      withClass(switchRow(['glacier', 'Glacier look', 'Frosted glass over the whole app, in Dark or Light. Photos are never touched.' +
        (phone ? ' A lighter version on the phone, for this phone only.' : ' The colour behind it drifts slowly.')]), 'glacier-row'),
      withClass(switchRow(['neon', 'Neon look', 'Glowing edges and accents over the whole app - bright at night in Dark, deeper ink in Light. Photos are never touched.' +
        ' With Glacier on too, the two mix: frosted glass with neon edges.' + (phone ? ' A lighter glow on the phone, for this phone only.' : '')]), 'glacier-row', 'neon-row'),
      h('p.small.muted.addon-note', 'Add-ons are optional. Either, both or none - each works with Dark, Light and System.'),
      saveBar())
  ]
};

/* ---------- Gallery: the ways to look, the live pages, the tools (two cards, a Save bar in each - as 4.5.5) ---------- */
const gallery = {
  id: 'gallery', title: 'Gallery', icon: 'gallery', where: 'all',
  summary: () => 'Ways to look' + (isPhone() ? ', live pages' : '') + ' and tools',
  cards: phone => {
    const modes = MODES.filter(m => okHere(m[4], phone));
    const looks = modes.filter(m => m[5] === 'look'), lives = modes.filter(m => m[5] === 'live');
    const tools = TOOLS.filter(t => okHere(t[4], phone)).map(t => ['tool:' + t[0], t[1], t[2]]);
    return [
      h('h2.section-title', 'Gallery · Ways to look'),
      h('section.card.glass', row('Muses', 'Every person and her photos. Always on.', h('span.muted', 'Always on')), looks.map(switchRow), saveBar()),
      h('h2.section-title', phone ? 'Gallery · Live and tools' : 'Gallery · Tools'),
      h('section.card.glass', lives.map(switchRow), tools.map(switchRow), saveBar())
    ];
  }
};

/* ---------- Music ---------- */
const music = {
  id: 'music', title: 'Music', icon: 'music', where: 'all',
  summary: () => 'Velora’s own music, made on this ' + (isPhone() ? 'phone' : 'PC'),
  cards: phone => [
    h('h2.section-title', 'Music'),
    h('section.card',
      row('Music for every page', 'Velora writes its own music on this ' + (phone ? 'phone' : 'PC') + '. Off until you press play. Nothing is downloaded.',
        h('button.btn.sm', { type: 'button', onclick: async () => { const m = await import('../../sound/player.js'); m.toggle(); } }, icon('music'), 'Play / pause')),
      row('Choose the kind of music', 'Pick the kind of music (or press M).', h('button.btn.sm', { type: 'button', onclick: () => { const b = document.querySelector('.md-open'); if (b) b.click(); } }, 'Open the music panel')))
  ]
};

/* ---------- This phone / This window ---------- */
const device = {
  id: 'device', title: 'This window', icon: 'laptop', where: 'all',
  titleFor: phone => phone ? 'This phone' : 'This window',
  iconFor: phone => phone ? 'phone' : 'laptop',
  summary: () => isPhone() ? 'Shake, battery saving, lock' : 'Lock everything, sign out',
  cards: phone => {
    const hs = host(), p = prefs();
    const shake = phone ? row('Shake for a surprise', 'Shake the phone for a random muse.',
      h('div.seg', { role: 'group', 'aria-label': 'Shake for a surprise' }, [['on', 'On'], ['off', 'Off']].map(([v, t]) =>
        h('button', { type: 'button', 'aria-pressed': String((p.shake || 'on') === v), onclick: async () => {
          if (v === 'on') { const t2 = await import('../../gallery/touch.js'); if (!await t2.askMotion()) { toast('The phone did not allow motion.', true); return; } }
          setPref('shake', v); toast(v === 'on' ? 'Shake the phone for a surprise.' : 'Shaking does nothing now.'); refreshView();
          if (v === 'on') location.reload();                              // starts listening (and stops after Off on the next start)
        } }, t)))) : null;
    // 5.0 Phone Assist: low battery (20 % or less, not charging) or Data Saver -> calmer effects; photos keep their quality
    const calm = phone ? row('Save battery', 'On low battery or with Data Saver on, Velora calms its moving effects by itself. Photos keep their full quality.',
      seg('assist_calm', [['on', 'On'], ['off', 'Off']], 'Save battery')) : null;
    return [
      h('h2.section-title', phone ? 'This phone' : 'This window'),
      h('section.card',
        shake, calm,
        row('Lock everything', phone ? 'Locks the folders open on this phone now (the same as Lock in the bar below).' : 'Locks every folder now' + (hs.panicKey ? ' (same as ' + hs.panicKey + ').' : '.'),
          h('button.btn.sm', { type: 'button', onclick: lockAll }, icon('lock'), phone ? 'Lock' : 'Lock all')),
        phone ? null : row('Sign out', 'Closes Velora in this window. Opening it again asks Velora once more.', h('button.btn.sm.ghost', { type: 'button', onclick: signOut }, icon('signout'), 'Sign out')))
    ];
  }
};

/* ---------- Security & backup (the PC only: a phone can only open folders) ---------- */
const security = {
  id: 'security', title: 'Security & backup', icon: 'shield', where: 'pc',
  summary: () => { const hs = host(); return (hs.panicKey ? 'Panic key ' + hs.panicKey : 'No panic key') + ' · backup kit'; },
  cards: () => {
    const hs = host(), list = folders();
    return [
      h('h2.section-title', 'Security'),
      h('section.card',
        row('Panic key', hs.panicKey ? 'Press ' + hs.panicKey + ' anywhere to lock everything at once.' : 'Not set.'),
        row('Default auto-lock', autoLock(hs.idleMinutes == null ? 5 : hs.idleMinutes, 0).replace(' (default)', '') + ' of inactivity (folders set to “default”).'),
        row('Lock Windows after 3 wrong passwords', hs.pcLock ? 'On' : 'Off'),
        h('div.row', { style: { marginTop: '12px' } }, h('button.btn', { type: 'button', disabled: !list.length, onclick: () => change(list) }, icon('key'), 'Change'))),
      h('h2.section-title', 'Backup kit'),
      h('section.card', row('Save or restore the kit', 'One encrypted file with every folder’s passwords and settings - for a new PC or after reinstalling Windows.',
        h('button.btn.sm', { type: 'button', onclick: () => kit(list) }, icon('export'), list.length ? 'Backup kit' : 'Restore a kit')))
    ];
  }
};

/* ---------- About & updates ---------- */
const about = {
  id: 'about', title: 'About & updates', icon: 'check', where: 'all',
  summary: () => 'Velora ' + (state.hello ? state.hello.version : ''),
  cards: () => {
    const hs = host();
    return [
      h('h2.section-title', 'About'),
      h('section.card', h('dl.facts',
        h('dt', 'Version'), h('dd', 'Velora ' + (state.hello ? state.hello.version : '')),
        h('dt', 'Updates'), h('dd', h('button.btn.sm#upd-btn', { type: 'button', onclick: checkForUpdate }, icon('undo'), 'Check for updates'),
          h('div.muted.small#upd-msg', { role: 'status', 'aria-live': 'polite', style: { marginTop: '6px' } }, 'Velora also checks when you come back to it.')),
        h('dt', 'Helper'), h('dd', hs.helper === false ? 'Not running' : 'Running'),
        h('dt', 'Privacy'), h('dd', 'Everything stays on this PC and your paired phones. No account, no internet, no tracking.')))
    ];
  }
};

/** The topics in order, for this device. */
export function topics(phone = isPhone()) { return [look, gallery, music, device, security, about].filter(t => okHere(t.where, phone)); }
export const titleOf = (t, phone) => t.titleFor ? t.titleFor(phone) : t.title;
export const iconOf = (t, phone) => t.iconFor ? t.iconFor(phone) : t.icon;

/* ---------- actions (unchanged from 4.5.5) ---------- */
async function change(list) {
  const a = await nativeAsk('settings', list[0].id, 'Panic key & auto-lock');
  if (a.state === 'allowed') toast('Saved.');
}
async function kit(list) {
  const a = await nativeAsk('kit', list.length ? list[0].id : null, 'Backup kit');
  if (a.state === 'allowed') toast('Done.');
}
async function checkForUpdate() {
  const btn = document.getElementById('upd-btn'), msg = document.getElementById('upd-msg');
  const say = t => { if (msg) msg.textContent = t; };
  if (btn) btn.disabled = true;
  say('Checking with your laptop…');
  const r = await checkUpdateNow();
  if (btn) btn.disabled = false;
  if (r.state === 'updating') say('A newer Velora (' + r.version + ') is ready. Updating now…');
  else if (r.state === 'current') say('You have the newest Velora (' + r.version + ').');
  else say('Your laptop could not be reached. Turn on the hotspot, connect the laptop to it, and make sure Velora is running there.');
}
async function signOut() {
  if (!await confirm({ title: 'Sign out of this window?', text: 'Your folders are not affected.', ok: 'Sign out' })) return;
  try { await post('/api/v1/session/end'); } catch { /* */ }
  location.replace('/');
}
