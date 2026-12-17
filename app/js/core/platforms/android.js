/* Velora - js/core/platforms/android.js: Android (Chrome). These are the steps Velora has always shown on Android, word for word;
   6.7 only moved them here from install.js so that every phone kind lives in one file. */
import { h, icon } from '../dom.js';

export const android = {
  id: 'android',
  label: 'Android phone',
  classes: ['plat-android'],
  matches: ua => /Android/.test(ua),
  deviceName(ua) {
    const m = /Android [\d.]+; ([^;)]+)/.exec(ua || '');
    return m ? m[1].replace(/ Build.*$/, '').trim().slice(0, 60) : null;
  },
  iconNote: null,                                                       // an installed Android app shares Chrome's pairing
  card({ trusted: t, installed: i, canInstall, install, redraw }) {
    return {
      kicker: 'This phone', title: t && i ? 'All set' : 'Make Velora an app on this phone',
      finished: t && i,                                                 // the card goes away by itself when both steps are done
      steps: [
        { done: t, title: '1. Trust Velora’s certificate (once)', body: t ? h('p.muted.small', 'Done: the connection is fully trusted.') : [
          h('p.small', h('a.btn.sm.primary', { href: '/ca.crt', download: 'Velora.crt' }, icon('download'), 'Download the certificate')),
          h('p.small.muted', 'Then open Settings → search “CA certificate”. On iQOO / vivo: Settings → Security & privacy → More security settings → Encryption & credentials → Install a certificate → CA certificate → Install anyway → choose Velora.crt.'),
          h('p.small.muted', 'Check: Encryption & credentials → Trusted credentials → USER tab must list “SecureFolder Muse (this PC only)”. If it is not there, it was installed as a VPN / Wi-Fi certificate - install it again as “CA certificate”. Then close Chrome fully (recent apps → swipe it away) and reopen Velora: the red ✕ in the address bar must be gone.'),
          h('p.small.muted', 'Come back and reopen Velora. Android then says “network may be monitored”: that is normal for any personal certificate. This one can only vouch for private addresses like your hotspot - never for a website.')] },
        { done: i, title: '2. Install Velora', body: i ? h('p.muted.small', 'Done: open Velora from its icon.') : canInstall
          ? h('p.small', h('button.btn.sm.primary', { type: 'button', onclick: async () => { await install(); redraw(); } }, icon('plus'), 'Install Velora'))
          : h('p.small.muted', t ? 'In Chrome’s menu ⋮ choose “Install and create shortcut” (older Chrome: “Add to Home screen”) → Install. Velora then opens from its own icon, straight in - no QR code, no Chrome tabs.' : 'Possible after step 1.') }
      ]
    };
  }
};
