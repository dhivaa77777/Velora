/* Velora - js/sound/compose.js: writes a whole song from a genre and a seed - pure data, no audio, so it also runs in Node.
   composeTrack(genre, seed) -> { title, genre, bpm, key, bars, lengthBeats, events }
   An event is { b: start (beats), d: length (beats), i: instrument, n: midi note, v: 0..1, x: extras }.
   A song has a FORM (intro, verse A, chorus B, verse A, chorus B, bridge C, ending O); every section turns the layers on or
   off (drums, bass, keys, pad, arpeggio, lead), the verse and chorus melodies come back (with small changes), fills and
   crashes mark the joins, and the intro / ending fade. The same seed always writes the same song. */
import { rng, pick, weighted, parseChord, voice, bassRoot, scaleNotes, chordPcs, SCALES, NOTE_NAMES, hashStr } from './theory.js';
import { GENRES } from './genres.js';
import { PIECES, buildPiece } from './songs.js';

const RHY = {
  long: [[[0, 16]], [[0, 8], [8, 8]], [[0, 12], [12, 4]], [[0, 6], [6, 10]]],
  sparse: [[[0, 6], [8, 4]], [[0, 4], [6, 2], [8, 6]], [[2, 4], [8, 8]], [[0, 8], [10, 6]], [[0, 3], [4, 4], [10, 6]]],
  mid: [[[0, 2], [2, 2], [4, 4], [8, 2], [10, 2], [12, 4]], [[0, 3], [3, 3], [6, 2], [8, 4], [12, 4]], [[0, 4], [4, 2], [6, 2], [8, 4], [12, 2], [14, 2]], [[0, 2], [4, 2], [6, 2], [8, 6], [14, 2]]],
  syn: [[[0, 2], [3, 2], [6, 2], [8, 2], [11, 2], [14, 2]], [[0, 3], [3, 3], [6, 3], [10, 3], [13, 3]], [[2, 2], [4, 2], [7, 3], [10, 2], [12, 4]], [[0, 1], [2, 2], [5, 3], [8, 2], [11, 3], [14, 2]]],
  dense: [[[0, 1], [1, 1], [2, 2], [4, 1], [5, 1], [6, 2], [8, 2], [10, 1], [11, 1], [12, 4]], [[0, 2], [2, 1], [3, 1], [4, 2], [6, 2], [8, 2], [10, 2], [12, 2], [14, 2]], [[0, 1], [2, 1], [4, 2], [6, 1], [7, 1], [8, 4], [12, 2], [14, 2]]]
};
const ADJ = ['Velvet', 'Neon', 'Quiet', 'Golden', 'Midnight', 'Paper', 'Silver', 'Slow', 'Honey', 'Crystal', 'Hazy', 'Violet', 'Amber', 'Distant', 'Gentle', 'Electric', 'Soft', 'Wandering', 'Sunlit', 'Faded', 'Marble', 'Cinder', 'Coral', 'Lunar', 'Scarlet', 'Tender', 'Floating', 'Brass', 'Starlit', 'Cloudy'];
const NOUN = ['Hours', 'Rain', 'Garden', 'Skyline', 'Letters', 'Tide', 'Window', 'Orchard', 'Echoes', 'Harbour', 'Carousel', 'Memory', 'Lanterns', 'Weather', 'Avenue', 'Daydream', 'Meadow', 'Train', 'Mirror', 'Postcards', 'Summer', 'Horizon', 'Snow', 'River', 'Balcony', 'Compass', 'Season', 'Café', 'Lights', 'Lullaby'];
const RISER = new Set(['synthwave', 'house', 'pop', 'dnb', 'trap', 'latin']);
const NOFILL = new Set(['jazz', 'folk', 'bossa', 'dub', 'ambient']);
const MINORISH = new Set(['minor', 'dorian', 'phrygian', 'harmonic']);

export function titleFor(seed) { const r = rng(seed ^ 0x7171); return pick(r, ADJ) + ' ' + pick(r, NOUN); }
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

