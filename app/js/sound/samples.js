/* Velora - js/sound/samples.js: builds the drum hits and the played-note instruments (piano, electric piano, guitars, vibes, bells,
   upright bass, plucks) as plain sample arrays, in JavaScript, with physical-style models: nothing is downloaded or recorded.
   Every function is deterministic (a fixed noise seed), so the same note always sounds the same and tests can compare. */
import { rng, midiHz } from './theory.js';

export const SR = 44100;
const TAU = Math.PI * 2;
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

/** RBJ biquad (lp / hp / bp) as a one-sample function */
function bq(type, fc, q, sr) {
  fc = clamp(fc, 20, sr * .45);
  const w = TAU * fc / sr, c = Math.cos(w), s = Math.sin(w), al = s / (2 * q);
  let b0, b1, b2;
  if (type === 'lp') { b0 = (1 - c) / 2; b1 = 1 - c; b2 = b0; } else if (type === 'hp') { b0 = (1 + c) / 2; b1 = -(1 + c); b2 = b0; } else { b0 = al; b1 = 0; b2 = -al; }
  const a0 = 1 + al, a1 = -2 * c / a0, a2 = (1 - al) / a0; b0 /= a0; b1 /= a0; b2 /= a0;
  let x1 = 0, x2 = 0, y1 = 0, y2 = 0;
  return x => { const y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = x; y2 = y1; y1 = y; return y; };
}
const noise = seed => { const r = rng(seed); return () => r() * 2 - 1; };
function normalise(a, peak) {
  let m = 0; for (let i = 0; i < a.length; i++) { const v = Math.abs(a[i]); if (v > m) m = v; }
  if (m > 0) { const k = peak / m; for (let i = 0; i < a.length; i++) a[i] *= k; }
  return a;
}
function fadeEnds(a, inMs, outMs) {
  const ni = Math.min(a.length, Math.round(SR * inMs / 1000)), no = Math.min(a.length, Math.round(SR * outMs / 1000));
  for (let i = 0; i < ni; i++) a[i] *= i / ni;
  for (let i = 0; i < no; i++) a[a.length - 1 - i] *= i / no;
  return a;
}

