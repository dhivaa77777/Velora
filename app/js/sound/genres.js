/* Velora - js/sound/genres.js: the sixteen genres. Each one is DATA for the composer (tempo, chord progressions, song form,
   drum / bass / chord / arpeggio / melody patterns, the instruments to use and the room they sit in).
   Pattern strings are 16 steps (one bar of sixteenth notes): x = hit, X = accent, o = soft ghost note, . = rest.
   Notes in `pat` lists are [step, which, length-in-steps, velocity] - which: r = root, 5 = fifth, 3 = third, o = octave,
   c = the whole chord. Layers (`lay`): d drums, b bass, k keys, p pad, a arpeggio, l lead melody. */

const F1 = [['I', 4], ['A', 8], ['B', 8], ['A', 8], ['B', 8], ['O', 4]];                              // short song
const F2 = [['I', 4], ['A', 8], ['B', 8], ['A', 8], ['B', 8], ['C', 8], ['B', 8], ['O', 4]];          // with a bridge
const F3 = [['I', 4], ['A', 8], ['A', 8], ['B', 8], ['C', 8], ['A', 8], ['O', 4]];

export const GENRES = {
  lofi: {
    name: 'Lo-fi Chill', blurb: 'Dusty drums, warm electric piano, vinyl crackle', bpm: [72, 86], swing: 0.34, human: 0.02, lag: { snare: .045, clap: .045, hat: .012 }, kit: 'lofi', form: [F1, F2],
    prog: [{ scale: 'major', a: ['Imaj7', 'vi7', 'ii7', 'V7'] }, { scale: 'major', a: ['IVmaj7', 'iii7', 'vi7', 'Imaj7'] }, { scale: 'major', a: ['ii7', 'V7', 'Imaj7', 'vi7'] },
      { scale: 'minor', a: ['i7', 'iv7', 'bVII', 'bIIImaj7'] }, { scale: 'minor', a: ['i7', 'bVImaj7', 'bIIImaj7', 'bVII'] }, { scale: 'dorian', a: ['i7', 'IV7', 'i7', 'bVII'] }],
    lay: { I: 'k', A: 'dbk', B: 'dbkl', C: 'kl', O: 'k' },
    drums: { I: {}, A: { kick: 'X.....o...x.....', snare: '....X.......X..o', hat: 'x.o.x.o.x.o.x.ox' }, B: { kick: 'X.....o..ox.....', snare: '....X.......X.o.', hat: 'x.o.x.o.x.o.x.ox', shaker: '..x...x...x...x.' } },
    bass: { inst: 'sub', pat: [[0, 'r', 6, .9], [7, '5', 2, .55], [10, 'r', 4, .8]] },
    keys: { inst: 'epiano', centre: 62, notes: 4, strum: .012, pat: [[0, 'c', 6, .7], [6, 'c', 2, .45], [8, 'c', 7, .62]] },
    lead: { inst: 'vibes', range: [64, 84], sc: 'pent', rhy: ['sparse', 'mid'], rest: .25, vel: .6 },
    mix: { drums: .9, bass: .9, keys: .85, lead: .6 },
    fx: { chorus: 0.18, rev: [1.7, .2], del: [.75, .3, .12], lp: 4600, sat: .5, tex: 'vinyl', duck: 0, gain: 0.51 }
  },
  synthwave: {
    name: 'Synthwave', blurb: 'Neon night drive: pulsing bass, big saws, gated snare', bpm: [98, 116], swing: 0, human: 0, kit: 'synth', form: [F2, F1],
    prog: [{ scale: 'minor', a: ['i', 'bVI', 'bIII', 'bVII'] }, { scale: 'minor', a: ['i', 'bVII', 'bVI', 'V'] }, { scale: 'minor', a: ['i', 'bIII', 'bVII', 'bVI'] }, { scale: 'major', a: ['I', 'V', 'vi', 'IV'] }],
    lay: { I: 'pa', A: 'dbpa', B: 'dbpal', C: 'pl', O: 'pa' },
    drums: { I: {}, A: { kick: 'X...x...X...x...', snare: '....X.......X...', hat: 'x.x.x.x.x.x.x.xo' }, B: { kick: 'X...x...X...x.x.', snare: '....X.......X...', hat: 'xoxoxoxoxoxoxoxo', ohat: '..............x.' } },
    bass: { inst: 'sawbass', pat: [[0, 'r', 2, .9], [2, 'r', 2, .7], [4, 'r', 2, .8], [6, 'o', 2, .7], [8, 'r', 2, .9], [10, 'r', 2, .7], [12, 'r', 2, .8], [14, 'o', 2, .7]] },
    pad: { inst: 'supersaw', centre: 60, notes: 4, a: .3, vel: .5 },
    arp: { inst: 'pluck', steps: 'xxxxxxxxxxxxxxxx', seq: [0, 1, 2, 3, 2, 1, 2, 3], vel: .5, up: 12 },
    lead: { inst: 'lead', range: [66, 90], sc: 'full', rhy: ['mid', 'syn'], rest: .15, vel: .7 },
    mix: { drums: .95, bass: .8, pad: .5, arp: .5, lead: .7 },
    fx: { chorus: 0.55, gate: 1, rev: [2.8, .3], del: [.75, .4, .25], lp: 14000, sat: .35, tex: null, duck: .15, gain: 0.55 }
  },
  ambient: {
    name: 'Ambient Drift', blurb: 'Slow shimmering pads, soft bells and a big quiet room', bpm: [54, 66], swing: 0, human: .03, kit: 'soft', bpc: 2, form: [F1, F3],
    prog: [{ scale: 'major', a: ['Imaj7', 'IVmaj7', 'vi7', 'IVmaj7'] }, { scale: 'lydian', a: ['Imaj7', 'II', 'Imaj7', 'vi7'] }, { scale: 'minor', a: ['i7', 'bVImaj7', 'bIIImaj7', 'bVII'] }, { scale: 'dorian', a: ['i7', 'IV7', 'i7', 'bVII'] }],
    lay: { I: 'p', A: 'pkab', B: 'pkalb', C: 'pl', O: 'p' },
    drums: {}, pad: { inst: 'pad', centre: 57, notes: 4, a: 1.8, vel: .6 },
    keys: { inst: 'piano', centre: 64, notes: 3, pat: [[0, 'c', 30, .35]], slow: true },
    arp: { inst: 'bell', steps: 'x...............', seq: [3, 2, 1, 3, 0, 2], vel: .3, up: 12 },
    lead: { inst: 'bell', range: [72, 96], sc: 'pent', rhy: ['long', 'sparse'], rest: .45, vel: .45 },
    bass: { inst: 'sub', pat: [[0, 'r', 16, .5]], lo: 33 },
    mix: { bass: .6, keys: .5, pad: .7, arp: .5, lead: .5 },
    fx: { chorus: 0.4, rev: [6, .45], del: [.75, .5, .3], lp: 7000, sat: .1, tex: 'air', duck: 0, gain: 1.17 }
  },
  house: {
    name: 'Deep House', blurb: 'Four on the floor, off-beat bass, chord stabs, pumping pads', bpm: [120, 124], swing: .08, human: .004, kit: 'house', form: [F2, F1],
    prog: [{ scale: 'minor', a: ['i9', 'iv9', 'bVII', 'bIII'] }, { scale: 'minor', a: ['i7', 'bVI', 'bIII', 'bVII'] }, { scale: 'major', a: ['Imaj7', 'ii7', 'iii7', 'IVmaj7'] }, { scale: 'dorian', a: ['i7', 'IV', 'i7', 'bVII'] }],
    lay: { I: 'dk', A: 'dbk', B: 'dbkpl', C: 'pkl', O: 'dk' },
    drums: { I: { kick: 'x...x...x...x...', hat: '..x...x...x...x.' }, A: { kick: 'X...X...X...X...', clap: '....x.......x...', hat: '..x...x...x...x.', ohat: '..x...x...x...x.', shaker: 'xxxxxxxxxxxxxxxx' }, B: { kick: 'X...X...X...X...', clap: '....X.......X...', hat: 'x.x.x.x.x.x.x.x.', ohat: '..x...x...x...x.', shaker: 'xoxoxoxoxoxoxoxo' } },
    bass: { inst: 'sawbass', pat: [[2, 'r', 2, .9], [6, 'r', 2, .85], [10, 'r', 2, .9], [14, '5', 2, .8]] },
    keys: { inst: 'pluck', centre: 64, notes: 4, pat: [[0, 'c', 2, .8], [3, 'c', 2, .65], [6, 'c', 2, .7], [10, 'c', 2, .8], [13, 'c', 2, .6]] },
    pad: { inst: 'supersaw', centre: 58, notes: 3, a: .4, vel: .4 },
    lead: { inst: 'bell', range: [69, 93], sc: 'pent', rhy: ['syn', 'sparse'], rest: .35, vel: .55 },
    mix: { drums: 1, bass: .85, keys: .6, pad: .5, lead: .55 },
    fx: { chorus: 0.22, rev: [1.1, .16], del: [.75, .3, .16], lp: 16000, sat: .3, tex: null, duck: .5, gain: 0.42 }
  },
  pop: {
    name: 'Idol Pop', blurb: 'Bright hooks, snappy drums, wide synths - a dance-pop chorus', bpm: [100, 126], swing: 0, human: .004, kit: 'pop', form: [F2, F1],
    prog: [{ scale: 'major', a: ['I', 'V', 'vi', 'IV'] }, { scale: 'major', a: ['vi', 'IV', 'I', 'V'] }, { scale: 'major', a: ['I', 'vi', 'IV', 'V'] }, { scale: 'minor', a: ['i', 'bVI', 'bIII', 'bVII'] }, { scale: 'minor', a: ['i', 'bVII', 'bVI', 'bVII'] }],
    lay: { I: 'ka', A: 'dbka', B: 'dbkpal', C: 'pkl', O: 'k' },
    drums: { I: {}, A: { kick: 'X.....x...x.....', snare: '....X.......X...', hat: 'x.x.x.x.x.x.x.xx' }, B: { kick: 'X...x...X...x...', clap: '....X.......X...', snare: '....x.......x...', hat: 'xxxxxxxxxxxxxxxx', ohat: '..............x.' } },
    bass: { inst: 'sub', pat: [[0, 'r', 3, .95], [3, 'r', 1, .7], [6, 'r', 2, .8], [8, '5', 3, .85], [12, 'r', 3, .8]] },
    keys: { inst: 'piano', centre: 62, notes: 4, pat: [[0, 'c', 4, .75], [4, 'c', 3, .55], [8, 'c', 4, .7], [12, 'c', 3, .55]] },
    pad: { inst: 'supersaw', centre: 61, notes: 3, a: .12, vel: .42 },
    arp: { inst: 'pluck', steps: 'x.x.x.x.x.x.x.x.', seq: [0, 2, 1, 3], vel: .42, up: 12 },
    lead: { inst: 'lead', range: [67, 91], sc: 'full', rhy: ['mid', 'syn', 'dense'], rest: .12, vel: .72 },
    mix: { drums: .95, bass: .85, keys: .7, pad: .45, arp: .45, lead: .72 },
    fx: { chorus: 0.28, rev: [1.5, .2], del: [.5, .25, .14], lp: 15000, sat: .4, tex: null, duck: .25, gain: 0.52 }
  },
  folk: {
    name: 'Acoustic Folk', blurb: 'Fingerpicked guitar, upright bass, a whistle-like flute', bpm: [84, 104], swing: .1, human: .02, kit: 'acoustic', form: [F2, F3],
    prog: [{ scale: 'major', a: ['I', 'V', 'vi', 'IV', 'I', 'IV', 'V', 'I'] }, { scale: 'major', a: ['I', 'vi', 'IV', 'V'] }, { scale: 'major', a: ['I', 'IV', 'I', 'V'] }, { scale: 'dorian', a: ['i', 'IV', 'bVII', 'i'] }, { scale: 'minor', a: ['i', 'bVII', 'bVI', 'bVII'] }],
    lay: { I: 'a', A: 'dbka', B: 'dbkal', C: 'kl', O: 'a' },
    drums: { I: {}, A: { kick: 'x.......x.......', rim: '....o.......o...', shaker: 'x.x.x.x.x.x.x.x.' }, B: { kick: 'x.......x.x.....', rim: '....x.......x...', shaker: 'xoxoxoxoxoxoxoxo' } },
    bass: { inst: 'upright', pat: [[0, 'r', 6, .8], [8, '5', 6, .7]] },
    keys: { inst: 'guitar', centre: 56, notes: 4, strum: .022, pat: [[0, 'c', 8, .65], [8, 'c', 6, .5]] },
    arp: { inst: 'guitar', steps: 'x.x.x.x.x.x.x.x.', seq: [0, 2, 1, 3, 2, 1], vel: .48, up: 12 },
    lead: { inst: 'flute', range: [67, 88], sc: 'pent', rhy: ['mid', 'sparse'], rest: .2, vel: .6 },
    mix: { drums: .6, bass: .8, keys: .75, arp: .6, lead: .65 },
    fx: { chorus: 0.08, rev: [1.3, .2], del: [.5, .2, .1], lp: 12000, sat: .15, tex: null, duck: 0, gain: 1.24 }
  },
  jazz: {
    name: 'Jazz Lounge', blurb: 'Swinging ride, walking bass, piano comping, a vibraphone head', bpm: [100, 132], swing: .62, human: .025, kit: 'jazz', form: [F3, F2],
    prog: [{ scale: 'major', a: ['ii7', 'V7', 'Imaj7', 'vi7'] }, { scale: 'major', bpc: .5, a: ['ii7', 'V7', 'iii7', 'VI7', 'ii7', 'V7', 'Imaj7', 'Imaj7'] }, { scale: 'minor', a: ['ii7b5', 'V7', 'i7', 'i7'] }, { scale: 'major', a: ['Imaj7', 'vi7', 'ii7', 'V7'] }],
    lay: { I: 'bk', A: 'dbkl', B: 'dbkl', C: 'dbkl', O: 'bk' },
    drums: { I: {}, A: { ride: 'x..xx..xx..xx..x', hat: '....x.......x...', kick: 'o...o...o...o...', snare: '.......o..o.....' }, B: { ride: 'x..xx..xx..xx..x', hat: '....x.......x...', kick: 'o...o...o.o.o...', snare: '..o....o..o..o..' } },
    bass: { inst: 'upright', pat: 'walk' },
    keys: { inst: 'piano', centre: 60, notes: 4, strum: .01, pat: [[0, 'c', 3, .6], [6, 'c', 2, .5], [11, 'c', 3, .55]] },
    lead: { inst: 'vibes', range: [64, 86], sc: 'blues', rhy: ['syn', 'mid'], rest: .22, vel: .62 },
    mix: { drums: .75, bass: .9, keys: .75, lead: .65 },
    fx: { chorus: 0.12, rev: [1.5, .2], del: [.75, .22, .1], lp: 9500, sat: .2, tex: 'tape', duck: 0, gain: 0.93 }
  },
  cinematic: {
    name: 'Cinematic', blurb: 'Rising strings, a piano motif, deep drums and a big hall', bpm: [58, 74], swing: 0, human: .02, kit: 'epic', bpc: 2, form: [F2, F3],
    prog: [{ scale: 'minor', a: ['i', 'bVI', 'bIII', 'bVII'] }, { scale: 'minor', a: ['i', 'iv', 'bVI', 'V'] }, { scale: 'minor', a: ['i', 'bVII', 'bVI', 'bVII'] }, { scale: 'minor', a: ['i', 'bIII', 'iv', 'i'] }],
    lay: { I: 'pa', A: 'pkab', B: 'dpkabl', C: 'pl', O: 'p' },
    drums: { I: {}, A: {}, B: { kick: 'X...............', tom: '..........x.x...', crash: 'X...............' } },
    bass: { inst: 'sub', pat: [[0, 'r', 16, .8]], lo: 31 },
    pad: { inst: 'strings', centre: 58, notes: 4, a: .7, vel: .6 },
    keys: { inst: 'piano', centre: 62, notes: 3, pat: [[0, 'c', 14, .4]], slow: true },
    arp: { inst: 'piano', steps: 'x.x.x.x.x.x.x.x.', seq: [0, 1, 2, 1, 3, 2, 1, 2], vel: .4, up: 12 },
    lead: { inst: 'strings', range: [57, 81], sc: 'full', rhy: ['long', 'sparse'], rest: .2, vel: .6 },
    mix: { drums: .85, bass: .7, keys: .6, pad: .7, arp: .5, lead: .6 },
    fx: { chorus: 0.2, rev: [4.2, .35], del: [.75, .2, .1], lp: 12000, sat: .2, tex: null, duck: 0, gain: 0.84 }
  },
  classic: {
    name: 'Piano Classical', blurb: 'Solo piano: flowing arpeggios under a singing melody (and a few public-domain pieces)', bpm: [66, 92], swing: 0, human: .03, kit: 'soft', form: [F3, F1],
    prog: [{ scale: 'major', a: ['I', 'V', 'vi', 'iii', 'IV', 'I', 'IV', 'V'] }, { scale: 'minor', a: ['i', 'bIII', 'bVII', 'iv', 'bVI', 'bIII', 'iv', 'V'] }, { scale: 'major', a: ['I', 'IV', 'V', 'I'] }, { scale: 'minor', a: ['i', 'iv', 'V', 'i'] }],
    lay: { I: 'a', A: 'al', B: 'al', C: 'al', O: 'a' },
    drums: {}, arp: { inst: 'piano', steps: 'x.x.x.x.x.x.x.x.', seq: [0, 2, 1, 2], vel: .42, low: true },
    lead: { inst: 'piano', range: [64, 88], sc: 'full', rhy: ['mid', 'long', 'sparse'], rest: .1, vel: .62 },
    mix: { arp: .75, lead: .8 }, pieces: true,
    fx: { chorus: 0.06, rev: [2.4, .24], del: [.75, .1, .05], lp: 11000, sat: .1, tex: null, duck: 0, gain: 2.14 }
  },
  bossa: {
    name: 'Bossa Nova', blurb: 'Nylon guitar, rim-click clave, a gentle sway', bpm: [100, 120], swing: .12, human: .02, kit: 'bossa', form: [F2, F3],
    prog: [{ scale: 'major', a: ['Imaj7', 'ii7', 'iii7', 'IVmaj7'] }, { scale: 'major', a: ['ii7', 'V7', 'Imaj7', 'vi7'] }, { scale: 'minor', a: ['i7', 'ii7b5', 'V7', 'i7'] }],
    lay: { I: 'k', A: 'dbkl', B: 'dbkl', C: 'dbkl', O: 'k' },
    drums: { I: {}, A: { rim: 'x..x..x...x..x..', shaker: 'xoxoxoxoxoxoxoxo', kick: 'x.....x.x.....x.' }, B: { rim: 'x..x..x...x..x..', shaker: 'xoxoxoxoxoxoxoxo', kick: 'x.....x.x.....x.', hat: '....o.......o...' } },
    bass: { inst: 'upright', pat: [[0, 'r', 6, .8], [6, '5', 2, .65], [8, 'r', 6, .75], [14, '5', 2, .6]] },
    keys: { inst: 'nylon', centre: 60, notes: 4, strum: .014, pat: [[0, 'c', 3, .65], [3, 'c', 2, .5], [6, 'c', 3, .6], [10, 'c', 2, .5], [13, 'c', 2, .5]] },
    lead: { inst: 'flute', range: [67, 88], sc: 'full', rhy: ['syn', 'mid'], rest: .25, vel: .6 },
    mix: { drums: .7, bass: .8, keys: .8, lead: .65 },
    fx: { chorus: 0.1, rev: [1.2, .18], del: [.75, .18, .08], lp: 11000, sat: .12, tex: null, duck: 0, gain: 0.98 }
  },
  trap: {
    name: 'Trap Soul', blurb: 'Half-time snare, rolling hats, gliding 808 and music-box bells', bpm: [64, 74], swing: 0, human: 0, kit: 'trap', form: [F1, F2],
    prog: [{ scale: 'minor', a: ['i', 'bVI', 'bIII', 'bVII'] }, { scale: 'minor', a: ['i', 'iv', 'bVI', 'V'] }, { scale: 'minor', a: ['i', 'bVII', 'i', 'bVI'] }],
    lay: { I: 'pa', A: 'dbpa', B: 'dbpal', C: 'pl', O: 'pa' },
    drums: { I: {}, A: { kick: 'X.....o...x.....', snare: '........X.......', hat: 'XoxoXoxoXoxoXoxo' }, B: { kick: 'X.....o...x...x.', snare: '........X.......', clap: '........x.......', hat: 'XoxoXoxoXoxoXxxx' } },
    bass: { inst: 'bass808', pat: [[0, 'r', 10, 1], [10, '5', 4, .9]], slide: true, lo: 31 },
    pad: { inst: 'pad', centre: 57, notes: 3, a: 1, vel: .5 },
    arp: { inst: 'bell', steps: 'x...x...x...x...', seq: [3, 2, 1, 2, 0, 1], vel: .4, up: 12 },
    lead: { inst: 'bell', range: [72, 96], sc: 'minpent', rhy: ['sparse', 'mid'], rest: .3, vel: .5 },
    mix: { drums: .95, bass: .95, pad: .55, arp: .45, lead: .55 },
    fx: { chorus: 0.2, rev: [2.2, .25], del: [.75, .3, .2], lp: 9000, sat: .55, tex: null, duck: .2, gain: 0.52 }
  },
  dnb: {
    name: 'Liquid D&B', blurb: 'Fast breakbeat, rolling sub, lush pads and piano stabs', bpm: [168, 174], swing: 0, human: .003, kit: 'dnb', form: [F2, F1],
    prog: [{ scale: 'minor', a: ['i7', 'bVImaj7', 'bIIImaj7', 'bVII'] }, { scale: 'major', a: ['Imaj7', 'iii7', 'vi7', 'IVmaj7'] }, { scale: 'minor', a: ['i7', 'iv7', 'bVII', 'bIIImaj7'] }],
    lay: { I: 'pk', A: 'dbpk', B: 'dbpkl', C: 'pkl', O: 'pk' },
    drums: { I: {}, A: { kick: 'X.........x.....', snare: '....X.......X...', hat: 'x.x.x.x.x.x.x.xo' }, B: { kick: 'X.........x..o..', snare: '....X.......X.o.', hat: 'xoxoxoxoxoxoxoxo', ohat: '......x.......x.' } },
    bass: { inst: 'reese', pat: [[0, 'r', 8, .85], [8, 'r', 4, .8], [12, 'o', 4, .7]], lo: 34 },
    keys: { inst: 'epiano', centre: 64, notes: 4, strum: 0, pat: [[0, 'c', 2, .6], [3, 'c', 2, .5], [8, 'c', 2, .55], [11, 'c', 2, .5]] },
    pad: { inst: 'strings', centre: 60, notes: 4, a: .5, vel: .5 },
    lead: { inst: 'bell', range: [72, 96], sc: 'pent', rhy: ['syn', 'sparse'], rest: .35, vel: .5 },
    mix: { drums: .9, bass: .8, keys: .55, pad: .55, lead: .5 },
    fx: { chorus: 0.2, rev: [2, .24], del: [.75, .3, .15], lp: 15000, sat: .35, tex: null, duck: .25, gain: 0.55 }
  },
  dub: {
    name: 'Sunny Dub', blurb: 'One-drop drums, off-beat skank, deep bass and echoing delays', bpm: [68, 80], swing: .08, human: .02, kit: 'dub', form: [F3, F1],
    prog: [{ scale: 'major', a: ['I', 'IV', 'V', 'IV'] }, { scale: 'minor', a: ['i', 'bVII', 'bVI', 'bVII'] }, { scale: 'major', a: ['I', 'vi', 'IV', 'V'] }, { scale: 'minor', a: ['i', 'iv', 'i', 'V'] }],
    lay: { I: 'dbk', A: 'dbk', B: 'dbkl', C: 'dbkl', O: 'bk' },
    drums: { I: { kick: '........x.......', rim: '........x.......', hat: 'x.x.x.x.x.x.x.x.' }, A: { kick: '........X.......', rim: '........X.......', hat: 'x.x.x.x.x.x.x.x.' }, B: { kick: '........X.......', snare: '........X.......', rim: '....o.......o...', hat: 'xoxoxoxoxoxoxoxo' } },
    bass: { inst: 'sub', pat: [[0, 'r', 4, .95], [6, '5', 2, .8], [8, 'r', 4, .9], [14, '5', 2, .8]], lo: 33 },
    keys: { inst: 'epiano', centre: 62, notes: 3, strum: 0, pat: [[2, 'c', 1, .7], [6, 'c', 1, .7], [10, 'c', 1, .7], [14, 'c', 1, .7]] },
    lead: { inst: 'flute', range: [64, 86], sc: 'pent', rhy: ['sparse', 'mid'], rest: .3, vel: .55 },
    mix: { drums: .75, bass: 1, keys: .8, lead: .6 },
    fx: { chorus: 0.25, rev: [1, .2], del: [.75, .5, .35], lp: 9000, sat: .3, tex: 'tape', duck: 0, gain: 0.5 }
  },
  dream: {
    name: 'Dream Pop', blurb: 'Shimmering guitars, vocal-like synths, endless reverb', bpm: [86, 100], swing: 0, human: .02, kit: 'soft', form: [F1, F2],
    prog: [{ scale: 'major', a: ['Imaj7', 'iii7', 'IVmaj7', 'V'] }, { scale: 'major', a: ['vi7', 'IVmaj7', 'Imaj7', 'V'] }, { scale: 'minor', a: ['i', 'bIII', 'bVII', 'IV'] }, { scale: 'lydian', a: ['I', 'II', 'vi', 'I'] }],
    lay: { I: 'pa', A: 'dbpa', B: 'dbpal', C: 'pal', O: 'pa' },
    drums: { I: {}, A: { kick: 'X.......x.x.....', snare: '....x.......x...', hat: 'x.x.x.x.x.x.x.x.' }, B: { kick: 'X.....x.x.x.....', snare: '....X.......X...', hat: 'xxxxxxxxxxxxxxxx' } },
    bass: { inst: 'sub', pat: [[0, 'r', 2, .8], [2, 'r', 2, .6], [4, 'r', 2, .7], [6, 'r', 2, .6], [8, 'r', 2, .8], [10, 'r', 2, .6], [12, 'r', 2, .7], [14, 'r', 2, .6]] },
    pad: { inst: 'choir', centre: 62, notes: 3, a: .9, vel: .5 },
    arp: { inst: 'guitar', steps: 'x.x.x.x.x.x.x.x.', seq: [0, 1, 2, 3, 2, 1, 2, 3], vel: .45, up: 12 },
    lead: { inst: 'choir', range: [64, 86], sc: 'pent', rhy: ['long', 'sparse'], rest: .3, vel: .5 },
    mix: { drums: .7, bass: .75, pad: .6, arp: .6, lead: .5 },
    fx: { chorus: 0.6, rev: [3.6, .4], del: [.75, .45, .3], lp: 10000, sat: .25, tex: null, duck: 0, gain: 0.66 }
  },
  chip: {
    name: 'Chiptune', blurb: 'Square-wave leads, triangle bass and arcade drums', bpm: [128, 148], swing: 0, human: 0, kit: 'chip', form: [F1, F2],
    prog: [{ scale: 'major', a: ['I', 'V', 'vi', 'IV'] }, { scale: 'major', a: ['I', 'bVII', 'IV', 'I'] }, { scale: 'minor', a: ['i', 'bVI', 'bVII', 'i'] }, { scale: 'minor', a: ['i', 'iv', 'bVI', 'V'] }],
    lay: { I: 'ba', A: 'dba', B: 'dbal', C: 'bl', O: 'ba' },
    drums: { I: {}, A: { kick: 'X...x...X...x...', snare: '....X.......X...', hat: 'x.x.x.x.x.x.x.x.' }, B: { kick: 'X...x...X...x.x.', snare: '....X.......X..x', hat: 'xxxxxxxxxxxxxxxx' } },
    bass: { inst: 'tribass', pat: [[0, 'r', 2, .9], [2, 'o', 2, .8], [4, 'r', 2, .9], [6, 'o', 2, .8], [8, 'r', 2, .9], [10, 'o', 2, .8], [12, '5', 2, .85], [14, 'o', 2, .8]] },
    arp: { inst: 'chip', steps: 'xxxxxxxxxxxxxxxx', seq: [0, 1, 2, 3, 2, 1], vel: .42, up: 12 },
    lead: { inst: 'pulse', range: [72, 96], sc: 'full', rhy: ['mid', 'dense', 'syn'], rest: .1, vel: .6 },
    mix: { drums: .75, bass: .8, arp: .5, lead: .6 },
    fx: { chorus: 0, rev: [.5, .05], del: [.375, .2, .1], lp: 16000, sat: .1, tex: null, duck: 0, gain: 0.79 }
  },
  latin: {
    name: 'Latin Pop', blurb: 'Dembow groove, plucked guitar stabs and a warm 808', bpm: [88, 98], swing: 0, human: .006, kit: 'latin', form: [F2, F1],
    prog: [{ scale: 'harmonic', a: ['i', 'bVII', 'bVI', 'V'] }, { scale: 'minor', a: ['i', 'iv', 'V', 'i'] }, { scale: 'minor', a: ['i', 'bVI', 'bIII', 'bVII'] }, { scale: 'major', a: ['I', 'V', 'vi', 'IV'] }],
    lay: { I: 'ka', A: 'dbk', B: 'dbkal', C: 'kl', O: 'k' },
    drums: { I: {}, A: { kick: 'X...X...X...X...', rim: '...x..x....x..x.', hat: 'x.x.x.x.x.x.x.x.' }, B: { kick: 'X...X...X...X...', snare: '...x..x....x..x.', hat: 'xxxxxxxxxxxxxxxx', shaker: 'x.x.x.x.x.x.x.x.' } },
    bass: { inst: 'bass808', pat: [[0, 'r', 6, 1], [6, 'r', 4, .85], [10, '5', 6, .8]], lo: 32 },
    keys: { inst: 'nylon', centre: 62, notes: 4, strum: .01, pat: [[0, 'c', 3, .7], [3, 'c', 2, .55], [6, 'c', 3, .65], [10, 'c', 2, .55], [13, 'c', 2, .5]] },
    arp: { inst: 'pluck', steps: '..x...x...x...x.', seq: [2, 3, 1, 2], vel: .42, up: 12 },
    lead: { inst: 'pluck', range: [67, 91], sc: 'full', rhy: ['syn', 'mid'], rest: .2, vel: .65 },
    mix: { drums: .9, bass: .9, keys: .75, arp: .45, lead: .65 },
    fx: { chorus: 0.12, rev: [1.4, .2], del: [.75, .3, .15], lp: 14000, sat: .4, tex: null, duck: .2, gain: 0.53 }
  }
};

export const GENRE_IDS = Object.keys(GENRES);

/** the order the genres are dealt out to people, so neighbours rarely share a genre */
export const DEAL = ['pop', 'lofi', 'synthwave', 'bossa', 'dream', 'house', 'folk', 'cinematic', 'latin', 'jazz', 'trap', 'classic', 'dnb', 'ambient', 'chip', 'dub'];

/** which genres each part of Velora plays (the visitor's own choice, if any, replaces these) */
export const GROUPS = {
  ambient: ['ambient', 'lofi', 'dream', 'cinematic'],
  gallery: ['pop', 'lofi', 'bossa', 'folk', 'dream'],
  swipe: ['pop', 'house', 'latin', 'synthwave'],
  feed: ['lofi', 'trap', 'dub', 'jazz'],
  canvas: ['ambient', 'dream', 'cinematic', 'lofi'],
  orbit: ['ambient', 'dream', 'synthwave', 'cinematic'],
  wall: ['house', 'dnb', 'chip', 'synthwave'],
  timeline: ['classic', 'cinematic', 'folk', 'jazz'],
  favs: ['bossa', 'pop', 'dream', 'jazz'],
  reel: ['cinematic', 'pop', 'dream', 'synthwave']
};
