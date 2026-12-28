/* Velora - views/settings/topics.js (5.0): the Settings topics. Each topic is { id, title, icon, where, summary(), cards() }:
   cards() returns the section's headings + cards; the same cards are used on the PC (all topics on one page, a topic list
   beside them) and on the phone (a list of topics, each opening its own page). Nothing from 4.5.5 is left out - every
   row is still here, grouped by what it is about. */
import { h, icon } from '../../core/dom.js';
import { inApp } from '../../core/env.js';
import { checkUpdate, aboutApp } from '../../core/appupdate.js';     // 7.2.0: the Android app asks for a newer one
import { folders, host, state, isPhone, checkUpdateNow } from '../../core/store.js';
import { MODES, TOOLS } from '../../gallery/modes.js';
import { lookPicker } from '../../gallery/terralook.js';
import { get, post } from '../../core/api.js';
import { nativeAsk, prefs, setPref, toast, confirm } from '../../core/ui.js';
import { autoLock } from '../../core/format.js';
import { describe } from '../../core/theme.js';
import { row, seg, switchRow, saveBar, refreshView } from './shared.js';
import { lockAll } from '../../core/lock.js';                       // 5.0: on a phone this locks the folders open for it (lock-all is refused from a phone)
import * as Gpu from '../../core/gpu.js';                          // 5.1: is the graphics chip used for drawing
import { ACCENTS } from '../../core/prefs.js';                      // 5.1: the accent colours
import { groupsCard } from './featgroups.js';
import { masterCard } from './master.js';                                // 7.0.0: the Velora master password (Security & backup)
import { people } from './people.js';                                // 7.0.0: People info (a table about the people of the open folder, PC only)
import { songs } from './songs.js';                                  // 6.4: My songs (folders + the song analyser)
import { beam } from './beam.js';                                   // 6.3: Beam (file transfer)
import { placesCard } from './places.js';                         // 6.8.12: the places this phone knows + the camera box (phone only)
import { atelier } from './atelier.js';                             // 7.5.0: Atelier's own settings, apart from the Gallery's (PC with Atelier only)
import { agents } from './agents.js';                               // 7.3.0: the seven agents (PC only)
import { network } from './network.js';                             // 6.8.6: Network (the Wi-Fi rejector)
import { checkCard, doctorCard, trustCard, exportRow, windowCard, forgetRow, speedCard } from './safety.js';
import { whatsNewCard, helpCard } from './help.js';       // 6.0 WP-04 / WP-09                       // 6.0 WP-80: folded groups of switches from the registry

/** 5.1: the accent colours - applied at once, like Theme (kept on this device only). */
function accentPick() {
  const cur = prefs().accent || 'veil';
  return h('div.seg.accent-pick', { role: 'group', 'aria-label': 'Accent colour' }, ACCENTS.map(([v, name, sw]) =>
    h('button', { type: 'button', 'data-accent': v, 'aria-pressed': String(cur === v), onclick: () => { setPref('accent', v); refreshView(); } },
      h('span.swatch', { 'aria-hidden': 'true', style: { background: sw } }), name)));
}

/* 5.1: This window · Graphics - which graphics chip the window draws with (core/GpuEngine*.cs, GpuPolicy.cs, AppWindow.cs, core/gpu.js).
   Velora's recommendation comes first. A separate card is used only while a laptop is plugged in (and Windows is not
   saving energy); on battery the window moves to the power-saving chip by itself - a short fade, the same page. */
/* "G2 12 s" -> a sentence: which rule holds the change, and for about how long. */
function waitText(pol) {
  const [id, secs] = String(pol.waiting).split(' ');
  const rule = (pol.rules || []).find(r => r[0] === id);
  return 'A change is waiting, about ' + (secs || '?') + ' s (rule ' + id + (rule ? ': ' + rule[1].replace(/\.$/, '') : '') + ').';
}

