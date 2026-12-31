/* Velora - js/core/features.js (6.0 WP-80): THE SWITCH REGISTRY. One list describing every switchable function that 6.0 adds
   (id, label, one line, default, Settings topic and group, where it runs, what it stores). Settings is built from this list, so
   a later feature is one line here and Settings never has to be rewritten. A switch is kept on this device only, as "feat_<id>"
   in the Settings Manager (core/prefs.js), checked there like the page switches of 4.x.
   RULES (owner, 9 Dec 2026): a switch that is OFF leaves the page exactly as 5.2.3 had it; anything that keeps view history or
   uses location is OFF until switched on; Contact Sheet photos stay out of every new function (use lib.js allPhotos / noSheets);
   nothing here deletes or changes an original. */
import { onPhone } from './env.js';
import * as Prefs from './prefs.js';
import { host } from './store.js';

/** The groups. 'gallery' groups sit under the Gallery topic (folded), 'security' under Security & backup, 'device' under This window / phone. */
export const GROUPS = {
  tools: { topic: 'gallery', title: 'Photo tools', about: 'Sketch search, Best shot judge, Boards, Beat reel and Date detective. They only set marks or play; no photo is ever changed.' },
  find: { topic: 'gallery', title: 'Find & organise', about: 'Ratings, labels, tags, filters and baskets. Kept in your folder, never next to the originals.' },
  memories: { topic: 'gallery', title: 'Memories', about: 'Events, On this day, hidden shelf, places. Some keep a little history, so they start off.' },
  effects: { topic: 'gallery', title: 'Effects', about: 'Extra movement. They all follow the Animation level, Reduced motion and the battery.' },
  protect: { topic: 'security', title: 'More protection', about: 'Small guards around the edges. Each one can be switched off.' },
  phone: { topic: 'device', title: 'More for this phone', about: 'Memory, data and motion choices for this phone.' }
};

