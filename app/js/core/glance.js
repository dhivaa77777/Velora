/* Velora - js/core/glance.js (5.0 step 3b): the phone's glance line at the top of its gallery (the phone's dashboard):
   is the laptop reachable, and how many folders are open for this phone. Turns amber when the laptop cannot be reached
   (hotspot off, laptop asleep) with what to do - the same help as the 4.5.3 reconnect screen, in one line.
   Shows only what the phone already knows (the folders shared with it and their state); updates itself. */
import { h } from './dom.js';
import { subscribe, folders, state } from './store.js';
import { on, isOnline } from './lifecycle.js';

/** Returns the line and a stop() to call when the page goes away. */
export function glance() {
  const dot = h('i.dot'), b = h('b'), sub = h('span.muted.small');
  const el = h('div.card.glance', { role: 'status', 'aria-live': 'polite' }, dot, h('div', b, sub));
  const draw = () => {
    const away = !isOnline() || !!state.error;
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
  return { el, stop: () => { for (const f of offs) if (typeof f === 'function') f(); } };
}
