/* Velora - js/views/connect.js (6.8.12): the phone's "Not connected to your laptop" screen (plan section 6b).
   It replaces the old bare message: the reasons in plain words, Try again, "Scan a Velora code" (the camera box of core/scanner.js, at the top),
   and the places this phone knows (the phone hotspot, the home Wi-Fi) with a Try button each. The app tries again by itself, slowly and politely
   (5 s, then 15 s, then every 60 s; never while the screen is off) - main.js owns that timer, this screen only shows it. */
import { h, icon, mark } from '../core/dom.js';
import { openScanner } from '../core/scanner.js';
import { saved } from '../core/places.js';

export const SCHEDULE = [5, 15, 60];                                  // seconds between tries; the last one repeats
export const nextDelay = misses => SCHEDULE[Math.min(Math.max(misses, 0), SCHEDULE.length - 1)];

/** The screen. host = the address this phone is looking at now; tryAgain = the page's own "try now". */
export function connectView({ host, tryAgain, secondsToNext }) {
  const wrap = h('div.connect', { 'data-connect': '' });
  let scanner = null;
  const scanBtn = h('button.btn', { type: 'button', 'data-connect-scan': '', onclick: () => {
    if (scanner) return;
    scanner = openScanner(wrap.parentNode || wrap, { onClose: () => { scanner = null; scanBtn.disabled = false; } });
    scanBtn.disabled = true;
  } }, icon('qr'), 'Scan a Velora code');
  const places = saved();
  const now = 'https://' + host + '/';
  const rows = places.map(p => h('div.connect-place', { 'data-place': p.door },
    h('span.cp-name', h('b', p.label), h('span.muted.small', ' · ' + p.url.slice(8, -1) + (p.url === now ? ' · the place this app is looking at now' : ''))),
    p.url === now ? null : h('a.btn.sm', { href: p.url, 'data-place-try': p.door }, 'Try')));
  wrap.append(
    mark('locked', 'emblem'), h('h1', { style: { fontSize: '2rem', letterSpacing: '.12em' } }, 'Not connected to your laptop'),
    h('p', 'This phone and your laptop are not connected right now, so Velora is not available. Turn on the hotspot, connect the laptop to it (set that network to Private) and make sure Velora is running on the laptop. This screen tries again by itself (slowly, to be kind to your battery).'),
    h('ul.connect-why.small', { style: { textAlign: 'left', maxWidth: '360px', margin: '0 auto 14px' } },
      h('li', 'Is the laptop on, and is Velora running?'),
      h('li', 'Is the laptop on the same Wi-Fi (or on this phone’s hotspot) as this phone?'),
      h('li', 'Is this phone on the right Wi-Fi, with no VPN that blocks local addresses?')),
    h('div.connect-actions', h('button.btn.primary', { type: 'button', 'data-connect-retry': '', onclick: tryAgain }, 'Try again'), scanBtn),
    h('p.small.muted', { 'data-connect-next': '' }, secondsToNext ? 'Trying again by itself in ' + secondsToNext + ' s.' : ''),
    h('div.connect-places', { style: { maxWidth: '380px', margin: '18px auto 0', textAlign: 'left' } },
      h('h2.small', { style: { margin: '0 0 6px' } }, 'Places this phone knows'),
      rows.length ? rows : h('p.small.muted', 'None yet. After the first connection Velora remembers the laptop’s places here (the phone hotspot, your home Wi-Fi), so you can press the right one.')),
    // the one cause "try again" can never fix: the laptop has a new address and this app still looks at the old one
    h('p.small.muted', { style: { marginTop: '22px', lineHeight: '1.5' } }, 'Still stuck with the hotspot on and the laptop connected? Your phone gives the laptop a new address each time, and this app is looking at the old one (' + host + '). ',
      h('b', 'On the laptop open Velora → Devices: it shows a Reconnect code. Scan it with the button above, or with the phone’s camera'),
      ' - then install Velora again and remove this old icon.'));
  return h('main.enter', wrap);
}
