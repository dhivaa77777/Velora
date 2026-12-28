/* Velora - js/gallery/shoot.js: PHOTO SHOOT (6.2, PC and phone). Glass birds, bottles, orbs and paper planes fly across a soft night sky; each one carries one
   of your photos, frosted so only its colours show. Shoot one (mouse click / Space on a PC, a tap on a phone) and it bursts into glass; the photo opens in a
   card for 3 to 5 seconds while the game keeps flying. A missed shot costs nothing. It never ends: "Finish" shows what you found.
   Everything is drawn here, on one canvas, from the library already on screen - nothing is sent anywhere and no photo is changed. The photos in the
   targets are never the Contact Sheet ones (live.js pool). The flying itself (launch / advance / hit / deal / fitBox) is plain maths, exported so tests can use it. */
import { onPhone } from '../core/env.js';
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { isFav, display, tierFor } from './lib.js';
import { pool, fitStage, monthOf } from './live.js';
import { want } from '../core/images.js';
import { img, heart, reduced } from './fx.js';
import { keepAwake } from './awake.js';
import { focusOf } from './marks.js';
import { featOn } from '../core/features.js';
import { isOpen } from './viewer.js';

/* ------------------------------------------------------------------ the flying (pure) */
export const LEVELS = { calm: { name: 'Calm', every: 1.5, max: 4, speed: .78 }, normal: { name: 'Normal', every: 1.05, max: 6, speed: 1 }, fast: { name: 'Fast', every: .72, max: 8, speed: 1.3 } };
export const KINDS = ['bird', 'bottle', 'orb', 'plane'];
const SCALE = { bird: 1, bottle: .95, orb: .8, plane: .95 };

export function pickKind(rnd, golden) { if (golden) return 'orb'; const r = rnd(); return r < .34 ? 'bird' : r < .6 ? 'bottle' : r < .9 ? 'orb' : 'plane'; }

/** A new target about to fly across a stage of w x h pixels (all speeds are in stage sizes per second, so a phone and a big screen feel the same). */
export function launch(kind, w, hh, rnd, golden = false) {
  const size = Math.max(40, Math.min(96, Math.min(w, hh) * .12)) * (SCALE[kind] || 1) * (golden ? 1.12 : 1);
  const dir = rnd() < .5 ? 1 : -1;
  const t = { kind, size, dir, x: 0, y: 0, vx: 0, vy: 0, g: 0, rot: 0, vr: 0, age: 0, y0: 0, amp: 0, freq: 0, phase: rnd() * 6.283, golden, trail: [] };
  if (kind === 'bird') { t.x = dir > 0 ? -size * 2 : w + size * 2; t.y0 = t.y = hh * (.14 + rnd() * .34); t.vx = dir * w * (.2 + rnd() * .14); t.amp = hh * (.02 + rnd() * .04); t.freq = 1.4 + rnd() * 1.2; }
  else if (kind === 'bottle') { t.x = w * (.18 + rnd() * .64); t.y = hh + size * 1.5; const apex = hh * (.26 + rnd() * .3); t.g = hh * 1.25; t.vy = -Math.sqrt(2 * t.g * (t.y - apex)); t.vx = (rnd() - .5) * w * .34; t.vr = (rnd() - .5) * 6; t.rot = rnd() * 6.283; }
  else if (kind === 'orb') { t.x = dir > 0 ? -size : w + size; t.y = hh * (.5 + rnd() * .3); t.vx = dir * w * (.26 + rnd() * .14); t.vy = -hh * (.55 + rnd() * .25); t.g = hh * .7; t.vr = (rnd() - .5) * 2; }
  else { t.x = dir > 0 ? -size * 2 : w + size * 2; t.y0 = t.y = hh * (.12 + rnd() * .26); t.vx = dir * w * (.15 + rnd() * .1); t.vy = hh * (.025 + rnd() * .05); t.amp = hh * .03; t.freq = 1 + rnd(); }
  return t;
}

/** Moves a target on by dt seconds. Returns false when it has left the stage (it was missed). */
export function advance(t, dt, w, hh) {
  t.age += dt;
  if (t.kind === 'bird') { t.x += t.vx * dt; t.y = t.y0 + Math.sin(t.age * t.freq + t.phase) * t.amp; t.rot = Math.atan2(Math.cos(t.age * t.freq + t.phase) * t.amp * t.freq, Math.abs(t.vx)) * .6; }
  else if (t.kind === 'plane') { t.x += t.vx * dt; t.y0 += t.vy * dt; t.y = t.y0 + Math.sin(t.age * t.freq + t.phase) * t.amp; t.rot = Math.atan2(t.vy + Math.cos(t.age * t.freq + t.phase) * t.amp * t.freq, Math.abs(t.vx)) * .8; }
  else { t.vy += t.g * dt; t.x += t.vx * dt; t.y += t.vy * dt; t.rot += t.vr * dt; }
  const m = t.size * 3;
  if (t.age < .4) return true;
  return !(t.x < -m || t.x > w + m || t.y > hh + m * 1.2 || (t.y < -m * 2 && t.vy < 0 && t.kind !== 'bottle' && t.kind !== 'orb'));
}

/** Did a shot at (x, y) hit? pad = how forgiving (a finger needs more than a mouse). The bottle is a capsule; the others a circle. */
export function hit(t, x, y, pad = 0) {
  if (t.kind === 'bottle') {
    const hl = t.size * .8, ax = Math.cos(t.rot), ay = Math.sin(t.rot), dx = x - t.x, dy = y - t.y;
    const k = Math.max(-hl, Math.min(hl, dx * ax + dy * ay)), px = t.x + ax * k - x, py = t.y + ay * k - y, r = t.size * .5 + pad;
    return px * px + py * py <= r * r;
  }
  const r = t.size * (t.kind === 'bird' ? 1 : t.kind === 'plane' ? .9 : 1) + pad, dx = x - t.x, dy = y - t.y;
  return dx * dx + dy * dy <= r * r;
}