/** [id, label (8 words at most), what it does (one line), default on?, group, where: 'all'|'pc'|'phone', what it stores] */
export const FEATURES = [
  // ---- Photo tools (6.1, PC first) ----
  ['sketch', 'Sketch search', 'Paint rough blocks of colour to find a photo you only remember by its look.', true, 'tools', 'all', 'nothing (worked out in memory)'],
  ['judge', 'Best shot judge', 'Finds the sharpest of similar shots and the photos that look blurry or dark. Only sets marks.', true, 'tools', 'all', 'Pick / Reject / tuck-away marks in .velora'],
  ['boards', 'Boards', 'Your own named collections across people and folders.', true, 'tools', 'all', 'board names on photos in .velora'],
  ['beatreel', 'Beat reel', 'Photos change exactly on the beat of one of your songs.', true, 'tools', 'all', 'nothing'],
  ['datedet', 'Date detective', 'Suggests the real day of photos that only carry the day they were copied (from their file names). Off at first.', false, 'tools', 'all', 'corrected dates in .velora, only when you apply them'],
  ['contactsheet', 'Contact sheets', 'Lays photos out as a numbered grid, like a darkroom contact sheet, and saves it as one picture.', true, 'tools', 'all', 'nothing (the picture is only downloaded if you choose to)'],
  // ---- Find & organise (Phase 3) ----
  ['marks', 'Stars, colours and picks', 'Rate photos, give them a colour label, or mark pick / reject. Adds a filter bar.', true, 'find', 'all', 'ratings in the folder’s .velora'],
  ['tags', 'Tags', 'Add your own words to photos and find them again.', true, 'find', 'all', 'tags in the folder’s .velora'],
  ['filters', 'Filters and saved searches', 'Combine filters (and / or / not) and keep favourite searches.', true, 'find', 'all', 'saved searches in this device'],
  ['basket', 'Selection basket', 'Keep picked photos while you move between pages.', true, 'find', 'all', 'nothing (memory of this page only)'],
  ['stacks', 'Stacks of similar shots', 'Fold bursts and near-identical photos into one tile. Nothing is hidden for good.', true, 'find', 'all', 'nothing'],
  // ---- Memories (Phase 3) ----
  ['events', 'Events and On this day', 'Groups photos into events with friendly titles, a year scrubber and On this day.', true, 'memories', 'all', 'nothing (worked out from dates)'],
  ['stats', 'Library statistics page', 'A page of counts: photos, people, years, busiest days.', true, 'memories', 'all', 'nothing'],
  ['shelf', 'Tuck away and fix dates', 'Hide a photo from the pages (never deleted) and correct a wrong date.', true, 'memories', 'all', 'hidden flags and dates in .velora'],
  ['focus', 'Focus point for crops', 'Choose the spot a square or round tile keeps in view.', true, 'memories', 'all', 'one spot per photo in .velora'],
  ['exact', 'Exact copies and pins', 'Full-detail zoom, and labelled spots (pins) on a photo.', true, 'memories', 'all', 'pins in .velora; zoom detail in memory only'],
  ['rediscover', 'Rediscover (remembers what you viewed)', 'Brings back photos you have not seen for a long time. Keeps a view history.', false, 'memories', 'all', 'last-seen days in .velora (can be forgotten)'],
  ['places', 'Places board', 'Plots photos that carry a location on a plain board. Off: no location is read.', false, 'memories', 'all', 'named place clusters in .velora'],
  // ---- Effects (Phase 3b) ----
  ['reveal', 'Scroll reveal', 'Tiles ease in as they scroll into view.', true, 'effects', 'all', 'nothing'],
  ['shader', 'Shader transitions', 'Dissolve, ripple and wipe between photos in the viewer, drawn by the graphics chip.', true, 'effects', 'all', 'nothing'],
  ['expand', 'Tile opens into the viewer', 'A tile grows into the viewer and shrinks back.', true, 'effects', 'all', 'nothing'],
  ['livelook', 'Live Looks with sliders', 'Vignette, grain and glow for the photo you are viewing. View only.', true, 'effects', 'all', 'nothing (a Look is only a view)'],
  ['glow', 'Soft glow behind the photo', 'The photo’s main colour glows softly behind it.', true, 'effects', 'all', 'nothing'],
  ['burst', 'Heart burst', 'A small burst when you favourite a photo.', true, 'effects', 'all', 'nothing'],
  ['vibrate', 'Vibrate on favourite', 'A short buzz when you heart a photo.', true, 'effects', 'phone', 'nothing'],
  ['feedmodes', 'Feed modes', 'Choose Recent, Rediscover or Random for the Feed.', true, 'effects', 'all', 'the chosen mode on this device'],
  ['rail', 'Moments rail', 'Swipeable event cards at the top of the feed.', true, 'effects', 'all', 'nothing'],
  ['gridzoom', 'Smooth grid zoom', 'Ctrl + wheel or pinch to resize the grid smoothly.', true, 'effects', 'all', 'grid size on this device'],
  ['peek', 'Peek and browse', 'While you hold a photo for a peek, slide sideways to see the photos next to it; slide up still opens it.', true, 'effects', 'phone', 'nothing'],
  ['wheel', 'Thumb wheel', 'A small knob at the edge of long gallery pages: push it up or down to scroll fast, with a bubble naming the month.', true, 'effects', 'phone', 'nothing'],
  ['cast', 'Show on laptop', 'A button in the phone viewer sends that photo to the laptop gallery window. Same hotspot only.', true, 'effects', 'all', 'nothing (the laptop keeps one photo code in memory for 10 minutes)'],
  ['birthday', 'Birthday card', 'Give a muse a birthday; on that day her page opens with a special card of her best photos and years ago.', true, 'memories', 'all', 'a birthday date per person, on this device only'],
  ['typejump', 'Type to jump', 'On the gallery pages, type the first letters of a name to jump to it.', true, 'effects', 'pc', 'nothing'],
  ['showplus', 'Better slideshow', 'A slow drift on each photo (the screen is already kept awake).', true, 'effects', 'all', 'nothing'],
  ['tilt', 'Tilt with the phone', 'Tunnel and Sky lean gently as you tilt the phone.', false, 'effects', 'phone', 'nothing'],
  ['room', 'Gallery Room (walk through favourites)', 'A little room drawn by code where your favourites hang.', false, 'effects', 'all', 'nothing'],
  // ---- More protection (Phase 1, PC) ----
  ['cloudwarn', 'Warn about cloud-synced folders', 'Tell me when a folder sits inside OneDrive, Dropbox or similar.', true, 'protect', 'pc', 'nothing'],
  ['hideshot', 'Hide recovery window from screenshots', 'The recovery-code window is blanked in screenshots and screen sharing.', true, 'protect', 'pc', 'nothing'],
  ['clipclear', 'Clear the clipboard after a code', 'A recovery code copied to the clipboard is cleared after 30 seconds.', true, 'protect', 'pc', 'nothing'],
  ['reask', 'Ask for the password before easing protection', 'Turning a protection setting down asks for the password again.', true, 'protect', 'pc', 'nothing'],
  ['lockscreen', 'Lock folders when Windows locks', 'Locks every folder when you lock Windows or it goes to sleep.', true, 'protect', 'pc', 'one setting in Velora’s settings'],
  ['pwsuggest', 'Suggest a strong password', 'Offer a random multi-word password when protecting a folder.', true, 'protect', 'pc', 'nothing'],
  // ---- This phone ----
  ['preflight', 'Connection check on Devices', 'Names every reason a phone might not connect, with a 5 GHz speed tip.', true, 'phone', 'pc', 'nothing'],
  ['lowmem', 'Small photo memory on this phone', 'Keeps fewer photos in memory so a modest phone stays smooth.', true, 'phone', 'phone', 'nothing'],
  ['pcwait', 'Show a clear screen when the PC is locked', 'A plain screen says the PC folder is locked instead of a blank page.', true, 'phone', 'phone', 'nothing']
];

