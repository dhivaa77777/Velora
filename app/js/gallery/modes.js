/* Velora - js/gallery/modes.js: the ways to look at the gallery and the little helpers, each one a switch in Settings (on / off, kept on this device).
   The Muses page (home) is always on, so there is always somewhere to start. Orbit is off until switched on; the Canvas is PC only.
   4.5.5: some are for the PHONE only (Moments, Pulse, Tunnel, Bubbles); Sky and Compare are for both; a switched-off one has no tab and its address opens the home page. */
import { prefs } from '../core/ui.js';
import { isPhone } from '../core/store.js';

/** [page, label, what it is, on by default, where: 'all' | 'phone' | 'pc', group: 'look' (still ways to browse) | 'live' (alive: motion, music, play)] */
export const MODES = [
  ['moments', 'Moments', 'A fresh set of photos every day, with a reason for each.', true, 'phone', 'live'],
  ['deck', 'Swipe', 'Swipe through photos like cards.', true, 'all', 'look'],
  ['feed', 'Feed', 'A tall scrolling feed.', true, 'all', 'look'],
  ['pulse', 'Pulse', 'Photos cut to the beat of the music.', true, 'phone', 'live'],
  ['tunnel', 'Tunnel', 'Fly through your photos.', true, 'phone', 'live'],
  ['bubbles', 'Bubbles', 'Pop floating photo bubbles.', true, 'phone', 'live'],
  ['sky', 'Sky', 'Each muse is a cluster of stars.', true, 'all', 'look'],
  ['timeline', 'Timeline', 'Photos by the date taken.', true, 'all', 'look'],
  ['wall', 'Wall', 'A wall of photos to shuffle.', true, 'all', 'look'],
  ['shoot', 'Photo Shoot', 'Shoot glass birds, bottles and orbs: each one hides one of your photos. Click or tap to reveal it.', true, 'all', 'live'],
  ['sorter', 'Sorter', 'Sort photos with one thumb: up = pick, down = reject, sideways = colour label.', true, 'phone', 'live'],
  ['pocket', 'Pocket Moments', 'A short story of this day in past years. Made to watch once.', true, 'phone', 'live'],
  ['bedside', 'Bedside frame', 'Your phone as a photo frame while it charges: slow photos, a clock, dims at night, sleep timer.', true, 'phone', 'live'],
  ['canvas', 'Canvas', 'An endless board of photo islands. PC only.', true, 'pc', 'look'],
  ['spectrum', 'Spectrum', 'Drag along the rainbow; photos of that colour gather round.', true, 'all', 'look'],
  ['moods', 'Mood Collections', 'Warm, Cool, Soft and Night: photos gathered by the colour Velora already measured for each.', true, 'all', 'look'],
  ['orbit', 'Orbit', 'The 3D sphere of photos.', false, 'all', 'look'],
  ['terra', 'Terra', 'A real 3D globe of your photos: each person is her own patch, and it turns under your hand. Every person’s own page has its own Terra button, always there.', false, 'all', 'look'],
  ['compare', 'Compare', 'Two photos, one slider, pick the better.', true, 'all', 'look'],
  ['favs', 'Favourites', 'Photos you hearted.', true, 'all', 'look'],
  ['book', 'Memory book', 'A photo book that turns its pages: random memories of everyone, or one person’s own book from her page. On a phone, one page at a time - swipe to turn.', true, 'all', 'look'],   // 5.1 (phone: 8 Dec)
  ['jigsaw', 'Jigsaw & Memory', 'Piece together one of your photos, or flip cards to find every matching pair.', true, 'all', 'live'],   // 7.6.3
];

/** The small helpers that are not pages: [id, label, what it does, on by default, where] */
export const TOOLS = [
  ['select', 'Select several', 'Press and hold a photo to pick several (PC: Ctrl-click).', true, 'all'],
  ['awake', 'Keep the screen on', 'The screen stays on while photos play by themselves.', true, 'all'],
  ['tuck', 'Music button steps aside', 'The round music button slides away as you scroll.', true, 'phone'],
];

const key = page => page === 'orbit' ? 'orbit' : 'view_' + page;                       // Orbit keeps its first-version setting name
const here = where => where === 'phone' ? isPhone() : where === 'pc' ? !isPhone() : true;

/** Is this page offered on this device (right kind of device AND switched on)? */
export function viewOn(page) {
  const m = MODES.find(x => x[0] === page);
  if (!m) return true;                                                                    // home, muse, reel ... are not switchable
  if (!here(m[4])) return false;
  const v = prefs()[key(page)];
  return v ? v === 'on' : m[3];
}
export const modeKey = key;

export const toolKey = id => 'tool_' + id;
export function toolOn(id) {
  const t = TOOLS.find(x => x[0] === id);
  if (!t || !here(t[4])) return false;
  const v = prefs()[toolKey(id)];
  return v ? v === 'on' : t[3];
}
