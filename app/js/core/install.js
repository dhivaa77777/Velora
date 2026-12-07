/* Velora - js/core/install.js: Velora as a real app on the phone (once), and staying up to date.
     1. Trust Velora's certificate (one time): the connection becomes fully trusted - no warning page, and Chrome lets
        Velora install and work as an app. The certificate can only vouch for private addresses (your hotspot), never
        for any website.
     2. Install Velora: its own icon on the home screen; it opens straight into Velora (no QR code, no Chrome tabs).
   Each step shows a tick when it is done; the guide goes away by itself once both are. */
import { h, icon } from './dom.js';
// (the tick and the download arrow are drawn icons, like everywhere else - no text symbols)

let deferred = null;                                              // Chrome's "install this app" offer, kept for our button
const listeners = new Set();
addEventListener('beforeinstallprompt', e => { e.preventDefault(); deferred = e; listeners.forEach(f => f()); });
addEventListener('appinstalled', () => { deferred = null; listeners.forEach(f => f()); });

export const installed = () => matchMedia('(display-mode: standalone)').matches || navigator.standalone === true;
/** True only when Chrome trusts the connection NOW. An old service worker can stay registered after the certificate
    stopped being trusted (gap 39: the card said "Done" while Chrome showed a red ✕ and refused to install), so this
    asks Chrome to register again - Chrome refuses that ("SSL certificate error") whenever the certificate is not
    trusted. Cached for the page's life once true. */
let trustedNow = false;
export async function trusted() {
  if (trustedNow) return true;
  try {
    if (!('serviceWorker' in navigator) || !window.isSecureContext) return false;
    await navigator.serviceWorker.register('/sw.js');
    return (trustedNow = true);
  } catch { return false; }
}
export async function install() {
  if (!deferred) return false;
  deferred.prompt();
  const r = await deferred.userChoice.catch(() => null);
  deferred = null;
  return !!r && r.outcome === 'accepted';
}

const HIDE = 'velora.setupHidden';
/** The "set up this phone" card (phone only); null when there is nothing left to do or it was hidden. */
export function setupCard(always) {
  if (!always) { try { if (localStorage.getItem(HIDE) === '1') return null; } catch { } }
  const card = h('section.card.setup', { hidden: true });
  let drawn = false;
  const draw = async () => {
    if (drawn && !card.isConnected) { listeners.delete(draw); return; }   // that page is gone
    drawn = true;
    const t = await trusted(), i = installed();
    if (t && i && !always) { card.remove(); return; }
    const step = (done, title, body) => h('li' + (done ? '.done' : ''), h('span.tick', done ? icon('check') : ''), h('div', h('b', title), body));
    card.replaceChildren(
      h('div.kicker', 'This phone'), h('h2', t && i ? 'All set' : 'Make Velora an app on this phone'),
      h('ol.setup-steps',
        step(t, '1. Trust Velora’s certificate (once)', t ? h('p.muted.small', 'Done: the connection is fully trusted.') : [
          h('p.small', h('a.btn.sm.primary', { href: '/ca.crt', download: 'Velora.crt' }, icon('download'), 'Download the certificate')),
          h('p.small.muted', 'Then open Settings → search “CA certificate”. On iQOO / vivo: Settings → Security & privacy → More security settings → Encryption & credentials → Install a certificate → CA certificate → Install anyway → choose Velora.crt.'),
          h('p.small.muted', 'Check: Encryption & credentials → Trusted credentials → USER tab must list “SecureFolder Muse (this PC only)”. If it is not there, it was installed as a VPN / Wi-Fi certificate - install it again as “CA certificate”. Then close Chrome fully (recent apps → swipe it away) and reopen Velora: the red ✕ in the address bar must be gone.'),
          h('p.small.muted', 'Come back and reopen Velora. Android then says “network may be monitored”: that is normal for any personal certificate. This one can only vouch for private addresses like your hotspot - never for a website.')]),
        step(i, '2. Install Velora', i ? h('p.muted.small', 'Done: open Velora from its icon.') : deferred
          ? h('p.small', h('button.btn.sm.primary', { type: 'button', onclick: async () => { await install(); draw(); } }, icon('plus'), 'Install Velora'))
          : h('p.small.muted', t ? 'In Chrome’s menu ⋮ choose “Install and create shortcut” (older Chrome: “Add to Home screen”) → Install. Velora then opens from its own icon, straight in - no QR code, no Chrome tabs.' : 'Possible after step 1.'))),
      always ? null : h('div.row', { style: { justifyContent: 'flex-end' } }, h('button.btn.sm.ghost', { type: 'button', onclick: () => { try { localStorage.setItem(HIDE, '1'); } catch { } card.remove(); } }, 'Hide')));
    card.hidden = false;
  };
  listeners.add(draw);
  draw();
  return card;
}
