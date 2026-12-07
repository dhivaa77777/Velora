/* Velora - js/sound/songs.js: a few PUBLIC-DOMAIN pieces written out note by note (Beethoven's Ode to Joy and the opening of
   Für Elise), and three pieces "in the style of" Pachelbel, Satie and Beethoven, which the composer writes over the
   chord loops those composers made famous (they are new music, not copies). Nothing is downloaded: it is all notes. */
import { NOTE_NAMES } from './theory.js';

const LETTER = { C: 0, D: 2, E: 4, F: 5, G: 7, A: 9, B: 11 };
export function noteNum(s) { const m = /^([A-G])(#|b)?(-?\d)$/.exec(s); if (!m) throw new Error('note? ' + s); return 12 * (+m[3] + 1) + LETTER[m[1]] + (m[2] === '#' ? 1 : m[2] === 'b' ? -1 : 0); }

/** "E4:1 r:.5 C3+G3+E4:2" -> events from beat t0 (r = rest); returns the beat where it ends */
function seq(out, str, t0, inst, vel, extra) {
  let t = t0;
  for (const tok of str.trim().split(/\s+/)) {
    const [names, len] = tok.split(':'), d = +len;
    if (names !== 'r') for (const nm of names.split('+')) out.push({ b: t, d: d * .98, i: inst, n: noteNum(nm), v: vel, x: extra });
    t += d;
  }
  return t;
}

const ODE = [
  'E4:1 E4:1 F4:1 G4:1 G4:1 F4:1 E4:1 D4:1 C4:1 C4:1 D4:1 E4:1 E4:1.5 D4:.5 D4:2',
  'E4:1 E4:1 F4:1 G4:1 G4:1 F4:1 E4:1 D4:1 C4:1 C4:1 D4:1 E4:1 D4:1.5 C4:.5 C4:2',
  'D4:1 D4:1 E4:1 C4:1 D4:1 E4:.5 F4:.5 E4:1 C4:1 D4:1 E4:.5 F4:.5 E4:1 D4:1 C4:1 D4:1 G3:2',
  'E4:1 E4:1 F4:1 G4:1 G4:1 F4:1 E4:1 D4:1 C4:1 C4:1 D4:1 E4:1 D4:1.5 C4:.5 C4:2'
].join(' ');
const ODE_CHORDS = ['C', 'G', 'C', 'G', 'C', 'G', 'C', 'C', 'G', 'C', 'G', 'G', 'C', 'G', 'C', 'C'];
const TRIAD = { C: ['C3', 'G3', 'E4'], G: ['G2', 'D3', 'B3'] };

function ode(seed) {
  const ev = [];
  for (let pass = 0; pass < 2; pass++) {
    const t0 = pass * 64;
    seq(ev, ODE, t0, 'piano', pass ? .78 : .7);
    ODE_CHORDS.forEach((c, bar) => {
      const [r, f, t] = TRIAD[c];
      seq(ev, [r, f, t, f, r, f, t, f].map(n => n + ':.5').join(' '), t0 + bar * 4, 'piano', .42);
    });
    if (pass) ODE_CHORDS.forEach((c, bar) => { if (bar % 2 === 0) for (const n of TRIAD[c]) ev.push({ b: t0 + bar * 4, d: 7.8, i: 'strings', n: noteNum(n) - 12 + 12, v: .34, x: { a: .6 } }); });
  }
  seq(ev, 'C3+G3+E4+C5:6', 128, 'piano', .6);
  return { bpm: 100, tonic: 0, scale: 'major', bars: 33, lengthBeats: 134, events: ev };
}

const ELISE = {
  rh: ['E5:.25 D#5:.25 E5:.25 B4:.25 D5:.25 C5:.25', 'A4:.75 C4:.25 E4:.25 A4:.25', 'B4:.75 E4:.25 G#4:.25 B4:.25', 'C5:.75 E4:.25 E5:.25 D#5:.25',
    'E5:.25 D#5:.25 E5:.25 B4:.25 D5:.25 C5:.25', 'A4:.75 C4:.25 E4:.25 A4:.25', 'B4:.75 E4:.25 C5:.25 B4:.25', 'A4:1.5'],
  lh: ['r:1.5', 'A2:.5 E3:.5 A3:.5', 'E2:.5 E3:.5 G#3:.5', 'A2:.5 E3:.5 A3:.5', 'r:1.5', 'A2:.5 E3:.5 A3:.5', 'E2:.5 E3:.5 G#3:.5', 'A2:.5 E3:.5 A3:.5']
};
function elise(seed) {
  const ev = [];
  const vels = [.55, .66, .72, .5];
  let t = 0;
  for (let pass = 0; pass < 4; pass++) {
    seq(ev, 'E5:.25 D#5:.25', t, 'piano', vels[pass]);                                   // the pick-up
    t += .5;
    for (let m = 0; m < 8; m++) { seq(ev, ELISE.rh[m], t, 'piano', vels[pass]); seq(ev, ELISE.lh[m], t, 'piano', vels[pass] * .6); t += 1.5; }
    if (pass === 1 || pass === 2) ev.push({ b: t - 12.5, d: 12.4, i: 'strings', n: noteNum('A3'), v: .3, x: { a: .5 } }, { b: t - 12.5, d: 12.4, i: 'strings', n: noteNum('E4'), v: .26, x: { a: .5 } });
    t += pass === 3 ? 0 : .5;
  }
  seq(ev, 'A2+E3+A3+C4:5', t, 'piano', .5);
  return { bpm: 126, tonic: 9, scale: 'minor', bars: Math.ceil((t + 5) / 4), lengthBeats: t + 6, events: ev };
}

export const PIECES = [
  { id: 'ode', kind: 'notes', title: 'Ode to Joy', by: 'Beethoven (public domain)', make: ode },
  { id: 'elise', kind: 'notes', title: 'Für Elise (opening theme)', by: 'Beethoven (public domain)', make: elise },
  { id: 'canon', kind: 'style', title: 'Canon-style', by: 'in the style of Pachelbel', style: { tonic: 2, bpm: 72, prog: { scale: 'major', a: ['I', 'V', 'vi', 'iii', 'IV', 'I', 'IV', 'V'] } } },
  { id: 'gymno', kind: 'style', title: 'Gymnopédie-style', by: 'in the style of Satie', style: { tonic: 2, bpm: 60, prog: { scale: 'major', bpc: 2, a: ['IVmaj7', 'Imaj7', 'IVmaj7', 'Imaj7'] } } },
  { id: 'moon', kind: 'style', title: 'Moonlight-style', by: 'in the style of Beethoven', style: { tonic: 1, bpm: 58, prog: { scale: 'minor', a: ['i', 'bVII', 'bVI', 'iv'] } } }
];

export function buildPiece(P, seed) {
  const r = P.make(seed);
  r.events.sort((a, b) => a.b - b.b);
  return Object.assign({ title: P.title, by: P.by, genre: 'classic', genreName: 'Piano Classical', seed, key: NOTE_NAMES[r.tonic] + (r.scale === 'minor' ? ' minor' : ' major') }, r);
}