/** The next photo for a target: one not shown yet this round; when all were shown the round starts over. mode 'fav' prefers hearted photos. */
export function deal(photos, used, rnd = Math.random, wantFav = false) {
  if (!photos.length) return null;
  let open = photos.filter(p => !used.has(p.key));
  if (!open.length) { used.clear(); open = photos; }
  const pool2 = wantFav ? open.filter(isFav) : open;
  const from = pool2.length ? pool2 : open;
  const p = from[Math.floor(rnd() * from.length)];
  used.add(p.key);
  return p;
}

/** The biggest box with this width / height ratio that fits in maxW x maxH. */
export function fitBox(ratio, maxW, maxH) { const r = ratio > 0.1 && ratio < 10 ? ratio : 1.5; const w = Math.min(maxW, maxH * r); return { w: Math.round(w), h: Math.round(w / r) }; }

/* ------------------------------------------------------------------ drawing helpers */
const rgba = (hex, a) => { const c = String(hex || '').replace('#', ''); if (!/^[0-9a-f]{6}$/i.test(c)) return 'rgba(184,156,255,' + a + ')'; return 'rgba(' + parseInt(c.slice(0, 2), 16) + ',' + parseInt(c.slice(2, 4), 16) + ',' + parseInt(c.slice(4, 6), 16) + ',' + a + ')'; };
const GOLD = '#ffd36a';

function path(points) { const p = new Path2D(); points.forEach(([x, y], i) => i ? p.lineTo(x, y) : p.moveTo(x, y)); p.closePath(); return p; }
const BIRD = (() => { const p = new Path2D(); p.moveTo(1.1, -.04); p.lineTo(.8, -.1); p.bezierCurveTo(.7, -.27, .45, -.29, .25, -.25); p.bezierCurveTo(-.2, -.21, -.55, -.1, -1.1, -.22); p.lineTo(-.86, -.02); p.lineTo(-1.1, .15); p.bezierCurveTo(-.6, .1, -.25, .32, .2, .32); p.bezierCurveTo(.55, .32, .76, .16, .8, .0); p.closePath(); return p; })();           // 6.4: a bird with a head, a forked tail and a belly
const PLANE = (() => { const p = new Path2D(); p.moveTo(1.12, 0); p.quadraticCurveTo(.1, -.2, -.9, -.64); p.quadraticCurveTo(-.62, -.28, -.46, 0); p.quadraticCurveTo(-.62, .28, -.9, .64); p.quadraticCurveTo(.1, .2, 1.12, 0); p.closePath(); return p; })();
const BOTTLE = (() => { const p = new Path2D(); p.moveTo(-1.1, -.3); p.quadraticCurveTo(-1.1, -.44, -.95, -.44); p.lineTo(.3, -.44); p.bezierCurveTo(.55, -.44, .58, -.14, .7, -.13); p.lineTo(1.1, -.13); p.quadraticCurveTo(1.2, -.13, 1.2, -.05); p.lineTo(1.2, .05); p.quadraticCurveTo(1.2, .13, 1.1, .13); p.lineTo(.7, .13); p.bezierCurveTo(.58, .14, .55, .44, .3, .44); p.lineTo(-.95, .44); p.quadraticCurveTo(-1.1, .44, -1.1, .3); p.closePath(); return p; })();
const CIRCLE = (() => { const p = new Path2D(); p.arc(0, 0, 1, 0, Math.PI * 2); return p; })();

/** Soft light for the glow behind things: one small radial sprite per colour (drawn bigger with "lighter"); far cheaper on a phone than shadowBlur. */
const glows = new Map();
function glow(color) {
  let g = glows.get(color); if (g) return g;
  g = document.createElement('canvas'); g.width = g.height = 96;
  const x = g.getContext('2d'), r = x.createRadialGradient(48, 48, 0, 48, 48, 48);
  r.addColorStop(0, rgba(color, .85)); r.addColorStop(.3, rgba(color, .34)); r.addColorStop(.65, rgba(color, .08)); r.addColorStop(1, rgba(color, 0));
  x.fillStyle = r; x.fillRect(0, 0, 96, 96); glows.set(color, g); return g;
}

/** A wing from the shoulder to a tip that swings up and down with the flap (unit space, facing +x). */
function wing(c, k, flap) {
  const ty = -.1 - 1.15 * flap * k, tx = -.5 * k - .1;
  c.beginPath(); c.moveTo(.4, -.1); c.bezierCurveTo(.18, ty * .35 - .16, -.05, ty * .9, tx, ty); c.bezierCurveTo(-.42, ty * .5, -.28, .02, -.34, .02); c.bezierCurveTo(-.05, .1, .3, 0, .4, -.1); c.closePath();
}

/** One glass target (unit size 1, centred, facing +x): a frosted-glass body that only shows the colours of its photo, an edge that catches light
    (brighter toward the rim, like real glass), a shine, and a soft bloom around it. acc = the accent colour. */
