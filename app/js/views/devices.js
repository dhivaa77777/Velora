/* Velora - views/devices.js: this PC, the phone door (on/off, where it listens or why not), paired phones, and adding
   a phone with a live checklist (network private -> QR scanned and paired on the laptop -> installed). */
import { h, icon } from '../core/dom.js';
import { state, isPhone, refresh, folders } from '../core/store.js';
import { post } from '../core/api.js';
import { toast, confirm } from '../core/ui.js';
import { ago } from '../core/format.js';
import { qrSvg } from '../lib/qr.js';
import { setupCard } from '../core/install.js';
import { redraw } from '../core/router.js';

export const live = true;
let pairing = null;                    // { url, number, address, before, reconnect, timer } while a QR code is shown
let autoFor = null;                    // the address set the Reconnect code was already shown for (it is shown by itself once per new address)

export function render() {
  // 4.5.3: the phone's hotspot gave this laptop a new address and no paired phone knows it: show the Reconnect code at once
  if (!isPhone() && state.phone && state.phone.reconnect && !pairing && autoFor !== state.phone.addresses.join(',')) {
    autoFor = state.phone.addresses.join(',');
    setTimeout(() => { if (!pairing && state.phone && state.phone.reconnect) startPair(true); }, 0);
  }
  if (state.phone && !state.phone.reconnect && !pairing) autoFor = null;
  if (isPhone()) return h('div.page', h('header.page-head', h('div', h('div.kicker', 'Devices'), h('h1', 'This phone'),
    h('p.sub', 'This phone is paired with the laptop. Photos come straight from the laptop over your own network - encrypted, and never stored anywhere else.'))),
    setupCard(true),
    h('section.card', h('p.muted', 'Phones are added and removed on the laptop: Velora → Devices.')));
  const p = state.phone, v = state.hello ? state.hello.version : '';
  return h('div.page',
    h('header.page-head', h('div', h('div.kicker', 'Devices'), h('h1', 'Devices'), h('p.sub', 'Where Velora can be seen. The laptop always decides; phones only see what is open.'))),
    h('section.card', h('div.device', icon('laptop'), h('div', { style: { flex: 1 } }, h('b', 'This PC'), h('div.muted.small', 'Velora ' + v + ' · the vault and every password live here')), h('span.pill.locked', 'This device'))),
    h('h2.section-title', 'Phone'),
    !p ? h('section.card', h('p.muted', 'Phone access is not available right now.')) : [
      h('section.card',
        h('div.setting', h('div.what', h('b', 'Let paired phones connect'),
          h('span', p.enabled ? (p.addresses.length ? 'On - listening on ' + p.addresses.join(', ') + ' (private networks only, encrypted).' : 'On - waiting: ' + (p.why || 'no private network yet') + '.') : 'Off - no phone can reach Velora.')),
          h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(p.enabled), 'aria-label': 'Let paired phones connect', onclick: () => enable(!p.enabled) })),
        p.phones.length ? p.phones.map(d => h('div.phone-block',
          h('div.device', icon('phone'), h('div', { style: { flex: 1 } }, h('b', d.name), h('div.muted.small', 'Added ' + ago(d.added) + ' · last seen ' + ago(d.seen))),
            h('button.btn.sm.ghost', { type: 'button', onclick: () => removePhone(d) }, icon('trash'), 'Remove')),
          h('div.setting', h('div.what', h('b', 'Type folder passwords on this phone'),
            h('span', d.typing ? 'On - this phone can type folder passwords itself.' : 'Off - folders are opened with the password on this PC.')),
            h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(!!d.typing), 'aria-label': 'Type folder passwords on ' + d.name, 'data-typing': d.id, onclick: () => typing(d, !d.typing) })))) : null,
        h('div.row', { style: { marginTop: '16px' } }, h('button.btn' + (p.phones.length ? '' : '.primary'), { type: 'button', disabled: !p.enabled || !p.addresses.length, title: p.enabled && !p.addresses.length ? 'Connect this PC to your phone’s hotspot (network set to Private) first' : null, onclick: startPair }, icon('plus'), 'Add a phone'))),
      // 4.5.3: Windows calls the hotspot Public, so the phone door is closed on it: one press (or "always", by the hotspot's name) fixes it
      p.enabled && !p.addresses.length && (p.publicNets || []).length ? (p.publicNets || []).map(n => h('section.card.public-net', { style: { marginTop: '16px' }, 'data-net': n },
        h('div.device', icon('phone'), h('div', { style: { flex: 1 } }, h('b', 'Windows calls “' + n + '” a Public network'),
          h('div.muted.small', 'Velora keeps the phone door closed on Public networks (cafés, college Wi-Fi). If this is your phone’s hotspot, mark it Private and phones can connect. “Always” remembers the hotspot’s name (' + hotspotBase(n) + ') and does it by itself next time.'))),
        h('div.row', { style: { marginTop: '12px', gap: '8px', flexWrap: 'wrap' } },
          h('button.btn.primary.sm', { type: 'button', 'data-private': n, onclick: () => makePrivate(n, false) }, 'Make it Private'),
          h('button.btn.sm', { type: 'button', 'data-private-always': n, onclick: () => makePrivate(n, true) }, 'Make it Private - and always for “' + hotspotBase(n) + '”')))) : null,
      (p.trusted || []).length ? h('section.card', { style: { marginTop: '16px' } },
        h('div.setting', h('div.what', h('b', 'Trusted hotspots'), h('span', 'Velora marks these Private by itself whenever they appear: ' + p.trusted.map(t => '“' + t + '”').join(', ') + '. It never does this for a college network.'))),
        p.trusted.map(t => h('div.device', icon('phone'), h('div', { style: { flex: 1 } }, h('b', t)),
          h('button.btn.sm.ghost', { type: 'button', 'data-untrust': t, onclick: () => untrust(t) }, icon('trash'), 'Stop trusting')))) : null,
      !pairing && p.reconnect && p.enabled && p.addresses.length ? h('section.card.reconnect', { style: { marginTop: '16px' } },
        h('div.device', icon('phone'), h('div', { style: { flex: 1 } }, h('b', 'Your phone may not find this laptop'),
          h('div.muted.small', 'The hotspot gave this laptop a new address (' + p.addresses[0] + '), so the Velora app on the phone is looking in the wrong place. Scan one code and it is connected again.')),
          h('button.btn.primary.sm', { type: 'button', onclick: () => startPair(true) }, 'Show the Reconnect code'))) : null,
      pairing ? pairCard(p) : null,
      // which folders a phone may see (only their gallery: no passwords, no activity, no settings on a phone)
      h('h2.section-title', 'Folders on phones'),
      h('section.card', h('p.muted.small', { style: { marginBottom: '8px' } }, 'A phone shows only the gallery of the folders switched on here, and can open (with its password typed on this PC - or on the phone itself, if you switch that on for it above) and lock them. Other folders are not even named on the phone.'),
        folders().map(f => {
          const on = (p.shared || []).includes(f.id);
          return h('div.setting', h('div.what', h('b', f.name), h('span', on ? 'Shown on paired phones' : 'Not shown on phones')),
            h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(on), 'aria-label': 'Show ' + f.name + ' on phones', 'data-share': f.id, onclick: () => share(f, !on) }));
        }))]);
}

