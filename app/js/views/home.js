/* Velora - views/home.js: how everything stands, what needs you, and the quickest actions.
   5.0 (step 3b): a dashboard of cards on the PC - the top card (what is open + the one thing to do), "Needs you" (the
   same warnings as 4.x, only when there is one), Folders (the same folder cards with Open / Lock), Phones, Safety,
   Recently and Music. Every card reads only what this page already had in 4.x (folder states and times, the phone list,
   the helper / panic key / auto-lock settings) - never a password, a photo or the activity log (that still needs the
   folder's password, behind "Activity"). Each card links to its full page; nothing moved away from where it was.
   (A phone never shows this page: the router keeps a phone on its gallery and its own Settings.) */
import { h, icon, mark } from '../core/dom.js';
import { folders, host, state, isPhone } from '../core/store.js';
import { toast } from '../core/ui.js';
import { lockAll } from '../core/lock.js';
import { ago, plural, time, autoLock } from '../core/format.js';
import { folderCard } from './vault.js';
import { go, onLeave } from '../core/router.js';
import { setupCard } from '../core/install.js';
import { noticesCard } from '../core/agents.js';

export const live = true;

export function render() {
  const list = folders(), hs = host();
  const open = list.filter(f => f.state === 'open');
  const now = Date.now();

  let title, line;
  if (!state.status) { title = 'Velora'; line = 'Connecting…'; }
  else if (!list.length) { title = 'Welcome'; line = 'Velora keeps a folder locked, hidden and safe - and shows its photos beautifully when you open it. Start by protecting a folder.'; }
  else if (!open.length) { title = 'All locked'; line = plural(list.length, 'folder') + ' protected. Nothing is open.'; }
  else { title = open.length === list.length ? 'All open' : plural(open.length, 'folder') + ' open'; line = open.map(f => f.name).join(', ') + (open.length === 1 ? ' is' : ' are') + ' open. Lock when you are done' + (hs.panicKey ? ' - or press ' + hs.panicKey + '.' : '.'); }

  const actions = h('div.row');
  if (open.length) actions.append(h('button.btn.primary', { type: 'button', onclick: lockAll }, icon('lock'), 'Lock all now'));
  if (!isPhone()) actions.append(h('button.btn' + (open.length ? '' : '.primary'), { type: 'button', onclick: () => go('#/protect') }, icon('plus'), 'Protect a folder'));
  if (list.length) actions.append(h('a.btn.ghost', { href: '#/gallery' }, icon('gallery'), 'Open the gallery'));

  const alerts = h('div.alerts');
  if (state.status && hs.helper === false) alerts.append(alert(true, 'The Velora helper is not running', 'Folders cannot be opened until it runs again. Restart the PC; if it stays, reinstall Velora.'));
  for (const f of list) {
    if (f.lockedOutUntil > now) alerts.append(alert(true, f.name + ' is locked out', 'Too many wrong passwords. No password is accepted until ' + time(f.lockedOutUntil) + '.'));
    else if (f.wrongSinceOpened > 0) alerts.append(alert(false, plural(f.wrongSinceOpened, 'wrong password') + ' for ' + f.name, 'Since it was last opened. ' + f.attemptsLeft + ' attempt' + (f.attemptsLeft === 1 ? '' : 's') + ' left before a lock-out.', f));
    if (f.tamperRepaired && now - f.tamperRepaired < 7 * 86400000) alerts.append(alert(true, 'Someone changed ' + f.name + '’s protection', 'Velora repaired it ' + ago(f.tamperRepaired) + '. See the folder’s activity for details.', f));
    if (f.state === 'missing') alerts.append(alert(false, f.name + ' was not found', 'It may be on a drive that is not connected.'));
    if (f.securing) alerts.append(alert(false, 'Securing ' + f.name, 'Encrypting and hardening in the background: ' + f.securing + '. It is already locked.'));
  }
  const needs = alerts.childNodes.length > 0;

  return h('div.page.dash',
    h('div.dash-grid',
      h('section.card.hero' + (needs ? '' : '.full'),
        h('div.emblem', mark(open.length ? 'open' : 'locked')),
        h('div', h('div.kicker', 'Velora'), h('h1', title), h('p', line), actions)),
      needs ? h('section.card.dash-card.needs', { 'aria-label': 'Needs you' }, head('alert', 'Needs you'), alerts) : null,
      isPhone() ? h('div.wide', setupCard(false)) : null,
      !isPhone() ? noticesCard() : null,                          // 7.3.0: only there when an agent has something to say
      list.length ? foldersCard(list, open) : null,
      !isPhone() ? phonesCard() : null,
      !isPhone() && state.status ? safetyCard(hs) : null,
      list.length ? recentCard(list) : null,
      musicCard()));
}

/* ---------- the cards ---------- */
function head(ic, title, link, linkText) {
  return h('div.dash-head', icon(ic), h('h2', title), link ? h('a.dash-more', { href: link }, linkText, icon('chevron')) : null);
}

function foldersCard(list, open) {
  return h('section.card.dash-card.wide.dash-folders',
    head('vault', 'Your folders', '#/vault', 'Manage'),
    h('p.dash-big', h('b', String(list.length)), ' protected · ' + (open.length ? open.length + ' open' : 'all locked')),
    h('div.folders', list.map(f => folderCard(f, true))));
}

