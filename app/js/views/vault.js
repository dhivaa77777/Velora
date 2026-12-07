/* Velora - views/vault.js: every protected folder as a card (state, protection, auto-lock, last opened, attempts). */
import { h, icon, mark } from '../core/dom.js';
import { folders, host, isPhone, state } from '../core/store.js';
import { typePassword } from '../core/typepw.js';
import { post } from '../core/api.js';
import { toast, nativeAsk } from '../core/ui.js';
import { ago, autoLock, protection } from '../core/format.js';
import { go } from '../core/router.js';

export const live = true;

export function render() {
  const list = folders();
  return h('div.page',
    h('header.page-head', h('div', h('div.kicker', 'Vault'), h('h1', 'Protected folders'),
      h('p.sub', 'Locked folders are hidden and closed to everyone - even File Explorer. Open one to see it here and in the gallery.')),
      !isPhone() ? h('button.btn.primary', { type: 'button', onclick: () => go('#/protect') }, icon('plus'), 'Protect a folder') : null),
    list.length ? h('div.folders', list.map(f => folderCard(f, false)),
      !isPhone() ? h('button.card.fcard.add', { type: 'button', onclick: () => go('#/protect') }, h('div', icon('plus'), h('div', { style: { marginTop: '8px' } }, 'Protect another folder'))) : null)
      : h('div.card.empty', mark('locked'), h('h2', 'No folder is protected yet'), h('p', 'Choose a folder, give it a password, and Velora keeps it locked and hidden.'),
        !isPhone() ? h('button.btn.primary', { type: 'button', style: { marginTop: '20px' }, onclick: () => go('#/protect') }, 'Protect a folder') : null));
}

export function statePill(f) {
  if (f.state === 'missing') return h('span.pill.missing', 'Not found');
  if (f.lockedOutUntil > Date.now()) return h('span.pill.out', 'Locked out');
  return f.state === 'open' ? h('span.pill.open', 'Open') : h('span.pill.locked', 'Locked');
}

export function folderCard(f, compact) {
  const hs = host();
  const acts = h('div.acts');
  if (f.state === 'open') {
    acts.append(h('a.btn.sm', { href: '#/gallery', onclick: e => e.stopPropagation() }, icon('gallery'), 'Gallery'));
    acts.append(h('button.btn.sm', { type: 'button', onclick: e => { e.preventDefault(); e.stopPropagation(); lock(f); } }, icon('lock'), 'Lock'));
  } else if (f.state === 'locked') {
    acts.append(h('button.btn.sm.primary', { type: 'button', onclick: e => { e.preventDefault(); e.stopPropagation(); open(f); } }, icon('unlock'), 'Open'));
  }
  return h('a.card.fcard', { href: '#/vault/' + f.id, 'aria-label': f.name + ', ' + (f.state === 'open' ? 'open' : f.state === 'missing' ? 'not found' : 'locked') },
    h('div.top', h('div.glyph', mark(f.state === 'open' ? 'open' : 'locked')),
      h('div', { style: { minWidth: 0, flex: 1 } }, h('h3', f.name), h('div.meta', f.state === 'open' ? 'Open now' : 'Last opened ' + ago(f.lastOpened))), statePill(f)),
    compact ? null : h('div.chips', protection(f).map(p => h('span.chip', p)), h('span.chip', icon('lock'), 'Auto-lock: ' + autoLock(f.autoLock, hs.idleMinutes))),
    acts);
}

export async function open(f) {
  // a phone the laptop's owner switched on for this may type the password right here (the laptop still does every check);
  // otherwise - and for "ask on the laptop instead" - the password is typed in Velora's own window on the laptop
  if (isPhone() && state.status && state.status.typing === true && f.state === 'locked') {
    const t = await typePassword(f);
    if (t.state === 'cancelled') return;
    if (t.state === 'allowed') { toast(f.name + ' is open.'); go('#/gallery'); return; }
  }
  const a = await nativeAsk('open', f.id, 'Open ' + f.name);
  if (a.state === 'allowed') { toast(f.name + ' is open.'); go('#/gallery'); }
}

export async function lock(f) {
  try { await post('/api/v1/folders/' + f.id + '/lock'); toast(f.name + ' is locked.'); }
  catch (e) { toast(e.message, true); }
}
