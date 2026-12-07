/* Velora - js/gallery/moments.js: MOMENTS (4.5.5, phone). A fresh set of photos every day, each one with its reason ("Muse of the day",
   "2 years ago, around today", "Warm tones today", "Something you loved"). The set is the same all day (the date is the seed) and changes tomorrow.
   Moods (Warm, Cool, Soft, Night) pick photos by the colour Velora measured. Swipe up / down from one moment to the next; tap to open the photo.
   Contact Sheet photos are never used. Nothing leaves the PC; the set is worked out here from the library already on screen. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { display, isFav, on } from './lib.js';
import { img, heart, tint } from './fx.js';
import { pool, seeded, dayNumber, shuffled, MOODS, inMood, monthOf, screenBottom } from './live.js';
import { keepAwake } from './awake.js';

const SIZE = 12;

/** The set for one day: [{ p, why }] - pure (the same photos + day + favourites give the same set), so the tests can use it. */
export function todaysSet(photos, day, isLoved = () => false) {
  const rnd = seeded(day), out = [], seen = new Set();
  const add = (p, why) => { if (p && !seen.has(p.key) && out.length < SIZE) { seen.add(p.key); out.push({ p, why }); } };
  if (!photos.length) return out;
  const by = new Map(); for (const p of photos) { if (!by.has(p.muse)) by.set(p.muse, []); by.get(p.muse).push(p); }
  const names = [...by.keys()].sort();
  // 1. the muse of the day: four of her photos
  const rich = names.filter(n => by.get(n).length >= 4), mname = (rich.length ? rich : names)[Math.floor(rnd() * (rich.length ? rich.length : names.length))];
  shuffled(by.get(mname), rnd).slice(0, 4).forEach(p => add(p, 'Muse of the day'));
  // 2. around today's date, in an earlier year
  const now = new Date(day / 10000 | 0, (day / 100 | 0) % 100 - 1, day % 100);
  const near = photos.filter(p => { if (!p.t) return false; const d = new Date(p.t); if (d.getFullYear() >= now.getFullYear()) return false; const a = new Date(now.getFullYear(), d.getMonth(), d.getDate()); return Math.abs(a - now) <= 3 * 864e5; });
  shuffled(near, rnd).slice(0, 3).forEach(p => { const y = now.getFullYear() - new Date(p.t).getFullYear(); add(p, (y === 1 ? '1 year ago' : y + ' years ago') + ', around today'); });
  // 3. the colour mood of the day
  const mood = MOODS[day % MOODS.length];
  shuffled(photos.filter(p => inMood(p, mood[0])), rnd).slice(0, 3).forEach(p => add(p, mood[1] + ' tones today'));
  // 4. something you loved
  shuffled(photos.filter(p => isLoved(p)), rnd).slice(0, 2).forEach(p => add(p, 'Something you loved'));
  // 5. fill up with surprises
  for (const p of shuffled(photos, rnd)) { if (out.length >= SIZE) break; add(p, monthOf(p) ? 'From ' + monthOf(p) : 'A surprise'); }
  return out;
}

/** A set of one colour mood: [{ p, why }] (the day and the mood are the seed, so it is steady for the day). */
export function moodSet(photos, id, day, n = 30) {
  const m = MOODS.find(x => x[0] === id); if (!m) return [];
  let k = 0; for (const c of id) k = k * 31 + c.charCodeAt(0);
  return shuffled(photos.filter(p => inMood(p, id)), seeded(day + k)).slice(0, n).map(p => ({ p, why: m[1] + ' tones' }));
}

export function page(root, _arg, ctx) {
  const all = pool();
  if (!all.length) { root.append(h('div.card.empty', h('h2', 'No photos yet'), h('p', 'Moments needs photos in the open folder.'))); return; }
  const day = dayNumber();
  let mood = 'today', items = [], auto = null, release = null;
  const feed = h('div.mo-feed', { tabIndex: 0, 'aria-label': 'Moments' });
  const chips = h('div.mo-chips', { role: 'group', 'aria-label': 'Mood' });
  const count = h('span.mo-count');
  const playBtn = h('button.mo-chip.mo-play', { type: 'button', 'aria-pressed': 'false', onclick: () => setAuto(!auto) }, icon('playFill'), 'Play');
  const hearts = [];

  function setAuto(want) {
    if (!want) { clearInterval(auto); auto = null; if (release) { release(); release = null; } }
    else if (!auto) {
      release = keepAwake();
      auto = setInterval(() => { const n = feed.children.length; if (!n) return; const i = Math.round(feed.scrollTop / feed.clientHeight); feed.scrollTo({ top: ((i + 1) % n) * feed.clientHeight, behavior: 'smooth' }); }, 4200);
    }
    playBtn.setAttribute('aria-pressed', String(!!auto)); playBtn.replaceChildren(icon(auto ? 'pause' : 'playFill'), auto ? 'Pause' : 'Play');
  }

  function build() {
    const now = pool();                                                     // read afresh: colours are measured a little after the library first arrives
    items = mood === 'today' ? todaysSet(now, day, isFav) : moodSet(now, mood, day);
    hearts.splice(0).forEach(b => b.off && b.off());
    feed.replaceChildren(...items.map(({ p, why }, i) => {
      const hb = heart(() => p); hearts.push(hb);
      const card = h('article.mo-card', { 'data-key': p.key, style: { '--c': p.c || '#444' } },
        img('g', p, 'mo-img', i < 2),
        h('div.mo-why', h('div.mo-who', h('b', display(p.muse)), h('span', why)), hb));
      card.addEventListener('click', e => { if (e.target.closest('.heart')) return; ctx.open(items.map(x => x.p), i, card); });
      return card;
    }));
    feed.scrollTop = 0; tint(items[0] && items[0].p);
    count.textContent = items.length + (items.length === 1 ? ' moment' : ' moments');
    for (const b of chips.children) b.setAttribute('aria-pressed', String(b.dataset.mood === mood));
    if (!items.length) feed.append(h('div.mo-none', 'No photo of this mood yet. Try another mood.'));
    fit();
  }
  function fit() { const top = feed.getBoundingClientRect().top, bottom = screenBottom(); feed.style.height = Math.max(300, Math.floor(bottom - top - 10)) + 'px'; }

  for (const [id, label] of [['today', 'Today'], ...MOODS]) chips.append(h('button.mo-chip', { type: 'button', 'data-mood': id, 'aria-pressed': String(id === mood), onclick: () => { mood = id; build(); } }, label));
  root.append(h('div.mo-page',
    h('header.g-head', h('div', h('div.kicker', 'Moments'), h('h1', 'Today in Muse')), count),
    h('div.mo-bar', chips, playBtn), feed));
  build();
  const onRes = () => fit(); addEventListener('resize', onRes);
  const t = setTimeout(fit, 300);                                           // the tab bar and the fonts settle a moment after the page is drawn
  let tintOff = on(w => { if (w === 'fav') { /* the hearts follow by themselves */ } });
  feed.addEventListener('scroll', () => { const i = Math.round(feed.scrollTop / Math.max(1, feed.clientHeight)); if (items[i]) tint(items[i].p); }, { passive: true });
  onLeave(() => { setAuto(false); removeEventListener('resize', onRes); clearTimeout(t); tintOff(); hearts.forEach(b => b.off && b.off()); });
}
