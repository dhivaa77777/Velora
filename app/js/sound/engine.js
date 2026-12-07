/* Velora - js/sound/engine.js: turns a composed track into sound. A "rig" is one song's mixing desk: six buses (drums, bass, keys,
   pad, lead, effects), a reverb and a tempo-synced ping-pong delay shared by the buses, a ducking ("sidechain") gain driven by the
   kick, and a master chain (high-pass, tone, soft saturation, compressor, limiter). The same code runs in a real AudioContext and
   in an OfflineAudioContext, so the tests can render a song and measure it. */
import { GENRES } from './genres.js';
import { renderDrum, renderNote, SAMPLED, DRUMS, SR } from './samples.js';
import { playLive, LIVE } from './voices.js';

const BUS_OF = {
  kick: 'drums', snare: 'drums', clap: 'drums', rim: 'drums', hat: 'drums', ohat: 'drums', ride: 'drums', shaker: 'drums', tom: 'drums', crash: 'drums',
  sub: 'bass', bass808: 'bass', reese: 'bass', sawbass: 'bass', tribass: 'bass', upright: 'bass',
  pad: 'pad', strings: 'pad', choir: 'pad',
  lead: 'lead', flute: 'lead', pulse: 'lead', chip: 'lead',
  riser: 'fx', impact: 'fx'
};
const busFor = (e, G) => (e.x && e.x.lead && (SAMPLED.has(e.i) || e.i === 'supersaw')) ? 'lead' : (BUS_OF[e.i] || 'keys');
export const MASTER = .2;                 // overall loudness so that a song sits around -16 dB (leaves room for the phone volume)
/* per-bus clean-up, after the mix-engineer skill's per-stem chains (claude-ai-music-skills, public on GitHub): bass high-pass 30 Hz and a
   mud cut near 200 Hz, keyboards high-pass 40 Hz and a mud cut near 300 Hz, strings/pads a gentle top tame, leads a presence lift near 3 kHz */
const EQ = {
  bass: [['highpass', 30, 0, .7], ['peaking', 210, -2.5, .9]],
  keys: [['highpass', 40, 0, .7], ['peaking', 300, -2, .8], ['peaking', 2500, 1, .8], ['highshelf', 9000, -1.5, .7]],
  pad: [['highpass', 60, 0, .7], ['peaking', 250, -1.5, .8], ['highshelf', 9000, -1, .7]],
  lead: [['highpass', 120, 0, .7], ['peaking', 3000, 1.5, 1.2], ['highshelf', 8000, -1.5, .7]],
  drums: [['highpass', 25, 0, .7]]
};
const BUS = {                       // trim, reverb send, delay send
  drums: [1, .09, 0], bass: [.95, 0, 0], keys: [.82, .3, .12], pad: [.62, .5, .08], lead: [.78, .34, .5], fx: [.8, .5, 0]
};

/* ---------- sample cache (global, shared by every rig) ---------- */
const cache = new Map(), ctxBuffers = new WeakMap();
let cacheBytes = 0;
const keyOf = (e, kit) => DRUMS.has(e.i) ? 'd:' + kit + ':' + e.i : 'n:' + e.i + ':' + e.n;
function need(track) {
  const G = GENRES[track.genre], kit = G ? G.kit : 'pop', want = new Map();
  for (const e of track.events) { if (DRUMS.has(e.i) || SAMPLED.has(e.i)) { const k = keyOf(e, kit); if (!want.has(k)) want.set(k, e); } }
  return { want, kit };
}
function build(key, e, kit) {
  if (cache.has(key)) return cache.get(key);
  const a = DRUMS.has(e.i) ? renderDrum(kit, e.i) : renderNote(e.i, e.n);
  cache.set(key, a); cacheBytes += a.byteLength;
  return a;
}
/** render every sound the track needs (yields now and then so the page stays smooth) */
export async function prepare(track, onProgress, keepKeys) {
  const { want, kit } = need(track), keys = [...want.keys()];
  if (cacheBytes > 160e6) { for (const k of [...cache.keys()]) if (!want.has(k) && !(keepKeys && keepKeys.has(k))) { cacheBytes -= cache.get(k).byteLength; cache.delete(k); } }
  let n = 0, t0 = Date.now();
  for (const k of keys) {
    build(k, want.get(k), kit);
    if (++n % 3 === 0 || Date.now() - t0 > 30) { if (onProgress) onProgress(n / keys.length); await new Promise(r => setTimeout(r, 0)); t0 = Date.now(); }
  }
  if (onProgress) onProgress(1);
  return new Set(keys);
}
function audioBuffer(ctx, key, e, kit) {
  let m = ctxBuffers.get(ctx); if (!m) ctxBuffers.set(ctx, m = new Map());
  let b = m.get(key);
  if (!b) { const a = build(key, e, kit); b = ctx.createBuffer(1, a.length, SR); b.copyToChannel(a, 0); m.set(key, b); }
  return b;
}

