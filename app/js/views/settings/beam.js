/* Velora - views/settings/beam.js (6.3): the Settings topic for BEAM (file transfer between a paired phone and this laptop).
   Laptop only. Its switch, the Inbox and Gentle mode are saved by the laptop itself the moment they change (not part of the
   Save button's draft): the card says what is on, and every change is noted in the activity log. */
import { h, icon } from '../../core/dom.js';
import { toast } from '../../core/ui.js';
import { nativeAsk } from '../../core/ui.js';
import * as B from '../../core/beam.js';
import { row } from './shared.js';

function card() {
  const box = h('section.card.bm-set');
  const load = async () => {
    let s;
    try { s = await B.status(); } catch { box.replaceChildren(row('Beam', 'Velora could not read its Beam settings just now.', h('span.muted', ''))); return; }
    if (!box.isConnected && box.dataset.drawn) return;
    box.dataset.drawn = '1';
    const toggle = h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(!!s.enabled), 'aria-label': 'Beam', 'data-beam-switch': '', onclick: async () => {
      const r = await B.send('settings', { on: s.enabled ? '0' : '1' });
      if (!r.ok) toast(r.data.error || 'Beam could not be switched.', true); else toast(s.enabled ? 'Beam is off.' : 'Beam is on.');
      load();
    } });
    const inbox = h('div.row', { style: { gap: '8px', flexWrap: 'wrap' } },
      h('button.btn.sm', { type: 'button', 'data-beam-inbox': '', onclick: async () => {
        const a = await nativeAsk('beam-inbox', null, 'Choose the Beam Inbox');
        if (a.state === 'allowed') toast('The Inbox is set.'); load();
      } }, icon('folder'), s.inbox ? 'Change' : 'Choose a folder'),
      s.inbox ? h('button.btn.ghost.sm', { type: 'button', onclick: async () => { const a = await nativeAsk('beam-open', null, 'Opening the Inbox'); if (a.state === 'error') toast(a.message, true); } }, 'Open') : null);
    const gentle = h('div.seg', { role: 'group', 'aria-label': 'Gentle mode' }, [[0, 'Off'], [1, 'Gentle'], [2, 'Very gentle']].map(([v, t]) =>
      h('button', { type: 'button', 'data-gentle': String(v), 'aria-pressed': String((s.gentle || 0) === v), onclick: async () => { await B.send('settings', { gentle: String(v) }); load(); } }, t)));
    const one = h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(s.one !== false), 'aria-label': 'One transfer at a time', 'data-beam-queue': '', onclick: async () => {
      const r = await B.send('settings', { queue: s.one !== false ? '0' : '1' });
      if (!r.ok) toast(r.data.error || 'The setting could not be changed.', true); else toast(s.one !== false ? 'Several transfers may move together.' : 'One transfer at a time.');
      load();
    } });
    const wifis = s.wifis || [];
    box.replaceChildren(
      row('Beam', s.enabled ? 'On. Phones you paired can offer files to this laptop (you are asked every time), and you can send files to them.' : 'Off. Nothing can be sent or received.', toggle, 'beam'),
      row('Inbox', s.inbox ? s.inbox + (s.ready ? '' : ' - this folder cannot be used right now. Choose another.') : 'Where files from phones are saved, each kind in its own folder. Choose an ordinary folder - a protected folder is refused. Beam only switches on once it is chosen.', inbox, 'beaminbox'),
      row('Gentle mode', 'Caps the speed so the hotspot stays usable for other things: Gentle 10 MB/s, Very gentle 4 MB/s. Off = as fast as the link allows.', gentle, 'beamgentle'),
      row('One transfer at a time', s.one !== false ? 'On (recommended). Only one batch of files moves at any moment, across all phones and both directions - the others wait in line, in the order you said Yes, and start by themselves. Two heavy transfers together can overload the laptop.' : 'Off. Several batches may move at the same time (the way Beam worked before 6.8). Heavy transfers together can slow or overload the laptop.', one, 'beamqueue'),
      row('This laptop’s Wi-Fi', wifis.length > 1 ? wifis.map(w => w.adapter + ': ' + B.bandText(w)).join(' · ') + (wifis.some(w => w.band === '2.4 GHz') ? '. 2.4 GHz is slow for big files - switch that phone’s hotspot to 5 GHz.' : '.') : s.wifi ? B.bandText(s.wifi) + (s.wifi.band === '2.4 GHz' ? '. 2.4 GHz is slow for big files - switch the phone’s hotspot to 5 GHz.' : '.') : 'Not connected to Wi-Fi right now.', null));
  };
  load();
  return box;
}

function safetyCard() {
  return h('section.card', h('details.safe-fold', h('summary', 'What Beam does to keep you safe'), h('ul.bm-safe',
    h('li', 'Only phones you paired can use it, and only while it is on.'),
    h('li', 'Every batch of files from a phone is approved by you in a Velora window on this laptop - the page on the phone cannot approve itself.'),
    h('li', 'Files land in the Inbox only after every byte was checked (a checksum per part and for the whole file). Nothing is ever overwritten: a name that exists becomes “name (2)”.'),
    h('li', 'Programs and scripts (.exe, .bat, .ps1 …) are held aside in “Held by Velora” until you say OK.'),
    h('li', 'The Inbox can never be a protected folder or a Windows folder, and Beam can never send a file out of a protected folder.'),
    h('li', 'The activity log records only counts - never a file name. The history list on the Beam page stays on this laptop.'),
    h('li', 'While data moves, Windows is asked not to go to sleep. If the laptop restarts or the hotspot drops, the transfer continues from the last good part.'))));
}

export const beam = {
  id: 'beam', title: 'Beam', icon: 'beam', where: 'pc',
  summary: () => 'Send any file between a phone and this laptop',
  cards: () => [h('h2.section-title', 'Beam · file transfer'), card(), safetyCard()]
};
