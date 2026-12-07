/* Velora - js/sound/theory.js: the small amount of music theory the composer needs (scales, chords from Roman numerals,
   close voicings, a seeded random generator). Pure functions: no audio, no page - so it also runs in Node for the tests. */

export function hashStr(s) { let x = 2166136261; s = String(s); for (let i = 0; i < s.length; i++) x = Math.imul(x ^ s.charCodeAt(i), 16777619); return x >>> 0; }
export function rng(seed) {
  let a = seed >>> 0;
  return () => { a = (a + 0x6D2B79F5) >>> 0; let t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; };
}
export const pick = (r, a) => a[Math.floor(r() * a.length)];
export function weighted(r, pairs) { let t = 0; for (const p of pairs) t += p[1]; let x = r() * t; for (const p of pairs) { x -= p[1]; if (x <= 0) return p[0]; } return pairs[pairs.length - 1][0]; }
export const midiHz = n => 440 * Math.pow(2, (n - 69) / 12);
export const NOTE_NAMES = ['C', 'C♯', 'D', 'E♭', 'E', 'F', 'F♯', 'G', 'A♭', 'A', 'B♭', 'B'];

export const SCALES = {
  major: [0, 2, 4, 5, 7, 9, 11], minor: [0, 2, 3, 5, 7, 8, 10], dorian: [0, 2, 3, 5, 7, 9, 10], mixolydian: [0, 2, 4, 5, 7, 9, 10],
  lydian: [0, 2, 4, 6, 7, 9, 11], phrygian: [0, 1, 3, 5, 7, 8, 10], harmonic: [0, 2, 3, 5, 7, 8, 11],
  majpent: [0, 2, 4, 7, 9], minpent: [0, 3, 5, 7, 10], blues: [0, 3, 5, 6, 7, 10]
};

/** chord quality -> intervals above the root (semitones; 14 = the ninth, 21 = the thirteenth) */
export const QUAL = {
  '': [0, 4, 7], m: [0, 3, 7], '7': [0, 4, 7, 10], maj7: [0, 4, 7, 11], m7: [0, 3, 7, 10], m9: [0, 3, 7, 10, 14], maj9: [0, 4, 7, 11, 14],
  '9': [0, 4, 7, 10, 14], sus2: [0, 2, 7], sus4: [0, 5, 7], add9: [0, 4, 7, 14], madd9: [0, 3, 7, 14], dim: [0, 3, 6], m7b5: [0, 3, 6, 10],
  '6': [0, 4, 7, 9], m6: [0, 3, 7, 9], '13': [0, 4, 10, 14, 21], aug: [0, 4, 8]
};
const DEG = { i: 0, ii: 2, iii: 4, iv: 5, v: 7, vi: 9, vii: 11 };

/** "ii7", "bVImaj7", "V7", "i" ... -> { root: semitones above the key's tonic, q, ivl } */
export function parseChord(sym) {
  const m = /^([b#]?)(VII|VI|IV|V|III|II|I|vii|vi|iv|v|iii|ii|i)(.*)$/.exec(sym);
  if (!m) throw new Error('chord? ' + sym);
  const lower = m[2] === m[2].toLowerCase();
  let root = DEG[m[2].toLowerCase()] + (m[1] === 'b' ? -1 : m[1] === '#' ? 1 : 0);
  root = (root + 12) % 12;
  const suf = m[3];
  let q;
  if (lower) q = suf === '' ? 'm' : suf === '7' ? 'm7' : suf === '9' ? 'm9' : suf === '6' ? 'm6' : suf === 'add9' ? 'madd9' : suf === '7b5' ? 'm7b5' : suf === 'dim' ? 'dim' : suf === 'sus4' ? 'sus4' : 'm';
  else q = QUAL[suf] ? suf : '';
  return { sym, root, q, ivl: QUAL[q] };
}

/** the pitch class `pc` (0-11) placed in the octave nearest `centre` */
export function nearest(pc, centre) { let n = pc + 12 * Math.round((centre - pc) / 12); return n; }

/** a close voicing of the chord around `centre`: at most maxNotes, between lo and hi */
export function voice(tonic, chord, centre, lo, hi, maxNotes) {
  let ivl = chord.ivl.slice();
  while (ivl.length > (maxNotes || 4)) { const k = ivl.indexOf(7); ivl.splice(k >= 0 ? k : ivl.length - 1, 1); }
  const out = ivl.map(i => {
    let n = nearest((tonic + chord.root + i) % 12, centre);
    while (n < lo) n += 12; while (n > hi) n -= 12;
    return n;
  });
  return Array.from(new Set(out)).sort((a, b) => a - b);
}

/** the chord's root as a bass note: lowest placement not below lo */
export function bassRoot(tonic, chord, lo) { let n = (tonic + chord.root) % 12; while (n < lo) n += 12; return n; }

/** every note of the scale between lo and hi */
export function scaleNotes(tonic, scale, lo, hi) {
  const s = SCALES[scale], out = [];
  for (let n = lo; n <= hi; n++) if (s.indexOf(((n - tonic) % 12 + 12) % 12) >= 0) out.push(n);
  return out;
}
export function chordPcs(tonic, chord) { return chord.ivl.map(i => (tonic + chord.root + i) % 12); }