/** "Pixel 8a 57" -> "Pixel 8a" (Windows adds a number to a network name it has seen before) - the same rule as the laptop's */
function hotspotBase(n) { return String(n || '').trim().replace(/ \d+$/, '').trim() || String(n || ''); }

async function makePrivate(name, always) {
  try {
    await post('/api/v1/phone/private', always ? { name, always: '1' } : { name });
    await refresh();
    toast('“' + name + '” is Private now' + (always ? ' - and will be again next time.' : '.') + ' Phones can connect.');
  } catch (e) { toast(e.message, true); }
}

async function untrust(name) {
  try { await post('/api/v1/phone/trust', { name, on: '0' }); await refresh(); toast('“' + name + '” is no longer marked Private by itself.'); }
  catch (e) { toast(e.message, true); }
}

async function typing(d, on) {
  if (on) {
    const ok = await confirm({ title: 'Type folder passwords on ' + d.name + '?',
      text: 'The password is typed on the phone and checked on this PC exactly as if typed here (3 wrong in a row still lock Windows and the folder for 1 hour). ' +
        'The trade-off: a folder opened this way stays unlocked on this PC’s disk until it locks, and whoever holds this unlocked phone can try passwords. Switch it on only for a phone you keep with you. Every use is logged.', ok: 'Switch on' });
    if (!ok) return;
  }
  try { await post('/api/v1/phone/typing', { id: d.id, on: on ? '1' : '0' }); await refresh(); toast(on ? 'Passwords can now be typed on ' + d.name + '.' : 'Passwords are asked on this PC again for ' + d.name + '.'); }
  catch (e) { toast(e.message, true); }
}

