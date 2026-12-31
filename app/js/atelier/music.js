/* Velora - js/atelier/music.js (7.3.0, owner): ATELIER'S OWN MUSIC. Every paint style has its own kind of music and every picture
   its own tune in that kind. It is composed and played by this file alone: no recordings, no downloads, and nothing to do with the
   gallery, Muse or your songs. A piece is written for the exact length of a drawing: quiet while the pencil works, fuller when the
   colour arrives, and it comes home to its own chord as the picture is finished.
   The same picture in the same style always gets the same tune. */

const MAJOR = [0, 2, 4, 5, 7, 9, 11], MINOR = [0, 2, 3, 5, 7, 8, 10], DORIAN = [0, 2, 3, 5, 7, 9, 10], LYDIAN = [0, 2, 4, 6, 7, 9, 11];

/* (the names shown on screen are in styles.js)
   bpm · beats in a bar · scale · chord rows to choose from (steps of the scale) · who plays what */
export const GENRES = {
  natural: { bpm: 70, beats: 4, scale: MAJOR, rows: [[0, 4, 5, 3], [0, 5, 3, 4], [0, 2, 3, 4], [5, 3, 0, 4]], lead: 'piano', bed: 'soft', figure: 'broken', room: .34 },
  oil: { bpm: 112, beats: 3, scale: MINOR, rows: [[0, 3, 4, 0], [0, 5, 3, 4], [0, 6, 5, 4], [0, 3, 6, 2]], lead: 'violin', bed: 'strings', figure: 'waltz', room: .32 },
  water: { bpm: 58, beats: 4, scale: LYDIAN, rows: [[0, 1, 0, 4], [0, 4, 1, 0], [0, 2, 1, 4]], lead: 'glass', bed: 'pad', figure: 'drops', room: .55 },
  pastel: { bpm: 76, beats: 4, scale: DORIAN, rows: [[0, 3, 0, 3], [1, 4, 0, 5], [0, 6, 3, 4]], lead: 'keys', bed: 'keys', figure: 'beat', room: .22 },
  impression: { bpm: 80, beats: 4, scale: MAJOR, rows: [[0, 2, 3, 1], [3, 0, 1, 4], [0, 5, 1, 3]], lead: 'flute', bed: 'pad', figure: 'harp', room: .46 },
  pencil: { bpm: 84, beats: 4, scale: MINOR, rows: [[0, 5, 2, 6], [0, 3, 5, 4], [0, 6, 5, 6]], lead: 'guitar', bed: 'none', figure: 'pick', room: .2 },
  charcoal: { bpm: 66, beats: 4, scale: MINOR, rows: [[0, 2, 5, 3], [0, 4, 2, 5], [0, 6, 2, 3]], lead: 'guitar', bed: 'none', figure: 'pick', room: .28 },
  sumi: { bpm: 54, beats: 4, scale: LYDIAN, rows: [[0, 4, 1, 0], [0, 2, 4, 1], [0, 1, 0, 4]], lead: 'glass', bed: 'pad', figure: 'drops', room: .6 }
};
export const genreOf = style => GENRES[style] || GENRES.natural;

