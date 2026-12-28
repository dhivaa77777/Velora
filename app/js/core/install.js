/* Velora - js/core/install.js: Velora as a real app on the phone (once), and staying up to date.
     1. Trust Velora's certificate (one time): the connection becomes fully trusted - no warning page, and Chrome lets
        Velora install and work as an app. The certificate can only vouch for private addresses (your hotspot), never
        for any website.
     2. Install Velora: its own icon on the home screen; it opens straight into Velora (no QR code, no Chrome tabs).
   Each step shows a tick when it is done; the guide goes away by itself once both are. */
import { h, icon } from './dom.js';
import { platform } from './platform.js';
import { inApp } from './env.js';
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
  if (inApp()) return null;                                            // 7.2.0: this IS the app: nothing to install, no certificate to trust
  if (!always) { try { if (localStorage.getItem(HIDE) === '1') return null; } catch { } }
  const card = h('section.card.setup', { hidden: true });
  let drawn = false;
  const draw = async () => {
    if (drawn && !card.isConnected) { listeners.delete(draw); return; }   // that page is gone
    drawn = true;
    const t = await trusted(), i = installed();
    // 6.7: the steps come from the adapter of this kind of phone (js/core/platform.js); the frame, the ticks and Hide are the same for all
    const c = platform().card({ trusted: t, installed: i, canInstall: !!deferred, install, redraw: draw });
    if (c.finished && !always) { card.remove(); return; }
    const step = ({ done, title, body }) => h('li' + (done ? '.done' : ''), h('span.tick', done ? icon('check') : ''), h('div', h('b', title), body));
    card.replaceChildren(
      h('div.kicker', c.kicker), h('h2', c.title),
      h('ol.setup-steps', c.steps.map(step)),
      always ? null : h('div.row', { style: { justifyContent: 'flex-end' } }, h('button.btn.sm.ghost', { type: 'button', onclick: () => { try { localStorage.setItem(HIDE, '1'); } catch { } card.remove(); } }, 'Hide')));
    card.hidden = false;
  };
  listeners.add(draw);
  draw();
  return card;
}
