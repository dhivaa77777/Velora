/* Velora - js/gallery/terra.js (7.0.0): TERRA, a photo globe you can turn with your hand.
     #/gallery/terra              everyone: each person is her own patch of the globe, like a country (a switch in Settings > Gallery, off until you turn it on)
     #/gallery/terra/<person>     one person's globe: only her photos (the Terra button on her page - always there, no switch)
   Photos are wrapped onto a real ball: the ones that face you are flat and sharp, toward the edge they bend and squeeze, the back is
   hidden. Turn it and the photos at the edge fold away while new ones unfold from the side you are turning toward.
   A globe holds a limited set of random photos (never all of them): Compact up to 200 (small, close together), Grand up to 120 (bigger,
   easier to see). With fewer photos the globe uses what exists. The choice is remembered on this device; "New set" deals another.
   The photos to choose from come from lib.js photosOf(), so the ONE filter bar every gallery page shares (stars, labels, shape ...) also
   decides what Terra can pick, tucked-away photos stay hidden, and Contact Sheet photos never take part. A photo keeps its own shape.
   How it is drawn: WebGL2 on the graphics chip (no library): one real ball, every photo a curved patch of it, pictures from the Image
   Hub as small copies that live only in the chip's memory (deleted when you leave). With no usable chip (core/gpu.js says 'none'), no
   WebGL2, or a lost context, a simpler version of tilted tiles (CSS 3D) takes over. Motion off = no turning by itself. Nothing is stored
   but the size you chose; nothing leaves the device. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { isPhone } from '../core/store.js';
import { prefs, setPref } from '../core/ui.js';
import { S, photosOf, shuffle, display, ref, isSheet } from './lib.js';
import { want } from '../core/images.js';
import { reduced, tint } from './fx.js';
import * as Gpu from '../core/gpu.js';
import { watchFrames } from '../core/resources.js';
import { lookPicker, lookNow, namesOn } from './terralook.js';
import { SIZES, SIZE_IDS, LOOKS, CAM, build, rotation, turn, turnBack, rotateTo, near, rayHit, hitTile } from '../lib/terramath.js';

const GRID = 6;                                         // each photo is a patch of 6 x 6 squares, so it really bends with the ball
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
const smooth = (a, b, x) => { const t = clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); };

export const sizeNow = () => { const v = prefs().terra_size; return SIZES[v] ? v : SIZE_IDS[0]; };

/** A colour for a photo that has not arrived yet: its own average colour, or a calm grey. */
function colourOf(p) {
  const c = p && p.c ? String(p.c).replace('#', '') : '';
  if (/^[0-9a-f]{6}$/i.test(c)) return [parseInt(c.slice(0, 2), 16) / 255, parseInt(c.slice(2, 4), 16) / 255, parseInt(c.slice(4, 6), 16) / 255];
  return [.32, .3, .4];
}
function accent() {
  const v = (getComputedStyle(document.documentElement).getPropertyValue('--acc') || '').trim();
  const m = /^#?([0-9a-f]{6})$/i.exec(v);
  if (m) return [parseInt(m[1].slice(0, 2), 16) / 255, parseInt(m[1].slice(2, 4), 16) / 255, parseInt(m[1].slice(4, 6), 16) / 255];
  const r = /rgba?\((\d+)[ ,]+(\d+)[ ,]+(\d+)/.exec(v);
  return r ? [r[1] / 255, r[2] / 255, r[3] / 255] : [.75, .6, 1];
}

/* ------------------------------------------------------------------ the globe on the graphics chip ------------------------------------------------------------------ */
const VS = `#version 300 es
in vec3 aPos; in vec2 aUv;
uniform mat3 uRot; uniform vec2 uScale; uniform float uCam; uniform float uLift;
out vec2 vUv; out vec3 vN; out vec3 vM;
void main(){
  vec3 q = uRot * (aPos * (1.0 + uLift));
  vN = normalize(uRot * aPos); vM = aPos; vUv = aUv;
  gl_Position = vec4(q.x * uScale.x, q.y * uScale.y, -q.z * 0.5, uCam - q.z);
}`;
const FS_TILE = `#version 300 es
precision mediump float;
in vec2 vUv; in vec3 vN; in vec3 vM;
uniform sampler2D uTex; uniform float uHave; uniform vec3 uTint; uniform vec3 uAcc; uniform float uAppear; uniform float uHov; uniform vec3 uLight; uniform float uAspect;
out vec4 o;
void main(){
  vec2 p = (vUv - .5) * vec2(uAspect, 1.0), half_ = vec2(uAspect, 1.0) * .5;
  vec2 q = abs(p) - half_ + .06;
  float d = length(max(q, 0.0)) - .06;
  if (d > 0.0) discard;
  vec3 base = uHave > .5 ? texture(uTex, vUv).rgb : mix(uTint * .5, uTint * .85, vUv.y);
  float f = clamp(vN.z, 0.0, 1.0);
  float shade = mix(.22, 1.0, smoothstep(0.0, .8, f));
  float rim = pow(1.0 - f, 3.0);
  float spec = pow(max(dot(vN, uLight), 0.0), 26.0) * .30;
  float frame = smoothstep(-.035, 0.0, d);
  vec3 col = base * shade + uAcc * rim * .22 + vec3(spec) + uAcc * uHov * .16;
  col = mix(col, uAcc * .8 + .2, frame * .55 * (.4 + uHov));
  float a = smoothstep(0.0, .2, f) * uAppear;
  o = vec4(col, a);
}`;
const FS_SHELL = `#version 300 es
precision highp float;
in vec2 vUv; in vec3 vN; in vec3 vM;
uniform vec3 uW1; uniform vec3 uW2; uniform vec3 uL1; uniform vec3 uL2; uniform vec3 uRimC; uniform vec3 uLineC; uniform float uLineAmt; uniform float uLandOn;
out vec4 o;
float hash(vec3 p){ p = 50.0 * fract(p * 0.3183099 + vec3(.71, .113, .419)); return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float noise(vec3 x){ vec3 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(mix(hash(i), hash(i + vec3(1,0,0)), f.x), mix(hash(i + vec3(0,1,0)), hash(i + vec3(1,1,0)), f.x), f.y),
             mix(mix(hash(i + vec3(0,0,1)), hash(i + vec3(1,0,1)), f.x), mix(hash(i + vec3(0,1,1)), hash(i + vec3(1,1,1)), f.x), f.y), f.z); }
float fbm(vec3 p){ float a = .5, s = 0.0; for (int k = 0; k < 4; k++) { s += a * noise(p); p *= 2.03; a *= .5; } return s; }
void main(){
  float f = clamp(vN.z, 0.0, 1.0);
  float rim = pow(1.0 - f, 2.4);
  vec3 dir = normalize(vM);
  float lat = asin(clamp(dir.y, -1.0, 1.0)), lon = atan(dir.x, dir.z), st = .2618;
  float gl = min(abs(fract(lat / st + .5) - .5) * st, abs(fract(lon / st + .5) - .5) * st * max(.15, cos(lat)));
  float line = 1.0 - smoothstep(0.0, .007, gl);
  vec3 col = mix(uW1, uW2, f);
  if (uLandOn > .5) {
    float n = fbm(dir * 2.1 + 3.7);
    float land = smoothstep(.535, .575, n);
    float shallow = smoothstep(.49, .535, n) * (1.0 - land);
    vec3 ground = mix(uL1, uL2, smoothstep(.575, .72, n));
    float ice = smoothstep(.8, .92, abs(dir.y) + (n - .5) * .25);
    col = mix(col, uW2 * 1.7 + .05, shallow * .7);
    col = mix(col, ground * mix(.5, 1.0, f), land);
    col = mix(col, vec3(.93, .96, 1.0) * mix(.55, 1.0, f), ice);
  }
  col += uRimC * rim * .5 + uLineC * line * uLineAmt * (.35 + f);
  o = vec4(col, 1.0);
}`;

function makeGL(stage, g, cfg) {
  const cv = h('canvas.tr-canvas', { 'aria-hidden': 'true' });
  const gl = cv.getContext('webgl2', { alpha: true, antialias: true, premultipliedAlpha: false, preserveDrawingBuffer: false });
  if (!gl) return null;
  const sh = (ty, s) => { const o = gl.createShader(ty); gl.shaderSource(o, s); gl.compileShader(o); if (!gl.getShaderParameter(o, gl.COMPILE_STATUS)) throw new Error('shader'); return o; };
  const prog = (fs) => { const p = gl.createProgram(); gl.attachShader(p, sh(gl.VERTEX_SHADER, VS)); gl.attachShader(p, sh(gl.FRAGMENT_SHADER, fs)); gl.bindAttribLocation(p, 0, 'aPos'); gl.bindAttribLocation(p, 1, 'aUv'); gl.linkProgram(p); if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error('link'); return p; };
  let pT, pS;
  try { pT = prog(FS_TILE); pS = prog(FS_SHELL); } catch { return null; }
  const U = (p, n) => gl.getUniformLocation(p, n);
  const uT = { rot: U(pT, 'uRot'), scale: U(pT, 'uScale'), cam: U(pT, 'uCam'), lift: U(pT, 'uLift'), tex: U(pT, 'uTex'), have: U(pT, 'uHave'), tint: U(pT, 'uTint'), acc: U(pT, 'uAcc'), appear: U(pT, 'uAppear'), hov: U(pT, 'uHov'), light: U(pT, 'uLight'), aspect: U(pT, 'uAspect') };
  const uS = { rot: U(pS, 'uRot'), scale: U(pS, 'uScale'), cam: U(pS, 'uCam'), lift: U(pS, 'uLift'), w1: U(pS, 'uW1'), w2: U(pS, 'uW2'), l1: U(pS, 'uL1'), l2: U(pS, 'uL2'), rim: U(pS, 'uRimC'), line: U(pS, 'uLineC'), lineAmt: U(pS, 'uLineAmt'), landOn: U(pS, 'uLandOn') };

  // the photos' patches: every tile is a GRID x GRID sheet bent onto the ball (the gnomonic way: a flat photo seen from the middle of the ball)
  const N = g.tiles.length, V = (GRID + 1) * (GRID + 1), per = GRID * GRID * 6;
  const verts = new Float32Array(N * V * 5), idx = new Uint16Array(N * per);
  g.tiles.forEach((t, k) => {
    let o = k * V * 5;
    const rad = 1 + k * 0.00006;
    for (let j = 0; j <= GRID; j++) for (let i = 0; i <= GRID; i++) {
      const u = (i / GRID - .5) * t.w, v = (.5 - j / GRID) * t.h;
      let x = t.c.x + t.e.x * u + t.n.x * v, y = t.c.y + t.e.y * u + t.n.y * v, z = t.c.z + t.e.z * u + t.n.z * v;
      const l = Math.hypot(x, y, z) || 1;
      verts[o++] = x / l * rad; verts[o++] = y / l * rad; verts[o++] = z / l * rad; verts[o++] = i / GRID; verts[o++] = j / GRID;
    }
    let q = k * per;
    for (let j = 0; j < GRID; j++) for (let i = 0; i < GRID; i++) {
      const a = k * V + j * (GRID + 1) + i, b = a + 1, c = a + GRID + 1, d = c + 1;
      idx[q++] = a; idx[q++] = c; idx[q++] = b; idx[q++] = b; idx[q++] = c; idx[q++] = d;
    }
  });
  // the glass ball under the photos (a plain sphere)
  const SEG = 48, sv = [], si = [];
  for (let j = 0; j <= SEG; j++) for (let i = 0; i <= SEG * 2; i++) {
    const lat = Math.PI * (j / SEG - .5), lon = Math.PI * 2 * (i / (SEG * 2)) - Math.PI;
    sv.push(Math.cos(lat) * Math.sin(lon), Math.sin(lat), Math.cos(lat) * Math.cos(lon), i / (SEG * 2), j / SEG);
  }
  for (let j = 0; j < SEG; j++) for (let i = 0; i < SEG * 2; i++) { const a = j * (SEG * 2 + 1) + i, b = a + 1, c = a + SEG * 2 + 1, d = c + 1; si.push(a, b, c, b, d, c); }
  const mkVao = (vArr, iArr) => {
    const vao = gl.createVertexArray(); gl.bindVertexArray(vao);
    const vb = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, vb); gl.bufferData(gl.ARRAY_BUFFER, vArr, gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 20, 0);
    gl.enableVertexAttribArray(1); gl.vertexAttribPointer(1, 2, gl.FLOAT, false, 20, 12);
    const ib = gl.createBuffer(); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ib); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, iArr, gl.STATIC_DRAW);
    return { vao, vb, ib };
  };
  const tileVao = mkVao(verts, idx), shellVao = mkVao(new Float32Array(sv), new Uint16Array(si));

  const tex = new Array(N).fill(null), appear = new Float32Array(N), hov = new Float32Array(N);
  const tints = g.tiles.map(t => colourOf(t.photo));
  let lost = false, acc = accent(), look = LOOKS[cfg.look] || LOOKS.theme;
  cv.addEventListener('webglcontextlost', e => { e.preventDefault(); lost = true; cfg.onLost(); });

  const api = {
    kind: 'gl', el: cv,
    resize(W, H, dpr) { cv.width = Math.max(2, Math.round(W * dpr)); cv.height = Math.max(2, Math.round(H * dpr)); },
    /** a small copy of photo k arrives: kept as a texture in the chip's memory */
    give(k, canvas) {
      if (lost) return;
      const t = gl.createTexture();
      gl.bindTexture(gl.TEXTURE_2D, t);
      gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, canvas);
      gl.generateMipmap(gl.TEXTURE_2D);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      tex[k] = t; appear[k] = 0;
    },
    has: k => !!tex[k],
    draw(R, view) {
      if (lost) return;
      const W = cv.width, H = cv.height;
      gl.viewport(0, 0, W, H);
      gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
      gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL); gl.enable(gl.CULL_FACE); gl.cullFace(gl.BACK);
      const rot = new Float32Array([R[0], R[3], R[6], R[1], R[4], R[7], R[2], R[5], R[8]]);
      const sc = [2 * view.f / view.W, 2 * view.f / view.H];
      // the glass ball
      gl.disable(gl.BLEND);
      gl.useProgram(pS); gl.uniformMatrix3fv(uS.rot, false, rot); gl.uniform2f(uS.scale, sc[0], sc[1]); gl.uniform1f(uS.cam, CAM); gl.uniform1f(uS.lift, -.018);
      const lk = look, c3 = (loc, v) => gl.uniform3f(loc, v[0], v[1], v[2]);
      c3(uS.w1, lk.w1); c3(uS.w2, lk.w2); c3(uS.l1, lk.l1 || lk.w1); c3(uS.l2, lk.l2 || lk.w2); c3(uS.rim, lk.acc ? acc : lk.rim); c3(uS.line, lk.acc ? acc : lk.line);
      gl.uniform1f(uS.lineAmt, lk.lineAmt); gl.uniform1f(uS.landOn, lk.land ? 1 : 0);
      gl.bindVertexArray(shellVao.vao); gl.drawElements(gl.TRIANGLES, si.length, gl.UNSIGNED_SHORT, 0);
      // the photos
      gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
      gl.useProgram(pT); gl.uniformMatrix3fv(uT.rot, false, rot); gl.uniform2f(uT.scale, sc[0], sc[1]); gl.uniform1f(uT.cam, CAM);
      gl.uniform3f(uT.acc, acc[0], acc[1], acc[2]); gl.uniform3f(uT.light, view.light.x, view.light.y, view.light.z); gl.uniform1i(uT.tex, 0);
      gl.bindVertexArray(tileVao.vao); gl.activeTexture(gl.TEXTURE0);
      for (let k = 0; k < N; k++) {
        const t = g.tiles[k], tg = tex[k] ? 1 : .0;
        appear[k] += ((view.born ? 1 : 0) - appear[k]) * .12;
        hov[k] += ((view.hover === k ? 1 : 0) - hov[k]) * .22;
        gl.uniform1f(uT.appear, tex[k] ? Math.min(1, appear[k] + .0) : .55 * Math.min(1, appear[k]));
        gl.uniform1f(uT.hov, hov[k]); gl.uniform1f(uT.lift, hov[k] * .045);
        gl.uniform1f(uT.aspect, t.w / t.h); gl.uniform1f(uT.have, tg); gl.uniform3f(uT.tint, tints[k][0], tints[k][1], tints[k][2]);
        if (tex[k]) gl.bindTexture(gl.TEXTURE_2D, tex[k]);
        gl.drawElements(gl.TRIANGLES, per, gl.UNSIGNED_SHORT, k * per * 2);
      }
    },
    recolour() { acc = accent(); },
    setLook(id) { look = LOOKS[id] || LOOKS.theme; },
    destroy() {
      try {
        for (const t of tex) if (t) gl.deleteTexture(t);
        gl.deleteBuffer(tileVao.vb); gl.deleteBuffer(tileVao.ib); gl.deleteBuffer(shellVao.vb); gl.deleteBuffer(shellVao.ib);
        gl.deleteProgram(pT); gl.deleteProgram(pS);
        const x = gl.getExtension('WEBGL_lose_context'); if (x) x.loseContext();
      } catch { /* the chip is gone already */ }
    }
  };
  return api;
}

