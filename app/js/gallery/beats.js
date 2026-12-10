/* Velora - js/gallery/beats.js (6.1): finds the BEAT of a song from its sound alone, ahead of time (so the Beat reel can cut exactly on it).
   Plain maths on the decoded samples - no library, no internet, nothing stored. Steps: loudness per 11-millisecond slice of the sound's sharp
   changes -> how much each slice jumps up from the one before (flux) -> the tempo that repeats best (autocorrelation, 80-180 per minute) ->
   the phase where the beats of that tempo hit the biggest jumps -> a grid of beat times for the whole song -> cut times chosen from the grid
   (rarer in quiet parts, denser in loud parts). Pure functions; tests/ui/tools.mjs feeds them a synthetic click track. */

export const HOP = 512;

/** Energy of the sound's sharp changes, one number per HOP samples (about 11 ms at 44.1 kHz). */
export function envelope(mono, rate) {
  const n = Math.floor(mono.length / HOP), env = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    let s = 0;
    for (let j = i * HOP + 1, e = Math.min(mono.length, (i + 1) * HOP + 1); j < e; j++) { const d = mono[j] - mono[j - 1]; s += d * d; }
    env[i] = Math.sqrt(s / HOP);
  }
  return env;
}

/** How much each slice jumps above the average of the slices just before it (never below 0). */
export function flux(env) {
  const f = new Float32Array(env.length);
  for (let i = 1; i < env.length; i++) {
    let m = 0, c = 0;
    for (let j = Math.max(0, i - 12); j < i; j++) { m += env[j]; c++; }
    f[i] = Math.max(0, env[i] - (c ? m / c : 0) * 1.1);
  }
  return f;
}

/** The tempo (beats per minute, 80-180) whose spacing repeats most in the flux. { bpm, period (seconds), strength 0..1 } */
export function tempo(fl, hopSec) {
  const lo = Math.round(60 / 180 / hopSec), hi = Math.round(60 / 80 / hopSec);
  let best = lo, top = -1, total = 0;
  for (let i = 0; i < fl.length; i++) total += fl[i] * fl[i];
  for (let lag = lo; lag <= hi; lag++) {
    let s = 0;
    for (let i = lag; i < fl.length; i++) s += fl[i] * fl[i - lag];
    if (s > top) { top = s; best = lag; }
  }
  const period = best * hopSec;
  return { bpm: 60 / period, period, strength: total ? Math.min(1, top / total) : 0 };
}

/** The beat times (seconds) of the whole song, and the exact period: the tempo's grid, with period and phase fine-tuned (a tenth of a
    millisecond-slice steps) to where it meets the biggest jumps. { beats, period } */
export function beatGrid(fl, hopSec, period0, duration) {
  const at = x => { const i = Math.floor(x); if (i < 0 || i >= fl.length - 1) return 0; const f = x - i; return fl[i] * (1 - f) + fl[i + 1] * f; };
  const p0 = period0 / hopSec;                                   // the coarse period in slices
  let best = { s: -1, p: p0, ph: 0 };
  for (let p = p0 - 1.3; p <= p0 + 1.3; p += .05) {
    for (let ph = 0; ph < p; ph += 1) {
      let s = 0; for (let x = ph; x < fl.length; x += p) s += at(x);
      if (s > best.s) best = { s, p, ph };
    }
  }
  // refine the phase of the best period to a quarter slice
  let ph2 = best.ph, top = -1;
  for (let ph = best.ph - 1; ph <= best.ph + 1; ph += .25) { let s = 0; for (let x = ph; x < fl.length; x += best.p) s += at(x); if (s > top) { top = s; ph2 = ph; } }
  const period = best.p * hopSec, out = [];
  for (let t = Math.max(0, ph2) * hopSec; t < duration; t += period) out.push(t);
  return { beats: out, period };
}

/** Loudness of each `len`-second part of the song compared with the song's usual loudness (1 = usual, 2 = twice as loud; 0 = silence). */
export function sections(env, hopSec, len = 4) {
  const per = Math.max(1, Math.round(len / hopSec)), out = [];
  for (let i = 0; i < env.length; i += per) { let s = 0, c = 0; for (let j = i; j < Math.min(env.length, i + per); j++) { s += env[j]; c++; } out.push(c ? s / c : 0); }
  const med = out.slice().sort((a, b) => a - b)[Math.floor(out.length / 2)] || 1e-9;
  return out.map(v => Math.min(2, v / med));
}

/** The moments to change photo. every = beats between cuts at medium loudness (4 calm, 2 medium, 1 strong). */
export function cutPlan(beats, sec, hopSec, every = 2, len = 4) {
  const out = []; let next = 0;
  for (let i = 0; i < beats.length; i++) {
    if (i < next) continue;
    const e = sec[Math.min(sec.length - 1, Math.floor(beats[i] / len))] ?? 1;
    const step = e < .6 ? Math.min(8, every * 2) : e > 1.3 ? Math.max(1, Math.ceil(every / 2)) : every;
    out.push(beats[i]); next = i + step;
  }
  return out;
}

/** Where the loudest stretch of `span` seconds begins, moved back to the nearest beat (so a reel can start at the chorus). 0 when the song is short. */
export function loudStart(sec, beats, len = 4, span = 28) {
  const w = Math.max(1, Math.round(span / len));
  if (sec.length <= w) return 0;
  let best = 0, top = -1;
  for (let i = 0; i + w <= sec.length; i++) { let s = 0; for (let j = i; j < i + w; j++) s += sec[j]; if (s > top) { top = s; best = i; } }
  const at = best * len; let b = 0;
  for (const x of beats) { if (x <= at) b = x; else break; }
  return b;
}

/** Everything at once from decoded channel data. { bpm, beats, cuts(every), duration } */
export function analyse(channels, rate) {
  const n = channels[0].length, mono = new Float32Array(n);
  for (const ch of channels) for (let i = 0; i < n; i++) mono[i] += ch[i] / channels.length;
  const hopSec = HOP / rate, env = envelope(mono, rate), fl = flux(env), t = tempo(fl, hopSec), duration = n / rate;
  const g = beatGrid(fl, hopSec, t.period, duration), sec = sections(env, hopSec), beats = g.beats;
  return { bpm: Math.round(60 / g.period), strength: t.strength, beats, duration, sec, loud: loudStart(sec, beats), cuts: every => cutPlan(beats, sec, hopSec, every) };
}