/* ---------- impulse response for the reverb ---------- */
const irCache = new Map();
function impulse(ctx, secs) {
  const key = ctx.sampleRate + ':' + secs;
  if (irCache.has(key)) return irCache.get(key);
  const sr = ctx.sampleRate, n = Math.floor(sr * secs), ir = ctx.createBuffer(2, n, sr);
  for (let c = 0; c < 2; c++) {
    const d = ir.getChannelData(c); let seed = 7771 + c * 313, lp = 0;
    for (let i = 0; i < n; i++) {
      seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
      const w = seed / 2147483648 - 1, t = i / sr, damp = .12 + .75 * Math.exp(-t / (secs * .35));   // the tail gets darker
      lp += (w - lp) * damp;
      const pre = t < .014 ? 0 : 1, e = Math.pow(1 - i / n, 2.2) * Math.exp(-t * 4.6 / secs);
      d[i] = lp * e * pre * (t < .12 ? .6 + t * 3.3 : 1);
    }
  }
  irCache.set(key, ir);
  return ir;
}
function satCurve(amount) {
  const k = 1 + amount * 4, n = 1024, c = new Float32Array(n), nm = Math.tanh(k);
  for (let i = 0; i < n; i++) { const x = i / (n - 1) * 2 - 1; c[i] = Math.tanh(k * x) / nm; }
  return c;
}
function textureBuffer(ctx, kind) {
  const sr = ctx.sampleRate, n = sr * 6, b = ctx.createBuffer(2, n, sr);
  for (let c = 0; c < 2; c++) {
    const d = b.getChannelData(c); let seed = 99 + c * 17, lp = 0, lp2 = 0;
    for (let i = 0; i < n; i++) {
      seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
      const w = seed / 2147483648 - 1;
      if (kind === 'vinyl') { lp += (w - lp) * .35; let s = lp * .05; if ((seed >>> 8) % 9000 === 0) s += (w > 0 ? 1 : -1) * (.3 + (seed & 255) / 600); d[i] = s; }
      else if (kind === 'tape') { lp += (w - lp) * .12; lp2 += (lp - lp2) * .5; d[i] = lp2 * .4; }
      else if (kind === 'rain') { lp += (w - lp) * .5; d[i] = lp * (.25 + .2 * Math.sin(i / sr * 3.1 + c)); }
      else { lp += (w - lp) * .02; d[i] = lp * 1.6; }
    }
  }
  return b;
}

