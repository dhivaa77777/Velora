/* Velora - js/gallery/rediscover.js (6.0, WP-25 and WP-76): REDISCOVER. Photos you have not looked at for the longest time (never
   viewed first). It needs the view history, so the switch "Rediscover" is OFF until chosen. The history is one small "day last viewed"
   per photo, kept in the folder's .velora, never leaves it, and "Forget what I viewed" clears it. With the switch off nothing is
   recorded and nothing is shown. Contact Sheet photos are never recorded or shown. */
import { allPhotos, shuffle } from './lib.js';
import * as K from './marks.js';
import { featOn } from '../core/features.js';
import { h } from '../core/dom.js';
import { attach } from '../core/images.js';

/** Starts recording views (the viewer calls this for each photo it shows). */
export function viewed(p) { if (featOn('rediscover')) K.noteSeen(p); }

/** Up to n photos: never viewed first (in random order), then those viewed longest ago. */
export function pick(n = 24) {
  const all = allPhotos(), never = shuffle(all.filter(p => !K.seenDay(p)));
  if (never.length >= n) return never.slice(0, n);
  const old = all.filter(p => K.seenDay(p)).sort((a, b) => K.seenDay(a) - K.seenDay(b));
  return never.concat(old).slice(0, n);
}

/** 6.0: the home page's two shelves - "On this day" (switch: Events) and "Rediscover" (switch: Rediscover). null when neither has anything. */
export async function shelf(ctx) {
  const parts = [];
  const strip = (kicker, title, list) => {
    const row = h('div.rv-strip', list.slice(0, 14).map((p, i) => {
      const im = h('img', { alt: '', draggable: 'false' }); attach(im, 't', p);
      return h('button.rv-tile', { type: 'button', 'aria-label': 'Open photo', onclick: () => ctx.open(list, i, im) }, im);
    }));
    return h('section.ev-today.rv-shelf', h('div.kicker', kicker), h('h2', title), row);
  };
  if (featOn('events')) {
    const { onThisDay } = await import('./events.js');
    const d = onThisDay()[0];
    if (d) parts.push(strip('On this day', d.ago === 1 ? 'One year ago' : d.ago + ' years ago', d.photos));
  }
  if (featOn('rediscover')) { const l = pick(14); if (l.length >= 4) parts.push(strip('Rediscover', 'Photos you have not seen for a while', l)); }
  return parts.length ? h('div.rv-shelves', parts) : null;
}
