/* Velora - views/protect.js: protecting a folder - what will happen, then Velora's guided window does it (choose the
   folder, choose how strongly, set its one password, get a recovery code). */
import { h, icon, mark } from '../core/dom.js';
import { folders, isPhone } from '../core/store.js';
import { nativeAsk, toast } from '../core/ui.js';
import { go } from '../core/router.js';

export const live = true;

const STEPS = [
  ['folder', 'Choose a folder', 'Any folder on this PC - its files stay exactly as they are.'],
  ['shield', 'Choose how strongly', 'Basic or hardened lock, optional AES-256 encryption, optionally hidden while locked. A lock without encryption keeps out your account, its programs and other users, but not a Windows administrator or someone with the disk.'],
  ['key', 'Set its password', 'One password - it opens the folder, nothing else is asked. Then save the recovery code it shows once.'],
  ['gallery', 'Show it in the gallery?', 'Yes: its pictures appear in the gallery. No: it is protected exactly the same, but its pictures never appear there. Change it later in Settings → Gallery folders.'],
  ['lock', 'Done', 'It locks at once. Open it any time from Velora, File Explorer or the gallery.']
];

export function render() {
  if (isPhone()) return h('div.page', h('div.card.empty', mark('locked'), h('h2', 'Protect folders on the laptop'), h('p', 'Velora → Protect a folder.')));
  const list = folders();
  return h('div.page',
    h('header.page-head', h('div', h('div.kicker', 'Vault'), h('h1', 'Protect a folder'),
      h('p.sub', list.length ? 'You will be asked for the password of a folder you already protect first - so nobody else can add folders to your Velora.' : 'A few short steps. Nothing is moved off this PC.'))),
    h('div.grid.two', STEPS.map(([ic, t, d], i) => h('section.card', h('div.row', h('span.pill', String(i + 1)), icon(ic)), h('h2', { style: { marginTop: '12px' } }, t), h('p.hint', d)))),
    h('div.row', { style: { marginTop: '24px' } }, h('button.btn.primary', { type: 'button', onclick: () => start(list) }, icon('plus'), 'Start'), h('a.btn.ghost', { href: '#/vault' }, 'Not now')));
}

async function start(list) {
  const a = await nativeAsk('protect', list.length ? list[0].id : null, 'Protect a folder');
  if (a.state === 'allowed') { toast('The folder is protected and locked.'); go('#/vault'); }
}