const hz = m => 440 * Math.pow(2, (m - 69) / 12);
function rng(seed) { let a = seed >>> 0; return () => { a = (a + 0x6d2b79f5) >>> 0; let t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }

/** The instruments, made of plain oscillators and noise on one audio context. */
function band(ctx, out, send, rand) {
  const noise = ctx.createBuffer(1, ctx.sampleRate, ctx.sampleRate);
  { const d = noise.getChannelData(0); for (let i = 0; i < d.length; i++) d[i] = rand() * 2 - 1; }
  const live = [];                                                             // voices still sounding
  const voice = (t, peak, attack, hold, release, pan = 0, wet = 1) => {       // a volume shape; everything plays into one of these
    const g = ctx.createGain(), p = ctx.createStereoPanner(), s = ctx.createGain();
    p.pan.value = pan; s.gain.value = wet;
    g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(peak, t + attack);
    g.gain.setTargetAtTime(peak * hold, t + attack, .25);
    g.gain.setTargetAtTime(0, t + attack + release[0], release[1]);
    g.connect(p); p.connect(out); p.connect(s); s.connect(send);
    live.push({ until: t + attack + release[0] + release[1] * 9, ends: [g, p, s] });
    return g;
  };
  const osc = (t, end, type, f, to, gain = 1, detune = 0) => {
    const o = ctx.createOscillator(), g = ctx.createGain();
    o.type = type; o.frequency.value = f; o.detune.value = detune; g.gain.value = gain;
    o.connect(g); g.connect(to); o.start(t); o.stop(end);
    return o;
  };
  const low = (to, f, q = .5) => { const n = ctx.createBiquadFilter(); n.type = 'lowpass'; n.frequency.value = f; n.Q.value = q; n.connect(to); return n; };
  const wobble = (t, end, params, rate, depth, after = .25) => {              // vibrato that comes in after the note has started
    const o = ctx.createOscillator(), g = ctx.createGain();
    o.frequency.value = rate; g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(depth, t + after);
    o.connect(g); for (const p of params) g.connect(p); o.start(t); o.stop(end);
  };
  const strings = new Map();                                                  // a plucked string (Karplus-Strong), one per note
  const string = (m, soft) => {
    const key = m + (soft ? 's' : '');
    if (strings.has(key)) return strings.get(key);
    const rate = ctx.sampleRate, n = Math.max(2, Math.round(rate / hz(m))), buf = ctx.createBuffer(1, rate * 2.4 | 0, rate), d = buf.getChannelData(0), line = new Float32Array(n);
    let last = 0;
    for (let i = 0; i < n; i++) { last += ((rand() * 2 - 1) - last) * (soft ? .35 : .65); line[i] = last; }
    for (let i = 0, k = 0; i < d.length; i++, k = (k + 1) % n) { d[i] = line[k]; line[k] = (line[k] + line[(k + 1) % n]) * .5 * .9965; }
    strings.set(key, buf);
    return buf;
  };
  const hiss = (t, dur, type, f, peak, decay, pan = 0) => {
    const s = ctx.createBufferSource(), flt = ctx.createBiquadFilter(), g = voice(t, peak, .002, 0, [decay, decay * .5], pan, .5);
    s.buffer = noise; s.loop = true; flt.type = type; flt.frequency.value = f; s.connect(flt); flt.connect(g); s.start(t); s.stop(t + dur);
  };
  return {
    /** Takes down what has died away, so only sounding notes cost anything. */
    sweep(now) { for (let i = live.length - 1; i >= 0; i--) if (live[i].until < now) { for (const n of live[i].ends) n.disconnect(); live.splice(i, 1); } },
    piano(t, m, dur, v, pan) {
      const end = t + dur + 1.6, g = voice(t, v * .5, .006, .35, [dur, .45], pan), f = low(g, Math.min(9000, hz(m) * 7));
      osc(t, end, 'triangle', hz(m), f, .8); osc(t, end, 'sine', hz(m) * 2.001, f, .28); osc(t, end, 'sine', hz(m) * 3.004, f, .1); osc(t, end, 'sine', hz(m), f, .4, 3);
    },
    violin(t, m, dur, v, pan) {
      const end = t + dur + .9, g = voice(t, v * .2, .09, .85, [dur, .16], pan), f = low(g, Math.min(5200, hz(m) * 5), .8);
      const a = osc(t, end, 'sawtooth', hz(m), f, .5, -4), b = osc(t, end, 'sawtooth', hz(m), f, .5, 4);
      wobble(t, end, [a.detune, b.detune], 5.4, 14);
    },
    strings(t, m, dur, v, pan) {
      const end = t + dur + 1.4, g = voice(t, v * .12, .28, .9, [dur, .3], pan), f = low(g, 1700);
      osc(t, end, 'sawtooth', hz(m), f, .5, -7); osc(t, end, 'sawtooth', hz(m), f, .5, 7);
    },
    pad(t, m, dur, v, pan) {
      const end = t + dur + 2.6, g = voice(t, v * .2, .9, .9, [dur, .7], pan);
      osc(t, end, 'sine', hz(m), g, .6, -5); osc(t, end, 'triangle', hz(m), g, .3, 6); osc(t, end, 'sine', hz(m + 12), g, .1);
    },
    glass(t, m, dur, v, pan) {
      const end = t + 3.2, g = voice(t, v * .3, .004, 0, [.02, .8], pan, 1.6), car = osc(t, end, 'sine', hz(m), g);
      const mo = ctx.createOscillator(), depth = ctx.createGain();
      mo.frequency.value = hz(m) * 3.01; depth.gain.setValueAtTime(hz(m) * 1.1, t); depth.gain.setTargetAtTime(0, t, .12);
      mo.connect(depth); depth.connect(car.frequency); mo.start(t); mo.stop(end);
    },
    keys(t, m, dur, v, pan) {
      const end = t + dur + 1.2, g = voice(t, v * .34, .008, .45, [dur, .3], pan, .7), car = osc(t, end, 'sine', hz(m), g);
      const mo = ctx.createOscillator(), depth = ctx.createGain();
      mo.frequency.value = hz(m); depth.gain.setValueAtTime(hz(m) * 1.3, t); depth.gain.setTargetAtTime(hz(m) * .25, t, .18);
      mo.connect(depth); depth.connect(car.frequency); mo.start(t); mo.stop(end);
      wobble(t, end, [car.detune], 4.2, 6, .1);                                 // the slightly worn tape of lo-fi
    },
    flute(t, m, dur, v, pan) {
      const end = t + dur + .8, g = voice(t, v * .26, .12, .85, [dur, .14], pan, 1.3);
      const a = osc(t, end, 'sine', hz(m), g, .9), b = osc(t, end, 'triangle', hz(m), g, .14);
      wobble(t, end, [a.detune, b.detune], 5, 12, .4);
      const s = ctx.createBufferSource(), f = ctx.createBiquadFilter(), air = ctx.createGain();
      s.buffer = noise; s.loop = true; f.type = 'bandpass'; f.frequency.value = hz(m) * 2; f.Q.value = 3; air.gain.value = .05;
      s.connect(f); f.connect(air); air.connect(g); s.start(t); s.stop(end);
    },
    guitar(t, m, dur, v, pan) { this.pluck(t, m, v * .55, pan, true, dur + .8); },
    harp(t, m, dur, v, pan) { this.pluck(t, m, v * .42, pan, false, dur + 1.4); },
    pluck(t, m, peak, pan, soft, ring) {
      const s = ctx.createBufferSource(), g = voice(t, peak, .002, 1, [ring, .25], pan, .9);
      s.buffer = string(m, soft); s.connect(low(g, soft ? 3400 : 6500)); s.start(t); s.stop(t + ring + 1);
    },
    bass(t, m, dur, v) { const end = t + dur + .5, g = voice(t, v * .42, .012, .6, [dur, .1], 0, .25); osc(t, end, 'sine', hz(m), g, .9); osc(t, end, 'triangle', hz(m), low(g, 500), .35); },
    kick(t, v) { const g = voice(t, v * .6, .003, 0, [.04, .09], 0, .1), o = osc(t, t + .5, 'sine', 120, g); o.frequency.setValueAtTime(120, t); o.frequency.exponentialRampToValueAtTime(42, t + .12); },
    snare(t, v) { hiss(t, .4, 'bandpass', 1900, v * .22, .07); },
    hat(t, v, pan) { hiss(t, .2, 'highpass', 7200, v * .1, .025, pan); },
    crackle(t, v) { hiss(t, .05, 'highpass', 2500, v * .09, .006, rand() - .5); }
  };
}

/** The room: a short burst of noise dying away, the same for the same picture. */
function hall(ctx, rand, seconds) {
  const rate = ctx.sampleRate, buf = ctx.createBuffer(2, rate * seconds | 0, rate);
  for (let c = 0; c < 2; c++) { const d = buf.getChannelData(c); let v = 0; for (let i = 0; i < d.length; i++) { v += ((rand() * 2 - 1) - v) * .55; d[i] = v * Math.pow(1 - i / d.length, 2.6); } }
  return buf;
}

/** Writes the piece: the notes go to the band. total = seconds, sketch = the share of the drawing that is still pencil. */
function write(play, g, rand, total, sketch) {
  const pick = list => list[rand() * list.length | 0];
  const tonic = 55 + (rand() * 8 | 0);                                        // the key of this picture
  const row = pick(g.rows), other = pick(g.rows);                             // its own chords, and others for the middle part
  const beat0 = 60 / (g.bpm * (.93 + rand() * .14)), start = .35, ring = 3.4;
  const bars = Math.max(4, Math.round((total - start - ring) / (beat0 * g.beats)));
  const beat = (total - start - ring) / (bars * g.beats), bar = beat * g.beats; // the tempo gives a little so the piece ends with the picture
  const note = (deg, octave = 0) => tonic + g.scale[((deg % 7) + 7) % 7] + 12 * (Math.floor(deg / 7) + octave);
  const chord = root => [note(root), note(root + 2), note(root + 4), note(root + 6)];
  const t0 = (b, at) => start + b * bar + at * beat + (rand() - .5) * .012;    // nobody plays exactly on the line

  // the tune: a two-bar idea of this picture's own, answered and varied
  const idea = () => {
    const out = [];
    for (let at = 0; at < g.beats * 2;) {
      const long = pick(g.figure === 'drops' ? [2, 2, 3, 4] : g.figure === 'waltz' ? [1, 1, 2, 3] : [.5, 1, 1, 1.5, 2]);
      const strong = at % g.beats === 0;
      out.push({ at, long: Math.min(long, g.beats * 2 - at), tone: strong ? pick([0, 2, 4]) : pick([0, 1, 2, 3, 4, 5]), rest: !strong && rand() < .18 });
      at += long;
    }
    return out;
  };
  const ideas = [idea(), idea()];

  for (let b = 0; b < bars; b++) {
    const f = (b + .5) / bars, pencil = f < sketch, home = b >= bars - 2, part = Math.floor(b / 8) % 3 === 2 ? other : row;
    const root = b === bars - 1 ? 0 : b === bars - 2 ? 4 : part[b % part.length], c = chord(root), loud = pencil ? .62 : home ? .8 : 1;
    const low = note(root, -1);

    // the floor
    if (g.bed === 'strings' && !pencil) c.slice(0, 3).forEach((m, i) => play.strings(t0(b, 0), m - (i === 1 ? 0 : 12), bar * .95, .55 * loud, (i - 1) * .5));
    if (g.bed === 'pad') c.slice(0, 3).forEach((m, i) => play.pad(t0(b, 0), m - 12, bar, (pencil ? .4 : .62) * loud, (i - 1) * .6));
    if (g.bed === 'soft' && !pencil) play.pad(t0(b, 0), c[0] - 12, bar, .3, -.2);

    // the hands
    if (g.figure === 'broken') {
      play.bass(t0(b, 0), low - (low > 50 ? 12 : 0), bar * .8, .5 * loud);
      const shape = pencil ? [0, 2, 1, 2] : [0, 1, 2, 3, 2, 1, 2, 1], step = g.beats / shape.length;
      shape.forEach((k, i) => play.piano(t0(b, i * step), c[k] - 12, beat * step * 1.6, .34 * loud, -.25 + k * .08));
    } else if (g.figure === 'waltz') {
      play.bass(t0(b, 0), low, beat * .9, .7 * loud);
      for (const at of [1, 2]) c.slice(0, 3).forEach((m, i) => play.pluck(t0(b, at), m, .07 * loud, (i - 1) * .35, true, beat * .7));
    } else if (g.figure === 'drops') {
      play.bass(t0(b, 0), low, bar, .34);
      for (let i = 0; i < (pencil ? 2 : 4); i++) play.glass(t0(b, rand() * g.beats), pick(c) + 12, 1, .22 + rand() * .2, rand() * 1.6 - .8);
    } else if (g.figure === 'beat') {
      c.forEach((m, i) => play.keys(t0(b, 0) + i * .018, m - 12, beat * 2.2, .34 * loud, (i - 1.5) * .2));
      c.slice(1).forEach((m, i) => play.keys(t0(b, 2.5) + i * .014, m - 12, beat * 1.1, .24 * loud, (i - 1) * .25));
      play.bass(t0(b, 0), low, beat * 1.4, .75 * loud); play.bass(t0(b, 2.66), low + 7, beat * .8, .5 * loud);
      for (let i = 0; i < 6; i++) play.crackle(t0(b, rand() * g.beats), rand());
      if (!pencil && !(home && b === bars - 1)) {
        play.kick(t0(b, 0), .8); play.kick(t0(b, 2.66), .55); play.snare(t0(b, 1), .8); play.snare(t0(b, 3), .9);
        for (let i = 0; i < 8; i++) play.hat(t0(b, i * .5 + (i % 2 ? .12 : 0)), i % 2 ? .45 : .8, .3);       // swung
      }
    } else if (g.figure === 'harp') {
      const up = [c[0] - 12, c[1] - 12, c[2] - 12, note(root + 1), c[0], c[1], c[2], note(root + 8)];
      const n = pencil ? 4 : 8;
      for (let i = 0; i < n; i++) { const k = b % 4 === 3 ? n - 1 - i : i; play.harp(t0(b, i * g.beats / n), up[pencil ? k * 2 : k], beat, (.5 + .2 * (k / n)) * loud, -.5 + k / n); }
      play.bass(t0(b, 0), low, bar * .7, .35);
    } else {                                                                   // picked guitar
      const shape = [c[0] - 12, c[2] - 12, c[0], c[1], c[2] - 12, c[1], c[0], c[1]], n = g.beats * 2;
      for (let i = 0; i < n; i++) play.guitar(t0(b, i * .5), shape[i % shape.length], beat * .5, (i % n === 0 ? .8 : .45 + rand() * .15) * loud, -.2 + (i % 4) * .12);
    }

    // the tune: not at first, soft under the pencil, clear with the colour
    if (b < 2 || b === bars - 1 || (pencil && b % 4 < 2)) continue;
    if (b % 2 === 0 || b === 2) {
      const phrase = ideas[Math.floor(b / 4) % 4 === 2 ? 1 : 0];
      for (const n of phrase) {
        const bb = b + Math.floor(n.at / g.beats);
        if (n.rest || bb >= bars - 1) continue;
        const here = bb === bars - 2 ? 4 : part[bb % part.length], deg = here + [0, 1, 2, 3, 4, 7][n.tone];
        play[g.lead](t0(bb, n.at % g.beats), note(deg, g.lead === 'glass' ? 1 : g.lead === 'guitar' ? 0 : 1), n.long * beat * .92, (pencil ? .5 : .78) * loud, .18);
      }
    }
  }
  // home: the key's own chord, rolled and left to ring
  const end = start + bars * bar, last = [note(0, -1), note(4, -1), note(0), note(2), note(4), note(0, 1)];
  const voiceOf = g.lead === 'violin' ? 'strings' : g.lead === 'flute' ? 'harp' : g.lead;
  last.forEach((m, i) => play[voiceOf](end + i * .09, m, ring - 1.4, .5, -.4 + i * .16));
  play.bass(end, note(0, -1), ring - 1.5, .5);
}

/** The piece for one drawing, ready to play. style: a paint style's id; seed: the picture; seconds: how long it must last. */
export async function compose(style, seed, seconds, { sketch = .46 } = {}) {
  const g = genreOf(style), rate = 44100, ctx = new OfflineAudioContext(2, Math.ceil(seconds * rate), rate);
  const rand = rng((seed ^ [...style].reduce((a, ch) => Math.imul(a, 31) + ch.charCodeAt(0) | 0, 7)) >>> 0);
  const squeeze = ctx.createDynamicsCompressor(), master = ctx.createGain(), send = ctx.createGain(), room = ctx.createConvolver(), back = ctx.createGain();
  squeeze.threshold.value = -16; squeeze.ratio.value = 3; squeeze.attack.value = .01; squeeze.release.value = .25;
  room.buffer = hall(ctx, rand, 2.6); send.gain.value = g.room; back.gain.value = .55;
  send.connect(room); room.connect(back); back.connect(squeeze); squeeze.connect(master); master.connect(ctx.destination);
  master.gain.setValueAtTime(0, 0); master.gain.linearRampToValueAtTime(.95, .6);
  master.gain.setValueAtTime(.95, Math.max(.7, seconds - 1.2)); master.gain.linearRampToValueAtTime(0, seconds);
  // the piece is written down first, then each note is built just before it sounds (a thousand notes left standing would take minutes)
  const real = band(ctx, squeeze, send, rand), notes = [];
  const paper = new Proxy(real, { get: (o, name) => (t, ...rest) => { notes.push({ t, name, args: [t, ...rest] }); } });
  write(paper, g, rand, seconds, sketch);
  notes.sort((a, b) => a.t - b.t);
  const slice = 1.5;
  let next = 0;
  const lay = until => { while (next < notes.length && notes[next].t < until) { const n = notes[next++]; real[n.name](...n.args); } };
  lay(slice);
  for (let k = 1; k * slice < seconds; k++) ctx.suspend(k * slice).then(() => { real.sweep(k * slice); lay((k + 1) * slice); ctx.resume(); });
  const out = await ctx.startRendering();
  let top = 0; for (let c = 0; c < 2; c++) { const d = out.getChannelData(c); for (let i = 0; i < d.length; i++) { const v = Math.abs(d[i]); if (v > top) top = v; } }
  if (top > 0) { const k = .84 / top; for (let c = 0; c < 2; c++) { const d = out.getChannelData(c); for (let i = 0; i < d.length; i++) d[i] *= k; } }   // every piece equally loud
  return out;
}

/** Plays a piece in step with the drawing. What it plays also goes to `track`, for the video, even with the speakers off. */
export function speaker() {
  const ctx = new AudioContext(), tape = ctx.createMediaStreamDestination(), ears = ctx.createGain();
  ears.connect(ctx.destination);
  let buffer = null, node = null, from = 0, since = 0;
  const wake = () => { if (ctx.state === 'suspended') ctx.resume().catch(() => {}); };
  const stop = () => { if (!node) return; try { node.stop(); } catch { /* already over */ } node.disconnect(); node = null; };
  document.addEventListener('pointerdown', wake);                              // a window may stay silent until it is clicked once
  return {
    track: () => tape.stream.getAudioTracks()[0],
    /** True when sound can really be made (a window may stay silent until it has been clicked once). */
    async ready() { if (ctx.state !== 'running') await Promise.race([ctx.resume().catch(() => {}), new Promise(go => setTimeout(go, 500))]); return ctx.state === 'running'; },
    get playing() { return !!node; },
    at: () => node ? from + ctx.currentTime - since : from,
    load(b) { stop(); buffer = b; from = 0; },
    play(at = from) {
      stop(); wake();
      if (!buffer || at >= buffer.duration - .05) return;
      node = ctx.createBufferSource(); node.buffer = buffer; node.connect(ears); node.connect(tape);
      from = Math.max(0, at); since = ctx.currentTime; node.start(0, from);
    },
    pause() { if (node) from = from + ctx.currentTime - since; stop(); },
    stop() { stop(); from = 0; },
    quiet(off) { ears.gain.value = off ? 0 : 1; },
    close() { stop(); document.removeEventListener('pointerdown', wake); ctx.close().catch(() => {}); }
  };
}