/* ------------------------------------------------------------------ the simpler globe: tilted tiles (CSS 3D) ------------------------------------------------------------------ */
function makeCss(stage, g) {
  const box = h('div.tr-flat', { 'aria-hidden': 'true' });
  const disc = h('div.tr-disc');                          // the ball behind the tiles (its colours come from the stage's data-look)
  box.append(disc);
  const els = g.tiles.map((t, k) => {
    const el = h('div.tr-tile', { 'data-i': k }, h('img', { alt: '', draggable: 'false', decoding: 'async' }));
    el.style.setProperty('--tint', '#' + colourOf(t.photo).map(v => Math.round(v * 255).toString(16).padStart(2, '0')).join(''));
    box.append(el);
    return el;
  });
  const flip = v => ({ x: v.x, y: -v.y, z: v.z });
  return {
    kind: 'css', el: box,
    resize() {},
    give(k, canvas) { const im = els[k].firstChild; try { im.src = canvas.toDataURL('image/jpeg', .85); els[k].classList.add('in'); } catch { /* a picture that cannot be read stays a colour */ } },
    has: k => els[k].classList.contains('in'),
    draw(R, view) {
      const Rp = view.Rpx;
      box.style.perspective = (CAM * Rp).toFixed(0) + 'px';
      const dd = Rp * 1.97; disc.style.width = disc.style.height = dd.toFixed(0) + 'px'; disc.style.marginLeft = disc.style.marginTop = (-dd / 2).toFixed(0) + 'px';
      for (let k = 0; k < els.length; k++) {
        const t = g.tiles[k], c = turn(R, t.c);
        const el = els[k], w = t.w * Rp, hh = t.h * Rp;
        if (c.z < .02) { el.style.display = 'none'; continue; }
        el.style.display = '';
        const X = flip(turn(R, t.e)), Y0 = flip(turn(R, t.n)), Y = { x: -Y0.x, y: -Y0.y, z: -Y0.z }, Z = flip(c);
        el.style.width = w.toFixed(1) + 'px'; el.style.height = hh.toFixed(1) + 'px';
        el.style.marginLeft = (-w / 2).toFixed(1) + 'px'; el.style.marginTop = (-hh / 2).toFixed(1) + 'px';
        el.style.transform = 'matrix3d(' + [X.x, X.y, X.z, 0, Y.x, Y.y, Y.z, 0, Z.x, Z.y, Z.z, 0, Z.x * Rp, Z.y * Rp, Z.z * Rp, 1].map(v => +v.toFixed(5)).join(',') + ')';
        el.style.opacity = (smooth(.02, .3, c.z) * (view.hover === k ? 1 : .96)).toFixed(3);
        el.classList.toggle('hot', view.hover === k);
      }
    },
    recolour() {}, setLook() {},
    destroy() { for (const e of els) e.firstChild.removeAttribute('src'); }
  };
}

