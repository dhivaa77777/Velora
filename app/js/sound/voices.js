/* Velora - js/sound/voices.js: the live synthesiser voices (pads, strings, leads, basses, choir, risers...). Each call builds a tiny
   Web Audio graph for one note, schedules its envelope and stops it, so it works the same in a real AudioContext and in an
   OfflineAudioContext (which the tests use). */
import { midiHz } from './theory.js';

const cache = new WeakMap();
function shared(ctx) {
  let s = cache.get(ctx);
  if (s) return s;
  const n = ctx.sampleRate * 2, noise = ctx.createBuffer(1, n, ctx.sampleRate), d = noise.getChannelData(0);
  let seed = 123456789;
  for (let i = 0; i < n; i++) { seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0; d[i] = seed / 2147483648 - 1; }
  s = { noise, waves: {} };
  cache.set(ctx, s);
  return s;
}
function pulseWave(ctx, duty) {
  const s = shared(ctx), key = 'p' + duty;
  if (s.waves[key]) return s.waves[key];
  const N = 48, re = new Float32Array(N), im = new Float32Array(N);
  for (let k = 1; k < N; k++) im[k] = 2 / (k * Math.PI) * Math.sin(k * Math.PI * duty);
  return (s.waves[key] = ctx.createPeriodicWave(re, im));
}
const osc = (ctx, type, f, t, det) => { const o = ctx.createOscillator(); o.type = type; o.frequency.value = f; if (det) o.detune.value = det; o.start(t); return o; };
const gain = (ctx, v) => { const g = ctx.createGain(); g.gain.value = v; return g; };
const filt = (ctx, type, f, q) => { const b = ctx.createBiquadFilter(); b.type = type; b.frequency.value = f; if (q != null) b.Q.value = q; return b; };

/** attack / decay / sustain / release on an AudioParam; returns when the sound has fully ended */
function adsr(p, t, dur, a, d, s, r, peak) {
  const e = t + Math.max(dur, a + .02);
  p.setValueAtTime(0, t);
  p.linearRampToValueAtTime(peak, t + a);
  p.setTargetAtTime(peak * s, t + a, Math.max(.005, d / 3));
  p.setTargetAtTime(0, e, Math.max(.005, r / 3));
  return e + r * 1.6;
}
function endAll(list, at) { for (const n of list) { try { n.stop(at); } catch (e) { /* */ } } }

export const LIVE = new Set(['pad', 'strings', 'supersaw', 'lead', 'flute', 'pulse', 'chip', 'choir', 'sub', 'bass808', 'reese', 'sawbass', 'tribass', 'riser', 'impact']);