/* ---------- drums ---------- */
const BASE = {
  kick: { f0: 165, f1: 46, sw: .028, dec: .24, click: .28, drive: 1.8, len: .6 },
  snare: { tone: 185, tdec: .075, ndec: .15, mix: .55, hp: 1300, lp: 12000, len: .45 },
  clap: { dec: .13, bp: 1250, q: .9, len: .45 },
  rim: { f: 1750, dec: .014, len: .12 },
  hat: { dec: .032, hp: 7200, len: .16 },
  ohat: { dec: .24, hp: 7200, len: .6 },
  ride: { dec: .9, len: 1.4 },
  shaker: { dec: .055, bp: 6500, atk: .008, len: .2 },
  tom: { f0: 215, f1: 115, dec: .27, len: .6 },
  crash: { dec: 1.25, len: 2.2 }
};
const KITS = {
  acoustic: { kick: { f0: 130, f1: 52, dec: .2, click: .35, drive: 1.3 }, snare: { tone: 200, mix: .62, ndec: .17 }, hat: { hp: 6500 } },
  bossa: { kick: { f0: 110, f1: 55, dec: .17, click: .15, drive: 1.1 }, snare: { mix: .3, ndec: .08, tone: 230 }, rim: { f: 1450, dec: .02 }, shaker: { dec: .075, atk: .012 }, hat: { dec: .02 }, lp: 12000 },
  chip: { chip: true },
  dnb: { kick: { f0: 190, f1: 52, dec: .16, click: .4, drive: 2.4 }, snare: { tone: 205, tdec: .06, ndec: .12, mix: .7, hp: 1700 }, hat: { dec: .022, hp: 8500 } },
  dub: { kick: { f0: 105, f1: 42, dec: .42, sw: .05, click: .06, drive: 1.5 }, snare: { tone: 150, tdec: .1, ndec: .1, mix: .35, hp: 900 }, rim: { f: 1500, dec: .03 }, hat: { dec: .05, hp: 6000 }, lp: 9500 },
  epic: { kick: { f0: 105, f1: 38, dec: .5, sw: .06, click: .18, drive: 1.6 }, snare: { tone: 170, tdec: .12, ndec: .4, mix: .55, hp: 800 }, tom: { f0: 150, f1: 70, dec: .6 }, crash: { dec: 2.2 }, lp: 11000 },
  house: { kick: { f0: 150, f1: 48, dec: .3, click: .22, drive: 2.1 }, clap: { dec: .15, bp: 1500 }, hat: { dec: .028, hp: 8000 }, ohat: { dec: .2, hp: 8000 } },
  jazz: { kick: { f0: 100, f1: 58, dec: .14, click: .05, drive: 1.05 }, snare: { mix: .35, ndec: .09, tone: 220 }, hat: { dec: .05, hp: 5200 }, ride: { dec: 1.1 }, lp: 11000 },
  latin: { kick: { f0: 118, f1: 54, dec: .18, click: .2, drive: 1.3 }, snare: { tone: 260, tdec: .05, ndec: .07, mix: .4 }, rim: { f: 1900, dec: .02 }, tom: { f0: 340, f1: 230, dec: .16 }, shaker: { dec: .05 } },
  lofi: { kick: { f0: 118, f1: 50, dec: .2, click: .08, drive: 1.4 }, snare: { tone: 175, mix: .45, ndec: .17, hp: 900 }, hat: { dec: .04, hp: 5000 }, lp: 5600 },
  pop: { kick: { f0: 148, f1: 50, dec: .22, click: .3, drive: 1.9 }, snare: { tone: 195, mix: .62, ndec: .2, hp: 1500 }, clap: { dec: .15 } },
  soft: { kick: { f0: 100, f1: 52, dec: .18, click: .04, drive: 1.1 }, snare: { mix: .25, ndec: .1, tone: 190 }, hat: { dec: .03, hp: 5500 }, shaker: { dec: .08 }, lp: 8000 },
  synth: { kick: { f0: 140, f1: 45, dec: .26, click: .25, drive: 2 }, snare: { tone: 170, tdec: .09, ndec: .32, mix: .7, hp: 1000 }, tom: { f0: 260, f1: 90, dec: .3 }, hat: { hp: 7000 } },
  trap: { kick: { f0: 95, f1: 38, sw: .06, dec: .75, click: .12, drive: 2.6, len: 1.1 }, snare: { tone: 210, tdec: .06, ndec: .11, mix: .72, hp: 1800 }, clap: { dec: .12, bp: 1600 }, hat: { dec: .02, hp: 8800 }, ohat: { dec: .16 } }
};
function merged(kit, voice) { const k = KITS[kit] || {}; return Object.assign({}, BASE[voice], k[voice] || {}); }