/* At most ONE note under "Drawing with now": the most important of what the policy is doing right now. */
function policyNote(pol, chips) {
  const aside = pol.setAside || [];
  if (aside.length) return 'Set aside after crashing twice: ' + aside.map(id => (chips.find(c => c.id === id) || { name: id }).name).join(', ') + '. Choose it below to give it one more try.';
  if (pol.flicker) return 'The power kept coming and going, so the card waits until the power has been steady for 10 minutes (rule G4).';
  if (pol.waiting) return waitText(pol);
  return '';
}

/* "More about graphics" (folded): what the chip does, the policy's rules with the one used now marked, the last changes. */
function moreAbout(pol, ruleNow) {
  const rules = pol.rules || [], hist = (pol.history || []).slice().reverse(), now = String(ruleNow || '');
  return [
    h('p.small.muted', 'The graphics chip draws the window: glass, page turns, moving pages and photos on the screen, so the CPU is free for the photo work (unpacking, copies, the folder). With a separate card the Memory book and the moving pages get richer animation. Photo copies stay on the CPU - measured faster there.'),
    rules.length ? h('div.gfx-sub', h('b', 'How Velora decides (the graphics policy)'),
      h('ol.gfx-rules', rules.map(([id, text]) => h('li', { class: now === id ? 'now' : '' }, h('b', id), ' ', text, now === id ? h('span.gfx-badge', 'now') : null)))) : null,
    hist.length ? h('div.gfx-sub.gfx-hist', h('b', 'Recent changes'), h('ul', hist.map(([at, from, to, why, reason]) =>
      h('li', h('span.muted', at + ' '), from + ' → ' + to, h('small', ' · ' + (reason || '') + ' (' + (why || '') + ')'))))) : null];
}

/* A folded part of the card that stays open or closed across redraws (the card is redrawn when the window reports a change). */
function fold(cls, title, kids, open, onToggle) {
  const d = h('details.gfx-fold' + cls, h('summary', title), ...kids.filter(Boolean));
  d.open = !!open;
  d.addEventListener('toggle', () => onToggle(d.open));
  return d;
}