export function drawTarget(c, t, acc, now) {
  const tone = t.golden ? GOLD : acc, flap = Math.sin(t.age * 15 + t.phase), calm = reduced();
  if (t.trail.length > 2) {                                   // a ribbon of light behind it
    c.save(); c.lineCap = 'round'; c.lineJoin = 'round'; c.globalCompositeOperation = 'lighter';
    for (let i = 1; i < t.trail.length; i++) { const a = t.trail[i - 1], b = t.trail[i], k = i / t.trail.length; c.strokeStyle = rgba(tone, .2 * k); c.lineWidth = t.size * .46 * k; c.beginPath(); c.moveTo(a[0], a[1]); c.lineTo(b[0], b[1]); c.stroke(); }
    c.restore();
  }
  c.save(); c.globalCompositeOperation = 'lighter'; c.globalAlpha = (t.golden ? .95 : .6) * (calm ? .7 : 1);        // the bloom
  const gs = t.size * (t.golden ? 4.4 : 3.4); c.drawImage(glow(tone), t.x - gs / 2, t.y - gs / 2, gs, gs); c.restore();
  c.save(); c.translate(t.x, t.y); c.rotate(t.rot); if (t.kind === 'bird' && t.dir < 0) c.scale(-1, 1);
  c.scale(t.size, t.size);
  const body = t.kind === 'bird' ? BIRD : t.kind === 'plane' ? PLANE : t.kind === 'bottle' ? BOTTLE : CIRCLE;
  const lw = .04;
  if (t.kind === 'bird') {                                   // the far wing, behind the body
    c.fillStyle = rgba(t.p && t.p.c, .4); wing(c, .72, -flap); c.fill(); c.strokeStyle = 'rgba(255,255,255,.4)'; c.lineWidth = .025; c.stroke();
  }
  const glass = c.createLinearGradient(-1, -1, 1, 1); glass.addColorStop(0, 'rgba(255,255,255,.36)'); glass.addColorStop(.55, 'rgba(255,255,255,.1)'); glass.addColorStop(1, rgba(tone, .28));
  c.fillStyle = glass; c.fill(body);
  c.save(); c.clip(body);
  if (t.tease) { c.globalAlpha = .88; c.imageSmoothingEnabled = true; c.imageSmoothingQuality = 'high'; c.drawImage(t.tease, -1.3, -1.3, 2.6, 2.6); c.globalAlpha = 1; }
  else { c.fillStyle = rgba(t.p && t.p.c, .5); c.fillRect(-1.3, -1.3, 2.6, 2.6); }
  const inner = c.createRadialGradient(0, .35, 0, 0, .1, 1.1); inner.addColorStop(0, rgba(tone, .34)); inner.addColorStop(1, rgba(tone, 0));          // light gathered inside, low down
  c.fillStyle = inner; c.fillRect(-1.3, -1.3, 2.6, 2.6);
  const rim = c.createRadialGradient(0, 0, .25, 0, 0, 1.18); rim.addColorStop(0, 'rgba(255,255,255,0)'); rim.addColorStop(.62, 'rgba(255,255,255,0)'); rim.addColorStop(1, 'rgba(255,255,255,.62)');    // glass is brightest at its edge
  c.fillStyle = rim; c.fillRect(-1.3, -1.3, 2.6, 2.6);
  const sheen = c.createLinearGradient(-1, -1, .9, 1); sheen.addColorStop(0, 'rgba(255,255,255,.5)'); sheen.addColorStop(.34, 'rgba(255,255,255,0)'); sheen.addColorStop(1, 'rgba(0,0,0,.26)');
  c.fillStyle = sheen; c.fillRect(-1.3, -1.3, 2.6, 2.6);
  if (t.kind === 'bottle') { c.fillStyle = 'rgba(255,255,255,.2)'; c.fillRect(-.55, -.5, .7, 1); c.fillStyle = 'rgba(255,255,255,.55)'; c.fillRect(-.95, -.34, 1.2, .07); }
  if (t.kind === 'plane') { c.strokeStyle = 'rgba(255,255,255,.55)'; c.lineWidth = .025; c.beginPath(); c.moveTo(1.1, 0); c.lineTo(-.45, 0); c.moveTo(-.45, 0); c.lineTo(-.9, -.3); c.moveTo(-.45, 0); c.lineTo(-.9, .3); c.stroke(); }
  if (t.kind === 'orb') {                                    // a glass ball: a ring inside, a caustic low down, a bright reflection up
    c.strokeStyle = rgba(tone, .8); c.lineWidth = .045; c.beginPath(); c.arc(0, 0, .68 + Math.sin(now / 260 + t.phase) * .035, 0, 6.283); c.stroke();
    const caus = c.createRadialGradient(.1, .62, 0, .1, .62, .5); caus.addColorStop(0, 'rgba(255,255,255,.6)'); caus.addColorStop(1, 'rgba(255,255,255,0)'); c.fillStyle = caus; c.fillRect(-1, -1, 2, 2);
    c.fillStyle = 'rgba(255,255,255,.85)'; c.beginPath(); c.ellipse(-.36, -.44, .3, .13, -.62, 0, 6.283); c.fill();
  } else {
    c.fillStyle = 'rgba(255,255,255,.7)'; c.beginPath(); c.ellipse(t.kind === 'bottle' ? -.1 : .15, -.16, .2, .045, -.12, 0, 6.283); c.fill();             // a small shine
  }
  c.restore();
  const edge = c.createLinearGradient(-1, -1, 1, 1); edge.addColorStop(0, 'rgba(255,255,255,.95)'); edge.addColorStop(.5, 'rgba(255,255,255,.5)'); edge.addColorStop(1, rgba(tone, .9));
  c.strokeStyle = edge; c.lineWidth = lw; c.lineJoin = 'round'; c.stroke(body);
  if (t.kind === 'bird') {                                   // the near wing, in front
    c.fillStyle = 'rgba(255,255,255,.34)'; c.strokeStyle = 'rgba(255,255,255,.85)'; c.lineWidth = lw * .7; c.lineJoin = 'round';
    wing(c, 1, flap); c.fill(); c.stroke();
    c.fillStyle = 'rgba(255,255,255,.95)'; c.beginPath(); c.arc(.64, -.09, .04, 0, 6.283); c.fill();
  }
  c.restore();
}

