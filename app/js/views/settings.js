/* Velora - views/settings.js (5.0: organised; 7.0 regrouped). The same topics on both devices, in the same words:
     Look · Gallery · Music · This window / This phone · Security & backup (PC) · Policy (5.1) · About & updates
   PC     two panes. 7.0.0: the list on the left had grown to 12 topics (taller than the window), so it is now SIX groups -
          Appearance · Gallery · Music · Phone & network · Security · About - and a group with several topics shows them as a row
          of tabs above its page (Gallery: Ways to look | Folders | People info). Every old address still works (#/settings/people
          opens the Gallery group on its People info tab), and the settings search still finds every row. The list keeps its scroll
          position when the page is drawn again, so it no longer jumps to the top.
   phone  a list of topics (#/settings); a topic opens its own page with a way back (#/settings/<topic>).
   The rows themselves live in views/settings/topics.js, the Save manager in views/settings/shared.js. */
import { h, icon } from '../core/dom.js';
import { isPhone } from '../core/store.js';
import { topics, titleOf, iconOf } from './settings/topics.js';
import { startRender, sync, unsaved, applyJump } from './settings/shared.js';
import { groupsFor, resolveTopic } from './settings/groups.js';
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
let navTop = 0;                                                          // the list's scroll position, kept while the page is drawn again
function pcPage(list, id) {
  const groups = groupsFor(list), at = resolveTopic(groups, id) || { group: groups[0], tab: groups[0].tabs[0] };
  const g = at.group, t = at.tab.topic;
  const nav = h('nav.set-nav', { 'aria-label': 'Settings' }, groups.map(x => {
    const first = x.tabs[0], sw = x.tabs.find(tb => tb.id === 'look' || tb.id === 'gallery');     // the group that holds a Save-able topic carries its "not saved" count
    return h('a', { href: '#/settings/' + (x.id === g.id ? t.id : first.id), 'data-topic': x.id, title: x.what, 'aria-current': x.id === g.id ? 'page' : null },
      icon(x.icon), h('span', h('b', x.title)),
      sw ? h('span.set-badge', { 'data-for': sw.id, hidden: !unsaved(sw.id) || null, title: 'Changes not saved yet' }, String(unsaved(sw.id))) : null);
  }));
  nav.addEventListener('scroll', () => { navTop = nav.scrollTop; }, { passive: true });
  const tabs = g.tabs.length > 1 ? h('nav.set-tabs', { 'aria-label': g.title }, g.tabs.map(tb =>
    h('a', { href: '#/settings/' + tb.id, 'data-tab': tb.id, 'aria-current': tb.id === t.id ? 'page' : null }, tb.label,
      tb.id === 'look' || tb.id === 'gallery' ? h('span.set-badge', { 'data-for': tb.id, hidden: !unsaved(tb.id) || null, title: 'Changes not saved yet' }, String(unsaved(tb.id))) : null))) : null;
  const pane = h('div.set-pane', tabs, h('section.set-topic', { id: 'set-' + t.id, 'aria-label': titleOf(t, false) }, t.cards(false)));
  requestAnimationFrame(() => { nav.scrollTop = navTop; const cur = nav.querySelector('[aria-current]'); if (cur && (cur.offsetTop < nav.scrollTop || cur.offsetTop + cur.offsetHeight > nav.scrollTop + nav.clientHeight)) cur.scrollIntoView({ block: 'nearest' }); });
  return h('div.page.settings-page',
    h('header.page-head', h('div', h('div.kicker', 'Settings'), h('h1', g.tabs.length > 1 ? g.title : titleOf(t, false))), searchBox()),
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