async function share(f, on) {
  try { await post('/api/v1/phone/share', { id: f.id, on: on ? '1' : '0' }); await refresh(); toast(on ? f.name + ' is shown on your phones.' : f.name + ' is no longer shown on phones.'); }
  catch (e) { toast(e.message, true); }
}

function pairCard(p) {
  // a new pairing is "done" when a phone was added - or, for a phone coming back (same name), when its entry was replaced (the count stays)
  const paired = p.phones.length > pairing.before || (pairing.ids && p.phones.some(d => !pairing.ids.includes(d.id)));
  const re = pairing.reconnect;
  const steps = [
    [p.addresses.length > 0, 'The laptop is on a private network (your phone’s hotspot is ideal)'],
    [true, 'Scan this code with the phone’s camera and open the link'],
    [paired, re ? 'Check the number matches, then choose Yes on the laptop (a phone with the same name is replaced, not added twice)' : 'Check the number matches, then choose Yes on the laptop'],
    [paired, 'On the phone: “Make Velora an app” on its Home - trust the certificate once, then Install' + (re ? ' (and remove the old Velora icon)' : '')]
  ];
  return h('section.card', { style: { marginTop: '16px' } },
    h('div.pairing', h('div.qr', qrSvg(pairing.url, 220)),
      h('div', h('div.kicker', re ? 'Reconnect your phone' : 'Add a phone'), h('div.number', pairing.number), h('p.muted.small', { style: { marginTop: '8px' } }, 'The phone shows this number too. Only say Yes on the laptop if they match.'),
        pairing.name ? h('p.small', { 'data-phone-name': pairing.name }, 'The phone will be called ', h('b', pairing.name), ' - your hotspot’s name, so nobody types a name and the same hotspot is always the same phone.') : null,
        h('ul.checklist', steps.map(([done, text]) => h('li' + (done ? '.done' : ''), icon('check'), text))),
        h('div.row', { style: { marginTop: '16px' } }, h('button.btn.sm', { type: 'button', onclick: stopPair }, paired ? 'Done' : 'Cancel')))));
}

async function enable(on) {
  try { await post('/api/v1/phone/enable', { on: on ? '1' : '0' }); await refresh(); toast(on ? 'Phones can connect on private networks.' : 'Phones are switched off.'); }
  catch (e) { toast(e.message, true); }
}

async function startPair(reconnect) {
  try {
    const r = await post('/api/v1/phone/pair', reconnect === true ? { reconnect: '1' } : null);
    stopPair();
    pairing = { url: r.url, number: r.number, address: r.address, name: r.name || '', before: state.phone ? state.phone.phones.length : 0, reconnect: reconnect === true,
      ids: state.phone ? state.phone.phones.map(d => d.id) : [] };
    pairing.timer = setInterval(refresh, 2000);            // the checklist follows the pairing as it happens
    pairing.stop = setTimeout(stopPair, 5 * 60000);
    // gap 45: the store only redraws a page when the STATUS changed (gap 34, no blinking) - starting a pairing does not
    // change it, so the QR code never appeared until something else happened. Draw the card now, then scroll to it.
    redraw();
    requestAnimationFrame(() => { const c = document.querySelector('.pairing'); if (c) c.scrollIntoView({ behavior: 'smooth', block: 'center' }); });
    refresh();
  } catch (e) { toast(e.message, true); }
}

function stopPair() {
  if (!pairing) return;
  clearInterval(pairing.timer); clearTimeout(pairing.stop);
  pairing = null;
  redraw();                                                    // the card goes away at once (same reason as above)
  refresh();
}

async function removePhone(d) {
  if (!await confirm({ title: 'Remove ' + d.name + '?', text: 'It can no longer see Velora until it is paired again.', ok: 'Remove', danger: true })) return;
  try { await post('/api/v1/phone/remove', { id: d.id }); await refresh(); toast(d.name + ' was removed.'); }
  catch (e) { toast(e.message, true); }
}