/** The launcher: a frosted-glass dome with a glowing rim and a slim glass barrel with a light inside, turned toward the aim. */
function drawGun(c, w, hh, aim, recoil, acc) {
  const rr = (x, y, ww, hh2, r) => c.roundRect ? c.roundRect(x, y, ww, hh2, r) : c.rect(x, y, ww, hh2);
  const s = Math.max(90, Math.min(150, Math.min(w, hh) * .22)), gx = w / 2, gy = hh - s * .02;
  const a = Math.max(-Math.PI + .35, Math.min(-.35, aim));
  c.save(); c.translate(gx, gy);
  const dome = c.createRadialGradient(0, -s * .14, s * .02, 0, 0, s * .38); dome.addColorStop(0, 'rgba(255,255,255,.55)'); dome.addColorStop(.55, rgba(acc, .2)); dome.addColorStop(1, 'rgba(255,255,255,.05)');
  c.fillStyle = dome; c.beginPath(); c.arc(0, 0, s * .34, Math.PI, 0); c.fill();
  c.strokeStyle = 'rgba(255,255,255,.5)'; c.lineWidth = 1.4; c.beginPath(); c.arc(0, 0, s * .34, Math.PI, 0); c.stroke();
  c.globalCompositeOperation = 'lighter'; c.strokeStyle = rgba(acc, .6); c.lineWidth = 3; c.beginPath(); c.arc(0, 0, s * .31, Math.PI * 1.08, Math.PI * 1.92); c.stroke(); c.globalCompositeOperation = 'source-over';
  c.rotate(a); c.translate(-recoil * s * .09, 0);
  const tube = c.createLinearGradient(0, -s * .08, 0, s * .08); tube.addColorStop(0, 'rgba(255,255,255,.78)'); tube.addColorStop(.45, 'rgba(255,255,255,.2)'); tube.addColorStop(1, rgba(acc, .5));
  c.fillStyle = tube; c.beginPath(); rr(s * .06, -s * .075, s * .82, s * .15, s * .075); c.fill();
  c.strokeStyle = 'rgba(255,255,255,.75)'; c.lineWidth = 1.2; c.stroke();
  c.globalCompositeOperation = 'lighter'; c.fillStyle = rgba(acc, .95); c.beginPath(); rr(s * .14, -s * .012, s * .64, s * .024, s * .012); c.fill();           // the light inside
  const tip = s * .52; c.globalAlpha = .75 + recoil * .25; c.drawImage(glow(acc), s * .9 - tip / 2, -tip / 2, tip, tip); c.globalAlpha = 1; c.globalCompositeOperation = 'source-over';
  c.restore();
  return { x: gx + Math.cos(a) * (s * .98 - recoil * s * .09), y: gy + Math.sin(a) * (s * .98 - recoil * s * .09), a };
}


/** A 24-pixel version of the photo: the frosted look inside a target (drawn bigger, it blurs by itself). */
function teaser(im, p) {
  const c = document.createElement('canvas'); c.width = c.height = 24;
  const x = c.getContext('2d'), iw = im.naturalWidth || 1, ih = im.naturalHeight || 1, s = Math.max(24 / iw, 24 / ih);
  const f = featOn('focus') ? focusOf(p) : null, fx = f ? f[0] : .5, fy = f ? f[1] : .5;
  x.drawImage(im, -(iw * s - 24) * fx, -(ih * s - 24) * fy, iw * s, ih * s);
  return c;
}

/* ------------------------------------------------------------------ sound (small, soft, off with one tap; only starts after Start was pressed) */
function makeSound() {
  let ac = null, on = true;
  const ctx = () => { if (!ac) { const A = window.AudioContext || window.webkitAudioContext; if (A) ac = new A(); } if (ac && ac.state === 'suspended') ac.resume(); return ac; };
  const noise = (a, dur, gain, hp) => { const n = Math.floor(a.sampleRate * dur), b = a.createBuffer(1, n, a.sampleRate), d = b.getChannelData(0); for (let i = 0; i < n; i++) d[i] = (Math.random() * 2 - 1) * (1 - i / n); const s = a.createBufferSource(), f = a.createBiquadFilter(), g = a.createGain(); s.buffer = b; f.type = 'highpass'; f.frequency.value = hp; g.gain.value = gain; s.connect(f); f.connect(g); g.connect(a.destination); s.start(); };
  const tone = (a, f0, f1, dur, gain, type = 'sine', at = 0) => { const o = a.createOscillator(), g = a.createGain(), t = a.currentTime + at; o.type = type; o.frequency.setValueAtTime(f0, t); o.frequency.exponentialRampToValueAtTime(f1, t + dur); g.gain.setValueAtTime(gain, t); g.gain.exponentialRampToValueAtTime(.0001, t + dur); o.connect(g); g.connect(a.destination); o.start(t); o.stop(t + dur + .02); };
  return {
    get on() { return on; }, set on(v) { on = !!v; },
    shot() { if (!on) return; try { const a = ctx(); if (!a) return; noise(a, .07, .12, 1800); tone(a, 260, 60, .1, .1, 'triangle'); } catch { /* no sound is fine */ } },
    glass(golden) { if (!on) return; try { const a = ctx(); if (!a) return; noise(a, .18, .09, 4500); tone(a, 1180, 1180, .4, .06, 'sine'); tone(a, golden ? 1760 : 1568, golden ? 1760 : 1568, .5, .05, 'sine', .04); if (golden) tone(a, 2349, 2349, .6, .04, 'sine', .09); } catch { /* no sound is fine */ } }
  };
}

const KEY = 'velora.shoot.';
const store = { get: (k, d) => { try { const v = localStorage.getItem(KEY + k); return v == null ? d : v; } catch { return d; } }, set: (k, v) => { try { localStorage.setItem(KEY + k, String(v)); } catch { /* not saved */ } } };

