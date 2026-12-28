/* Velora - js/core/glance.js (5.0 step 3b): the phone's glance line at the top of its gallery (the phone's dashboard):
   is the laptop reachable, and how many folders are open for this phone. Turns amber when the laptop cannot be reached
   (hotspot off, laptop asleep) with what to do - the same help as the 4.5.3 reconnect screen, in one line.
   Shows only what the phone already knows (the folders shared with it and their state); updates itself.
   7.2.0: "Laptop connected" is said once, for 5 seconds, then the line gets out of the way; it comes back when the laptop cannot be reached. */
import { h } from './dom.js';
import { subscribe, folders, state } from './store.js';
import { on, isOnline } from './lifecycle.js';

const SHOW_MS = 5000;
let since = 0;            // when "connected" was first shown (0 = not yet): it outlives the page, so scrolling or coming back does not bring the line back

/** Returns the line and a stop() to call when the page goes away. */
export function glance() {
  const dot = h('i.dot'), b = h('b'), sub = h('span.muted.small');
  const el = h('div.card.glance', { role: 'status', 'aria-live': 'polite' }, dot, h('div', b, sub));
  let timer = 0;
  const draw = () => {
    const away = !isOnline() || !!state.error;
    clearTimeout(timer);
    if (away) since = 0; else if (!since) since = Date.now();
    const left = away ? 0 : since + SHOW_MS - Date.now();
    el.hidden = !away && left <= 0;
    if (left > 0) timer = setTimeout(draw, left + 20);
    const list = folders(), open = list.filter(f => f.state === 'open').length;
    el.classList.toggle('away', away);
    dot.className = 'dot' + (away ? ' warn' : '');
    b.textContent = away ? 'Laptop not reachable' : 'Laptop connected';
    sub.textContent = away ? 'Turn on the hotspot and keep Velora running on the laptop - Velora keeps trying by itself.'
      : !list.length ? 'No folder is shared with this phone yet'
      : open ? (open === 1 ? '1 folder open for this phone' : open + ' folders open for this phone') : 'No folder open - open one below or on the laptop';
  };
  const offs = [subscribe(draw), on('offline', draw), on('online', draw)];
  draw();
  return { el, stop: () => { clearTimeout(timer); for (const f of offs) if (typeof f === 'function') f(); } };
}