const gb = mb => mb >= 1024 ? (mb / 1024).toFixed(1).replace(/\.0$/, '') + ' GB' : mb + ' MB';
function graphicsCard() {
  const card = h('section.card.gfx-card');
  const opened = { other: null, more: false };                       // what the owner opened stays open
  const fill = g => {
    if (!card.isConnected && card.dataset.drawn) return false;            // Settings was left: stop listening
    card.dataset.drawn = '1';
    if (!Gpu.canChoose()) { card.replaceChildren(row('Graphics chip', Gpu.describe() + ' The chip can be chosen in Velora’s own window.', h('span.muted', ''))); return true; }
    if (!g) { card.replaceChildren(row('Graphics chip', 'Asking Windows which graphics chips this PC has…', h('span.muted', '…'))); return true; }
    const p = g.power || {}, u = g.using || {}, chips = g.chips || [], pol = g.policy || {};
    const rec = chips.find(c => c.recommended), saver = chips.find(c => !c.separate);
    const laptop = !!p.battery;
    const powerText = !laptop ? 'A desktop PC: no battery, so the strongest chip can always be used.'
      : p.words || ('Battery ' + (p.percent >= 0 ? p.percent + '% · ' : '') + (p.plugged ? 'plugged in' : 'on battery') + (p.saver ? ' · Windows is saving energy' : '') + '.');
    const effectsText = p.effects === 'calm' ? ' Battery very low: calm animations until it charges.' : p.effects === 'lite' ? ' Battery low: lighter animations until it charges.' : '';
    const nowText = u.mode === 'none' ? 'The CPU (no graphics chip)' : u.mode === 'windows' ? 'Windows decides' : (u.chip || '…');
    const option = (value, title, text, badge) => h('button.gfx-opt', { type: 'button', 'aria-pressed': String(g.choice === value), onclick: () => {
      if (g.choice === value) return;
      Gpu.choose(value); toast('Graphics: ' + title + '. The window switches if it needs to.');
    } }, h('span.gfx-dot', { 'aria-hidden': 'true' }), h('span.gfx-txt', h('b', title, badge ? h('span.gfx-badge', icon('sparkle'), badge) : null), h('small', text)));
    // the recommendation is always in view; every other choice is folded (open by itself when one of them is chosen)
    const best = rec ? option('auto', 'Recommended: ' + rec.name,
      rec.separate && laptop && saver ? 'The strongest chip while plugged in; ' + saver.name + ' on battery, so the battery lasts. Switches by itself.'
        : 'The strongest graphics chip in this PC.', 'Best') : null;
    const others = chips.map(c => option(c.id, c.name, (c.separate ? 'Separate card · ' + gb(c.mb) + ' of its own memory' + (laptop ? ' · only while plugged in' : '') : 'Built in · shares the PC’s memory · saves battery') + ' · ' + c.brand));
    others.push(option('windows', 'Let Windows decide', 'Windows’ own graphics settings choose (Settings › System › Display › Graphics). Velora does not change them.'));
    others.push(option('none', 'No graphics chip', 'The CPU draws everything, with lighter effects. For a chip that causes trouble.'));
    const otherOpen = opened.other == null ? (g.choice !== 'auto' || !rec) : opened.other;
    const note = policyNote(pol, chips);
    card.replaceChildren(...[                                       // (replaceChildren would write an empty item as "null")
      row('Drawing with now', (u.reason ? u.reason[0].toUpperCase() + u.reason.slice(1) + '. ' : '') + powerText + effectsText, h('b.gfx-now', nowText)),
      note ? h('p.small.gfx-wait', note) : null,
      best ? h('div.gfx-opts', { role: 'group', 'aria-label': 'Recommended graphics chip' }, best) : null,
      fold('.gfx-other', 'Other choices (' + others.length + ')', [h('div.gfx-opts', { role: 'group', 'aria-label': 'Other graphics choices' }, others)], otherOpen, v => { opened.other = v; }),
      fold('.gfx-more', 'More about graphics: how Velora decides, recent changes', moreAbout(pol, u.rule), opened.more, v => { opened.more = v; })].filter(Boolean));
    return true;
  };  fill(Gpu.graphicsNow());
  const stop = Gpu.onGraphics(g => { if (fill(g) === false) stop(); });
  Gpu.ask();
  return card;
}

const okHere = (w, phone) => w === 'all' || (w === 'phone') === phone;
const withClass = (el, ...c) => { el.classList.add(...c); return el; };

/* ---------- Look: theme (System / Dark / Light only) + the add-ons + motion + text ---------- */
const look = {
  id: 'look', title: 'Look', icon: 'sun', where: 'all',
  summary: () => describe() + ' · text ' + Math.round(+prefs().text * 100) + '%',
  cards: phone => [
    h('h2.section-title', 'Look · this ' + (phone ? 'phone' : 'device')),
    h('section.card',
      row('Theme', 'Dark suits photos best. System follows ' + (phone ? 'the phone.' : 'Windows.'), seg('theme', [['system', 'System'], ['dark', 'Dark'], ['light', 'Light']], 'Theme'), 'theme'),
      row('Motion', 'Animations. System follows ' + (phone ? 'the phone.' : 'Windows.'), seg('motion', [['system', 'System'], ['on', 'On'], ['off', 'Off']], 'Motion'), 'motion'),
      row('Animation level', 'How much the extra effects move.', seg('anim', [['full', 'Full'], ['gentle', 'Gentle'], ['off', 'Off']], 'Animation level', null, animDefault()), 'anim'),
      row('Text size', 'Makes words larger.', seg('text', [['1', '100%'], ['1.125', '112%'], ['1.25', '125%']], 'Text size'), 'text'),
      row('Accent colour', 'Buttons, links and highlights.', accentPick(), 'accent')),
    h('h2.section-title', 'Look · add-ons'),
    h('section.card.glass.addons',
      withClass(switchRow(['glacier', 'Glacier look', 'Frosted glass over the whole app.' + (phone ? ' Lighter on a phone.' : '')]), 'glacier-row'),
      withClass(switchRow(['neon', 'Neon look', 'Glowing edges over the whole app.' + (phone ? ' Lighter on a phone.' : '')]), 'glacier-row', 'neon-row'),
      h('p.small.muted.addon-note', 'Optional: either, both or none.'),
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
      h('section.card.glass', row('Muses', 'Every person and her photos.', h('span.muted', 'Always on')), h('div.sw-grid', looks.map(switchRow)), saveBar()),
      h('h2.section-title', 'Gallery · Terra globe'),
      h('section.card.glass', row('Names on the globe', 'Off: photos only, and “Turn to…” finds a person. On: names float over the globe. This device only.', seg('terra_names', [['off', 'Photos only'], ['on', 'Show names']], 'Names on the globe', null, 'off'), 'terranames'),
        row('Globe look', 'The colour between the photos. Applies at once.', lookPicker(), 'terralook')),
      h('h2.section-title', phone ? 'Gallery · Live and tools' : 'Gallery · Tools'),
      h('section.card.glass', h('div.sw-grid', lives.map(switchRow), tools.map(switchRow)), saveBar()),
      h('h2.section-title', 'Gallery · More functions'),
      ...groupsCard(['tools', 'find', 'memories', 'effects']),
      h('section.card', forgetRow())
    ];
  }
};