const BY = new Map(FEATURES.map(f => [f[0], { id: f[0], label: f[1], what: f[2], def: f[3], group: f[4], where: f[5], stores: f[6] }]));
export const all = () => [...BY.values()];
export const get = id => BY.get(id);
export const featKey = id => 'feat_' + id;
const phone = () => onPhone();
const here = w => w === 'phone' ? phone() : w === 'pc' ? !phone() : true;
export const hereOk = id => { const f = BY.get(id); return !!f && here(f.where); };

let cache = null;
Prefs.onChange(() => { cache = null; });
const stored = () => cache || (cache = Prefs.all());

/** Is this function switched on, on this device? (an unknown id, or a function for the other kind of device, is off) */
export function featOn(id) {
  const f = BY.get(id);
  if (!f || !here(f.where)) return false;
  // the "More protection" switches are kept by the laptop itself (the native windows read them too): core/Hygiene.cs, /api/v1/protect-options
  if (f.group === 'protect') { const p = host().protect; return p && id in p ? !!p[id] : f.def; }
  const v = stored()[featKey(id)];
  return v ? v === 'on' : f.def;
}

/** The features of a group that apply here: [{ id, label, what, on }]. */
export function inGroup(group) { return all().filter(f => f.group === group && here(f.where)); }

/** "5 of 7 on" for a folded group's summary. */
export function groupSummary(group) {
  const l = inGroup(group), n = l.filter(f => featOn(f.id)).length;
  return n + ' of ' + l.length + ' on';
}

/* ---------- Animation level (Look): one choice for every Effect. Full on a PC, Gentle on a phone until chosen. ---------- */
export function animLevel() {
  const v = stored().anim;
  return v === 'full' || v === 'gentle' || v === 'off' ? v : (phone() ? 'gentle' : 'full');
}
const motionOk = () => { const m = document.documentElement.dataset.motion; return m === 'on' || (m !== 'off' && !matchMedia('(prefers-reduced-motion: reduce)').matches); };
/** 0 = no effect (switch off, Animation level Off, Motion off / Reduced motion, calm battery level), 1 = gentle, 2 = full. */
export function effect(id) {
  if (!featOn(id)) return 0;
  const lvl = animLevel();
  if (lvl === 'off' || !motionOk()) return 0;
  const fx = document.documentElement.dataset.fx;            // theme.js: absent = full, 'lite', 'calm'
  if (fx === 'calm') return 0;
  return lvl === 'gentle' || fx === 'lite' ? 1 : 2;
}
/** Puts data-anim on the page (CSS can switch effects off by it). Called by the Theme Engine. */
export function applyAnim() { document.documentElement.dataset.anim = animLevel(); }


/** True for the switches the laptop keeps itself (saved through /api/v1/protect-options, not in this device's preferences). */
export const serverSide = id => { const f = BY.get(id); return !!f && f.group === 'protect'; };