/* ------------------------------------------------------------------ the page */
export function page(root, _arg, ctx) {
  const all = pool();
  if (all.length < 6) { root.append(h('div.card.empty', h('h2', 'Not enough photos yet'), h('p', 'Photo Shoot needs at least a handful of photos in the open folder.'))); ctx.list = []; return; }
  const phone = onPhone(), fine = matchMedia('(pointer: fine)').matches;
  let level = LEVELS[store.get('level', 'normal')] ? store.get('level', 'normal') : 'normal';
  let secs = Math.max(3, Math.min(5, +store.get('secs', 4) || 4)), src = store.get('src', 'all');
  const sound = makeSound(); sound.on = store.get('sound', '1') !== '0';
  const favCount = all.filter(isFav).length; if (src === 'fav' && favCount < 12) src = 'all';

  // ---- state of one round
  let running = false, started = false, raf = 0, last = 0, spawnT = .6, release = null, W = 600, H = 400, dpr = 1;
  let targets = [], shards = [], sparks = [], rings = [], pops = [], tracers = [];
  let shots = 0, hits = 0, streak = 0, bestStreak = 0, found = [], used = new Set(), goldenAt = 0;
  let aimX = 0, aimY = 0, px = 0, py = 0, aim = -Math.PI / 2, recoil = 0, shake = 0, slow = 0, flash = 0, cardEl = null, cardTimer = 0, over = false, hoverHit = false;
  const rnd = Math.random, acc = (getComputedStyle(document.documentElement).getPropertyValue('--acc') || '').trim() || '#b89cff';
  const dust = Array.from({ length: 46 }, () => { const z = rnd(); return { x: rnd(), y: rnd(), z, r: .5 + z * 2.1, v: .003 + z * .014, a: .1 + z * .34, ph: rnd() * 6.283 }; });          // 6.4: stars in depth: the near ones are bigger, quicker and twinkle
  const bestOf = () => +store.get('best', 0) || 0;

  const canvas = h('canvas.sh-canvas', { 'aria-label': 'Photo Shoot playing field', role: 'img' });
  const c = canvas.getContext('2d');
  const stage = h('div.sh-stage' + (fine ? '.fine' : ''), canvas);
  const live = h('div.sh-sr', { 'aria-live': 'polite' });
  const score = h('b.sh-n', '0'), accEl = h('b.sh-n', '-'), streakEl = h('span.sh-streak'), tray = h('div.sh-tray', { 'aria-label': 'Photos found' });
  const soundBtn = h('button.sh-ib', { type: 'button', 'aria-pressed': String(sound.on), 'aria-label': 'Sound', title: 'Sound', onclick: () => { sound.on = !sound.on; store.set('sound', sound.on ? 1 : 0); syncSound(); } });
  const syncSound = () => { soundBtn.replaceChildren(icon(sound.on ? 'music' : 'musicOff')); soundBtn.setAttribute('aria-pressed', String(sound.on)); };
  syncSound();
  const pauseBtn = h('button.sh-ib', { type: 'button', 'aria-label': 'Pause', title: 'Pause (Esc)', onclick: () => pause(true) }, icon('pause'));
  const hud = h('div.sh-hud', h('div.sh-pill', icon('gallery'), score, h('span', 'found')), h('div.sh-pill', icon('star'), accEl, h('span', 'accuracy')), streakEl, h('span.sh-sp'), soundBtn, pauseBtn);
  stage.append(hud, tray, live);

  // ---- sizing
  const measure = fitStage(stage, { min: 340, gap: 10 });
  function resize() {
    measure(); W = stage.clientWidth || 600; H = stage.clientHeight || 400; dpr = Math.min(2, devicePixelRatio || 1);
    canvas.width = Math.round(W * dpr); canvas.height = Math.round(H * dpr); canvas.style.width = W + 'px'; canvas.style.height = H + 'px';
    c.setTransform(dpr, 0, 0, dpr, 0, 0);
    if (!aimX) { aimX = px = W / 2; aimY = py = H * .35; }
    if (!running) draw(performance.now());
  }

  // ---- photos for the targets
  const source = () => { const l = pool(); return src === 'fav' ? l.filter(isFav) : l; };
  function nextPhoto() { const l = source(); return deal(l.length >= 6 ? l : pool(), used, rnd, false); }
  function dress(t) {
    t.p = t.golden ? (deal(pool().filter(isFav).length ? pool().filter(isFav) : pool(), used, rnd) || nextPhoto()) : nextPhoto();
    want('t', t.p, { lane: 'now' }).then(u => { const im = new Image(); im.onload = () => { try { t.tease = teaser(im, t.p); } catch { /* stays plain */ } }; im.src = u; }).catch(() => { /* a lock: the page closes */ });
  }
  function spawn() {
    if (targets.length >= LEVELS[level].max) return;
    const g = streak >= 5 && streak !== goldenAt && !targets.some(t => t.golden);          // a golden orb after every five hits in a row
    if (g) goldenAt = streak;
    const t = launch(pickKind(rnd, g), W, H, rnd, g);
    dress(t); targets.push(t);
  }

  // ---- shooting
  function fire(x, y) {
    if (!running || over) return;
    shots++; recoil = 1; flash = 1; if (!reduced()) shake = Math.max(shake, .25);
    aimX = x; aimY = y; sound.shot();
    const m = muzzle(); tracers.push({ x0: m.x, y0: m.y, x1: x, y1: y, life: 1 });
    const pad = fine ? 8 : 30;
    let best = null, bd = 1e9;
    for (const t of targets) if (hit(t, x, y, pad)) { const d = (t.x - x) ** 2 + (t.y - y) ** 2; if (d < bd) { bd = d; best = t; } }
    if (best) kill(best, x, y); else { streak = 0; ring(x, y, 'rgba(255,255,255,.5)', 26); puff(x, y, 'rgba(255,255,255,.7)', 5); }
    stats();
  }
  const muzzle = () => { const s = Math.max(90, Math.min(150, Math.min(W, H) * .22)), a = Math.max(-Math.PI + .35, Math.min(-.35, aim)); return { x: W / 2 + Math.cos(a) * s * 1.0, y: H - s * .02 + Math.sin(a) * s * 1.0 }; };
  function ring(x, y, col, r) { rings.push({ x, y, col, r, life: 1 }); }
  function puff(x, y, col, n) { if (reduced()) n = Math.min(n, 3); for (let i = 0; i < n; i++) { const a = rnd() * 6.283, v = 60 + rnd() * 160; sparks.push({ x, y, vx: Math.cos(a) * v, vy: Math.sin(a) * v, life: 1, col, r: 1 + rnd() * 2 }); } }
  function kill(t, x, y) {
    targets.splice(targets.indexOf(t), 1);
    hits++; streak++; bestStreak = Math.max(bestStreak, streak); found.push(t.p);
    const col = t.golden ? GOLD : acc, n = reduced() ? 6 : t.golden ? 30 : 18;
    for (let i = 0; i < n; i++) { const a = rnd() * 6.283, v = 120 + rnd() * 320; shards.push({ x: t.x, y: t.y, vx: Math.cos(a) * v, vy: Math.sin(a) * v - 80, rot: rnd() * 6.283, vr: (rnd() - .5) * 14, s: t.size * (.1 + rnd() * .2), life: 1, col: rnd() < .5 ? 'rgba(255,255,255,.75)' : rgba(col, .75) }); }
    ring(t.x, t.y, rgba(col, .9), t.size * 1.6); puff(t.x, t.y, rgba(col, .95), t.golden ? 26 : 12);
    if (!reduced()) { slow = .22; shake = Math.max(shake, t.golden ? 1 : .6); }
    pops.push({ x: t.x, y: t.y, text: t.golden ? 'Favourite +1' : streak >= 10 ? 'Unstoppable ×' + streak : streak >= 5 ? 'On fire ×' + streak : streak >= 3 ? 'Nice ×' + streak : '+1', life: 1, col, big: t.golden || streak >= 3 });
    sound.glass(t.golden); if (featOn('vibrate') && navigator.vibrate) navigator.vibrate(t.golden ? [12, 40, 12] : 14);
    live.textContent = 'Found a photo from ' + display(t.p.muse);
    card(t);
  }

  // ---- the photo card (DOM: the picture itself stays sharp and uncropped)
  function card(t) {
    const p = t.p, old = cardEl; if (old) toTray(old, 160);
    clearTimeout(cardTimer);
    const maxW = Math.min(W * (phone ? .86 : .56), 760), maxH = Math.min(H * (phone ? .6 : .66), 620);
    const first = fitBox(p.w && p.h ? p.w / p.h : 1.5, maxW, maxH);
    const im = img(tierFor(first.w), p, 'sh-photo', true);
    const bar = h('i.sh-time', { style: { animationDuration: secs + 's' } });
    const hb = heart(() => p, 'sh-heart');
    const el = h('figure.sh-card' + (t.golden ? '.gold' : ''), { style: { width: first.w + 'px', height: first.h + 'px', '--c': p.c || '#444' } }, im,
      h('figcaption', h('span', h('b', display(p.muse)), monthOf(p) ? h('small', monthOf(p)) : null), h('span.sh-acts', hb, h('button.sh-ib.sm', { type: 'button', 'aria-label': 'Open this photo', title: 'Open', onclick: () => { ctx.open(found.slice(), found.indexOf(p) < 0 ? 0 : found.indexOf(p), el); } }, icon('expand')))), bar);
    im.addEventListener('load', () => { const b = fitBox(im.naturalWidth / (im.naturalHeight || 1), maxW, maxH); el.style.width = b.w + 'px'; el.style.height = b.h + 'px'; }, { once: true });
    stage.append(el); cardEl = el;
    if (el.animate && !reduced()) {
      const sr = stage.getBoundingClientRect(), er = el.getBoundingClientRect(), s0 = Math.max(.12, (t.size * 2) / Math.max(1, er.width));
      el.animate([{ transform: 'translate(' + (sr.left + t.x - (er.left + er.width / 2)) + 'px,' + (sr.top + t.y - (er.top + er.height / 2)) + 'px) scale(' + s0 + ') rotate(' + (t.rot * 40) + 'deg)', opacity: .2, filter: 'blur(10px)' }, { transform: 'none', opacity: 1, filter: 'none' }], { duration: 560, easing: 'cubic-bezier(.2,.9,.25,1.12)' });
    }
    cardTimer = setTimeout(() => { if (cardEl === el) { toTray(el, 460); cardEl = null; } }, secs * 1000);
    trayDraw();
  }
  function toTray(el, ms) {
    if (!el || !el.isConnected) return;
    const target = tray.lastElementChild || tray, a = el.getBoundingClientRect(), b = target.getBoundingClientRect();
    if (el.animate && !reduced()) {
      const an = el.animate([{ transform: 'none', opacity: 1 }, { transform: 'translate(' + (b.left + b.width / 2 - (a.left + a.width / 2)) + 'px,' + (b.top + b.height / 2 - (a.top + a.height / 2)) + 'px) scale(.08)', opacity: 0 }], { duration: ms, easing: 'cubic-bezier(.5,0,.8,.4)', fill: 'forwards' });
      an.onfinish = () => el.remove();
    } else el.remove();
    if (cardEl === el) cardEl = null;
  }
  function trayDraw() {
    const last5 = found.slice(-5);
    const items = last5.map(p => h('button.sh-th', { type: 'button', 'aria-label': display(p.muse), onclick: () => ctx.open(found.slice(), found.indexOf(p), null) }, img('t', p, 'sh-thimg', true)));
    if (found.length > 5) items.push(h('span.sh-more', '+' + (found.length - 5)));
    tray.replaceChildren(...items);
  }
  function stats() {
    score.textContent = String(hits); accEl.textContent = shots ? Math.round(hits / shots * 100) + '%' : '-';
    streakEl.replaceChildren(streak >= 2 ? h('span.sh-pill.hot', '×' + streak) : '');
  }

  // ---- the loop
  function step(dtRaw) {
    slow = Math.max(0, slow - dtRaw); const ts = slow > 0 ? .3 : 1, dt = dtRaw * ts, lv = LEVELS[level];
    spawnT -= dt; if (spawnT <= 0) { spawn(); spawnT = lv.every * (.7 + rnd() * .6); }
    for (let i = targets.length - 1; i >= 0; i--) {
      const t = targets[i]; t.trail.push([t.x, t.y]); if (t.trail.length > 9) t.trail.shift();
      if (!advance(t, dt * lv.speed, W, H)) { targets.splice(i, 1); if (t.p) used.delete(t.p.key); }     // it got away: that photo can come round again
    }
    px += (aimX - px) * Math.min(1, dtRaw * 18); py += (aimY - py) * Math.min(1, dtRaw * 18);
    const ta = Math.atan2(aimY - (H + 14), aimX - W / 2); aim += (ta - aim) * Math.min(1, dtRaw * 20);
    recoil = Math.max(0, recoil - dtRaw * 7); shake = Math.max(0, shake - dtRaw * 2.6); flash = Math.max(0, flash - dtRaw * 9);
    for (const s of shards) { s.vy += 700 * dt; s.x += s.vx * dt; s.y += s.vy * dt; s.rot += s.vr * dt; s.life -= dt * 1.2; }
    shards = shards.filter(s => s.life > 0);
    for (const s of sparks) { s.x += s.vx * dt; s.y += s.vy * dt; s.vx *= .94; s.vy *= .94; s.life -= dt * 2.4; }
    sparks = sparks.filter(s => s.life > 0);
    for (const r of rings) r.life -= dt * 2.4; rings = rings.filter(r => r.life > 0);
    for (const p of pops) { p.y -= 40 * dt; p.life -= dt * .9; } pops = pops.filter(p => p.life > 0);
    for (const t of tracers) t.life -= dtRaw * 9; tracers = tracers.filter(t => t.life > 0);
    for (const d of dust) { d.y -= d.v * dt; if (d.y < -.02) { d.y = 1.02; d.x = rnd(); } }
    hoverHit = fine && targets.some(t => hit(t, aimX, aimY, 8));
  }
  function draw(now) {
    c.clearRect(0, 0, W, H);
    c.save();
    if (shake > 0) c.translate((rnd() - .5) * shake * 9, (rnd() - .5) * shake * 9);
    for (const d of dust) { c.fillStyle = 'rgba(255,255,255,' + (d.a * (reduced() ? 1 : .65 + .35 * Math.sin(now / (500 + d.z * 500) + d.ph))).toFixed(3) + ')'; c.beginPath(); c.arc(d.x * W, d.y * H, d.r, 0, 6.283); c.fill(); }
    if (fine && started && !over && !reduced()) { const m = muzzle(); c.save(); c.setLineDash([2, 9]); c.lineCap = 'round'; c.strokeStyle = 'rgba(255,255,255,.22)'; c.lineWidth = 1.6; c.beginPath(); c.moveTo(m.x, m.y); c.lineTo(px, py); c.stroke(); c.restore(); }          // a dotted guide from the launcher to where you aim
    for (const t of targets) drawTarget(c, t, acc, now);
    for (const r of rings) { c.strokeStyle = r.col.replace(/[\d.]+\)$/, (r.life * .8).toFixed(2) + ')'); c.lineWidth = 2.5 * r.life + .5; c.beginPath(); c.arc(r.x, r.y, r.r * (1.5 - r.life * .5) , 0, 6.283); c.stroke(); }
    for (const s of shards) { c.save(); c.translate(s.x, s.y); c.rotate(s.rot); c.globalAlpha = Math.max(0, s.life); c.fillStyle = s.col; c.beginPath(); c.moveTo(0, -s.s); c.lineTo(s.s * .8, s.s * .6); c.lineTo(-s.s * .8, s.s * .5); c.closePath(); c.fill(); c.restore(); }
    c.globalCompositeOperation = 'lighter';
    for (const s of sparks) { c.fillStyle = s.col.replace(/[\d.]+\)$/, Math.max(0, s.life).toFixed(2) + ')'); c.beginPath(); c.arc(s.x, s.y, s.r, 0, 6.283); c.fill(); }
    for (const t of tracers) { const g = c.createLinearGradient(t.x0, t.y0, t.x1, t.y1); g.addColorStop(0, rgba(acc, 0)); g.addColorStop(1, 'rgba(255,255,255,' + (t.life * .9).toFixed(2) + ')'); c.lineCap = 'round'; c.strokeStyle = rgba(acc, .3 * t.life); c.lineWidth = 8; c.beginPath(); c.moveTo(t.x0, t.y0); c.lineTo(t.x1, t.y1); c.stroke(); c.strokeStyle = g; c.lineWidth = 2.2; c.beginPath(); c.moveTo(t.x0, t.y0); c.lineTo(t.x1, t.y1); c.stroke(); }
    c.globalCompositeOperation = 'source-over';
    const gun = drawGun(c, W, H, aim, recoil, acc);
    if (flash > 0) { c.globalCompositeOperation = 'lighter'; const f = c.createRadialGradient(gun.x, gun.y, 0, gun.x, gun.y, 46 * flash + 8); f.addColorStop(0, 'rgba(255,255,255,' + flash.toFixed(2) + ')'); f.addColorStop(1, 'rgba(255,255,255,0)'); c.fillStyle = f; c.beginPath(); c.arc(gun.x, gun.y, 54, 0, 6.283); c.fill(); c.globalCompositeOperation = 'source-over'; }
    c.textAlign = 'center';
    for (const p of pops) { const born = Math.min(1, (1 - p.life) * 7), k = .7 + .3 * born + (p.big ? .14 : 0); c.font = '800 ' + Math.round((p.big ? 22 : 16) * k) + 'px system-ui, sans-serif'; c.globalAlpha = Math.max(0, Math.min(1, p.life * 1.4)); c.lineWidth = 4; c.strokeStyle = 'rgba(8,10,24,.55)'; c.lineJoin = 'round'; c.strokeText(p.text, p.x, p.y - 30); c.fillStyle = p.big ? rgba(p.col, 1) : '#fff'; c.shadowColor = rgba(p.col, .9); c.shadowBlur = reduced() ? 0 : 10; c.fillText(p.text, p.x, p.y - 30); c.shadowBlur = 0; c.globalAlpha = 1; }
    if (fine && started && !over) {                              // the crosshair (a mouse only; a finger needs none)
      const r = 13 + recoil * 7 + (hoverHit ? -3 : 0), col = hoverHit ? GOLD : 'rgba(255,255,255,.95)';
      c.strokeStyle = col; c.lineWidth = 1.6; c.shadowColor = rgba(hoverHit ? GOLD : acc, .9); c.shadowBlur = 10;
      c.beginPath(); c.arc(px, py, r, 0, 6.283); c.stroke();
      c.beginPath(); for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) { c.moveTo(px + dx * (r + 3), py + dy * (r + 3)); c.lineTo(px + dx * (r + 10), py + dy * (r + 10)); } c.stroke();
      c.fillStyle = col; c.beginPath(); c.arc(px, py, 1.8, 0, 6.283); c.fill(); c.shadowBlur = 0;
    }
    c.restore();
  }
  function frame(now) {
    raf = requestAnimationFrame(frame);
    const dt = Math.min(.04, (now - last) / 1000 || 0); last = now;
    if (!isOpen()) step(dt);                                        // the viewer is over the game: it waits
    draw(now);
  }
  function play() { if (running) return; running = true; last = performance.now(); raf = requestAnimationFrame(frame); if (!release) release = keepAwake(); }
  function halt() { running = false; cancelAnimationFrame(raf); if (release) { release(); release = null; } }

  // ---- screens: start, pause, summary
  let screen = null;
  const close = () => { if (screen) { screen.remove(); screen = null; } };
  const chips = (label, opts, cur, set) => h('div.sh-row', h('span.sh-lab', label), h('div.sh-chips', { role: 'group', 'aria-label': label }, opts.map(([v, text, off]) => h('button.mo-chip', { type: 'button', disabled: off ? '' : null, 'aria-pressed': String(v === cur), onclick: e => { set(v); for (const b of e.currentTarget.parentNode.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); } }, text))));
  function startScreen(again) {
    close();
    screen = h('div.sh-screen', h('div.sh-glass',
      h('div.kicker', again ? 'Round over' : 'Photo Shoot'),
      h('h2', again ? found.length + (found.length === 1 ? ' photo found' : ' photos found') : 'Shoot to reveal'),
      again ? h('p.muted', 'Accuracy ' + (shots ? Math.round(hits / shots * 100) : 0) + '% - best streak ×' + bestStreak + ' - your best round: ' + Math.max(bestOf(), found.length)) :
        h('p.muted', 'Glass birds, bottles, orbs and planes fly past - each hides one of your photos. ' + (fine ? 'Aim with the mouse, click or press Space to shoot.' : 'Tap to shoot.') + ' It never ends; a miss costs nothing.'),
      again && found.length ? collection() : null,
      chips('Speed', Object.entries(LEVELS).map(([v, l]) => [v, l.name]), level, v => { level = v; store.set('level', v); }),
      chips('Photo stays', [[3, '3 s'], [4, '4 s'], [5, '5 s']], secs, v => { secs = +v; store.set('secs', v); }),
      chips('Photos from', [['all', 'Everyone'], ['fav', 'Favourites', favCount < 12]], src, v => { src = v; store.set('src', v); }),
      h('div.sh-go', h('button.btn.primary.big', { type: 'button', onclick: begin }, icon('playFill'), again ? 'Play again' : 'Start'))));
    stage.append(screen);
  }
  function collection() { return h('div.sh-coll', found.slice(0, 60).map((p, i) => h('button', { type: 'button', 'aria-label': display(p.muse), onclick: () => ctx.open(found.slice(), i, null) }, img('t', p, 'sh-colimg', i < 12)))); }
  function pause(show) {
    if (!started || over) return;
    if (show) { halt(); close(); screen = h('div.sh-screen', h('div.sh-glass.small', h('h2', 'Paused'), h('p.muted', hits + ' found - ' + (shots ? Math.round(hits / shots * 100) : 0) + '% accuracy'),
      h('div.sh-go', h('button.btn.primary', { type: 'button', onclick: resume }, icon('playFill'), 'Resume'), found.length ? h('button.btn', { type: 'button', onclick: () => ctx.open(found.slice(), 0, null) }, icon('gallery'), 'Collection') : null, h('button.btn.ghost', { type: 'button', onclick: finish }, 'Finish')))); stage.append(screen); draw(performance.now()); }
  }
  function resume() { close(); play(); }
  function begin() {
    close(); targets = []; shards = []; sparks = []; rings = []; pops = []; tracers = []; shots = hits = streak = bestStreak = goldenAt = 0; found = []; used = new Set(); over = false; started = true; spawnT = .5;
    if (cardEl) { cardEl.remove(); cardEl = null; } stats(); trayDraw(); sound.shot(); play();
  }
  function finish() {
    halt(); over = true; if (cardEl) { cardEl.remove(); cardEl = null; } clearTimeout(cardTimer);
    if (found.length > bestOf()) store.set('best', found.length);
    targets = []; draw(performance.now()); startScreen(true); ctx.list = found.slice();
  }

  // ---- input
  const at = e => { const r = canvas.getBoundingClientRect(); return [e.clientX - r.left, e.clientY - r.top]; };
  canvas.addEventListener('pointermove', e => { if (e.pointerType === 'mouse' || e.pointerType === 'pen') { const [x, y] = at(e); aimX = x; aimY = y; } });
  canvas.addEventListener('pointerdown', e => { if (e.button > 0 || !started || !running) return; e.preventDefault(); const [x, y] = at(e); aimX = x; aimY = y; if (e.pointerType !== 'mouse') { px = x; py = y; } fire(x, y); });
  const onKey = e => {
    if (!started || over || isOpen() || e.ctrlKey || e.metaKey || e.altKey) return;
    if (e.key === ' ' || e.key === 'Enter') { if (document.activeElement && /^(BUTTON|A|INPUT|SELECT|TEXTAREA)$/.test(document.activeElement.tagName)) return; e.preventDefault(); e.stopImmediatePropagation(); if (running) fire(aimX, aimY); }
    else if (e.key === 'Escape') { e.stopImmediatePropagation(); if (running) pause(true); else if (screen && screen.querySelector('.small')) resume(); }
    else if (e.key.startsWith('Arrow') && running) { e.preventDefault(); e.stopImmediatePropagation(); const k = 28; if (e.key === 'ArrowLeft') aimX = Math.max(0, aimX - k); if (e.key === 'ArrowRight') aimX = Math.min(W, aimX + k); if (e.key === 'ArrowUp') aimY = Math.max(0, aimY - k); if (e.key === 'ArrowDown') aimY = Math.min(H, aimY + k); }
  };
  addEventListener('keydown', onKey, true);
  const onVis = () => { if (document.hidden && running) pause(true); };
  document.addEventListener('visibilitychange', onVis);
  addEventListener('resize', resize);

  root.append(h('div.sh-page', stage));
  ctx.list = [];
  canvas.velora = { state: () => ({ running, started, hits, shots, streak, found: found.length, targets: targets.map(x => ({ kind: x.kind, x: x.x, y: x.y, golden: x.golden, key: x.p && x.p.key })) }), fire, begin, W: () => W, H: () => H };   // a read-only window for the tests
  resize(); setTimeout(resize, 300); setTimeout(resize, 1200); stats(); startScreen(false);
  onLeave(() => { halt(); clearTimeout(cardTimer); removeEventListener('keydown', onKey, true); document.removeEventListener('visibilitychange', onVis); removeEventListener('resize', resize); targets = []; found = []; });
}
