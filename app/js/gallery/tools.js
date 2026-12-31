/* Velora - js/gallery/tools.js (6.1): the PHOTO TOOLS door. One tab in the gallery bar opens this page, which lists the tools that are switched on
   (Settings -> Gallery -> Photo tools), so the tab bar stays short however many tools there are. A tool that is switched off is not listed and its address
   opens the gallery home. */
import { h, icon } from '../core/dom.js';
import { featOn } from '../core/features.js';
import * as A from './analyse.js';
import * as K from './marks.js';
import * as P from '../sound/player.js';
import { count } from './fx.js';

/** [page, feature id, title, one line, icon] */
export const TOOLS = [
  ['sketch', 'sketch', 'Sketch search', 'Paint rough blocks of colour and find the photo you only remember by its look.', 'search'],
  ['judge', 'judge', 'Best shot judge', 'Finds the sharpest of similar shots, and the photos that look blurry or too dark.', 'star'],
  ['boards', 'boards', 'Boards', 'Your own collections across people and folders: Trip 2025, Best of the year.', 'basket'],
  ['beatreel', 'beatreel', 'Beat reel', 'Photos change exactly on the beat of one of your songs.', 'pulse'],
  ['dates', 'datedet', 'Date detective', 'Suggests the real day of photos that only carry the day they were copied.', 'calendar'],
  ['contactsheet', 'contactsheet', 'Contact sheets', 'Lays a muse\u2019s (or everyone\u2019s) photos out as a numbered grid, like a darkroom contact sheet, and saves it as one picture.', 'grid']
];
export const toolPages = new Map(TOOLS.map(t => [t[0], t[1]]));
export const anyTool = () => TOOLS.some(t => featOn(t[1]));

/** A live line under each tool: what it has to work with right now (counts only; nothing is measured here). */
export function liveLine(pg) {
  if (pg === 'sketch' || pg === 'judge') { const n = A.knownCount(), all = A.work().length; return n ? count(n) + ' of ' + count(all) + ' photos learned' : count(all) + ' photos to learn the first time'; }
  if (pg === 'boards') { const b = K.allBoards(); return b.length ? count(b.length) + (b.length === 1 ? ' board' : ' boards') : 'No boards yet'; }
  if (pg === 'beatreel') { const n = P.mine && P.mine.list ? P.mine.list.length : 0; return n ? count(n) + ' songs ready' : 'Uses the songs in My songs'; }
  return 'Off at first - switch it on in Settings';
}

export function page(root, _arg, ctx) {
  ctx.list = [];
  const on = TOOLS.filter(t => featOn(t[1]));
  root.append(h('header.g-head', h('div', h('div.kicker', 'Gallery'), h('h1', 'Photo tools'), h('p.muted', 'Things that do real work with your photos. Each one has its own switch in Settings → Gallery.'))),
    on.length ? h('div.tl-grid', on.map(([pg, , title, line, ic], i) => h('a.card.tl-card.tool-in', { href: '#/gallery/' + pg, style: { '--i': i } }, h('span.tl-ico', icon(ic)), h('b', title), h('span.small.muted', line), h('span.tl-live', liveLine(pg)), h('span.tl-go', icon('next')))))
      : h('section.card.empty', h('h2', 'No tool is switched on'), h('p', 'Switch them on in Settings → Gallery → Photo tools.'), h('a.btn', { href: '#/settings/gallery' }, 'Open Settings')));
}
