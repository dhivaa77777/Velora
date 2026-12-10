/* Velora - js/gallery/stacks.js (6.0, WP-23): view-only STACKS. Bursts (photos within 4 seconds of each other in one muse) and
   near-identical photos (the look-alike groups the library already found) are folded into ONE tile with a count. Nothing is hidden for
   good, moved or deleted: the stack opens in the viewer with every photo in it. Behind "Stacks of similar shots". */
import { S, isSheet } from './lib.js';
import { dateOf } from './marks.js';

let built = null, of = new Map();
const BURST = 4000, MAXBURST = 8;

function build() {
  if (built === S.lib) return;
  built = S.lib; of = new Map();
  const join = (a, b) => {                                              // union of two stacks
    const x = of.get(a.key), y = of.get(b.key);
    if (x && y) { if (x === y) return; for (const p of y) { x.push(p); of.set(p.key, x); } }
    else if (x) { x.push(b); of.set(b.key, x); } else if (y) { y.push(a); of.set(a.key, y); } else { const g = [a, b]; of.set(a.key, g); of.set(b.key, g); }
  };
  for (const m of S.muses) {
    if (isSheet(m)) continue;
    const dated = m.photos.filter(p => dateOf(p)).sort((a, b) => dateOf(a) - dateOf(b));
    // a run of shots, each within 4 s of the one before. A real burst is a handful (8 at most); a longer run is a folder saved or copied in one go
    // (every file has about the same time), so it is NOT a burst and nothing is folded.
    for (let i = 0; i < dated.length;) {
      let j = i + 1; while (j < dated.length && dateOf(dated[j]) - dateOf(dated[j - 1]) <= BURST) j++;
      if (j - i >= 2 && j - i <= MAXBURST) for (let k = i + 1; k < j; k++) join(dated[k - 1], dated[k]);
      i = j;
    }
  }
  for (const g of S.dups || []) for (let i = 1; i < g.length; i++) if (!isSheet(g[0]) && !isSheet(g[i])) join(g[0], g[i]);
}
/** The photos stacked with this one (itself included), or null when it stands alone. */
export function stackOf(p) { build(); const g = of.get(p.key); return g && g.length > 1 ? g : null; }
/** A list with every stack reduced to its first photo in the list (order kept). */
export function foldStacks(list) {
  build(); const seen = new Set();
  return list.filter(p => { const g = of.get(p.key); if (!g) return true; if (seen.has(g)) return false; seen.add(g); return true; });
}
