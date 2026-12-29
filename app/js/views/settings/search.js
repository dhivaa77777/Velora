/* Velora - views/settings/search.js (6.0 WP-80): the Settings search box. It finds any switch or setting by a word of its name
   or its line, shows where it is ("Gallery · Effects"), and a tap jumps there: the topic opens, a folded group opens, the row glows.
   It only reads the registry (core/features.js), the page and tool lists (gallery/modes.js) and the fixed list below. */
import { h } from '../../core/dom.js';
import { isPhone, state } from '../../core/store.js';
import { FEATURES, GROUPS, hereOk } from '../../core/features.js';
import { MODES, TOOLS } from '../../gallery/modes.js';
import { jumpTo, refreshView } from './shared.js';

/** 7.1.1: rows of an add-on topic. */
export function addSearch(rows) { for (const r of rows) if (!FIXED.some(x => x[0] === r[0])) FIXED.push(r); }

/** [find id, topic, name, extra words, where] - rows that are not in a registry. */
const FIXED = [
  ['theme', 'look', 'Theme', 'dark light system colour scheme', 'all'], ['motion', 'look', 'Motion', 'animations reduce movement', 'all'],
  ['text', 'look', 'Text size', 'larger words bigger font', 'all'], ['accent', 'look', 'Accent colour', 'colours buttons highlights', 'all'],
  ['glacier', 'look', 'Glacier look', 'frosted glass', 'all'], ['neon', 'look', 'Neon look', 'glow edges', 'all'],
  ['anim', 'look', 'Animation level', 'effects full gentle off motion', 'all'],
  ['music', 'music', 'Music', 'songs play sound', 'all'],
  ['lock', 'device', 'Lock everything', 'lock all folders panic', 'all'], ['signout', 'device', 'Sign out', 'close window', 'pc'],
  ['shake', 'device', 'Shake for a surprise', 'phone random', 'phone'], ['appfloat', 'device', 'Floating window (Velora app)', 'picture in picture pip floating small window android app slideshow photo', 'phone'], ['appupdate', 'device', 'App updates (Velora app)', 'check for updates new newer version android app install upgrade', 'phone'], ['savebattery', 'device', 'Save battery', 'low battery data saver calm', 'phone'],
  ['graphics', 'device', 'Graphics chip', 'gpu card drawing software probe', 'pc'], ['rest', 'device', 'Battery rest', 'low battery lock', 'pc'],
  ['panic', 'security', 'Panic key', 'lock hotkey', 'pc'], ['autolock', 'security', 'Default auto-lock', 'idle minutes', 'pc'],
  ['kit', 'security', 'Backup kit', 'restore export passwords', 'pc'], ['check', 'security', 'Check vault', 'verify inspect health doctor', 'pc'],
  ['songs', 'songs', 'My songs', 'music folder local files mp3 analyser beat', 'pc'], ['songsanalyse', 'songs', 'Listen to my songs', 'analyse analyzer tempo bpm beat key piano', 'pc'],
  ['atpaint', 'atelier', 'Atelier paint style', 'oil watercolour pastel impressionist pencil natural draw art', 'pc'], ['atadapt', 'atelier', 'Atelier agents', 'colour color adapting automatic scenery crowd', 'pc'],
  ['atlength', 'atelier', 'Atelier drawing time', 'speed quick normal slow', 'pc'], ['atmusic', 'atelier', 'Atelier music', 'sound drawing', 'pc'],
  ['beam', 'beam', 'Beam', 'file transfer send receive phone laptop hotspot share', 'pc'], ['beaminbox', 'beam', 'Beam Inbox', 'folder received files downloads', 'pc'],
  ['beamgentle', 'beam', 'Gentle mode', 'speed limit cap slower hotspot', 'pc'], ['beamqueue', 'beam', 'One transfer at a time', 'queue line wait one at once together lane', 'pc'],
  ['rejector', 'network', 'Wi-Fi rejector', 'block network college school office public wifi never use', 'pc'], ['rejectorword', 'network', 'Block a network by a word', 'college name block wifi word', 'pc'],
  ['rejectoronly', 'network', 'Only my marked networks', 'trusted hotspot only strict marked', 'pc'],
  ['ways', 'network', 'Which way to connect', 'automatic home only hotspot only both ways conductor wifi connect', 'pc'], ['master', 'security', 'Velora master password', 'master password app settings unblock folder password different set change remove', 'pc'], ['people', 'people', 'People info', 'birthday born place debut date group excel paste table columns information details person', 'pc'], ['terranames', 'gallery', 'Names on the Terra globe', 'terra globe names labels people photos only hide show', 'all'], ['terralook', 'gallery', 'Terra globe look', 'globe colour water ocean earth night sunset theme between photos terra', 'all'], ['engine', 'network', 'Engine', 'slider engine hotspot home wifi move switch manual automatic', 'pc'], ['homedoor', 'network', 'Home Wi-Fi way', 'home wifi door switch on off router phones local', 'pc'], ['laptophotspot', 'network', 'Laptop hotspot', 'this pc own hotspot wifi direct velora network switch on off phone join', 'pc'],
  ['homebeam', 'network', 'Beam speed on the home Wi-Fi', 'gentle very gentle home beam speed family wifi', 'pc'], ['hometest', 'network', 'Test the home Wi-Fi', 'self test isolation guest double nat vpn round trip', 'pc'],
  ['homenet', 'network', 'Home network', 'this is my home wifi mark router judge trust forget', 'pc'], ['homenotice', 'network', 'Tell me when my home router looks different', 'notice router changed new router home', 'pc'],
  ['folders', 'folders', 'Gallery folders', 'subfolders show hide', 'all'], ['policy', 'policy', 'Velora’s policy', 'rules pdf', 'all'],
  ['update', 'about', 'Check for updates', 'version new', 'all'], ['whatsnew', 'about', 'What’s new and help', 'help shortcuts protects', 'all']
];

