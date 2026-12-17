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
import { featOn } from '../core/features.js';
import * as Beam from '../core/beam.js';

export const live = true;
/* 6.8.12: the laptop has TWO doors now (the phone hotspot way and the home Wi-Fi way); a phone may be known at both */
const doorCount = p => (p.addresses || []).length + ((p.nets || []).some(n => n.home) ? 1 : 0);
const homeNet = p => (p.nets || []).find(n => n.home) || null;
const WHERE = { hotspot: 'Phone hotspot', home: 'Home Wi-Fi' };
let sameAs = '';                       // 6.8.12: on the home Wi-Fi: the phone that is already paired another way (it then keeps ONE entry in the list)
let netChoice = '';                    // 6.7: with two private networks (a Wi-Fi card and a dongle), the address the next phone is paired on ('' = the first)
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
          h('span', p.enabled ? (doorCount(p) ? 'On - ' + [p.addresses.length ? 'the hotspot door listens on ' + p.addresses.join(', ') : '', homeNet(p) ? 'the home Wi-Fi door listens on ' + homeNet(p).address : ''].filter(Boolean).join(' and ') + ' (private networks only, encrypted).' : 'On - waiting: ' + (p.why || 'no private network yet') + '.') : 'Off - no phone can reach Velora.')),
          h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(p.enabled), 'aria-label': 'Let paired phones connect', onclick: () => enable(!p.enabled) })),
        p.phones.length ? p.phones.map(d => h('div.phone-block',
          h('div.device', icon('phone'), h('div', { style: { flex: 1 } }, h('b', d.name), h('div.muted.small', 'Added ' + ago(d.added) + ' · last seen ' + ago(d.seen)),
            (d.places || []).length ? h('div.small', { 'data-phone-places': d.id }, (d.places || []).map(x => h('span.pl-door', WHERE[x] || x)), d.via ? 'last used: ' + (WHERE[d.via] || d.via) : '', d.wifi && d.wifi.band ? ' · laptop Wi-Fi ' + Beam.bandText(d.wifi) : '') : null,
            h('div.muted.small', 'Local link - uses no internet data.')),
            h('button.btn.sm.ghost', { type: 'button', onclick: () => removePhone(d) }, icon('trash'), 'Remove')),
          h('div.setting', h('div.what', h('b', 'Type folder passwords on this phone'),
            h('span', d.typing ? 'On - this phone can type folder passwords itself.' : 'Off - folders are opened with the password on this PC.')),
            h('button.toggle', { type: 'button', role: 'switch', 'aria-checked': String(!!d.typing), 'aria-label': 'Type folder passwords on ' + d.name, 'data-typing': d.id, onclick: () => typing(d, !d.typing) })))) : null,
        h('div.row', { style: { marginTop: '16px' } }, netPicker(p), samePicker(p), h('button.btn' + (p.phones.length ? '' : '.primary'), { type: 'button', disabled: !p.enabled || !doorCount(p), title: p.enabled && !doorCount(p) ? 'Connect this PC to your phone’s hotspot (network set to Private) first, or turn on the home Wi-Fi way (Settings > Network)' : null, onclick: startPair }, icon('plus'), 'Add a phone'))),
      featOn('preflight') ? preflightCard(p) : null,
      linkCard(),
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
      !pairing && p.reconnect && p.enabled && doorCount(p) ? h('section.card.reconnect', { style: { marginTop: '16px' } },
        h('div.device', icon('phone'), h('div', { style: { flex: 1 } }, h('b', 'Your phone may not find this laptop'),
          h('div.muted.small', 'This laptop has a new address (' + (p.addresses[0] || (homeNet(p) || {}).address) + '), so the Velora app on the phone is looking in the wrong place. Scan one code and it is connected again.')),
          h('button.btn.primary.sm', { type: 'button', onclick: () => startPair(true) }, 'Show the Reconnect code'))) : null,
      p.phones.length > 1 ? h('section.card', { style: { marginTop: '16px' } }, h('div.setting', h('div.what', h('b', 'Sign out all phones'), h('span', 'Every phone must be paired again. Use it if a phone is lost. Nothing on the phones or the laptop is deleted.')),
        h('button.btn.sm.ghost', { type: 'button', 'data-signout-all': '1', onclick: removeAllPhones }, icon('trash'), 'Sign out all'))) : null,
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