function phonesCard() {
  const p = state.phone;
  if (!p) return h('section.card.dash-card', head('phone', 'Phones', '#/devices', 'Devices'), h('p.muted.small', 'Phone details are not available right now.'));
  const ok = p.enabled && p.addresses.length;
  const now = Date.now();
  return h('section.card.dash-card.dash-phones',
    head('phone', 'Phones', '#/devices', 'Devices'),
    h('div.dash-line', h('span.dot' + (ok ? '' : p.enabled ? '.warn' : '.off')),
      h('div', h('b', p.enabled ? (p.addresses.length ? 'Phones can connect' : 'Phones are on, waiting for a private network') : 'Phones are off'),
        h('div.muted.small', plural(p.phones.length, 'paired phone') + (p.enabled && !p.addresses.length && p.why ? ' · ' + p.why : '')))),
    p.phones.slice(0, 3).map(d => h('div.dash-row', icon('phone'), h('span.grow', d.name),
      d.seen && now - d.seen < 3 * 60000 ? h('span.pill.open.now', 'On now') : h('span.muted.small', d.seen ? 'seen ' + ago(d.seen) : 'not seen yet'))),
    h('div.row.dash-acts', h('a.btn.sm', { href: '#/devices' }, icon('plus'), p.phones.length ? 'Pair a phone' : 'Add a phone')));
}

function safetyCard(hs) {
  const item = (good, text, extra) => h('div.dash-row', h('span.dot' + (good === true ? '' : good === false ? '.warn' : '.off')), h('span.grow', text), extra || null);
  return h('section.card.dash-card.dash-safety',
    head('shield', 'Safety', '#/settings/security', 'Settings'),
    item(hs.helper !== false, hs.helper === false ? 'The helper is not running' : 'Helper running'),
    item(!!hs.panicKey, hs.panicKey ? 'Panic key ' + hs.panicKey : 'No panic key set'),
    item(true, 'Auto-lock: ' + autoLock(hs.idleMinutes == null ? 5 : hs.idleMinutes, 0).replace(' (default)', '')),
    item(hs.pcLock ? true : null, 'Lock Windows after 3 wrong passwords: ' + (hs.pcLock ? 'on' : 'off')),
    item(null, 'Backup kit', h('a.btn.sm.ghost', { href: '#/settings/security' }, 'Save or restore')));
}

/** "Recently": only times this page already showed in 4.x (opened, repaired) - not the activity log (password needed). */
function recentCard(list) {
  const ev = [];
  for (const f of list) {
    if (f.lastOpened) ev.push([f.lastOpened, f.state === 'open' ? f.name + ' opened - open now' : f.name + ' last opened', 'unlock']);
    if (f.tamperRepaired) ev.push([f.tamperRepaired, f.name + '’s protection repaired', 'shield']);
  }
  ev.sort((a, b) => b[0] - a[0]);
  return h('section.card.dash-card.wide.dash-recent',
    head('activity', 'Recently', '#/activity', 'Activity'),
    ev.length ? ev.slice(0, 4).map(([t, text, ic]) => h('div.dash-row', icon(ic), h('span.grow', text), h('span.muted.small', ago(t))))
      : h('p.muted.small', 'Nothing yet. The full activity of a folder is under Activity (it asks for the folder’s password).'));
}

/** Music: mirrors the music dock (one player for the whole app) - play / pause and the music panel from here too. */
function musicCard() {
  const t = h('b.dash-song', 'Music'), s = h('span.muted.small', 'Press play');
  const play = h('button.btn.sm.primary', { type: 'button', onclick: () => { const b = document.querySelector('.music-dock .md-play'); if (b) b.click(); else toast('The music is still starting.', true); } }, icon('music'), 'Play / pause');
  const sync = () => {
    const d = document.querySelector('.music-dock');
    if (!d) return;
    t.textContent = (d.querySelector('.md-title') || {}).textContent || 'Music';
    s.textContent = (d.querySelector('.md-sub') || {}).textContent || '';
  };
  const mo = new MutationObserver(sync);
  const hook = () => { const d = document.querySelector('.music-dock'); if (d) { mo.observe(d, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['data-state'] }); sync(); return true; } return false; };
  if (!hook()) { const id = setInterval(() => { if (hook()) clearInterval(id); }, 500); onLeave(() => clearInterval(id)); }
  onLeave(() => mo.disconnect());
  return h('section.card.dash-card.dash-music',
    head('music', 'Music'),
    h('div.dash-now', h('span.muted.small', 'Velora’s own music'), t, s),
    h('div.row.dash-acts', play, h('button.btn.sm.ghost', { type: 'button', onclick: () => { const b = document.querySelector('.md-open'); if (b) b.click(); } }, 'Choose')));
}

function alert(bad, title, text, f) {
  return h('div.alert' + (bad ? '.bad' : ''), { role: bad ? 'alert' : null }, icon('alert'),
    h('div', h('b', title), h('span.muted.small', text), f ? h('div', h('a.small', { href: '#/vault/' + f.id }, 'Open ' + f.name + '’s page')) : null));
}