export function renderDrum(kit, voice) {
  const K = KITS[kit] || {};
  const P = merged(kit, voice), n = Math.floor(SR * P.len), out = new Float32Array(n), N = noise(hashOf(kit + voice));
  const chip = !!K.chip;
  if (voice === 'kick') {
    let ph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR, f = chip ? 40 + 150 * Math.exp(-t / .03) : P.f1 + (P.f0 - P.f1) * Math.exp(-t / P.sw);
      ph += TAU * f / SR;
      let s = chip ? (Math.sin(ph) > 0 ? .7 : -.7) * Math.exp(-t / .12) : Math.sin(ph) * Math.exp(-t / P.dec);
      if (!chip) { s += N() * Math.exp(-t / .004) * P.click; s = Math.tanh(s * P.drive); }
      out[i] = s;
    }
  } else if (voice === 'snare') {
    const hp = bq('hp', chip ? 3000 : P.hp, .7, SR), lp = bq('lp', P.lp, .7, SR);
    let p1 = 0, p2 = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      p1 += TAU * P.tone / SR; p2 += TAU * P.tone * 1.62 / SR;
      const tone = (Math.sin(p1) + .45 * Math.sin(p2)) * Math.exp(-t / P.tdec);
      const nz = lp(hp(N())) * Math.exp(-t / (chip ? .08 : P.ndec));
      out[i] = Math.tanh((tone * (1 - P.mix) * 1.6 + nz * P.mix * 1.7) * 1.2);
    }
  } else if (voice === 'clap') {
    const f = bq('bp', P.bp, P.q, SR), gaps = [0, .011, .022, .034];
    for (let i = 0; i < n; i++) {
      const t = i / SR; let e = 0;
      for (let b = 0; b < 3; b++) if (t >= gaps[b] && t < gaps[b + 1]) e = Math.exp(-(t - gaps[b]) / .0045);
      if (t >= gaps[3]) e = Math.exp(-(t - gaps[3]) / P.dec * 2.2);
      out[i] = f(N()) * e * 2.2;
    }
  } else if (voice === 'rim') {
    let ph = 0; const hp = bq('hp', 2500, .7, SR);
    for (let i = 0; i < n; i++) { const t = i / SR; ph += TAU * P.f / SR; out[i] = (Math.sin(ph) * .8 + hp(N()) * .5) * Math.exp(-t / P.dec); }
  } else if (voice === 'hat' || voice === 'ohat') {
    const ratio = [2, 3, 4.16, 5.43, 6.79, 8.21], ph = [0, 0, 0, 0, 0, 0], hp = bq('hp', P.hp, .8, SR), hp2 = bq('hp', P.hp, .8, SR);
    for (let i = 0; i < n; i++) {
      const t = i / SR; let s = 0;
      if (chip) s = N() > .2 ? 1 : -1; else for (let k = 0; k < 6; k++) { ph[k] += TAU * 205.3 * ratio[k] / SR; s += Math.sin(ph[k]) > 0 ? 1 : -1; }
      out[i] = hp2(hp(s * (chip ? .7 : .25) + N() * .35)) * Math.exp(-t / P.dec);
    }
  } else if (voice === 'ride') {
    const f = [3150, 4210, 5320, 6730, 8200], ph = f.map(() => 0), hp = bq('hp', 5500, .7, SR);
    for (let i = 0; i < n; i++) {
      const t = i / SR; let s = 0;
      for (let k = 0; k < f.length; k++) { ph[k] += TAU * f[k] / SR; s += Math.sin(ph[k]) * (.5 + .1 * k); }
      out[i] = (s * .25 * Math.exp(-t / P.dec) + hp(N()) * .2 * Math.exp(-t / .35) + Math.sin(TAU * 2500 * t) * Math.exp(-t / .012) * .5);
    }
  } else if (voice === 'shaker') {
    const f = bq('bp', P.bp, 1.3, SR);
    for (let i = 0; i < n; i++) { const t = i / SR; const e = t < P.atk ? t / P.atk : Math.exp(-(t - P.atk) / P.dec); out[i] = f(N()) * e * 2.2; }
  } else if (voice === 'tom') {
    let ph = 0;
    for (let i = 0; i < n; i++) { const t = i / SR, f = P.f1 + (P.f0 - P.f1) * Math.exp(-t / .05); ph += TAU * f / SR; out[i] = Math.sin(ph) * Math.exp(-t / P.dec) + N() * Math.exp(-t / .006) * .25; }
  } else if (voice === 'crash') {
    const hp = bq('hp', 3200, .7, SR), f = [412, 887, 1344, 2310, 3777, 5120], ph = f.map(() => 0);
    for (let i = 0; i < n; i++) {
      const t = i / SR; let s = 0;
      for (let k = 0; k < f.length; k++) { ph[k] += TAU * f[k] * (1 + .01 * Math.sin(t * 3 + k)) / SR; s += Math.sin(ph[k]) * .12; }
      const e = Math.exp(-t / P.dec);
      out[i] = (hp(N()) * .6 + s) * e * Math.min(1, t / .002);
    }
  }
  if (K.lp && !chip) { const lp = bq('lp', K.lp, .7, SR); for (let i = 0; i < n; i++) out[i] = lp(out[i]); }
  fadeEnds(out, 0, 12);
  return normalise(out, voice === 'kick' ? .95 : voice === 'crash' || voice === 'ride' ? .7 : .85);
}
function hashOf(s) { let h = 2166136261; for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 16777619); } return h >>> 0; }