/** play one live note. t = ctx time, dur = seconds, v = 0..1, x = extras ({a, pan, slide}) */
export function playLive(ctx, inst, midi, t, dur, v, dest, x) {
  x = x || {};
  const f = midiHz(midi);
  let out = dest;
  if (x.pan && ctx.createStereoPanner) { const p = ctx.createStereoPanner(); p.pan.value = Math.max(-1, Math.min(1, x.pan)); p.connect(dest); out = p; }
  const vca = ctx.createGain(); vca.connect(out);
  const src = [];
  const add = (...n) => { for (const o of n) src.push(o); return n[0]; };
  let end;
  switch (inst) {
    case 'pad': {
      const lp = filt(ctx, 'lowpass', 900 + v * 1500, .4); lp.connect(vca);
      for (const c of [-9, 0, 8]) { const o = add(osc(ctx, 'sawtooth', f, t, c)), g = gain(ctx, .3); o.connect(g); g.connect(lp); }
      const o2 = add(osc(ctx, 'sine', f / 2, t)), g2 = gain(ctx, .25); o2.connect(g2); g2.connect(lp);
      end = adsr(vca.gain, t, dur, x.a || .55, .4, .85, .9, v * .55);
      break;
    }
    case 'strings': {
      const lp = filt(ctx, 'lowpass', 2300 + v * 2500, .5); lp.connect(vca);
      const lfo = add(osc(ctx, 'sine', 5.1, t)), lg = gain(ctx, 5); lfo.connect(lg);
      for (const c of [-13, -5, 4, 12]) { const o = add(osc(ctx, 'sawtooth', f, t, c)), g = gain(ctx, .26); lg.connect(o.detune); o.connect(g); g.connect(lp); }
      end = adsr(vca.gain, t, dur, x.a || .32, .3, .85, .7, v * .5);
      break;
    }
    case 'supersaw': {
      const lp = filt(ctx, 'lowpass', 3600 + v * 5000, .6); lp.connect(vca);
      for (const c of [-19, -10, 0, 9, 18]) { const o = add(osc(ctx, 'sawtooth', f, t, c)), g = gain(ctx, .21); o.connect(g); g.connect(lp); }
      const hp = filt(ctx, 'highpass', 140, .5); vca.disconnect(); vca.connect(hp); hp.connect(out);
      end = adsr(vca.gain, t, dur, .012, .35, .62, .28, v * .5);
      break;
    }
    case 'lead': {
      const lp = filt(ctx, 'lowpass', 1500, 2); lp.connect(vca);
      lp.frequency.setValueAtTime(900, t); lp.frequency.linearRampToValueAtTime(3800 + v * 2500, t + .05); lp.frequency.setTargetAtTime(2400, t + .05, .25);
      const o1 = add(osc(ctx, 'sawtooth', f, t, -6)), o2 = add(osc(ctx, 'square', f, t, 6)), g1 = gain(ctx, .5), g2 = gain(ctx, .28);
      const lfo = add(osc(ctx, 'sine', 5.6, t)), lg = ctx.createGain(); lg.gain.setValueAtTime(0, t); lg.gain.linearRampToValueAtTime(9, t + Math.min(dur, .45) + .15); lfo.connect(lg);
      lg.connect(o1.detune); lg.connect(o2.detune); o1.connect(g1); o2.connect(g2); g1.connect(lp); g2.connect(lp);
      end = adsr(vca.gain, t, dur, .012, .2, .72, .22, v * .6);
      break;
    }
    case 'flute': {
      const lp = filt(ctx, 'lowpass', 4200, .5); lp.connect(vca);
      const o = add(osc(ctx, 'sine', f, t)), o2 = add(osc(ctx, 'triangle', f, t)), o3 = add(osc(ctx, 'sine', f * 2, t)), g1 = gain(ctx, .6), g2 = gain(ctx, .22), g3 = gain(ctx, .1);
      const lfo = add(osc(ctx, 'sine', 5.3, t)), lg = ctx.createGain(); lg.gain.setValueAtTime(0, t); lg.gain.linearRampToValueAtTime(7, t + .4); lfo.connect(lg); lg.connect(o.detune); lg.connect(o2.detune);
      o.connect(g1); o2.connect(g2); o3.connect(g3); g1.connect(lp); g2.connect(lp); g3.connect(lp);
      const nz = ctx.createBufferSource(); nz.buffer = shared(ctx).noise; nz.loop = true; nz.start(t); add(nz);
      const bp = filt(ctx, 'bandpass', Math.min(9000, f * 3), 1.5), ng = ctx.createGain(); nz.connect(bp); bp.connect(ng); ng.connect(lp);
      ng.gain.setValueAtTime(0, t); ng.gain.linearRampToValueAtTime(.1 * v, t + .03); ng.gain.setTargetAtTime(.02, t + .03, .08);
      end = adsr(vca.gain, t, dur, .07, .15, .85, .14, v * .75);
      break;
    }
    case 'pulse': {
      const lp = filt(ctx, 'lowpass', 3200, .8); lp.connect(vca);
      const o = add(ctx.createOscillator()); o.setPeriodicWave(pulseWave(ctx, .25)); o.frequency.value = f; o.start(t);
      const g = gain(ctx, .7); o.connect(g); g.connect(lp);
      end = adsr(vca.gain, t, dur, .005, .18, .45, .1, v * .55);
      break;
    }
    case 'chip': {
      const o = add(ctx.createOscillator()); o.setPeriodicWave(pulseWave(ctx, .5)); o.frequency.value = f; o.start(t);
      const o2 = add(ctx.createOscillator()); o2.setPeriodicWave(pulseWave(ctx, .125)); o2.frequency.value = f; o2.start(t);
      const g = gain(ctx, .5), g2 = gain(ctx, .22); o.connect(g); o2.connect(g2); g.connect(vca); g2.connect(vca);
      end = adsr(vca.gain, t, dur, .002, .09, .55, .04, v * .42);
      break;
    }
    case 'choir': {
      const src0 = gain(ctx, 1);
      for (const c of [-8, 0, 7]) { const o = add(osc(ctx, 'sawtooth', f, t, c)), g = gain(ctx, .3); o.connect(g); g.connect(src0); }
      const lfo = add(osc(ctx, 'sine', 5.0, t)), lg = gain(ctx, 8); lfo.connect(lg);
      for (const o of src) if (o.detune && o !== lfo) lg.connect(o.detune);
      for (const [fr, q, gn] of [[780, 7, 1], [1180, 9, .55], [2750, 11, .25], [3500, 12, .12]]) { const b = filt(ctx, 'bandpass', fr, q), g = gain(ctx, gn * 3); src0.connect(b); b.connect(g); g.connect(vca); }
      end = adsr(vca.gain, t, dur, x.a || .35, .3, .85, .7, v * .5);
      break;
    }
    case 'sub': {
      const o = add(osc(ctx, 'sine', f, t)), o2 = add(osc(ctx, 'triangle', f * 2, t)), g2 = gain(ctx, .12);
      o.connect(vca); o2.connect(g2); g2.connect(vca);
      end = adsr(vca.gain, t, dur, .008, .12, .9, .09, v * .9);
      break;
    }
    case 'bass808': {
      const o = add(osc(ctx, 'sine', f * 2, t)), o2 = add(osc(ctx, 'sine', f * 2, t)), g2 = gain(ctx, .17);
      o.frequency.setValueAtTime(f * 2, t); o.frequency.exponentialRampToValueAtTime(f, t + .035);
      o2.frequency.setValueAtTime(f * 4, t); o2.frequency.exponentialRampToValueAtTime(f * 2, t + .035);
      if (x.slide) { const f2 = midiHz(x.slide), te = t + Math.max(.05, dur); o.frequency.setValueAtTime(f, te - .09); o.frequency.exponentialRampToValueAtTime(f2, te); o2.frequency.setValueAtTime(f * 2, te - .09); o2.frequency.exponentialRampToValueAtTime(f2 * 2, te); }
      o.connect(vca); o2.connect(g2); g2.connect(vca);
      const e = t + Math.max(dur, .1);
      vca.gain.setValueAtTime(0, t); vca.gain.linearRampToValueAtTime(v, t + .004);
      vca.gain.setTargetAtTime(v * .45, t + .01, Math.max(.2, dur * .55));
      vca.gain.setTargetAtTime(0, e, .07);
      end = e + .3;
      break;
    }
    case 'reese': {
      const lp = filt(ctx, 'lowpass', 750, 3.2); lp.connect(vca);
      const lfo = add(osc(ctx, 'sine', .27, t)), lg = gain(ctx, 380); lfo.connect(lg); lg.connect(lp.frequency);
      for (const c of [-15, 15]) { const o = add(osc(ctx, 'sawtooth', f, t, c)), g = gain(ctx, .45); o.connect(g); g.connect(lp); }
      const s = add(osc(ctx, 'sine', f, t)), sg = gain(ctx, .6); s.connect(sg); sg.connect(vca);
      end = adsr(vca.gain, t, dur, .01, .1, 1, .1, v * .7);
      break;
    }
    case 'sawbass': {
      const lp = filt(ctx, 'lowpass', 2000, 4); lp.connect(vca);
      lp.frequency.setValueAtTime(2300, t); lp.frequency.setTargetAtTime(420, t, .09);
      const o = add(osc(ctx, 'sawtooth', f, t)), o2 = add(osc(ctx, 'square', f / 2, t)), g = gain(ctx, .5), g2 = gain(ctx, .4);
      o.connect(g); o2.connect(g2); g.connect(lp); g2.connect(lp);
      end = adsr(vca.gain, t, dur, .004, .16, .6, .07, v * .75);
      break;
    }
    case 'tribass': {
      const o = add(osc(ctx, 'triangle', f, t)), o2 = add(osc(ctx, 'sine', f * 2, t)), g2 = gain(ctx, .2);
      o.connect(vca); o2.connect(g2); g2.connect(vca);
      end = adsr(vca.gain, t, dur, .006, .1, .75, .08, v * .85);
      break;
    }
    case 'riser': {
      const nz = ctx.createBufferSource(); nz.buffer = shared(ctx).noise; nz.loop = true; nz.start(t); add(nz);
      const bp = filt(ctx, 'bandpass', 300, 1.2); nz.connect(bp); bp.connect(vca);
      bp.frequency.setValueAtTime(300, t); bp.frequency.exponentialRampToValueAtTime(7000, t + dur);
      vca.gain.setValueAtTime(0, t); vca.gain.linearRampToValueAtTime(v * .6, t + dur); vca.gain.setTargetAtTime(0, t + dur, .03);
      end = t + dur + .2;
      break;
    }
    case 'impact': {
      const o = add(osc(ctx, 'sine', 90, t)); o.frequency.setValueAtTime(90, t); o.frequency.exponentialRampToValueAtTime(30, t + 1.4);
      const nz = ctx.createBufferSource(); nz.buffer = shared(ctx).noise; nz.loop = true; nz.start(t); add(nz);
      const lp = filt(ctx, 'lowpass', 1800, .7), ng = ctx.createGain(); nz.connect(lp); lp.connect(ng); ng.connect(vca);
      ng.gain.setValueAtTime(.5, t); ng.gain.setTargetAtTime(0, t, .5);
      o.connect(vca);
      vca.gain.setValueAtTime(0, t); vca.gain.linearRampToValueAtTime(v, t + .006); vca.gain.setTargetAtTime(0, t + .02, .7);
      end = t + 3.5;
      break;
    }
    default: end = t + .1;
  }
  endAll(src, end + .05);
  return end;
}