/** 6.1 (WP-19): "Connection check" - every reason a phone might not connect, named, from what the laptop already tells this page. Nothing is sent anywhere. */
export function preflight(p) {
  const rows = [];
  rows.push([p.enabled ? 'ok' : 'bad', 'Phone access', p.enabled ? 'On.' : 'Off - switch “Let paired phones connect” on.']);
  const pub = (p.publicNets || []).length;
  rows.push([doorCount(p) ? 'ok' : 'bad', 'Laptop address', doorCount(p) ? 'The laptop is reachable at ' + (p.addresses[0] || (homeNet(p) || {}).address) + '.' : (pub ? 'Windows calls the hotspot “' + p.publicNets[0] + '” a Public network, so the door is closed on it. Make it Private below.' : 'No private network found: ' + (p.why || 'connect this laptop to your phone’s hotspot') + '.')]);
  rows.push([p.phones.length ? 'ok' : 'warn', 'Paired phone', p.phones.length ? p.phones.length + (p.phones.length === 1 ? ' phone is' : ' phones are') + ' paired.' : 'No phone is paired yet: press “Pair a phone”.']);
  rows.push([p.reconnect ? 'warn' : 'ok', 'Phone knows this address', p.reconnect ? 'No paired phone has reached the laptop’s present address yet. The Reconnect code fixes it.' : 'A paired phone has reached this address (or none is paired yet).']);
  rows.push([(p.shared || []).length ? 'ok' : 'warn', 'Folders shown on phones', (p.shared || []).length ? (p.shared || []).length + (p.shared.length === 1 ? ' folder is' : ' folders are') + ' shown.' : 'No folder is switched on for phones, so a phone would see nothing.']);
  rows.push(['hint', 'Speed tip', 'If photos load slowly, open the phone’s hotspot settings and choose the 5 GHz band (or “Maximise compatibility” off). 5 GHz is much faster than 2.4 GHz and close to the laptop it works well.']);
  return rows;
}
function preflightCard(p) {
  const rows = preflight(p), bad = rows.filter(r => r[0] === 'bad').length, warn = rows.filter(r => r[0] === 'warn').length;
  return h('section.card.preflight', { style: { marginTop: '16px' } },
    h('div.setting', h('div.what', h('b', 'Connection check'), h('span', bad ? bad + (bad === 1 ? ' thing stops' : ' things stop') + ' a phone from connecting.' : warn ? 'Nothing is broken; ' + warn + (warn === 1 ? ' thing needs' : ' things need') + ' a look.' : 'Everything a phone needs is in place.'))),
    rows.map(([k, t, x]) => h('div.pf-row.' + k, h('span.pf-dot', { 'aria-hidden': 'true' }), h('div', h('b', t), h('div.muted.small', x)))));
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
    [doorCount(p) > 0, pairing.home ? 'The home Wi-Fi door is open on a network you marked as your home' : 'The laptop is on a private network (your phone’s hotspot is ideal)'],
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

/** Two private networks at once (say a Wi-Fi card on one phone's hotspot and a dongle on another's): choose the one the phone is on. Nothing when there is one. */
function samePicker(p) {
  const hn = homeNet(p);
  if (!hn || netChoice !== hn.address || !p.phones.length) return null;
  return h('label.small', { style: { display: 'inline-flex', gap: '8px', alignItems: 'center', marginRight: '12px' } }, 'This is',
    h('select', { 'aria-label': 'Is this phone already paired another way', 'data-same-as': '1', onchange: e => { sameAs = e.target.value; } },
      h('option', { value: '' }, 'a new phone'), p.phones.map(d => h('option', { value: d.id, selected: d.id === sameAs || null }, 'the same phone as ' + d.name))));
}
function netPicker(p) {
  const nets = (p.nets || []).filter(n => n && n.address);
  if (nets.length < 2) return null;
  if (!nets.some(n => n.address === netChoice)) netChoice = nets[0].address;
  return h('label.small', { style: { display: 'inline-flex', gap: '8px', alignItems: 'center', marginRight: '12px' } }, 'Phone is on',
    h('select', { 'aria-label': 'Which network the phone is on', 'data-nets': '1', onchange: e => { netChoice = e.target.value; } },
      nets.map(n => h('option', { value: n.address, selected: n.address === netChoice || null }, (n.name || 'Network') + ' (' + n.address + ')'))));
}

async function startPair(reconnect) {
  try {
    const q = {}; if (reconnect === true) q.reconnect = '1'; if (netChoice && state.phone && (state.phone.nets || []).length > 1) q.address = netChoice;
    const hn = state.phone ? homeNet(state.phone) : null, onHome = !!hn && (((state.phone.nets || []).length > 1 && netChoice === hn.address) || (state.phone.addresses || []).length === 0);
    if (onHome && sameAs && reconnect !== true) q.as = sameAs;
    if (onHome && reconnect === true && state.phone.phones.length === 1) q.as = state.phone.phones[0].id;
    const r = await post('/api/v1/phone/pair', Object.keys(q).length ? q : null);
    stopPair();
    pairing = { url: r.url, number: r.number, address: r.address, home: !!(state.phone && homeNet(state.phone) && r.address === homeNet(state.phone).address), name: r.name || '', before: state.phone ? state.phone.phones.length : 0, reconnect: reconnect === true,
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

async function removeAllPhones() {
  if (!await confirm({ title: 'Sign out all phones?', text: 'Every phone can no longer see Velora until it is paired again.', ok: 'Sign out all', danger: true, twoStep: true })) return;
  try { await post('/api/v1/phone/removeall', {}); await refresh(); toast('All phones were signed out.'); }
  catch (e) { toast(e.message, true); }
}

async function removePhone(d) {
  if (!await confirm({ title: 'Remove ' + d.name + '?', text: 'It can no longer see Velora until it is paired again.', ok: 'Remove', danger: true, twoStep: true })) return;
  try { await post('/api/v1/phone/remove', { id: d.id }); await refresh(); toast(d.name + ' was removed.'); }
  catch (e) { toast(e.message, true); }
}


/* 6.3 (Beam): how fast the link between this laptop and a phone is - the Wi-Fi band the laptop is on (2.4 GHz is the slow one) and the
   last "Check link speed" a phone ran in Beam. Numbers only; nothing is stored. Shown only while Beam is on. */
function linkCard() {
  const box = h('section.card.link-card', { hidden: true, style: { marginTop: '16px' } });
  Beam.status().then(s => {
    if (!s.enabled) return;
    box.hidden = false;
    const w = s.wifi, t = s.speedtest;
    box.replaceChildren(h('div.device', icon('wifi'), h('div', { style: { flex: 1 } }, h('b', 'Link speed (Beam)'),
      h('div.muted.small', w ? 'This laptop is on Wi-Fi ' + Beam.bandText(w) + '.' + (w.band === '2.4 GHz' ? ' 2.4 GHz is the slow band: switch the phone’s hotspot to 5 GHz before sending big files.' : '') : 'This laptop is not on Wi-Fi right now.'),
      h('div.muted.small', t ? 'Last check, from ' + t.device + ': ' + t.down + ' MB/s to the phone, ' + t.up + ' MB/s from it (' + ago(t.at) + ').' : 'No speed check yet - on the phone open Beam and tap “Check link speed”.'))));
  }).catch(() => { });
  return box;
}

