/* Velora - views/settings/places.js (6.8.12): "Places this phone knows" - the laptop's addresses this phone has reached (the phone hotspot, the home Wi-Fi), kept on this
   phone only (core/places.js), with the camera box to add one by scanning the laptop's code. Shown in Settings > This phone. */
import { h, icon } from '../../core/dom.js';
/** 6.8.12 (phone): the places this phone knows for its laptop (the phone hotspot, the home Wi-Fi) - kept on this phone only - and a camera box to add another one by scanning the laptop's code. */
export function placesCard() {
  const box = h('section.card.places-card', { 'data-places-card': '' });
  Promise.all([import('../../core/places.js'), import('../../core/scanner.js')]).then(([P, S]) => {
    const list = P.saved(), here = 'https://' + location.host + '/';
    let scanner = null;
    const scan = h('button.btn.sm', { type: 'button', 'data-places-scan': '', onclick: () => { if (scanner) return; scanner = S.openScanner(box, { onClose: () => { scanner = null; scan.disabled = false; } }); scan.disabled = true; } }, icon('qr'), 'Scan a Velora code');
    box.append(h('div.setting', h('div.what', h('b', 'Places this phone knows'), h('span', 'The laptop has a different address on your phone’s hotspot and on your home Wi-Fi. If Velora ever cannot be reached, the “Not connected” screen offers each place with a Try button. Kept on this phone only.')), scan),
      ...(list.length ? list.map(p => h('div.connect-place', { 'data-place': p.door }, h('span.cp-name', h('b', p.label), h('span.muted.small', ' · ' + p.url.slice(8, -1) + (p.url === here ? ' · this one' : ''))), p.url === here ? null : h('a.btn.sm', { href: p.url }, 'Open'))) : [h('p.small.muted', 'None yet - they appear after Velora has connected once.')]));
  }).catch(() => { box.hidden = true; });
  return box;
}