/* ---------- Gallery folders (5.1.1, core/GalleryChoice.cs): which protected folders - and which of their subfolders - the
   gallery shows. Applies at once. The PC only (folder and subfolder names never go to a phone); the phone shows the topic
   and says where it is done. A folder kept out is protected exactly the same. ---------- */
function galleryFoldersCard() {
  const card = h('section.card.gf-card', row('Gallery folders', 'Reading your folders…', h('span.muted', '…')));
  const opened = new Set();                                         // subfolder lists the owner opened stay open after a change
  let busy = false;
  const send = async (args, done) => {
    if (busy) return; busy = true;
    try { await post('/api/v1/gallery-folders', args); toast(done); }
    catch (e) { toast((e && e.message) || 'That could not be changed just now.'); }
    busy = false; load();
  };
  const load = async () => {
    let r;
    try { r = await get('/api/v1/gallery-folders'); } catch { card.replaceChildren(row('Gallery folders', 'Your folders could not be read just now.', h('span.muted', ''))); return; }
    const list = (r.folders || []).filter(f => f.state !== 'missing');
    if (!list.length) { card.replaceChildren(row('Gallery folders', 'No folder is protected yet. When you protect one, Velora asks whether its pictures go into the gallery.', h('span.muted', ''))); return; }
    card.replaceChildren(h('p.small.muted.gf-intro', 'Which folders show in the gallery. Protection stays the same either way.'),
      ...list.map(f => {
        const sw = h('button.sw', { type: 'button', role: 'switch', 'aria-checked': String(f.show), 'aria-label': f.name + ' in the gallery',
          onclick: () => send({ id: f.id, show: f.show ? '0' : '1' }, f.show ? '“' + f.name + '” is kept out of the gallery.' : '“' + f.name + '” is back in the gallery.') }, h('i'));
        const head = h('div.gf-folder', h('span.gf-ico', icon(f.state === 'open' ? 'unlock' : 'lock')),
          h('div.what', h('b', f.name), h('span', !f.show ? 'Kept out of the gallery. Still protected as usual.'
            : f.subs ? (f.subs.length ? f.subs.filter(s => s.on).length + ' of ' + f.subs.length + ' subfolders shown' : 'No subfolders - every picture in it is shown')
            : 'In the gallery, every subfolder')), sw);
        if (!f.show) return h('div.gf-item.off', head);
        if (!f.subs) return h('div.gf-item', head, h('div.gf-locked', h('span.small.muted', 'Open it to choose subfolders.'),
          h('button.btn.sm.ghost', { type: 'button', onclick: async () => { const a = await nativeAsk('open', f.id, 'Open ' + f.name); if (a && a.state === 'allowed') { opened.add(f.id); load(); } } }, icon('unlock'), 'Open it')));
        if (!f.subs.length) return h('div.gf-item', head);
        const pics = n => n === 1 ? '1 picture' : (n >= 99999 ? '99,999+' : Number(n || 0).toLocaleString()) + ' pictures';
        const allOn = f.subs.every(s => s.on), allOff = f.subs.every(s => !s.on);
        const d = h('details.gfx-fold.gf-subs', h('summary', 'Subfolders'),
          h('div.gf-all',
            h('button.btn.sm.ghost', { type: 'button', disabled: allOn || null, onclick: () => send({ id: f.id, all: '1' }, 'Every subfolder of “' + f.name + '” is shown.') }, 'Tick all'),
            h('button.btn.sm.ghost', { type: 'button', disabled: allOff || null, onclick: () => send({ id: f.id, all: '0' }, 'Every subfolder of “' + f.name + '” is left out.') }, 'Untick all')),
          h('ul.gf-list', f.subs.map(s => h('li', h('label.gf-sub', h('input', { type: 'checkbox', checked: s.on || null,
            onchange: e => send({ id: f.id, sub: s.key, on: e.target.checked ? '1' : '0' }, e.target.checked ? '“' + s.name + '” is shown in the gallery.' : '“' + s.name + '” is left out of the gallery.') }),
            h('span', s.name), h('small.gf-count', pics(s.photos)))))),
          h('p.small.muted', 'Unticked subfolders are left out of the gallery. Nothing is moved or deleted, and they stay protected.'));
        d.open = opened.has(f.id);
        d.addEventListener('toggle', () => { if (d.open) opened.add(f.id); else opened.delete(f.id); });
        return h('div.gf-item', head, d);
      }));
  };
  load();
  return card;
}

