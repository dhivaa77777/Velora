/* Velora 6.7 - js/core/platforms/ios.js: iPhone, iPod and iPad (Safari). Everything iPhone-only lives in this file (and css/ios.css).
   Why an iPhone needs its own steps (see IPHONE.md):
     - the certificate is installed by Apple's own steps (Safari -> Settings -> VPN & Device Management, then Certificate Trust Settings);
       Velora cannot do any of it for the owner, and does not try (policy H5);
     - an icon "Added to the Home Screen" is a separate little browser with its own memory: it does NOT share the pairing with Safari,
       so Velora is used in Safari (the icon is only an optional shortcut);
     - Safari freezes a page when the screen locks, so a file transfer waits (and continues) instead of running in the background. */
import { h } from '../dom.js';

/** True on an iPhone, iPod or iPad. iPadOS 13+ says "Macintosh" in its name, so a Mac with a touch screen means iPad. Pure: tools.mjs checks it. */
export function isIOSua(ua, touchPoints) {
  ua = String(ua || '');
  return /iPhone|iPad|iPod/.test(ua) || (/Macintosh/.test(ua) && touchPoints > 1);
}
/** The iOS version from the browser's name ("... CPU iPhone OS 17_4 like Mac OS X ..."), or 0 when it is not told (iPad in desktop mode). */
export function iosVersion(ua) {
  const m = /OS (\d+)[_.](\d+)/.exec(String(ua || ''));
  return m ? +m[1] + (+m[2]) / 100 : 0;
}
const isIPadUa = (ua, touch) => /iPad/.test(ua) || (/Macintosh/.test(ua) && touch > 1);

// (not <li>: the set-up card already styles its own list items as a tick + text row)
const row = (n, ...c) => h('p', h('b', n + ' '), ...c);

function trustSteps() {
  return [
    h('p.small', h('a.btn.sm.primary', { href: '/ca.mobileconfig' }, 'Get the Velora profile')),   // a plain link: a "download" attribute would save it to Files instead of Settings
    h('p.small.muted', 'Safari asks “This website is trying to download a configuration profile”: tap Allow, then Close. A second window shows the profile, “Not Signed” in red - that is expected (Velora has no Apple signing key); it holds one certificate and nothing else.'),
    h('div.small.muted.ios-steps',
      row('a)', 'Open ', h('b', 'Settings'), ' → ', h('b', 'General'), ' → ', h('b', 'VPN & Device Management'), ' (older iOS: “Profile Downloaded” right under your name). Tap ', h('b', 'Velora (this PC only)'), ' → ', h('b', 'Install'), ' → your passcode → Install → Install → Done.'),
      row('b)', 'Then ', h('b', 'Settings → General → About → Certificate Trust Settings'), ' (the very last item). Switch ', h('b', 'SecureFolder Muse (this PC only)'), ' ON and tap Continue. This is the step Apple wants you to do yourself.'),
      row('c)', 'Close Safari fully (swipe it away) and open Velora again. This card turns to “Done” when Safari trusts the connection.')),
    h('details.small.muted.ios-more',
      h('summary', 'It did not work? Another way, and why'),
      h('p', 'Another way: ', h('a', { href: '/ca-ios.crt' }, 'get the plain certificate file'), '. Same steps. If Safari says it cannot be installed, tap Share → Save to Files, open it from the Files app, then do the steps above.'),
      h('p', 'The trust switch is missing in Certificate Trust Settings? Some iOS 18 versions hide it the first time. Remove the profile (Settings → General → VPN & Device Management → Velora → Remove Profile), restart the iPhone, and install again.'),
      h('p', 'The first time, before trust, Safari may say “This Connection Is Not Private”. That is expected on your own hotspot: Show Details → visit this website. After the steps above it does not come back.'),
      h('p', 'The Install button is grey or the profile will not install? A phone from work or school, or Lockdown Mode, may not allow it - Velora cannot change that and should not: ask whoever manages the phone.'),
      h('p', 'What it can do: this certificate is limited to private addresses (like your hotspot). It cannot vouch for any website. To undo everything: Settings → General → VPN & Device Management → Velora → Remove Profile.'))
  ];
}

/** The two questions Safari asks an iPhone user about Velora (6.8.12). Plain words, shown in the set-up card; Velora cannot answer them for you. */
function permissionsNote() {
  return h('div.small.muted.ios-perms', { 'data-ios-permissions': '' },
    h('p', h('b', 'Two questions Safari may ask. '), '“Allow Velora to find devices on your local network?” - choose ', h('b', 'Allow'), '. It is how this iPhone finds your laptop at home; nothing leaves your home network. If you chose Don’t Allow: Settings → Privacy & Security → Local Network → Safari → switch it on.'),
    h('p', '“Velora would like to use the camera” - it appears only when you press ', h('b', 'Scan a Velora code'), ' on the “Not connected” screen. The camera only reads the laptop’s code, while the scan box is open: nothing is saved or sent, and it switches off by itself. You may also use the iPhone’s own Camera app instead.'));
}

/** Step 2 on an iPhone: nothing to install - use Velora in Safari; the Home Screen icon is optional and needs its own pairing. */
function useSteps(standalone) {
  return standalone
    ? h('p.small.muted', 'You opened Velora from a Home Screen icon. An iPhone keeps such an icon apart from Safari, so it has its own pairing. If it says “not paired”, open Velora in Safari instead (scan the laptop’s code with the camera).')
    : [permissionsNote(),
       h('p.small.muted', 'Nothing to install: use Velora right here in Safari. Keep it open and the screen on while Beam moves files - an iPhone pauses a page when the screen locks, and the transfer carries on from where it stopped.'),
       h('p.small.muted', 'Optional shortcut: Share → Add to Home Screen. The icon is a separate little browser, so it may ask to pair once more; if that is a nuisance, switch off “Open as Web App” when iOS asks (iOS 26) or just keep using Safari.')];
}

export const ios = {
  id: 'ios',
  label: 'iPhone',
  classes: ['ios', 'plat-ios'],
  matches: (ua, touch) => isIOSua(ua, touch),
  deviceName: ua => (isIPadUa(String(ua || ''), 5) && !/iPhone|iPod/.test(ua) ? 'iPad' : 'iPhone'),
  iconNote: 'This is a Home Screen icon. An iPhone keeps it apart from Safari, so it does not know the pairing made in Safari. Open Velora in Safari instead: scan the laptop’s code with the camera, and use Velora there.',
  card({ trusted: t, installed: i }) {
    return {
      kicker: 'This iPhone', title: t ? 'All set' : 'Let this iPhone trust Velora',
      finished: t,                                                      // nothing to install on an iPhone: trusting is the whole set-up
      steps: [
        { done: t, title: '1. Trust Velora’s certificate (once)', body: t ? h('p.muted.small', 'Done: the connection is fully trusted.') : trustSteps() },
        { done: t && i, title: '2. Using Velora on an iPhone', body: useSteps(i) }
      ]
    };
  }
};