const TOPIC = { atelier: 'Atelier', look: 'Look', gallery: 'Gallery', device: isPhone() ? 'This phone' : 'This window', security: 'Security & backup', folders: 'Gallery folders', music: 'Music', songs: 'My songs', beam: 'Beam', network: 'Network', policy: 'Policy', about: 'About & updates' };

function index() {
  const phone = isPhone(), out = [];
  for (const [id, topic, name, words, where] of FIXED) if ((where === 'all' || (where === 'phone') === phone) && (topic !== 'atelier' || (state.hello && state.hello.atelier))) out.push({ id, topic, name, hay: (name + ' ' + words).toLowerCase(), where: TOPIC[topic] });
  for (const m of MODES) if (m[4] === 'all' || (m[4] === 'phone') === phone) out.push({ id: m[0], topic: 'gallery', name: m[1], hay: (m[1] + ' ' + m[2]).toLowerCase(), where: 'Gallery · ' + (m[5] === 'look' ? 'Ways to look' : 'Live pages') });
  for (const t of TOOLS) if (t[4] === 'all' || (t[4] === 'phone') === phone) out.push({ id: 'tool:' + t[0], topic: 'gallery', name: t[1], hay: (t[1] + ' ' + t[2]).toLowerCase(), where: 'Gallery · Tools' });
  for (const f of FEATURES) { if (!hereOk(f[0])) continue; const g = GROUPS[f[4]]; out.push({ id: 'feat:' + f[0], topic: g.topic, name: f[1], hay: (f[1] + ' ' + f[2]).toLowerCase(), where: TOPIC[g.topic] + ' · ' + g.title }); }
  return out;
}

/** The search box; results appear under it (at most 8). */
export function searchBox() {
  const list = h('ul.set-results', { role: 'listbox', hidden: true });
  const input = h('input.set-find', { type: 'search', placeholder: 'Search Settings', 'aria-label': 'Search Settings', autocomplete: 'off', spellcheck: 'false' });
  let idx = null;
  const show = () => {
    const q = input.value.trim().toLowerCase();
    list.replaceChildren();
    if (!q) { list.hidden = true; return; }
    idx = idx || index();
    const words = q.split(/\s+/);
    const hits = idx.filter(e => words.every(w => e.hay.includes(w))).slice(0, 8);
    if (!hits.length) list.append(h('li.none', 'Nothing matches “' + input.value.trim() + '”.'));
    for (const e of hits) list.append(h('li', h('button', { type: 'button', role: 'option', onclick: () => go(e) }, h('b', e.name), h('small', e.where))));
    list.hidden = false;
  };
  const go = e => {
    input.value = ''; list.hidden = true; jumpTo(e.id);
    const to = '#/settings/' + e.topic;
    if (location.hash === to || (e.topic === 'look' && /^#\/settings\/?$/.test(location.hash) && !isPhone())) refreshView(); else location.hash = to;
  };
  input.addEventListener('input', show);
  input.addEventListener('keydown', ev => { if (ev.key === 'Escape') { input.value = ''; show(); } if (ev.key === 'Enter') { const b = list.querySelector('button'); if (b) b.click(); } });
  return h('div.set-search', input, list);
}
