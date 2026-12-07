/* Velora - js/core/phone-assist.js (5.0, owner: "help the mobile engine increase its efficiency"): the phone part of the
   Resource Manager. Runs on a phone only (the https phone door); on the PC it does nothing.
     battery    low (20 % or less and not charging), where the phone tells the browser -> effects at the calm level
     data saver the phone's Data Saver is on -> calm level (fewer photos fetched ahead)
     switch     prefs "assist_calm" (default on): Off = neither of the two above
   It only ASKS the Resource Manager for a calmer level (resources.limit); it never lowers photo quality (owner rule:
   copies keep their sizes) and never stores anything. Sleeping while the screen is off is done by the Resource Manager
   itself (lifecycle "hidden" -> paused). */
import { limit } from './resources.js';
import * as Prefs from './prefs.js';
import { count } from './diagnostics.js';

const phone = typeof location !== 'undefined' && location.protocol === 'https:';
const state = { battery: null, charging: null, saveData: false, active: false };

const allowed = () => Prefs.get('assist_calm') !== 'off';

function apply() {
  const lowBattery = state.battery != null && state.battery <= .2 && state.charging === false;
  limit('battery', allowed() && lowBattery ? 'calm' : null);
  limit('data-saver', allowed() && state.saveData ? 'calm' : null);
}

/** What Phone Assist sees now (numbers and flags only). */
export function status() { return Object.assign({ phone, allowed: allowed() }, state); }

/** Starts watching (once). Called from main.js after the app opened. */
export async function start() {
  if (!phone || state.active) return;
  state.active = true;
  count('phone-assist', 'start');
  const c = navigator.connection;
  if (c) { state.saveData = !!c.saveData; try { c.addEventListener('change', () => { state.saveData = !!c.saveData; apply(); }); } catch { } }
  try {
    if (navigator.getBattery) {
      const b = await navigator.getBattery();
      const read = () => { state.battery = b.level; state.charging = b.charging; apply(); };
      b.addEventListener('levelchange', read); b.addEventListener('chargingchange', read);
      read();
    }
  } catch { /* not offered: nothing to do */ }
  Prefs.onChange((p, keys) => { if (keys.includes('assist_calm')) apply(); });
  apply();
}

/** For tests: feed made-up readings. */
export function simulate(s) { Object.assign(state, s); apply(); }