/* ---------- the rig ---------- */
export function makeRig(ctx, track, opts) {
  opts = opts || {};
  // 5.0.1 "lite" (a phone or a weak PC): the same song with a lighter desk - a shorter reverb (the costliest part, done live for
  // every sample), no chorus, no gated reverb, saturation without oversampling - so the sound chip never runs out of time
  const lite = !!opts.lite;
  const G = GENRES[track.genre] || GENRES.pop, fx0 = G.fx || {}, spb = 60 / track.bpm;
  const fx = lite ? Object.assign({}, fx0, { chorus: 0, gate: false, rev: fx0.rev ? [Math.min(1.2, fx0.rev[0]), fx0.rev[1]] : [1.2, .2] }) : fx0;
  const out = ctx.createGain(); out.gain.value = opts.level == null ? 1 : opts.level;
  // master chain
  const hp = ctx.createBiquadFilter(); hp.type = 'highpass'; hp.frequency.value = 28; hp.Q.value = .6;
  const lowS = ctx.createBiquadFilter(); lowS.type = 'lowshelf'; lowS.frequency.value = 90; lowS.gain.value = 1.2;
  const presence = ctx.createBiquadFilter(); presence.type = 'peaking'; presence.frequency.value = 2800; presence.Q.value = .7; presence.gain.value = .8;
  const lp = ctx.createBiquadFilter(); lp.type = 'lowpass'; lp.frequency.value = Math.min(fx.lp || 16000, ctx.sampleRate * .45); lp.Q.value = .5;
  const sat = ctx.createWaveShaper(); sat.curve = satCurve(fx.sat == null ? .3 : fx.sat); sat.oversample = lite ? 'none' : '2x';
  const comp = ctx.createDynamicsCompressor(); comp.threshold.value = -17; comp.knee.value = 14; comp.ratio.value = 3.2; comp.attack.value = .012; comp.release.value = .22;
  const lim = ctx.createDynamicsCompressor(); lim.threshold.value = -3; lim.knee.value = 0; lim.ratio.value = 20; lim.attack.value = .002; lim.release.value = .09;
  const trim = ctx.createGain(); trim.gain.value = (opts.trim || 1) * .9;   // true peak about -1 dB, as the mastering skill asks
  const sum = ctx.createGain(); sum.gain.value = MASTER * (fx.gain || 1);
  const sw = ctx.createBiquadFilter(); sw.type = 'highpass'; sw.frequency.value = 20; sw.Q.value = .7;   // the build-up sweep (opens over a riser, drops back at the chorus)
  sum.connect(hp); hp.connect(sw); sw.connect(lowS); lowS.connect(presence); presence.connect(lp); lp.connect(sat); sat.connect(comp); comp.connect(lim); lim.connect(trim); trim.connect(out);
  // reverb
  const revSecs = Math.max(.6, (fx.rev || [1.8, .2])[0]), revWet = (fx.rev || [1.8, .2])[1];
  const conv = ctx.createConvolver(); conv.buffer = impulse(ctx, revSecs); conv.normalize = true;
  const revIn = ctx.createGain(), revOut = ctx.createGain(); revOut.gain.value = revWet * 2.1;
  revIn.connect(conv); conv.connect(revOut); revOut.connect(sum);
  // ping-pong delay
  const del = fx.del || [.75, .3, .1], dt = Math.max(.05, Math.min(1.9, del[0] * spb));
  const dIn = ctx.createGain(), dOut = ctx.createGain(); dOut.gain.value = del[2] * 3.2;
  const dl = ctx.createDelay(2), dr = ctx.createDelay(2), fb1 = ctx.createGain(), fb2 = ctx.createGain(), dlp = ctx.createBiquadFilter();
  dl.delayTime.value = dt; dr.delayTime.value = dt; fb1.gain.value = Math.min(.8, del[1]); fb2.gain.value = Math.min(.8, del[1]);
  dlp.type = 'lowpass'; dlp.frequency.value = 3600; dlp.Q.value = .4;
  dIn.connect(dlp); dlp.connect(dl); dl.connect(fb1); fb1.connect(dr); dr.connect(fb2); fb2.connect(dl);
  let pl = null, pr = null;
  if (ctx.createStereoPanner) { pl = ctx.createStereoPanner(); pr = ctx.createStereoPanner(); pl.pan.value = -.6; pr.pan.value = .6; dl.connect(pl); dr.connect(pr); pl.connect(dOut); pr.connect(dOut); } else { dl.connect(dOut); dr.connect(dOut); }
  dOut.connect(sum);
  // buses
  const nodes = [];
  const bus = {}, ducked = { bass: .55, pad: 1, keys: .8 }, duckDepth = fx.duck || 0;
  for (const name of Object.keys(BUS)) {
    const [lv, rv, dv] = BUS[name], inG = ctx.createGain(); inG.gain.value = lv * ((G.mix && G.mix[name + 'Bus']) || 1);
    const eq = EQ[name] ? EQ[name].map(([type, f, g, q]) => { const b = ctx.createBiquadFilter(); b.type = type; b.frequency.value = f; b.gain.value = g || 0; b.Q.value = q || .7; return b; }) : [];
    let tail = inG; for (const b of eq) { tail.connect(b); tail = b; }
    const duck = ctx.createGain(); tail.connect(duck); duck.connect(sum);
    // stereo chorus on keys and pads (after the "tuna" effects library): two slowly moving delays panned apart widen the sound, mono-safe
    if ((fx.chorus || 0) > 0 && (name === 'pad' || name === 'keys') && ctx.createStereoPanner) {
      for (const side of [-1, 1]) {
        const d = ctx.createDelay(.05); d.delayTime.value = .016 + (side > 0 ? .004 : 0);
        const lfo = ctx.createOscillator(); lfo.frequency.value = side < 0 ? .31 : .43;
        const lg = ctx.createGain(); lg.gain.value = .0035; lfo.connect(lg); lg.connect(d.delayTime); lfo.start(0); nodes.push(lfo);
        const p = ctx.createStereoPanner(); p.pan.value = side * .85; const w = ctx.createGain(); w.gain.value = fx.chorus * .5;
        tail.connect(d); d.connect(p); p.connect(w); w.connect(duck);
      }
    }
    const rs = ctx.createGain(); rs.gain.value = rv; tail.connect(rs); rs.connect(revIn);
    const ds = ctx.createGain(); ds.gain.value = dv; tail.connect(ds); ds.connect(dIn);
    bus[name] = { in: inG, duck };
  }
  // texture (vinyl crackle / tape hiss / air / rain)
  if (fx.tex) { const s = ctx.createBufferSource(); s.buffer = textureBuffer(ctx, fx.tex); s.loop = true; const g = ctx.createGain(); g.gain.value = fx.tex === 'vinyl' ? .55 : fx.tex === 'rain' ? .05 : .03; s.connect(g); g.connect(sum); s.start(0); nodes.push(s); }
  // gated reverb (synthwave's big, sudden-stop snare): a short hall that a gate shuts 0.2 s after every snare / clap
  let gate = null;
  if (fx.gate) {
    const gc = ctx.createConvolver(); gc.buffer = impulse(ctx, 1.3); gc.normalize = true;
    gate = ctx.createGain(); gate.gain.value = 0;
    const gin = ctx.createGain(); gin.gain.value = .9; const gout = ctx.createGain(); gout.gain.value = 1.3;
    gin.connect(gc); gc.connect(gate); gate.connect(gout); gout.connect(sum);
    gate.input = gin;
  }
  let openHat = null;
  const kit = G.kit;

  function duckAt(t, depth) {
    for (const nm of Object.keys(ducked)) {
      const p = bus[nm].duck.gain, d = depth * ducked[nm];
      p.setValueAtTime(1, t); p.linearRampToValueAtTime(1 - d, t + .012); p.setTargetAtTime(1, t + .04, .11);
    }
  }
  function schedule(e, t) {
    const when = t + e.b * spb, dur = Math.max(.04, e.d * spb), name = busFor(e, G), dest = bus[name].in;
    if (DRUMS.has(e.i)) {
      const key = keyOf(e, kit), s = ctx.createBufferSource(); s.buffer = audioBuffer(ctx, key, e, kit);
      const g = ctx.createGain(); g.gain.value = e.v * .95; s.connect(g);
      if (e.x && e.x.pan && ctx.createStereoPanner) { const p = ctx.createStereoPanner(); p.pan.value = e.x.pan; g.connect(p); p.connect(dest); } else g.connect(dest);
      s.start(when);
      if (gate && (e.i === 'snare' || e.i === 'clap')) { const q = ctx.createGain(); q.gain.value = .8; g.connect(q); q.connect(gate.input); gate.gain.setValueAtTime(1, when); gate.gain.setValueAtTime(1, when + .19); gate.gain.linearRampToValueAtTime(0, when + .215); }
      if (e.i === 'ohat') openHat = g; else if (e.i === 'hat' && openHat) { openHat.gain.setTargetAtTime(0, when, .012); openHat = null; }
      if (e.i === 'kick' && duckDepth > 0) duckAt(when, duckDepth);
      return;
    }
    if (SAMPLED.has(e.i)) {
      const key = keyOf(e, kit), s = ctx.createBufferSource(); s.buffer = audioBuffer(ctx, key, e, kit);
      const g = ctx.createGain(); s.connect(g);
      const ring = e.i === 'bell' || e.i === 'vibes' ? 1.6 : e.i === 'piano' || e.i === 'epiano' ? 1 : .8;       // how long the note keeps ringing after its length
      const rel = Math.max(.12, Math.min(1.2, .12 + (e.i === 'piano' ? .25 : 0) + (e.i === 'bell' ? .9 : 0)));
      const endAt = when + dur * ring + (e.i === 'bell' ? 1.2 : .05);
      g.gain.setValueAtTime(e.v, when); g.gain.setValueAtTime(e.v, endAt); g.gain.setTargetAtTime(0, endAt, rel / 3);
      if (e.x && e.x.pan && ctx.createStereoPanner) { const p = ctx.createStereoPanner(); p.pan.value = e.x.pan; g.connect(p); p.connect(dest); } else g.connect(dest);
      s.start(when); try { s.stop(endAt + rel * 1.6 + .1); } catch (err) { /* */ }
      return;
    }
    if (e.i === 'riser') { const len = e.d * spb; sw.frequency.setValueAtTime(20, when); sw.frequency.exponentialRampToValueAtTime(900, when + len * .97); sw.frequency.setValueAtTime(20, when + len + .02); }
    if (LIVE.has(e.i)) playLive(ctx, e.i, e.n, when, e.i === 'riser' ? e.d * spb : dur, e.v, dest, e.x);
  }
  function dispose() { for (const n of nodes) { try { n.stop(); } catch (e) { /* */ } } try { out.disconnect(); } catch (e) { /* */ } }
  return { out, schedule, dispose, spb, bus, master: { comp, lim, trim } };
}

/** render a track (or its first `seconds`) offline; returns { l, r, sampleRate } - used by the tests */
export async function renderOffline(track, seconds, OfflineCtx) {
  const sr = 44100, length = Math.floor(sr * seconds), ctx = new OfflineCtx(2, length, sr);
  await prepare(track);
  const rig = makeRig(ctx, track); rig.out.connect(ctx.destination);
  const lastBeat = seconds / rig.spb + 1;
  for (const e of track.events) { if (e.b > lastBeat) break; rig.schedule(e, 0); }
  const buf = await ctx.startRendering();
  return { l: buf.getChannelData(0), r: buf.getChannelData(1), sampleRate: sr };
}
