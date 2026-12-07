/* Velora - js/sound/context.js: tells the player which page (or person) you are on, so the music changes with it.
   A person's page and slideshow use THAT person's own genres; every other page has its own mix of genres. */
import { setContext, genreOfPerson, st } from './player.js';
import { GROUPS, GENRES, DEAL } from './genres.js';
import { hashStr } from './theory.js';

/** the three genres of one person (stable: the same person always gets the same ones) */
export const genresOfPerson = ref => { const h = hashStr(ref || ''); return [DEAL[h % DEAL.length], DEAL[(h + 5) % DEAL.length], DEAL[(h + 11) % DEAL.length]].filter((g, i, a) => a.indexOf(g) === i); };

async function nameOf(ref) {
  try { const lib = await import('../gallery/lib.js'); const m = lib.S.muses.find(x => lib.ref(x.name) === ref); return m ? m.name : ''; } catch { return ''; }
}
export function contextFor(hash) {
  const m = /^#\/gallery(?:\/([a-z]+))?(?:\/([^/@]+))?/.exec(hash || '');
  if (!m) return { id: 'ambient', label: 'Velora', genres: GROUPS.ambient };
  const page = m[1] || 'home', arg = m[2] ? decodeURIComponent(m[2]) : '';
  if ((page === 'muse' || page === 'reel') && /^m[0-9a-f]{8}$/.test(arg)) return { id: 'person:' + arg, label: '', person: arg, genres: genresOfPerson(arg) };
  const key = page === 'home' ? 'gallery' : page === 'reel' ? 'reel' : GROUPS[page] ? page : 'gallery';
  return { id: key, label: key === 'gallery' ? 'Gallery' : key[0].toUpperCase() + key.slice(1), genres: GROUPS[key] };
}
export function watch() {
  const apply = async () => {
    const c = contextFor(location.hash);
    let label = c.label;
    if (c.person) { const n = await nameOf(c.person); label = n ? n + '’s music' : 'Her music'; }
    setContext(c.id, label, c.genres);
  };
  addEventListener('hashchange', apply); apply();
}
export { genreOfPerson, st, GENRES };
