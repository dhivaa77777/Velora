/* Velora - views/settings/help.js (6.0, WP-31): "What's new" and the offline help. Everything is text inside Velora itself: nothing is
   downloaded, no page is opened on the internet, and the help can be read with the network off. */
import { h } from '../../core/dom.js';
import { all, GROUPS } from '../../core/features.js';
import { state } from '../../core/store.js';
import { row } from './shared.js';

const NEW = [
  ['Beam', 'Send any file between a paired phone and this laptop over the hotspot - no internet, 10 GB and more, many files at once, both ways. Off until you switch it on in Settings > Beam and choose an Inbox folder. The laptop asks you once per batch, every file is checked byte by byte before it gets its name, a cut connection continues by itself, programs are held aside until you say OK, and the phone gallery waits (with a Pause transfer button) while a transfer runs.'],
  ['Photo Shoot', 'Glass birds, bottles, orbs and planes fly across a soft night sky, each one hiding one of your photos. Click or tap to shoot; the photo opens in a card for 3 to 5 seconds while the game flies on. A miss costs nothing, it never ends. On the laptop and the phone.'],
  ['Made for the phone', 'Sorter (sort photos with one thumb: up = pick, down = reject, sideways = colour), Pocket Moments (a short story of this day in past years), Bedside frame (your phone as a photo frame while it charges, with a clock, night dimming and a sleep timer), a Thumb wheel for long pages, and sideways browsing while you hold a photo to peek.'],
  ['Birthday card', 'Give a muse a birthday (kept on this device only); on that day her page opens with a card of her best photos and years ago. Nothing is sent or announced.'],
  ['Show on laptop', 'A button in the phone viewer sends the photo to the laptop’s gallery window. Same hotspot only; one photo code, kept in memory for 10 minutes.'],
  ['Fixes', 'The accent colour now tints the whole app including the side bar and logo, and the Size button works inside a muse too.'],
  ['My songs and the analyser', 'Choose your own songs folders in Settings (on the PC only). Velora listens to each song once and finds its tempo, beats, key and feel, so the Beat reel cuts on the real beat.'],
  ['Photo Shoot, redrawn', 'Glass birds, planes, bottles and orbs with light and shine, on the PC and the phone.'],
  ['Viewer fixed', 'The Looks (Vivid, Film, Noir ...) work again, and the marks (stars, colours, tags ...) sit in a tidy side panel with a Marks button.'],
  ['Safer by default', 'A copy of your settings is taken before every update, the vault can be checked without opening it, and Velora Doctor shows facts about this PC (never names).'],
  ['Marks', 'Stars, colour labels, pick / reject, tags, tucked-away photos and a corrected date. They live in the folder’s .velora, never in a photo.'],
  ['Find things', 'A filter bar, saved searches and a selection basket. Nothing is changed in a photo.'],
  ['Memories', 'Events from your dates, Stats, On this day, Rediscover (off until you choose it), Places (off until you choose it), and stacks of similar shots.'],
  ['Photo tools', 'Sketch search (find a photo by painting its colours), Best shot judge (the sharpest of similar shots), Boards (your own collections), Beat reel (photos change on the beat of your song) and Date detective (off at first). On the laptop and on a paired phone (a phone looks at its first 800 photos); each has a switch.'],
  ['Photos that move', 'If you rename or move a photo, Velora recognises it, so its stars, labels, hearts and boards follow it. Your photos are never touched.'],
  ['Phones', 'A Connection check on Devices names every reason a phone might not connect, an address that keeps knocking without a key is paused, and the gallery has a size button and type-to-jump.'],
  ['Newer vault format (optional)', 'For folders with “Encrypt the files”, each file can be locked in small pieces that are each checked, and every new file is read back before it replaces the original. Off until you switch it on, per folder.'],
  ['Smoother', 'Photos load only where you look, a zoomed photo fetches only the part you see, and a timed test checks how well this window draws.'],
  ['Calm Settings', 'Every new function has its own switch in folded groups, and the search box finds any setting.']
];

export function whatsNewCard() {
  const v = (state.hello && state.hello.version) || '';
  return h('section.card.help-card', h('h3', 'What’s new in Velora 6.4'), h('ul.trust-list', NEW.map(([t, x]) => h('li', h('b', t + ': '), x))),
    v ? h('p.small.muted', 'This is Velora ' + v + '.') : null);
}

/** The help list: every function, what it does and where it keeps anything. A box filters it. */
export function helpCard() {
  const list = h('div.help-list');
  const q = h('input.set-find', { type: 'search', placeholder: 'Search the help', 'aria-label': 'Search the help', autocomplete: 'off' });
  const draw = () => {
    const w = q.value.trim().toLowerCase();
    list.replaceChildren(...Object.entries(GROUPS).map(([g, info]) => {
      const rows = all().filter(f => f.group === g && (!w || (f.label + ' ' + f.what).toLowerCase().includes(w)));
      return rows.length ? h('details.feat-group', { open: !!w }, h('summary', info.title), rows.map(f => h('p.small', h('b', f.label + ': '), f.what + ' ', h('span.muted', 'Keeps: ' + f.stores + '.')))) : null;
    }).filter(Boolean));
    if (!list.children.length) list.append(h('p.muted', 'Nothing in the help matches “' + q.value + '”.'));
  };
  q.addEventListener('input', draw); draw();
  return h('section.card.help-card', row('Help', 'What every function does and where it keeps anything. Works without a network.', h('span', ''), 'help functions'), q, list);
}
