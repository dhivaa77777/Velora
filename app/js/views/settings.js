/* Velora - views/settings.js (5.0: organised). The same topics on both devices, in the same words:
     Look · Gallery · Music · This window / This phone · Security & backup (PC) · About & updates
   PC     two panes: the list of topics on the left (it stays in view), every topic on the right; a topic in the list
          jumps to it (#/settings/<topic>) and the list follows where you are while you scroll.
   phone  a list of topics (#/settings); a topic opens its own page with a way back (#/settings/<topic>).
   The rows themselves live in views/settings/topics.js, the Save manager in views/settings/shared.js. */
import { h, icon } from '../core/dom.js';
import { isPhone } from '../core/store.js';
import { onLeave } from '../core/router.js';
import { topics, titleOf, iconOf } from './settings/topics.js';
import { startRender, sync, unsaved } from './settings/shared.js';

export const live = true;

const topicOf = hash => { const m = /^#\/settings\/([a-z-]+)$/.exec(hash || location.hash); return m ? m[1] : null; };

/** On the PC the page takes over its own #/settings/<topic> addresses: it scrolls, it does not redraw. */
let shownAt = '';                                    // the address this page was last drawn or scrolled for
export function handles(hash) {
  if (isPhone() || !/^#\/settings(\/[a-z-]+)?$/.test(hash)) return false;
  if (hash === shownAt) return false;                // the same address again = "redraw" (after a choice or a Save)
  shownAt = hash;
  jump(topicOf(hash), true);
  return true;
}

export function render(params = []) {
  const phone = isPhone(), list = topics(phone);
  startRender();
  shownAt = location.hash;
  const view = phone ? phonePage(list, params[0]) : pcPage(list);
  sync();
  return view;
}

/* ---------- PC: two panes ---------- */
function pcPage(list) {
  const nav = h('nav.set-nav', { 'aria-label': 'Settings topics' }, list.map(t =>
    h('a', { href: '#/settings/' + t.id, 'data-topic': t.id }, icon(iconOf(t, false)), h('span', h('b', titleOf(t, false)), h('small', t.summary())))));
  const pane = h('div.set-pane', list.map(t => h('section.set-topic', { id: 'set-' + t.id, 'aria-label': titleOf(t, false) }, t.cards(false))));
  const page = h('div.page.settings-page',
    h('header.page-head', h('div', h('div.kicker', 'Settings'), h('h1', 'Settings'))),
    h('div.set-layout', nav, pane));
  // the list follows where you are
  let io = null;
  requestAnimationFrame(() => {
    if (!page.isConnected) return;
    const mark = id => { for (const a of nav.querySelectorAll('a')) { if (a.dataset.topic === id) a.setAttribute('aria-current', 'true'); else a.removeAttribute('aria-current'); } };
    const seen = new Map();
    io = new IntersectionObserver(es => {
      for (const e of es) seen.set(e.target.id.slice(4), e.intersectionRatio);
      let best = null, top = -1; for (const t of list) { const r = seen.get(t.id) || 0; if (r > top + .001) { top = r; best = t.id; } }
      if (best) mark(best);
    }, { threshold: [0, .25, .5, .75, 1], rootMargin: '-80px 0px -40% 0px' });
    for (const s of pane.querySelectorAll('.set-topic')) io.observe(s);
    mark(topicOf() || list[0].id);
    if (topicOf()) jump(topicOf(), false);
  });
  onLeave(() => { if (io) io.disconnect(); });
  return page;
}

function jump(id, smooth) {
  const el = id && document.getElementById('set-' + id);
  if (!el) { if (!id) scrollTo({ top: 0, behavior: smooth ? 'smooth' : 'auto' }); return; }
  const motion = document.documentElement.dataset.motion !== 'off' && !matchMedia('(prefers-reduced-motion: reduce)').matches;
  el.scrollIntoView({ block: 'start', behavior: smooth && motion ? 'smooth' : 'auto' });
  const head = el.querySelector('.section-title');
  if (head) { head.setAttribute('tabindex', '-1'); head.focus({ preventScroll: true }); }
}

/* ---------- phone: a list, then one topic per page ---------- */
function phonePage(list, id) {
  const t = id && list.find(x => x.id === id);
  if (!t) {
    const n = unsaved();
    return h('div.page.settings-page.set-home',
      h('header.page-head', h('div', h('div.kicker', 'Settings'), h('h1', 'Settings'))),
      h('nav.set-list', { 'aria-label': 'Settings topics' }, list.map(x =>
        h('a.set-item', { href: '#/settings/' + x.id, 'data-topic': x.id }, h('span.set-ico', icon(iconOf(x, true))),
          h('span.set-txt', h('b', titleOf(x, true)), h('small', x.summary())),
          n && (x.id === 'look' || x.id === 'gallery') ? h('span.set-badge', String(n)) : null, icon('chevron')))));
  }
  return h('div.page.settings-page.set-topic-page',
    h('a.set-back', { href: '#/settings' }, icon('back'), 'Settings'),
    h('header.page-head', h('div', h('div.kicker', 'Settings'), h('h1', titleOf(t, true)))),
    h('section.set-topic', { id: 'set-' + t.id }, t.cards(true)));
}
