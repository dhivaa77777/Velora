/* Velora - views/settings/master.js (7.0.0): the Settings card VELORA MASTER PASSWORD (Security & backup, laptop only).
   Every protected folder keeps its OWN password: it is the only key to that folder's files. The master password is a second, separate kind, for Velora
   itself: it confirms changes to Velora (unblocking a Wi-Fi network, protecting another folder, the panic key and default auto-lock, and changing or
   removing the master password) and it can never open a folder. A change to Velora is accepted with EITHER the master password OR the Open password of
   ANY one protected folder - so forgetting one never locks you out, and a forgotten master password is replaced by typing any folder's password.
   It is optional: until it is set, a folder's Open password is what is asked. The passwords are typed only in Velora's own windows, never on this page;
   this page only learns whether one is set. */
import { h, icon } from '../../core/dom.js';
import { get } from '../../core/api.js';
import { toast, nativeAsk } from '../../core/ui.js';
import { row } from './shared.js';

export function masterCard() {
  const box = h('section.card.ms-card');
  const draw = async () => {
    let s;
    try { s = await get('/api/v1/master'); } catch { s = null; }
    if (!s) { box.replaceChildren(row('Velora master password', 'Velora could not read this just now.', h('span.muted', ''), 'master')); return; }
    const act = async (action, label, done) => {
      const a = await nativeAsk('master', null, label, { action });
      if (a && a.state === 'allowed') toast(done);
      draw();
    };
    const buttons = s.set
      ? h('div.row', { style: { gap: '8px', flexWrap: 'wrap' } },
        h('button.btn.sm', { type: 'button', 'data-master-set': '', onclick: () => act('set', 'Change the master password', 'The master password was changed.') }, icon('key'), 'Change'),
        h('button.btn.sm.ghost', { type: 'button', 'data-master-clear': '', onclick: () => act('clear', 'Remove the master password', 'The master password was removed.') }, 'Remove'))
      : h('button.btn.sm', { type: 'button', 'data-master-set': '', onclick: () => act('set', 'Set a master password', 'The master password is set.') }, icon('key'), 'Set a master password');
    box.replaceChildren(
      row('Velora master password', s.set
        ? 'Set. It confirms changes to Velora itself - unblocking a Wi-Fi network, protecting another folder, the panic key and auto-lock. Either it or the Open password of ANY folder you protect works, so forgetting one never locks you out.'
        : 'Not set (optional; Velora offers it once at its first start, and you can choose Not now). Changes to Velora itself are confirmed with the Open password of any folder you protect. A master password gives Velora a password of its own, different from every folder’s.', buttons, 'master'),
      h('p.small.muted.ms-note', { style: { padding: '0 var(--s4) var(--s4)', margin: 0 } },
        'Each folder keeps its own password - the only key to that folder’s files. The master password can never open a folder, and a folder cannot use it as its password. ' + plural(s.folders) +
        (s.locked ? ' Velora’s own settings are locked for a while after wrong passwords.' : '') + (s.helper === false ? ' (The Velora helper is not available here.)' : '')));
  };
  draw();
  return box;
}
const plural = n => (n === 1 ? '1 folder is' : n + ' folders are') + ' protected now.';
