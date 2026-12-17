/* Velora 6.7 - js/core/platforms/other.js: any phone that is neither an iPhone nor Android (another system, an unusual browser).
   It always matches, so the engine always has an adapter. It says only what is safe on any phone: download the same limited
   certificate, install it as a trusted CA certificate in the phone's own security settings, use Velora in the browser. */
import { h, icon } from '../dom.js';

export const other = {
  id: 'other',
  label: 'phone',
  classes: [],                                                          // nothing is put on the page (a PC window is "other" too)
  matches: () => true,
  deviceName: () => null,
  iconNote: null,
  card({ trusted: t, installed: i }) {
    return {
      kicker: 'This phone', title: t ? 'All set' : 'Let this phone trust Velora',
      finished: t,
      steps: [
        { done: t, title: '1. Trust Velora’s certificate (once)', body: t ? h('p.muted.small', 'Done: the connection is fully trusted.') : [
          h('p.small', h('a.btn.sm.primary', { href: '/ca.crt', download: 'Velora.crt' }, icon('download'), 'Download the certificate')),
          h('p.small.muted', 'Install it in your phone’s security settings as a trusted CA (authority) certificate, then close the browser completely and open Velora again. This certificate can only vouch for private addresses like your hotspot - never for a website.'),
          h('p.small.muted', 'Velora has steps written for Android and iPhone; this phone was not recognised as either. If you cannot install it, Velora still works with a warning page.')] },
        { done: t && i, title: '2. Using Velora', body: h('p.small.muted', 'Use Velora in your phone’s browser. If the browser offers “Add to Home screen” or “Install”, you can add an icon.') }
      ]
    };
  }
};