const galleryFolders = {
  id: 'folders', title: 'Gallery folders', icon: 'folder', where: 'all',
  summary: () => isPhone() ? 'Chosen on the Windows PC or laptop' : 'Which folders and subfolders the gallery shows',
  cards: phone => [h('h2.section-title', 'Gallery folders'), phone
    ? h('section.card.gf-card', row('Gallery folders', 'Which folders and subfolders appear in the gallery can only be chosen on your Windows PC or laptop: Velora → Settings → Gallery folders. The phone then shows the same.', h('span.muted', 'PC only')))
    : galleryFoldersCard()]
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
  summary: () => isPhone() ? 'Shake, battery saving, lock' : 'Lock everything, sign out, graphics chip',
  cards: phone => {
    const hs = host(), p = prefs();
    const shake = phone ? row('Shake for a surprise', 'Shake the phone for a random muse.',
      h('div.seg', { role: 'group', 'aria-label': 'Shake for a surprise' }, [['on', 'On'], ['off', 'Off']].map(([v, t]) =>
        h('button', { type: 'button', 'aria-pressed': String((p.shake || 'on') === v), onclick: async () => {
          if (v === 'on') { const t2 = await import('../../gallery/touch.js'); if (!await t2.askMotion()) { toast('The phone did not allow motion.', true); return; } }
          setPref('shake', v); toast(v === 'on' ? 'Shake the phone for a surprise.' : 'Shaking does nothing now.'); refreshView();
          if (v === 'on') location.reload();                              // starts listening (and stops after Off on the next start)
        } }, t)))) : null;
    // 7.2.0 (owner): the Android app can keep a photo or slideshow in a small floating window - off unless switched on here
    const floating = phone && inApp() ? row('Floating window', 'When you press Home while a photo or the slideshow is open, Velora stays in a small window over your other apps. Off (the default): nothing of yours is ever shown over another app.', seg('app_float', [['off', 'Off'], ['on', 'On']], 'Floating window', null, 'off'), 'appfloat') : null;
    const updates = phone && inApp() ? row('App updates', aboutApp(), checkUpdate(), 'appupdate') : null;
    // 5.0 Phone Assist: low battery (20 % or less, not charging) or Data Saver -> calmer effects; photos keep their quality
    const calm = phone ? row('Save battery', 'On low battery or with Data Saver on, Velora calms its moving effects by itself. Photos keep their full quality.',
      seg('assist_calm', [['on', 'On'], ['off', 'Off']], 'Save battery')) : null;
    return [
      h('h2.section-title', phone ? 'This phone' : 'This window'),
      h('section.card',
        shake, floating, calm, updates,
        row('Lock everything', phone ? 'Locks the folders open on this phone now (the same as Lock in the bar below).' : 'Locks every folder now' + (hs.panicKey ? ' (same as ' + hs.panicKey + ').' : '.'),
          h('button.btn.sm', { type: 'button', onclick: lockAll }, icon('lock'), phone ? 'Lock' : 'Lock all'), 'lock'),
        phone ? null : row('Sign out', 'Closes Velora in this window. Opening it again asks Velora once more.', h('button.btn.sm.ghost', { type: 'button', onclick: signOut }, icon('signout'), 'Sign out'), 'signout'),
        phone ? null : restRow(hs)),
      ...(phone ? [h('h2.section-title', 'More for this phone'), ...groupsCard(['phone'])] : []),
      phone ? null : h('h2.section-title', 'This window · Graphics'),
      phone ? null : graphicsCard(),
      phone ? null : windowCard()
    ];
  }
};