/** chords sounding in each bar of a section: [{ c, from, to }] (steps) */
function segsFor(list, bpc, bar) {
  if (bpc < 1) { const n = Math.round(1 / bpc); const out = []; for (let k = 0; k < n; k++) out.push({ c: list[(bar * n + k) % list.length], from: k * 16 / n, to: (k + 1) * 16 / n }); return out; }
  return [{ c: list[Math.floor(bar / bpc) % list.length], from: 0, to: 16, start: bar % bpc === 0 }];
}
const segAt = (segs, step) => { for (const s of segs) if (step >= s.from && step < s.to) return s; return segs[segs.length - 1]; };

export function composeTrack(genreId, seed, opts) {
  opts = opts || {};
  const G = GENRES[genreId];
  if (!G) throw new Error('genre? ' + genreId);
  const r = rng((seed >>> 0) ^ hashStr(genreId));
  if (G.pieces) {
    const pi = opts.piece !== undefined ? opts.piece : (r() < .45 ? Math.floor(r() * PIECES.length) : -1);
    if (pi >= 0) {
      const P = PIECES[pi % PIECES.length];
      if (P.kind === 'notes') return buildPiece(P, seed);
      return composeTrack(genreId, seed, Object.assign({}, opts, { piece: -1 }, P.style, { title: P.title, by: P.by }));
    }
  }
  const bpm = opts.bpm || Math.round(G.bpm[0] + r() * (G.bpm[1] - G.bpm[0]));
  const progDef = opts.prog || pick(r, G.prog);
  const tonic = opts.tonic !== undefined ? opts.tonic : Math.floor(r() * 12);
  const scaleName = progDef.scale;
  const minorish = MINORISH.has(scaleName);
  const bpc = progDef.bpc || G.bpc || 1;
  const form = opts.form || pick(r, G.form);
  const chA = progDef.a.map(parseChord);
  let chB = progDef.b ? progDef.b.map(parseChord) : chA;
  if (!progDef.b && chA.length >= 4 && r() < .5) chB = chA.slice(2).concat(chA.slice(0, 2));       // the chorus starts elsewhere in the loop
  const listFor = t => (t === 'B' || t === 'C') ? chB : chA;
  const swing = G.swing || 0, human = G.human || 0;
  const bars = form.reduce((s, f) => s + f[1], 0);
  const ev = [];
  const sBeat = (bar, step) => bar * 4 + step * .25 + (step % 4 >= 2 ? swing * .25 : 0) + (step % 2 === 1 ? swing * .12 : 0);
  const jit = () => human ? (r() - .5) * 2 * human : 0;
  const push = (b, d, i, n, v, x) => { const e = { b: Math.max(0, b + jit()), d, i, n, v: clamp(v * (.94 + r() * .12), .02, 1) }; if (x) e.x = x; ev.push(e); return e; };

  // chords of every bar of the song (the bass needs the next bar's chord for its walking line)
  const secOf = []; let g0 = 0;
  for (const [name, nb] of form) { for (let k = 0; k < nb; k++) secOf.push({ type: name, k, nb, list: listFor(name), g: g0 + k }); g0 += nb; }
  const segsAt = g => { const s = secOf[g]; return s ? segsFor(s.list, bpc, s.k) : null; };

  const memo = {}, seen = {};
  const lay = t => (G.lay[t] || '');
  let g = 0;
  for (const [type, nb] of form) {
    const L = lay(type), occ = seen[type] = (seen[type] || 0) + 1;
    const melody = L.indexOf('l') >= 0 && G.lead ? melodyFor(type, occ) : null;
    for (let k = 0; k < nb; k++, g++) {
      const segs = segsAt(g), gain = type === 'I' ? .6 + .4 * k / nb : type === 'O' ? 1 - .8 * k / nb : 1, last = k === nb - 1;
      const bar = g;
      if (L.indexOf('d') >= 0) drumBar(bar, type, k, nb, last, gain, occ);
      if (L.indexOf('b') >= 0 && G.bass) bassBar(bar, segs, gain, type);
      if (L.indexOf('k') >= 0 && G.keys && !G.keys.none) keysBar(bar, segs, gain, type, k);
      if (L.indexOf('p') >= 0 && G.pad) padBar(bar, segs, gain);
      if (L.indexOf('a') >= 0 && G.arp) arpBar(bar, segs, gain, type);
      if (melody) for (const m of melody) if (m.bar === k) push(sBeat(bar, m.step), m.len * .25 * .96, G.lead.inst, m.n, m.v * gain * (type === 'B' ? 1.08 : 1), { lead: 1 });
      // joins: crash on the first bar of a chorus, a riser in the bar before it, a boom for the cinematic one
      if (k === 0 && (type === 'B' || (type === 'A' && occ === 1 && g > 0)) && G.drums && G.drums[type === 'B' ? 'B' : 'A'] && G.kit !== 'soft' && G.kit !== 'chip' && lay(type).indexOf('d') >= 0) push(bar * 4, 2, 'crash', 60, type === 'B' ? .55 : .35);
      if (k === 0 && type === 'B' && genreId === 'cinematic') push(bar * 4, 4, 'impact', 36, .7);
      if (last && RISER.has(genreId)) { const nx = secOf[g + 1]; if (nx && nx.type === 'B' && lay('B').indexOf('d') >= 0) push(bar * 4, 4, 'riser', 60, .5); }
    }
  }

  function drumBar(bar, type, k, nb, last, gain, occ) {
    const pat = G.drums[type] || G.drums.B || G.drums.A || {};
    for (const voiceName of Object.keys(pat)) {
      const s = pat[voiceName];
      for (let i = 0; i < 16; i++) {
        const c = s[i % s.length];
        if (c === '.') continue;
        if (last && i >= 12 && (voiceName === 'kick' || voiceName === 'hat' || voiceName === 'ohat') && hasFill(pat) && fillNow(occ, type)) continue;
        push(sBeat(bar, i) + ((G.lag && G.lag[voiceName]) || 0), .25, voiceName, 60, (c === 'X' ? 1 : c === 'x' ? .78 : .38) * gain * (G.mix.drums || .9), voiceName === 'rim' || voiceName === 'hat' ? { pan: ((i % 2) ? .15 : -.15) } : null);
      }
    }
    if (last && hasFill(pat) && fillNow(occ, type) && type !== 'O') {
      const fv = pat.snare ? 'snare' : 'clap';
      for (let i = 0; i < 4; i++) push(sBeat(bar, 12 + i), .25, fv, 60, (.5 + i * .16) * gain * (G.mix.drums || .9));
    }
  }
  function hasFill(pat) { return !NOFILL.has(genreId) && (pat.snare || pat.clap) && pat.kick; }
  function fillNow(occ, type) { return type !== 'I'; }

  function bassNoteFor(which, c, lo) {
    const root = bassRoot(tonic, c, lo);
    if (which === 'r') return root;
    if (which === '5') return root + 7 > lo + 14 ? root - 5 : root + 7;
    if (which === 'o') return root + 12 > lo + 15 ? root : root + 12;
    if (which === '3') return root + c.ivl[1];
    if (which === '7') return root + (c.ivl[3] || 10);
    return root;
  }
  function bassBar(bar, segs, gain, type) {
    const B = G.bass, lo = B.lo || 34;
    if (B.pat === 'walk') {
      const nextSegs = segsAt(bar + 1);
      for (let beat = 0; beat < 4; beat++) {
        const step = beat * 4, seg = segAt(segs, step), c = seg.c;
        let n;
        if (beat === 0 || (segs.length > 1 && step === seg.from)) n = bassNoteFor('r', c, lo);
        else if (beat === 3) { const nc = nextSegs ? nextSegs[0].c : c; const tgt = bassRoot(tonic, nc, lo); n = tgt + (r() < .5 ? 1 : -1); if (n < lo - 1) n += 12; }
        else n = bassNoteFor(pick(r, ['3', '5', '5', 'o']), c, lo);
        push(sBeat(bar, step), .95, B.inst, n, (beat === 0 ? .85 : .7) * gain * (G.mix.bass || .9));
      }
      return;
    }
    const notes = [];
    for (const [step, which, len, vel] of B.pat) {
      const seg = segAt(segs, step);
      let n = bassNoteFor(which, seg.c, lo);
      notes.push(push(sBeat(bar, step), len * .25 * .95, B.inst, n, vel * gain * (G.mix.bass || .9)));
    }
    if (B.slide) for (let i = 0; i < notes.length - 1; i++) { const a = notes[i], b = notes[i + 1]; if (b.n !== a.n && Math.abs(b.n - a.n) <= 9 && b.b - (a.b + a.d) < .3 && r() < .7) a.x = { slide: b.n }; }
  }
  function keysBar(bar, segs, gain, type, k) {
    const K = G.keys;
    if (K.slow) {
      for (const seg of segs) if (seg.start !== false && (bpc >= 1 ? seg.start : true)) {
        const lenBeats = (bpc >= 1 ? bpc : .5) * 4 - .1;
        const notes = voice(tonic, seg.c, K.centre, K.centre - 9, K.centre + 10, K.notes);
        notes.forEach((n, i) => push(bar * 4 + seg.from * .25 + i * .03, lenBeats, K.inst, n, K.pat[0][3] * gain * (G.mix.keys || .7) * (i === 0 ? 1 : .8)));
      }
      return;
    }
    for (const [step, which, len, vel] of K.pat) {
      const seg = segAt(segs, step);
      const notes = voice(tonic, seg.c, K.centre, K.centre - 9, K.centre + 10, K.notes);
      const dir = (bar % 2) ? 1 : 0;
      notes.forEach((n, i) => push(sBeat(bar, step) + (K.strum ? (dir ? notes.length - 1 - i : i) * K.strum : 0), len * .25 * .95, K.inst, n, vel * gain * (G.mix.keys || .7) * (type === 'B' ? 1.08 : 1) * (i === notes.length - 1 ? 1.05 : .92)));
    }
  }
  function padBar(bar, segs, gain) {
    const P = G.pad;
    for (const seg of segs) {
      if (bpc >= 1 && !seg.start) continue;
      const lenBeats = bpc >= 1 ? bpc * 4 : (seg.to - seg.from) * .25;
      const notes = voice(tonic, seg.c, P.centre, P.centre - 10, P.centre + 9, P.notes);
      notes.forEach((n, i) => push(bar * 4 + seg.from * .25, lenBeats, P.inst, n, P.vel * gain * (G.mix.pad || .5), { a: P.a, pan: (i - (notes.length - 1) / 2) * .35 }));
    }
  }
  function arpBar(bar, segs, gain, type) {
    const A = G.arp;
    let idx = 0;
    const steps = [];
    for (let i = 0; i < 16; i++) if (A.steps[i % A.steps.length] === 'x') steps.push(i);
    steps.forEach((step, j) => {
      const seg = segAt(segs, step);
      const tones = A.low ? voice(tonic, seg.c, 50, 38, 66, 4) : voice(tonic, seg.c, 64, 55, 79, 4);
      const all = tones.concat(tones.map(n => n + (A.up || 12)));
      const n = all[A.seq[(bar * steps.length + j) % A.seq.length] % all.length];
      const gap = (steps[j + 1] === undefined ? 16 : steps[j + 1]) - step;
      push(sBeat(bar, step), gap * .25 * (A.low ? 2.2 : 1.1), A.inst, n, A.vel * gain * (G.mix.arp || .5) * (j % 4 === 0 ? 1.1 : .9) * (type === 'B' ? 1.1 : 1));
    });
  }

  function melodyFor(type, occ) {
    const Ld = G.lead;
    let sc = Ld.sc === 'pent' ? (minorish ? 'minpent' : 'majpent') : Ld.sc === 'minpent' ? 'minpent' : Ld.sc === 'blues' ? (minorish ? 'blues' : 'major') : scaleName;
    if (sc === 'harmonic' && r() < .3) sc = 'minor';
    let [lo, hi] = Ld.range;
    if (type === 'B') { lo += 2; hi = Math.min(hi + 3, 100); }
    const notes = scaleNotes(tonic, sc, lo, hi);
    const nb = form.find(f => f[0] === type)[1];
    const list = listFor(type);
    const bank = (type === 'C' ? ['long', 'sparse'] : type === 'B' ? Ld.rhy.slice().reverse() : Ld.rhy);
    if (memo[type]) {                                                                    // second time through: the same tune, a little changed
      let m = memo[type].map(e => Object.assign({}, e));
      if (occ >= 2 && r() < .6) {
        const cut = nb - 2; m = m.filter(e => e.bar < cut).concat(phrase(cut, memo[type][0] ? notes.indexOf(memo[type][0].n) : 0, 'new', true));
      }
      if (occ >= 3 && type === 'B' && r() < .5) m = m.map(e => (e.n + 12 <= 100 ? Object.assign({}, e, { n: e.n + 12 }) : e));
      return m;
    }
    let out = [], first = null;
    for (let p = 0; p < nb / 2; p++) {
      const kind = p % 4;
      let ph;
      if (kind === 1 && first) ph = vary(first, p * 2);
      else if (kind === 3 && first) ph = vary(first, p * 2, true);
      else { ph = phrase(p * 2, null, 'new', p === nb / 2 - 1); if (kind === 0) first = ph; }
      out = out.concat(ph);
    }
    memo[type] = out;
    return out;

    function chordPcsAt(bar, step) { const seg = segAt(segsFor(list, bpc, bar), step); return new Set(chordPcs(tonic, seg.c)); }
    function phrase(bar0, startIdx, kind, ending) {
      const rA = pick(r, RHY[pick(r, bank)]), rB = pick(r, RHY[pick(r, bank)]);
      let idx = startIdx !== null && startIdx >= 0 ? startIdx : Math.floor(notes.length * (.35 + r() * .3));
      const out2 = [], dirBias = r() < .5 ? 1 : -1;
      const slots = rA.map(s => [0, s[0], s[1]]).concat(rB.map(s => [1, s[0], s[1]]));
      slots.forEach(([bi, step, len], si) => {
        if (si > 0 && step !== 0 && len < 6 && r() < Ld.rest) return;                    // a rest
        const strong = step % 8 === 0;
        if (si === 0 || strong) {
          const pcs = chordPcsAt(bar0 + bi, step);
          let best = idx, bd = 99;
          for (let j = Math.max(0, idx - 3); j <= Math.min(notes.length - 1, idx + 3); j++) if (pcs.has(notes[j] % 12) && Math.abs(j - idx) < bd) { bd = Math.abs(j - idx); best = j; }
          idx = best;
        } else {
          const bias = (si < slots.length / 2 ? dirBias : -dirBias) * .15;
          const d = weighted(r, [[0, .1], [1, .3 + bias], [-1, .3 - bias], [2, .11], [-2, .11], [3, .04], [-3, .04]]);
          idx = clamp(idx + d, 0, notes.length - 1);
        }
        if (idx > notes.length - 3) idx -= 1; if (idx < 2) idx += 1;
        out2.push({ bar: bar0 + bi, step, len, n: notes[idx], v: (Ld.vel || .6) * (strong ? 1 : .86) });
      });
      if (ending && out2.length) {                                                       // the tune comes home
        const lastE = out2[out2.length - 1];
        let best = 0, bd = 99; for (let j = 0; j < notes.length; j++) if (((notes[j] - tonic) % 12 + 12) % 12 === 0 && Math.abs(notes[j] - lastE.n) < bd) { bd = Math.abs(notes[j] - lastE.n); best = j; }
        lastE.n = notes[best]; lastE.len = Math.max(lastE.len, 16 - lastE.step - 2);
      }
      return out2;
    }
    function vary(src, bar0, ending) {
      const copy = src.map(e => Object.assign({}, e, { bar: e.bar + bar0 }));
      for (let i = copy.length - 1, c = 0; i >= 0 && c < 2; i--, c++) {
        const at = notes.indexOf(copy[i].n); if (at < 0) continue;
        copy[i].n = notes[clamp(at + pick(r, [-2, -1, 1, 2]), 0, notes.length - 1)];
      }
      if (ending && copy.length) {
        const lastE = copy[copy.length - 1];
        let best = 0, bd = 99; for (let j = 0; j < notes.length; j++) if (((notes[j] - tonic) % 12 + 12) % 12 === 0 && Math.abs(notes[j] - lastE.n) < bd) { bd = Math.abs(notes[j] - lastE.n); best = j; }
        lastE.n = notes[best]; lastE.len = Math.max(lastE.len, 16 - lastE.step - 2);
      }
      return copy;
    }
  }

  ev.sort((a, b) => a.b - b.b);
  return {
    title: opts.title || titleFor((seed ^ hashStr(genreId)) >>> 0), by: opts.by || '', genre: genreId, genreName: G.name, bpm, tonic, scale: scaleName,
    key: NOTE_NAMES[tonic] + (minorish ? ' minor' : ' major'), bars, lengthBeats: bars * 4, seed, events: ev
  };
}