/* ------------------------------------------------------------------ the page ------------------------------------------------------------------ */
export function page(root, arg, ctx) {
  const person = arg ? S.byName.get(arg) : null;
  if (arg && (!person || isSheet(person))) {
    root.append(h('section.card.empty', h('h2', 'No Terra for this one'), h('p', 'A globe is made of one person’s photos, or of everyone’s.'), h('p', h('a.btn', { href: '#/gallery' }, 'See all muses'))));
    return;
  }
  const people = () => (person ? [person] : S.muses.filter(m => !isSheet(m))).map(m => ({ m, photos: shuffle(photosOf(m)) })).filter(p => p.photos.length);
  const stage = h('div.tr-stage', { tabindex: '0', role: 'application', 'aria-label': (person ? display(person.name) + ' as a globe' : 'Your photos as a globe') + '. Drag to turn it, the arrow keys also turn it, Enter opens the photo in the middle.' });
  const stars = h('div.tr-stars', { 'aria-hidden': 'true' });
  const names = h('div.tr-names');
  const note = h('p.small.muted.tr-note', { role: 'status' });
  stage.append(stars, h('div.tr-glow', { 'aria-hidden': 'true' }));

  let look = lookNow(), size = sizeNow(), g = null, eng = null, raf = 0, stopWatch = null, abort = null, gone = false, forced = (typeof window !== 'undefined' && window.__terraForce) || '';
  let dirty = true, last = performance.now();
  let rx = -.25, ry = 0, vx = 0, vy = 0, zoom = 1, drag = null, hover = -1, tween = null, born = false, W = 0, H = 0, Rpx = 200, f = 600;
  const light = { x: -.35, y: .45, z: .82 }, wantLight = { x: -.35, y: .45, z: .82 };
  const pointers = new Map(); let pinch0 = 0, zoom0 = 1;
  const labels = [];

  const layout = () => {
    W = stage.clientWidth || 800; H = stage.clientHeight || 600;
    Rpx = Math.min(W, H) * .5 * .92 * zoom; f = CAM * Rpx;
    if (eng) eng.resize(W, H, Gpu.sharpness(2));
  };
  const at = (cx, cy) => { const r = stage.getBoundingClientRect(); return { x: cx - r.left, y: cy - r.top }; };
  const project = c => { const q = turn(rotation(rx, ry), c), w = CAM - q.z; return { x: W / 2 + q.x * f / w, y: H / 2 - q.y * f / w, z: q.z }; };
  const pick = (cx, cy) => {
    if (!g || !g.tiles.length) return -1;
    const p = at(cx, cy), hit = rayHit(p.x, p.y, W, H, f);
    if (!hit) return -1;
    return hitTile(g.tiles, turnBack(rotation(rx, ry), hit));
  };

  /* ---- dealing a globe ---- */
  const deal = () => {
    if (abort) abort.abort();
    abort = new AbortController();
    if (eng) { eng.destroy(); eng.el.remove(); eng = null; }
    for (const l of labels.splice(0)) l.el.remove();
    const ps = people();
    g = build(ps.map(p => ({ name: p.m.name, photos: p.photos })), SIZES[size].max);
    g.people = ps;
    born = false; hover = -1;
    const n = g.tiles.length;
    note.textContent = n ? n.toLocaleString() + ' photo' + (n === 1 ? '' : 's') + (person ? '' : ' · ' + g.patches.length + ' ' + (g.patches.length === 1 ? 'person' : 'people')) + ' · ' + SIZES[size].label : '';
    if (!n) { empty.hidden = false; return; }
    empty.hidden = true;
    start(forced === 'css' ? 'css' : 'gl');
    if (!person && namesOn()) for (const p of g.patches) {
      const el = h('a.tr-name', { href: '#/gallery/muse/' + ref(g.people[p.who].m.name), tabindex: '-1' }, display(g.people[p.who].m.name), h('small', String(p.n)));
      names.append(el); labels.push({ el, c: p.c });
    }
    if (!person) fillGoto();
    layout();
    // face the largest patch first (or the middle of a single person's globe)
    const first = g.patches.slice().sort((a, b) => b.n - a.n)[0];
    if (first) { const r = rotateTo(first.c); rx = clamp(r.rx, -1.2, 1.2); ry = r.ry; }
    requestAnimationFrame(() => { born = true; });
    loadPictures();
  };
  const start = kind => {
    let e = null;
    if (kind === 'gl' && (forced === 'gl' || Gpu.tier() !== 'none')) { try { e = makeGL(stage, g, { look, onLost: () => { if (gone) return; forced = 'css'; deal(); } }); } catch { e = null; } }
    if (!e) e = makeCss(stage, g);
    eng = e; stage.dataset.engine = e.kind; e.setLook(look);
    stage.insertBefore(e.el, names);
  };

  /* ---- the pictures: small copies through the Image Hub, scaled down, handed to the chip ---- */
  const loadPictures = () => {
    const ctl = abort, tiles = g.tiles, mine = g, cap = isPhone() ? 160 : (size === 'compact' ? 192 : 256);
    const order = tiles.map((t, k) => k).sort((a, b) => turn(rotation(rx, ry), tiles[b].c).z - turn(rotation(rx, ry), tiles[a].c).z);
    let next = 0;
    const one = async () => {
      while (next < order.length && !ctl.signal.aborted) {
        const k = order[next++], p = tiles[k].photo;
        try {
          const url = await want('t', p, { lane: 'later', signal: ctl.signal });
          const im = new Image(); im.decoding = 'async'; im.src = url; await im.decode();
          if (ctl.signal.aborted || mine !== g || !eng) return;
          const s = Math.min(1, cap / Math.max(im.naturalWidth, im.naturalHeight)), cw = Math.max(2, Math.round(im.naturalWidth * s)), ch = Math.max(2, Math.round(im.naturalHeight * s));
          const c = document.createElement('canvas'); c.width = cw; c.height = ch; c.getContext('2d').drawImage(im, 0, 0, cw, ch);
          eng.give(k, c);
          dirty = true;
        } catch { /* this one stays a colour */ }
      }
    };
    for (let i = 0; i < 6; i++) one();
  };

  /* ---- the toolbar ---- */
  const empty = h('div.card.empty', { hidden: true }, h('h2', 'No photos to put on a globe'), h('p', 'Nothing matches the filters, or this folder has no photos yet.'));
  const pill = h('div.tr-pill', { role: 'radiogroup', 'aria-label': 'Globe size' });
  const drawPill = () => {
    pill.style.setProperty('--i', String(SIZE_IDS.indexOf(size)));
    pill.replaceChildren(h('span.tr-thumb', { 'aria-hidden': 'true' }), ...SIZE_IDS.map(id => h('button', { type: 'button', role: 'radio', 'aria-checked': String(id === size), 'data-terra-size': id, title: SIZES[id].note, onclick: () => setSize(id) }, SIZES[id].label, h('small', String(SIZES[id].max)))));
  };
  const setSize = id => { if (id === size || !SIZES[id]) return; size = id; setPref('terra_size', id); drawPill(); deal(); };
  const goto = h('select.select', { 'aria-label': 'Turn to', onchange: e => { const i = +e.target.value; e.target.value = ''; const p = g && g.patches[i]; if (p) { const r = rotateTo(p.c); tween = { t0: performance.now(), rx0: rx, ry0: ry, rx1: clamp(r.rx, -1.2, 1.2), ry1: near(ry, r.ry), dur: 800 }; } } });
  const fillGoto = () => { goto.replaceChildren(h('option', { value: '' }, 'Turn to…'), ...(g ? g.patches.map((p, i) => h('option', { value: String(i) }, display(g.people[p.who].m.name) + ' (' + p.n + ')')) : [])); };

  stage.dataset.look = look;
  const looks = lookPicker(id => { look = id; stage.dataset.look = id; if (eng) eng.setLook(id); dirty = true; });
  drawPill();
  const head = h('div.bar-tools.tr-bar',
    h('h1', person ? display(person.name) : 'Terra'),
    h('p.muted.small', 'Drag to turn · scroll or pinch to zoom · click a photo' + (person || !namesOn() ? '' : ' or a name')),
    h('span.spacer'),
    person ? h('a.btn.sm.ghost', { href: '#/gallery/muse/' + ref(person.name) }, icon('gallery'), 'Her photos') : goto,
    looks, pill,
    h('button.btn.sm', { type: 'button', 'data-terra-new': '', onclick: () => deal() , title: 'Deal another random set of photos'}, icon('dice'), 'New set'));
  stage.append(names);
  root.append(h('section.terra', head, stage, h('div.tr-foot', note), empty));
  deal();

  /* ---- the loop ---- */
  const frame = now => {
    raf = requestAnimationFrame(frame);
    if (!eng || !g) return;
    const dt = Math.min(50, now - last) / 16.7; last = now;
    const calm = reduced();
    if (tween) {
      const k = clamp((now - tween.t0) / tween.dur, 0, 1), e = k < .5 ? 2 * k * k : 1 - Math.pow(-2 * k + 2, 2) / 2;
      rx = tween.rx0 + (tween.rx1 - tween.rx0) * e; ry = tween.ry0 + (tween.ry1 - tween.ry0) * e; dirty = true;
      if (k >= 1) tween = null;
    } else if (!drag) {
      if (!calm) { ry += (vy + .0016) * dt; rx += vx * dt; dirty = true; }
      else if (Math.abs(vx) + Math.abs(vy) > 1e-4) { ry += vy * dt; rx += vx * dt; dirty = true; }
      vx *= Math.pow(.95, dt); vy *= Math.pow(.97, dt);
    }
    rx = clamp(rx, -1.3, 1.3);
    light.x += (wantLight.x - light.x) * .12; light.y += (wantLight.y - light.y) * .12; light.z += (wantLight.z - light.z) * .12;
    const R = rotation(rx, ry);
    eng.draw(R, { W, H, f, Rpx, hover, light, born });
    for (const l of labels) {
      const p = project(l.c), a = smooth(.42, .8, p.z);
      l.el.style.transform = 'translate(' + p.x.toFixed(1) + 'px,' + p.y.toFixed(1) + 'px) translate(-50%,-50%) scale(' + (.8 + .3 * a).toFixed(3) + ')';
      l.el.style.opacity = a.toFixed(3); l.el.style.pointerEvents = a > .6 ? 'auto' : 'none';
    }
    stars.style.transform = 'translate(' + (-ry * 14 % 40).toFixed(1) + 'px,' + (rx * 10).toFixed(1) + 'px)';
    dirty = false;
  };
  stopWatch = watchFrames();

  /* ---- hands ---- */
  stage.addEventListener('pointerdown', e => {
    pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    try { stage.setPointerCapture(e.pointerId); } catch { /* not capturable */ }
    tween = null; vx = vy = 0;
    if (pointers.size === 2) { const [a, b] = [...pointers.values()]; pinch0 = Math.hypot(a.x - b.x, a.y - b.y); zoom0 = zoom; drag = null; return; }
    drag = { x: e.clientX, y: e.clientY, moved: false, id: e.pointerId };
  });
  stage.addEventListener('pointermove', e => {
    const pt = pointers.get(e.pointerId); if (pt) { pt.x = e.clientX; pt.y = e.clientY; }
    const p = at(e.clientX, e.clientY);
    wantLight.x = clamp((p.x - W / 2) / Rpx, -1, 1); wantLight.y = clamp(-(p.y - H / 2) / Rpx, -1, 1); wantLight.z = Math.sqrt(Math.max(.05, 1 - wantLight.x ** 2 - wantLight.y ** 2));
    if (pointers.size === 2 && pinch0) { const [a, b] = [...pointers.values()]; zoom = clamp(zoom0 * Math.hypot(a.x - b.x, a.y - b.y) / pinch0, .7, 1.6); layout(); dirty = true; return; }
    if (drag && drag.id === e.pointerId) {
      const dx = e.clientX - drag.x, dy = e.clientY - drag.y;
      drag.total = (drag.total || 0) + Math.abs(dx) + Math.abs(dy);
      if (drag.total > 5) drag.moved = true;
      const k = .0055 / zoom;
      ry += dx * k; rx += dy * k; vy = dx * k * .6; vx = dy * k * .6;
      drag.x = e.clientX; drag.y = e.clientY; dirty = true;
    } else if (e.pointerType === 'mouse') {
      const i = pick(e.clientX, e.clientY);
      if (i !== hover) { hover = i; stage.style.cursor = i >= 0 ? 'pointer' : 'grab'; dirty = true; }
    }
  });
  const release = e => {
    pointers.delete(e.pointerId); if (pointers.size < 2) pinch0 = 0;
    const d = drag; if (!d || d.id !== e.pointerId) return;
    drag = null;
    if (d.moved) return;
    const nm = document.elementFromPoint(e.clientX, e.clientY), lab = nm && nm.closest && nm.closest('.tr-name');
    if (lab) { location.hash = lab.getAttribute('href'); return; }
    const i = pick(e.clientX, e.clientY);
    if (i >= 0) openTile(i);
  };
  stage.addEventListener('pointerup', release);
  stage.addEventListener('pointercancel', e => { pointers.delete(e.pointerId); if (drag && drag.id === e.pointerId) drag = null; });
  stage.addEventListener('pointerleave', () => { if (hover !== -1) { hover = -1; dirty = true; } });
  stage.addEventListener('wheel', e => { e.preventDefault(); zoom = clamp(zoom * (e.deltaY < 0 ? 1.07 : 1 / 1.07), .7, 1.6); layout(); dirty = true; }, { passive: false });
  stage.addEventListener('keydown', e => {
    const step = .12;
    if (e.key === 'ArrowLeft') ry -= step; else if (e.key === 'ArrowRight') ry += step; else if (e.key === 'ArrowUp') rx -= step; else if (e.key === 'ArrowDown') rx += step;
    else if (e.key === '+' || e.key === '=') { zoom = clamp(zoom * 1.1, .7, 1.6); layout(); } else if (e.key === '-') { zoom = clamp(zoom / 1.1, .7, 1.6); layout(); }
    else if (e.key === 'Enter' || e.key === ' ') { const m = centreMost(); if (m >= 0) openTile(m); } else return;
    e.preventDefault(); dirty = true;
  });
  const centreMost = () => { let b = -1, bz = .5; g.tiles.forEach((t, i) => { const z = turn(rotation(rx, ry), t.c).z; if (z > bz) { bz = z; b = i; } }); return b; };

  /* click: the photo lifts off the globe and opens in the viewer (the viewer grows from where the photo was) */
  function openTile(i) {
    const t = g.tiles[i], p = project(t.c), w = Math.max(24, t.w * Rpx * .9), hh = Math.max(24, t.h * Rpx * .9);
    const ghost = h('div.tr-ghost', { 'aria-hidden': 'true', style: { left: (p.x - w / 2) + 'px', top: (p.y - hh / 2) + 'px', width: w + 'px', height: hh + 'px' } });
    stage.append(ghost); setTimeout(() => ghost.remove(), 900);
    tint(t.photo);
    ctx.open(g.tiles.map(x => x.photo), i, ghost);
  }

  // a small handle for the tests (what is on the globe, where a tile is on screen, how far it is turned) - it changes nothing
  stage.__terra = {
    count: () => (g ? g.tiles.length : 0), engine: () => (eng ? eng.kind : ''), rot: () => [rx, ry], keys: () => (g ? g.tiles.map(t => t.photo.key) : []), people: () => (g ? g.patches.length : 0),
    front: () => { const i = centreMost(); if (i < 0) return null; const p = project(g.tiles[i].c), r = stage.getBoundingClientRect(); return { i, x: r.left + p.x, y: r.top + p.y }; },
    pending: () => (eng && g ? g.tiles.filter((t, k) => !eng.has(k)).length : 0)
  };
  const ro = typeof ResizeObserver === 'function' ? new ResizeObserver(() => { layout(); dirty = true; }) : null;
  if (ro) ro.observe(stage);
  addEventListener('resize', layout);
  const themeWatch = new MutationObserver(() => { if (eng) eng.recolour(); dirty = true; });
  themeWatch.observe(document.documentElement, { attributes: true, attributeFilter: ['style', 'data-theme', 'data-accent', 'class'] });
  raf = requestAnimationFrame(frame);
  const offGpu = Gpu.onChange(t => { if (t === 'none' && eng && eng.kind === 'gl') { forced = 'css'; deal(); } });
  onLeave(() => {
    gone = true; cancelAnimationFrame(raf); if (abort) abort.abort();
    if (ro) ro.disconnect(); removeEventListener('resize', layout); themeWatch.disconnect(); offGpu(); if (stopWatch) stopWatch();
    if (eng) eng.destroy();
  });
}