/* 5.1 Battery rest (core/BatteryRest.cs, Agent.Rest.cs): read only - it is always on and cannot be switched off (policy B8). */
function restRow(hs) {
  const r = hs.rest || {};
  if (!r.battery) return row('Battery rest', 'This PC has no battery, so Velora never rests.', h('span.muted', 'Not needed'), 'rest');
  const warn = r.state === 'warning' ? ' Resting in about ' + r.left + ' s - plug in the charger to keep Velora open.' : '';
  return row('Battery rest', 'Below ' + (r.below || 30) + ' % and not charging, Velora warns you, locks every open folder and rests: this window, the gallery, the music and the phone door close (paired phones are kept). Your folders’ security never rests. Charging again brings everything back by itself.' + warn,
    h('span.muted', 'Always on'));
}
/* ---------- Security & backup (the PC only: a phone can only open folders) ---------- */
const security = {
  id: 'security', title: 'Security & backup', icon: 'shield', where: 'pc',
  summary: () => { const hs = host(); return (hs.panicKey ? 'Panic key ' + hs.panicKey : 'No panic key') + ' · backup kit'; },
  cards: () => {
    const hs = host(), list = folders();
    return [
      h('h2.section-title', 'Security'),
      h('section.card',
        row('Panic key', hs.panicKey ? 'Press ' + hs.panicKey + ' anywhere to lock everything at once.' : 'Not set.', null, 'panic'),
        row('Default auto-lock', autoLock(hs.idleMinutes == null ? 5 : hs.idleMinutes, 0).replace(' (default)', '') + ' of inactivity (folders set to “default”).'),
        row('Lock Windows after 3 wrong passwords', hs.pcLock ? 'On' : 'Off'),
        h('div.row', { style: { marginTop: '12px' } }, h('button.btn', { type: 'button', disabled: !list.length, onclick: () => change(list) }, icon('key'), 'Change'))),
      h('h2.section-title', 'Velora master password'),
      masterCard(),
      h('h2.section-title', 'More protection'),
      ...groupsCard(['protect']),
      h('h2.section-title', 'Check and inspect'),
      checkCard(list),
      h('h2.section-title', 'Backup kit'),
      h('section.card', row('Save or restore the kit', 'One encrypted file with every folder’s passwords and settings - for a new PC or after reinstalling Windows.',
        h('button.btn.sm', { type: 'button', onclick: () => kit(list) }, icon('export'), list.length ? 'Backup kit' : 'Restore a kit'), 'kit'), exportRow())
    ];
  }
};

