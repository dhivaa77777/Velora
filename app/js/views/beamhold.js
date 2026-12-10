/* Velora - views/beamhold.js (6.3): what the phone's gallery shows instead of itself while a Beam transfer runs
   (the laptop does not serve photos or songs then: the hotspot's whole speed goes to the transfer). It lifts by itself the moment
   the transfer finishes, is paused, is cancelled or the connection breaks - and "Pause transfer" does it by hand. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import * as B from '../core/beam.js';

export function render() {
  const nums = h('p.bm-hold-nums'), more = h('p.muted.small');
  const stop = B.watch(s => {
    const b = s && (s.batches || []).find(x => x.state === 'running');
    if (!b) return;
    nums.textContent = B.progress(b.bytes, b.total);
    more.textContent = [b.speed > 0 ? B.speed(b.speed) : '', B.left(b.eta), s.wifi ? B.bandText(s.wifi) : ''].filter(Boolean).join(' · ');
  });
  onLeave(stop);
  return h('div.page.bm-hold',
    h('section.card', icon('wifi'), h('h1', 'Gallery paused'),
      h('p.muted', 'A file transfer is running, so the laptop keeps the whole hotspot for it. Your photos and songs are back the moment it finishes.'),
      nums, more,
      h('div.row', { style: { gap: '10px', flexWrap: 'wrap', marginTop: '14px' } },
        h('button.btn.primary', { type: 'button', 'data-act': 'pause', onclick: async () => { await B.pause(); } }, icon('pause'), 'Pause transfer'),
        h('a.btn', { href: '#/beam' }, 'Show the transfer'))));
}
