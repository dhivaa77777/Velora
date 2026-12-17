/* Velora - js/core/places.js (6.8.12): the places this phone knows for its laptop (the phone hotspot, the home Wi-Fi), kept ON THIS PHONE only.
   Why: the laptop has a different address on each way, and an app on the phone belongs to ONE address. When that address stops answering, the
   "Not connected" screen can offer the other places with a Try button, so the owner presses the right one instead of scanning again.
   The list comes from the laptop (/api/v1/places: only places THIS phone has really reached) and is kept in this browser's own storage.
   Nothing here is sent anywhere; every address is checked again before it is used as a link (a private address and a Velora port, nothing else). */
import { get } from './api.js';
import { privateV4 } from '../lib/veloralink.js';

const KEY = 'velora.places';
export const LABELS = { hotspot: 'Phone hotspot', home: 'Home Wi-Fi' };

/** A place that is safe to use as a link: https, a private address, a port, nothing after the slash. */
export function validPlace(p) {
  if (!p || (p.door !== 'home' && p.door !== 'hotspot') || typeof p.url !== 'string') return false;
  const m = /^https:\/\/(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3}):(\d{4,5})\/$/.exec(p.url);
  if (!m || +m[5] < 1024 || +m[5] > 65535) return false;
  if (privateV4([+m[1], +m[2], +m[3], +m[4]])) return true;
  return m[1] + '.' + m[2] + '.' + m[3] + '.' + m[4] === '127.0.0.1' && typeof location !== 'undefined' && location.hostname === '127.0.0.1';      // only the test door (a page that is itself on this address); a real phone is never there
}

/** The places kept on this phone (at most 8, only valid ones). */
export function saved() {
  try { const a = JSON.parse(localStorage.getItem(KEY) || '[]'); return Array.isArray(a) ? a.filter(validPlace).slice(0, 8).map(p => ({ door: p.door, url: p.url, label: LABELS[p.door] })) : []; }
  catch { return []; }
}

/** Asks the laptop which places this phone knows, and keeps them (and this one). Quiet: any problem just leaves the old list. */
export async function remember() {
  try {
    const r = await get('/api/v1/places');
    const list = (r.places || []).filter(validPlace);
    const here = { door: r.here, url: location.origin + '/' };
    if (validPlace(here) && !list.some(p => p.url === here.url)) list.unshift(here);
    localStorage.setItem(KEY, JSON.stringify(list.slice(0, 8).map(p => ({ door: p.door, url: p.url }))));
  } catch { /* the old list stays */ }
}
