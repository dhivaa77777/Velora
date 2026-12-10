/* Velora - views/settings.js (5.0: organised). The same topics on both devices, in the same words:
     Look · Gallery · Music · This window / This phone · Security & backup (PC) · Policy (5.1) · About & updates
   PC     two panes: the list of topics on the left (it stays in view), every topic on the right; a topic in the list
          jumps to it (#/settings/<topic>) and the list follows where you are while you scroll.
   phone  a list of topics (#/settings); a topic opens its own page with a way back (#/settings/<topic>).
   The rows themselves live in views/settings/topics.js, the Save manager in views/settings/shared.js. */
import { h, icon } from '../core/dom.js';
import { isPhone } from '../core/store.js';
import { topics, titleOf, iconOf } from './settings/topics.js';
import { startRender, sync, unsaved, applyJump } from './settings/shared.js';
import { searchBox } from './settings/search.js';                         // 6.0 WP-80: find any switch by name

export const live = true;

const topicOf = hash => { const m = /^#\/settings\/([a-z-]+)$/.exec(hash || location.hash); return m ? m[1] : null; };

export function render(params = []) {
  const phone = isPhone(), list = topics(phone);
  startRender();
  const view = phone ? phonePage(list, params[0]) : pcPage(list, params[0] || topicOf());
  sync();
  requestAnimationFrame(() => requestAnimationFrame(applyJump));          // 6.0: a search result opens its group and lets the row glow
  return view;
}

/* ---------- PC: two panes, ONE topic at a time (5.1.1, owner: "each page for each one", not one long scroll) ---------- */
function pcPage(list, id) {
  const t = list.find(x => x.id === id) || list[0];
  const nav = h('nav.set-nav', { 'aria-label': 'Settings topics' }, list.map(x =>
    h('a', { href: '#/settings/' + x.id, 'data-topic': x.id, 'aria-current': x.id === t.id ? 'page' : null },
      icon(iconOf(x, false)), h('span', h('b', titleOf(x, false)), h('small', x.summary())),
      x.id === 'look' || x.id === 'gallery' ? h('span.set-badge', { 'data-for': x.id, hidden: !unsaved(x.id) || null, title: 'Changes not saved yet' }, String(unsaved(x.id))) : null)));
  const pane = h('div.set-pane', h('section.set-topic', { id: 'set-' + t.id, 'aria-label': titleOf(t, false) }, t.cards(false)));
  return h('div.page.settings-page',
    h('header.page-head', h('div', h('div.kicker', 'Settings'), h('h1', titleOf(t, false))), searchBox()),
    h('div.set-layout', nav, pane));
}

/* ---------- phone: a list, then one topic per page ---------- */
function phonePage(list, id) {
  const t = id && list.find(x => x.id === id);
  if (!t) {
    return h('div.page.settings-page.set-home',
      h('header.page-head', h('div', h('div.kicker', 'Settings'), h('h1', 'Settings'))),
      searchBox(),
      h('nav.set-list', { 'aria-label': 'Settings topics' }, list.map(x =>
        h('a.set-item', { href: '#/settings/' + x.id, 'data-topic': x.id }, h('span.set-ico', icon(iconOf(x, true))),
          h('span.set-txt', h('b', titleOf(x, true)), h('small', x.summary())),
          x.id === 'look' || x.id === 'gallery' ? h('span.set-badge', { 'data-for': x.id, hidden: !unsaved(x.id) || null }, String(unsaved(x.id))) : null, icon('chevron')))));
  }
  return h('div.page.settings-page.set-topic-page',
    h('a.set-back', { href: '#/settings' }, icon('back'), 'Settings'),
    h('header.page-head', h('div', h('div.kicker', 'Settings'), h('h1', titleOf(t, true)))),
    h('section.set-topic', { id: 'set-' + t.id }, t.cards(true)));
}
