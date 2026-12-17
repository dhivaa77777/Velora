/* Velora 6.7 - js/core/platform.js: ONE phone engine, a small adapter for each kind of phone.
   The engine (pairing, the phone door, the gallery, Beam, the set-up card's frame, offline copy) never asks "is this an iPhone?".
   Everything that differs between phones lives in ONE adapter file each, behind the same short contract:
     platforms/android.js   Android (Chrome)         - the original steps, unchanged
     platforms/ios.js       iPhone / iPod / iPad     - Apple's own steps (profile + Certificate Trust Settings), used in Safari
     platforms/other.js     any other phone browser  - plain, safe steps (always matches; the last in the list)
   The contract (checked by tests/ui/tools.mjs; a new phone kind = one new file + one line below):
     id            'android' | 'ios' | 'other'
     label         what the phone is called in words
     classes       classes put on <html> (css/ios.css hangs its few rules on "ios"; Android and "other" add only an unused marker)
     matches(ua, touchPoints)   true when this adapter is for that browser (the first adapter that matches wins; exactly one is used)
     deviceName(ua)             the name a phone gets when it pairs and has none of its own (or null)
     iconNote                   text for a Home Screen icon that opens unpaired (null when the icon shares the pairing, as on Android)
     card(ctx)                  the set-up card: { kicker, title, steps: [{ done, title, body }], finished } - ctx = { trusted, installed, canInstall, install(), redraw() }
   Nothing outside js/core/platform.js and js/core/platforms/ may read the browser's name (a test scans for it). */
import { ios } from './platforms/ios.js';
import { android } from './platforms/android.js';
import { other } from './platforms/other.js';

export const PLATFORMS = [ios, android, other];                       // asked in this order; "other" matches everything, so there is always an answer
export const CONTRACT = ['id', 'label', 'classes', 'matches', 'deviceName', 'iconNote', 'card'];

export function pick(ua, touchPoints) {
  const u = String(ua || ''), t = touchPoints || 0;
  return PLATFORMS.find(p => p.matches(u, t)) || other;
}
export const detect = (ua, touchPoints) => pick(ua, touchPoints).id;
let now = null;
/** The adapter for the phone this page is open on (decided once per page). */
export function platform() { return now || (now = pick(navigator.userAgent, navigator.maxTouchPoints || 0)); }
/** The name a phone gets when it pairs and has none of its own: its model where the browser tells it, else "Phone". */
export const deviceName = () => platform().deviceName(navigator.userAgent) || 'Phone';