/* ---------- Policy (5.1; 5.1.1 shorter): the rules the whole app follows (core/AppPolicy.cs, docs/VELORA-POLICY.md).
   Settings shows only whether they hold right now ("All holding" / "n broken", "Check again" runs the app's live checks).
   The rules themselves are in a document: app/docs/velora-policy.pdf (made by tools/make-policy-pdf.ps1 from the same
   rules - a test fails if a rule changes and the PDF was not made again). ---------- */
function policyCard() {
  const card = h('section.card.plc-card', row('Velora’s policy', 'Reading the rules…', h('span.muted', '…')));
  const load = async () => {
    let pol;
    try { pol = await get('/api/v1/policy'); } catch { card.replaceChildren(row('Velora’s policy', 'The rules could not be read just now.', h('span.muted', ''))); return; }
    const ok = !pol.broken;
    const broken = ok ? [] : pol.groups.flatMap(g => g.rules).filter(r => r.kind === 'checked' && !r.ok);
    card.replaceChildren(
      row('Velora’s policy', pol.count + ' rules the whole app follows; ' + pol.checked + ' of them it checks on itself right now (last at ' + pol.at + ').',
        h('div.plc-head', h('span.plc-state' + (ok ? '.ok' : '.bad'), icon(ok ? 'check' : 'alert'), ok ? 'All holding' : pol.broken + ' broken'),
          h('button.btn.sm.ghost', { type: 'button', onclick: () => { load(); toast('Velora checked its policy again.'); } }, 'Check again'))),
      ...(broken.length ? [h('ul.plc-broken', broken.map(r => h('li', h('b', r.id), ' ', r.text, h('span.plc-kind.bad', '✕ ' + (r.problem || 'broken')))))] : []),
      pdfRow);
  };
  // 5.1.2: the PDF row also says which version and date the document is (app/docs/velora-policy.js is made with the PDF)
  const pdfRow = row('Read every rule', 'The whole policy as a document (PDF): every rule, and how Velora keeps it.',
    h('a.btn.sm', { href: '/app/docs/velora-policy.pdf', download: 'Velora policy.pdf' }, icon('download'), 'Download PDF'));
  import('/app/docs/velora-policy.js').then(m => {
    const a = m.default, t = pdfRow.querySelector('.what span');
    if (a && t) t.textContent = 'The whole policy as a document (PDF, ' + a.pages + ' pages): every rule, and how Velora keeps it. Version ' + a.version + ', made ' + a.date + '.';
  }).catch(() => {});
  load();
  return card;
}

const policy = {
  id: 'policy', title: 'Policy', icon: 'shield', where: 'all',
  summary: () => 'The rules Velora always follows, checked',
  cards: () => [h('h2.section-title', 'Policy'), policyCard()]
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
        h('dt', 'Privacy'), h('dd', 'Everything stays on this PC and your paired phones. No account, no internet, no tracking.'))),
      h('h2.section-title', 'Help and trust'),
      trustCard(), whatsNewCard(), helpCard(), speedCard(),
      ...(isPhone() ? [] : [doctorCard()])
    ];
  }
};

/** The topics in order, for this device. */
{ const deviceCards = device.cards; device.cards = phone => { const c = deviceCards(phone); return phone && !inApp() ? [...c, h('h2.section-title', 'Places'), placesCard()] : c; }; }   // 7.2.0: the app finds the laptop by itself - this is for the browser
const addons = [];                                                      // 7.1.1: topics added by this PC's own add-ons (app/local)
export function addTopic(t) { if (!addons.some(x => x.id === t.id)) addons.push(t); }
export function topics(phone = isPhone()) { const art = state.hello && state.hello.atelier ? [atelier] : []; return [look, gallery, galleryFolders, people, ...art, music, songs, device, beam, network, agents, security, policy, about, ...addons].filter(t => okHere(t.where, phone)); }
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


/** 6.0: the Animation level a device starts with when none was chosen: Full on a PC, Gentle on a phone. */
function animDefault() { return isPhone() ? 'gentle' : 'full'; }