/* ---------- played notes ---------- */
function ks(f, dur, o) {                       // Karplus-Strong string with a tuned fractional delay
  const n = Math.floor(SR * dur), out = new Float32Array(n), N = noise(hashOf('ks' + f.toFixed(2) + o.name));
  const mix = o.mix, ntot = SR / f - (1 - mix), L = Math.max(2, Math.floor(ntot)), d = ntot - L, a = (1 - d) / (1 + d);
  const buf = new Float32Array(L);
  let prev = 0;
  for (let i = 0; i < L; i++) { const w = N(); prev = prev * o.smooth + w * (1 - o.smooth); buf[i] = prev * (o.smooth > 0 ? 1 / Math.sqrt(1 - o.smooth * o.smooth) * .6 : 1); }
  const g = Math.exp(-6.9 / (o.t60 * f));
  let idx = 0, pd = 0, apx = 0, apy = 0;
  for (let i = 0; i < n; i++) {
    const dl = buf[idx], lpOut = mix * dl + (1 - mix) * pd; pd = dl;
    const y = a * lpOut + apx - a * apy; apx = lpOut; apy = y;
    const v = y * g;
    buf[idx] = v; idx = (idx + 1) % L;
    out[i] = v;
  }
  if (o.body) { const lp = bq('bp', o.body, 1.2, SR); for (let i = 0; i < n; i++) out[i] += lp(out[i]) * .6; }
  return out;
}
function modal(f, dur, parts, o) {
  const n = Math.floor(SR * dur), out = new Float32Array(n), N = noise(hashOf('modal' + f));
  for (const [r, a, t60] of parts) {
    const fr = f * r; if (fr > SR * .45) continue;
    const k = 6.9 / t60;
    for (let i = 0; i < n; i++) { const t = i / SR; out[i] += Math.sin(TAU * fr * t) * a * Math.exp(-t * k); }
  }
  if (o && o.trem) for (let i = 0; i < n; i++) { const t = i / SR; out[i] *= 1 - o.trem * .5 * (1 - Math.cos(TAU * o.tremHz * t)); }
  if (o && o.click) { const hp = bq('bp', o.click, 1, SR); for (let i = 0; i < SR * .02; i++) out[i] += hp(N()) * Math.exp(-i / SR / .004) * .35; }
  return out;
}

function piano(m) {
  const f0 = midiHz(m), dur = clamp(7.2 - (m - 36) * .055, 2.4, 6.2), n = Math.floor(SR * dur), out = new Float32Array(n);
  const base = clamp(9.5 - (m - 30) * .1, 2.2, 8.5);                     // how long the first partial rings (seconds)
  const B = .00006 * Math.pow(2, (m - 60) / 14) + .00004 * (m > 84 ? (m - 84) * .3 : 0);   // string stiffness -> slightly stretched partials
  const nP = Math.max(3, Math.min(18, Math.floor(SR * .42 / f0)));
  const det = [.00028 + m * .000002, -(.00028 + m * .000002)];
  const bright = clamp(1.25 - (m - 40) * .006, .55, 1.2);
  const parts = [];
  for (let k = 1; k <= nP; k++) {
    const fk = f0 * k * Math.sqrt(1 + B * k * k);
    if (fk > SR * .44) break;
    const amp = Math.pow(1 / k, .72 * bright + .15) * Math.abs(Math.sin(Math.PI * k * .115)) * (k === 1 ? 1.05 : 1);
    parts.push([fk, amp, base / (1 + .62 * (k - 1) * (k > 4 ? 1.2 : 1))]);
  }
  for (const [fk, amp, t60] of parts) {
    const kk = 6.9 / t60, w1 = TAU * fk * (1 + det[0]) / SR, w2 = TAU * fk * (1 + det[1]) / SR, ph0 = fk * .37;
    let p1 = ph0, p2 = ph0 * 1.7;
    const lim = Math.min(n, Math.floor(SR * t60 * 1.15));
    // two strings beat slowly; a quick initial decay (prompt sound) then a slower one (after-sound)
    for (let i = 0; i < lim; i++) {
      const t = i / SR, e = Math.exp(-t * kk) * (.62 + .38 * Math.exp(-t * kk * 5));
      out[i] += (Math.sin(p1) + Math.sin(p2)) * .5 * amp * e;
      p1 += w1; p2 += w2;
    }
  }
  const N = noise(hashOf('pn' + m)), bp = bq('bp', clamp(f0 * 5, 900, 5200), 1.4, SR), lo = bq('lp', 1200, .7, SR);
  for (let i = 0; i < SR * .05; i++) { const t = i / SR; out[i] += (bp(N()) * .5 * Math.exp(-t / .006) + lo(N()) * .5 * Math.exp(-t / .016)) * (.09 + .04 * bright); }
  for (let i = 0; i < n; i++) { const t = i / SR; out[i] *= t < .0018 ? t / .0018 : 1; }
  return out;
}

