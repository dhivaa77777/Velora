/* Velora - views/settings/help.js (6.0, WP-31): "What's new" and the offline help. Everything is text inside Velora itself: nothing is
   downloaded, no page is opened on the internet, and the help can be read with the network off. */
import { h } from '../../core/dom.js';
import { all, GROUPS } from '../../core/features.js';
import { state } from '../../core/store.js';
import { row } from './shared.js';

const NEW = [
  ['Settings, regrouped', 'On the laptop, Settings had grown to twelve topics. It is now six groups - Appearance, Gallery, Music, Phone & network, Security, About - and a group with more than one topic shows them as tabs on top (Gallery: Ways to look | Folders | People info). The list always fits the window, and every setting is still found by the search box. People info now shows and reads dates as dd-mm-yyyy, and its buttons (Add a column, Paste a whole sheet, Copy as text) tell you in words what they did.'],
  ['Velora 7.0: your home Wi-Fi', 'Velora now works at home as well as on your phone’s hotspot. Turn on Home Wi-Fi way in Settings > Network and Velora opens one encrypted door on the network you marked as your home, nowhere else, with the hotspot way resting while you are home. Below: everything that came with it - the Wi-Fi rejector, the home-network judge, phone keys, the home door and its Wi-Fi test, the “Not connected” screen with the code scanner, and Beam that starts gentle at home.'],
  ['Terra', 'A photo globe you turn with your hand. Photos bend and fold away at the edge and new ones unfold as you turn. Each person is her own patch; Grand holds up to 120 random photos, Compact up to 200. The everyone-globe is a switch in Settings > Gallery (off); every person’s own page has a Terra button, always there, on the PC and the phone. Globe look (swatches on the page and in Settings > Gallery): Theme colour, Ocean, Earth, Night or Sunset.'],
  ['Velora master password', 'Optional, in Settings > Security & backup. Each folder keeps its own password; the master password is a separate one for Velora itself (unblocking a Wi-Fi network, protecting another folder, the panic key). A change to Velora is accepted with the master password OR the Open password of ANY folder you protect, so forgetting one never locks you out. It never opens a folder. Velora offers it once, the first time it starts after installing or updating; you can choose Not now.'],
  ['People info', 'A new Settings topic on the laptop: a little spreadsheet about the people of the open folder. One row for each person the gallery shows, and columns you make (Birthday, Born place, Debut date, Group ...) of ten types: text, long text, date, number, choice, tags, yes / no, rating, link, colour. Type, or copy cells in Excel and paste them; or paste a whole sheet and Velora matches the names, makes the columns and guesses their types. It shows on each person’s own page (phones read it, only the laptop changes it) and is kept inside the folder. A row’s On box switches off her card; a person left out in Settings > Gallery folders has no row while she is left out.'],
  ['Engine slider', 'Settings > Network > Ways to connect has a slider: phone hotspot on the left, Home Wi-Fi on the right. In Automatic it moves by itself with the conductor. To move it by hand you must accept a dialog that says what changes (it switches Which way to connect to Home only or Hotspot only). Press Automatic to give control back.'],
  ['Not connected, scan, places', 'When the phone cannot reach the laptop it now says why in plain words, offers Try again and Scan a Velora code, and lists the places it knows (your hotspot, your home Wi-Fi) with a Try button each. It tries again slowly (5 s, 15 s, then every minute) and not while the screen is off. The scan box uses the camera only to read the laptop’s code: nothing is saved or sent, it switches off by itself, and it opens only a Velora link after showing you the address. Devices shows each phone once, with where it is known and how it is connected.'],
  ['Home Wi-Fi way', 'Settings > Network has a new group, Ways to connect. Turn on Home Wi-Fi way (it is off until you do) and Velora opens ONE encrypted door (TLS 1.3 only, its own port) on the network you marked as your home, and nowhere else. Anyone who is not one of your paired phones, or does not hold your pairing code, gets no answer at all. Choose Automatic (home first, one way at a time), Home only, Hotspot only or Both. Beam starts gentle on the home Wi-Fi, and Test the home Wi-Fi asks a paired phone to measure the link and explains guest Wi-Fi, client isolation, two routers and phone VPNs in plain words.'],
  ['Home network', 'Settings > Network now has a Home network card. Velora reads what Windows knows about each network this PC is on and tells you in plain words whether it could be your home. A work or school login, an open Wi-Fi, a Public or sign-in network, a very big network, or anything on your block list is never called home. If it looks right, press This is my home network and answer Yes in the Velora window. Velora remembers it on this PC only, for about a year, and asks again only if the router really looks different. It only judges: nothing is opened or sent.'],
  ['Phone keys', 'Each phone now makes a key that never leaves it. A phone with a key needs that key as well as its cookie, so a copied cookie alone opens nothing. A phone paired earlier sets its key up by itself the next time it opens Velora. If a phone loses its key (its browser cleared saved data), it asks for a new one and you say Yes on the laptop.'],
  ['Wi-Fi rejector', 'In Settings > Network you can block any Wi-Fi you must not use (a college, an office): press Block next to it or block a word of its name. Velora then opens no phone door on it, sends nothing on it, and cuts what was connected. Unblock asks for an Open password on this PC. There is also an off-by-default switch to use only your marked networks.'],
  ['Beam: one at a time', 'Only one transfer moves at a time, across all phones and both directions. The others wait in line in the order you said Yes and start by themselves; the laptop shows an In line strip with Run next and Cancel. A lost connection sends that phone to the back of the line. You can turn it off in Settings > Beam > One transfer at a time.'],
  ['Wi-Fi band per phone', 'If this PC has two Wi-Fi adapters, each phone is shown the band of the adapter its own link uses.'],
  ['iPhone support', 'An iPhone can now be paired (iOS 16 or newer, Safari), with its own steps for trusting the certificate. Any mix of Android phones and iPhones, and a PC on two private networks, works.'],
  ['Photo tools, refined', 'Sketch search has a strictness setting, the Beat reel has looks and pace, the marks panel can be hidden, and Compare shows both photos at an equal size.'],
  ['Beam', 'Send any file between a paired phone and this laptop over the hotspot - no internet, 10 GB and more, many files at once, both ways. Off until you switch it on in Settings > Beam and choose an Inbox folder. The laptop asks you once per batch, every file is checked byte by byte before it gets its name, a cut connection continues by itself, programs are held aside until you say OK, and the phone gallery waits (with a Pause transfer button) while a transfer runs.'],
  ['Photo Shoot', 'Glass birds, bottles, orbs and planes fly across a soft night sky, each one hiding one of your photos. Click or tap to shoot; the photo opens in a card for 3 to 5 seconds while the game flies on. A miss costs nothing, it never ends. On the laptop and the phone.'],
  ['Made for the phone', 'Sorter (sort photos with one thumb: up = pick, down = reject, sideways = colour), Pocket Moments (a short story of this day in past years), Bedside frame (your phone as a photo frame while it charges, with a clock, night dimming and a sleep timer), a Thumb wheel for long pages, and sideways browsing while you hold a photo to peek.'],
  ['Birthday card', 'Give a muse a birthday (it is the Birthday column of Settings > People info, kept inside the folder on the laptop); on that day her page opens with a card of her best photos and years ago. Nothing is sent or announced.'],
  ['Show on laptop', 'A button in the phone viewer sends the photo to the laptop’s gallery window. Same hotspot only; one photo code, kept in memory for 10 minutes.'],
  ['Fixes', 'The accent colour now tints the whole app including the side bar and logo, and the Size button works inside a muse too.'],
  ['Beam, refined', 'Finished transfers go straight to the History (PC) or a Finished list (phone), the stuck Continue after receiving is fixed, and on the PC you can drag files onto the Beam page to send them.'],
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
  return h('section.card.help-card', h('h3', 'What’s new in Velora 7.0.0'), h('ul.trust-list', NEW.map(([t, x]) => h('li', h('b', t + ': '), x))),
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
