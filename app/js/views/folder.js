/* Velora - views/folder.js: one folder - everything the old dashboard did for it, in one page:
   open / lock / gallery / File Explorer / Browse & search, protection, auto-lock, passwords, recovery, activity,
   backup kit, remove protection. Anything that needs a password opens Velora's native window. */
import { h, icon, mark } from '../core/dom.js';
import { folder, host, isPhone, keepActivity } from '../core/store.js';
import { nativeAsk, toast, confirm } from '../core/ui.js';
import { ago, autoLock, protection, time, dateTime } from '../core/format.js';
import { statePill, open, lock } from './vault.js';
import { go } from '../core/router.js';

export const live = true;

export function render([id]) {
  const f = folder(id);
  if (!f) return h('div.page', h('div.card.empty', mark('locked'), h('h2', 'Folder not found'), h('p', 'It may have been removed from Velora.'), h('a.btn', { href: '#/vault', style: { marginTop: '16px' } }, 'Back to the vault')));
  const hs = host(), phone = isPhone(), out = f.lockedOutUntil > Date.now();

  const top = h('div.row');
  if (f.state === 'open') {
    top.append(h('a.btn.primary', { href: '#/gallery' }, icon('gallery'), 'Show in gallery'),
      h('button.btn', { type: 'button', onclick: () => lock(f) }, icon('lock'), 'Lock now'));
  } else if (f.state === 'locked') {
    top.append(h('button.btn.primary', { type: 'button', disabled: out, onclick: () => open(f) }, icon('unlock'), 'Open'));
  }
  if (!phone && f.state !== 'missing') top.append(
    h('button.btn', { type: 'button', onclick: () => run('explorer', f) }, icon('folder'), 'File Explorer'),
    h('button.btn', { type: 'button', onclick: () => run('browse', f) }, icon('search'), 'Browse & search'));

  const facts = h('dl.facts',
    h('dt', 'State'), h('dd', f.state === 'open' ? 'Open' : f.state === 'missing' ? 'Not found' : out ? 'Locked out until ' + time(f.lockedOutUntil) : 'Locked and hidden'),
    h('dt', 'Last opened'), h('dd', f.lastOpened ? dateTime(f.lastOpened) + ' (' + ago(f.lastOpened) + ')' : 'Never'),
    h('dt', 'Wrong passwords'), h('dd', f.wrongSinceOpened ? f.wrongSinceOpened + ' since it was last opened · ' + f.attemptsLeft + ' left before a lock-out' : 'None since it was last opened'),
    f.tamperRepaired ? [h('dt', 'Tampering'), h('dd', 'Repaired ' + ago(f.tamperRepaired))] : null,
    f.securing ? [h('dt', 'Securing'), h('dd', f.securing + ' (in the background)')] : null);

  return h('div.page',
    h('a.btn.ghost.sm', { href: '#/vault', style: { marginBottom: '16px' } }, icon('back'), 'Vault'),
    h('header.fhead', h('div.glyph', mark(f.state === 'open' ? 'open' : 'locked')),
      h('div', { style: { flex: 1, minWidth: 0 } }, h('div.row', h('h1', f.name), statePill(f)), h('p.muted', { style: { marginTop: '6px' } }, protection(f).join(' · '))), top),
    h('section.card', facts),
    phone ? h('p.muted.small', { style: { marginTop: '24px' } }, 'Protection, the password and removal are changed on the laptop.') : [
      h('h2.section-title', 'Protection'),
      h('section.card',
        setting('Lock strength', f.hardened ? 'Hardened: the vault and every item in it are closed to everyone, even if their hidden names are known.' : 'Basic: the vault folder is closed to everyone.'),
        // 5.0.3 (outside review, point A): say plainly what the lock cannot stop when the folder is not encrypted
        setting('Encryption', f.encrypted ? 'On: file contents are encrypted with AES-256 while locked - unreadable without your password, even for a Windows administrator or on another PC.'
          : 'Off: files are moved into the closed vault, not encrypted. Hidden and closed to everyone, but a Windows administrator, or someone with this PC’s disk, could still read them.'),
        setting('Hide when locked', f.hidden ? 'On: the folder itself is hidden while locked.' : 'Off: the empty folder stays visible.'),
        setting('Auto-lock', autoLock(f.autoLock, hs.idleMinutes) + ' of inactivity.'),
        h('div.row', { style: { marginTop: '12px' } }, h('button.btn', { type: 'button', onclick: () => run('options', f, 'Change protection') }, icon('shield'), 'Change protection & auto-lock'))),
      h('h2.section-title', 'Password & recovery'),
      h('section.card',
        // Velora 4.2: ONE password per folder - it opens the folder; nothing else is ever asked (no PIN, no copy-out / paste-in)
        setting('Password', 'The folder’s only password: it opens the folder. While it is open you copy, paste and save like any normal folder.', h('button.btn.sm', { type: 'button', onclick: () => run('password', f, 'Change the password') }, icon('key'), 'Change')),
        setting('Recovery code', !f.recovery ? 'Off: a forgotten password cannot be reset.' : f.recoveryCode ? 'Set: your recovery code can reset a forgotten password.' : 'Still a security question. A recovery code (128 random bits) is far stronger - make one.', h('button.btn.sm' + (f.recovery && !f.recoveryCode ? '.primary' : ''), { type: 'button', onclick: () => run('recovery', f, 'Recovery code') }, f.recovery && f.recoveryCode ? 'New code' : 'Make a code')),
        setting('Backup kit', 'An encrypted file that restores the passwords and settings on another PC or after a reinstall.', h('button.btn.sm', { type: 'button', onclick: () => run('kit', f, 'Backup kit') }, icon('export'), 'Backup kit'))),
      h('h2.section-title', 'Activity'),
      h('section.card', setting('What happened', 'Every opening, lock and wrong password - sealed so changes are detected.',
        h('button.btn.sm', { type: 'button', onclick: () => activity(f) }, icon('activity'), 'See activity'))),
      h('h2.section-title', 'Remove protection'),
      h('section.card.danger-zone', setting('Stop protecting this folder', 'Its files are put back as a normal folder. Nothing inside is deleted.',
        h('button.btn.sm.danger', { type: 'button', onclick: () => remove(f) }, 'Remove protection')))]);
}

function setting(title, text, action) {
  return h('div.setting', h('div.what', h('b', title), h('span', text)), action || null);
}

async function run(kind, f, label) {
  const a = await nativeAsk(kind, f.id, label || f.name);
  if (a.state === 'allowed' && kind !== 'explorer' && kind !== 'browse') toast('Done.');
}

async function activity(f) {
  const a = await nativeAsk('activity', f.id, f.name + '’s activity');
  if (a.state === 'allowed' && a.data) { keepActivity(f.id, a.data); go('#/activity/' + f.id); }
}

async function remove(f) {
  const ok = await confirm({ title: 'Remove protection?', text: '"' + f.name + '" goes back to being a normal folder. Every file stays exactly where it is. Velora will ask for its password.', ok: 'Continue', danger: true, twoStep: true });
  if (!ok) return;
  const a = await nativeAsk('remove', f.id, 'Remove protection');
  if (a.state === 'allowed') { toast(f.name + ' is no longer protected.'); go('#/vault'); }
}