function epiano(m) {
  const f = midiHz(m), dur = clamp(5.2 - (m - 40) * .04, 2, 5), n = Math.floor(SR * dur), out = new Float32Array(n);
  const I0 = 1.5 + clamp((72 - m) * .02, -.5, 1);
  for (let i = 0; i < n; i++) {
    const t = i / SR, idx = I0 * Math.exp(-t / .55) + .22;
    const mod = Math.sin(TAU * f * t) * idx;
    const car = Math.sin(TAU * f * t + mod);
    const tine = Math.sin(TAU * f * 7 * t + Math.sin(TAU * f * 14 * t) * .5) * .16 * Math.exp(-t / .07);
    const amp = Math.exp(-t / 1.9) * (t < .003 ? t / .003 : 1);
    out[i] = (car * .85 + Math.sin(TAU * f * 2 * t) * .12 * Math.exp(-t / .9) + tine) * amp;
  }
  return out;
}

const NAMES = {
  piano, epiano,
  guitar: m => ks(midiHz(m), clamp(4.5 - (m - 40) * .03, 1.8, 4), { name: 'g', mix: .5, smooth: .1, t60: 2.8, body: 220 }),
  nylon: m => ks(midiHz(m), clamp(4 - (m - 40) * .03, 1.6, 3.5), { name: 'n', mix: .5, smooth: .55, t60: 2.2, body: 190 }),
  pluck: m => ks(midiHz(m), 1.9, { name: 'p', mix: .62, smooth: .2, t60: 1.1 }),
  vibes: m => modal(midiHz(m), 4.2, [[1, 1, 3.8], [3.98, .36, 1.5], [10.1, .12, .5]], { trem: .35, tremHz: 4.6, click: 3000 }),
  bell: m => modal(midiHz(m), 5, [[1, 1, 4.2], [2, .5, 2.6], [2.76, .65, 2], [4.07, .28, 1.3], [5.4, .3, 1], [8.93, .13, .55]], { click: 5200 }),
  upright: m => {
    const f = midiHz(m), n = Math.floor(SR * 1.5), out = new Float32Array(n), N = noise(hashOf('up' + m)), lo = bq('lp', 420, .7, SR);
    for (let k = 1; k <= 10; k++) {
      const fk = f * k * (1 + .00012 * k * k); if (fk > SR * .4) break;
      const a = Math.pow(1 / k, 1.15), kk = 6.9 / (1.1 / (1 + .7 * (k - 1)));
      for (let i = 0; i < n; i++) out[i] += Math.sin(TAU * fk * i / SR) * a * Math.exp(-i / SR * kk);
    }
    for (let i = 0; i < SR * .03; i++) out[i] += lo(N()) * Math.exp(-i / SR / .006) * .5;
    for (let i = 0; i < n; i++) { const t = i / SR; out[i] *= t < .004 ? t / .004 : 1; }
    return out;
  }
};
export const SAMPLED = new Set(Object.keys(NAMES));
export const DRUMS = new Set(['kick', 'snare', 'clap', 'rim', 'hat', 'ohat', 'ride', 'shaker', 'tom', 'crash']);

export function renderNote(inst, midi) {
  const a = NAMES[inst](midi);
  fadeEnds(a, 0, 20);
  return normalise(a, inst === 'upright' ? .9 : inst === 'piano' ? .8 : .75);
}
