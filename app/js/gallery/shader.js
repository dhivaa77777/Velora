/* Velora - js/gallery/shader.js (6.0, WP-70): SHADER TRANSITIONS between two photos in the viewer, drawn by the graphics chip (WebGL2,
   no library). grab(img) keeps the picture on screen as a texture; run() draws it dissolving / rippling / wiping into the next one over
   about half a second, then the canvas goes and the real picture is shown. If WebGL2 is missing, the context is lost, a picture is not
   ready, or the window draws with the CPU (core/gpu.js tier 'none'), every function answers null / false and the viewer uses its
   ordinary slide. Pictures come from this same server (no cross-origin texture), live only in the chip's memory, and are deleted at
   the end of each transition. Nothing is stored or sent. */
import { tier } from '../core/gpu.js';

const VS = '#version 300 es\nin vec2 p; out vec2 uv; void main(){ uv = p*.5+.5; uv.y = 1.-uv.y; gl_Position = vec4(p,0.,1.); }';
const FS = `#version 300 es
precision mediump float;
in vec2 uv; out vec4 o;
uniform sampler2D a, b; uniform float t, kind, sa, sb; uniform vec2 ra, rb;
vec4 fit(sampler2D s, vec2 r, vec2 u){ vec2 q = (u-.5)*r+.5; if(q.x<0.||q.x>1.||q.y<0.||q.y>1.) return vec4(0.,0.,0.,1.); return texture(s,q); }
float h(vec2 p){ return fract(sin(dot(p,vec2(127.1,311.7)))*43758.5453); }
float n(vec2 p){ vec2 i=floor(p), f=fract(p); f=f*f*(3.-2.*f); return mix(mix(h(i),h(i+vec2(1,0)),f.x),mix(h(i+vec2(0,1)),h(i+vec2(1,1)),f.x),f.y); }
void main(){
  float e = t*t*(3.-2.*t);
  if (kind < .5) { float m = smoothstep(0.,1., clamp((e*1.6 - n(uv*7.)*.6), 0., 1.)); o = mix(fit(a,ra,uv), fit(b,rb,uv), m); }
  else if (kind < 1.5) { vec2 c = uv-.5; float d = length(c); float w = sin(d*34.-e*18.)*.02*(1.-e)*smoothstep(0.,.1,e*2.-d); vec2 u2 = uv + normalize(c+1e-4)*w; o = mix(fit(a,ra,u2), fit(b,rb,u2), smoothstep(0.,1., e*1.5 - d*.5)); }
  else { float x = uv.x + (n(vec2(uv.y*6.,0.))-.5)*.08; float m = smoothstep(e-.04, e+.04, x); o = mix(fit(b,rb,uv), fit(a,ra,uv), m); }
}`;

let gl = null, cv = null, prog = null, bad = false;
function ensure() {
  if (bad) return false;
  if (gl && !gl.isContextLost()) return true;
  try {
    cv = document.createElement('canvas');
    gl = cv.getContext('webgl2', { alpha: false, antialias: false, premultipliedAlpha: false, preserveDrawingBuffer: false });
    if (!gl) throw new Error('no webgl2');
    const sh = (ty, s) => { const o = gl.createShader(ty); gl.shaderSource(o, s); gl.compileShader(o); if (!gl.getShaderParameter(o, gl.COMPILE_STATUS)) throw new Error('shader'); return o; };
    prog = gl.createProgram(); gl.attachShader(prog, sh(gl.VERTEX_SHADER, VS)); gl.attachShader(prog, sh(gl.FRAGMENT_SHADER, FS)); gl.linkProgram(prog);
    if (!gl.getProgramParameter(prog, gl.LINK_STATUS)) throw new Error('link');
    gl.useProgram(prog);
    const buf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, buf);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW);
    const loc = gl.getAttribLocation(prog, 'p'); gl.enableVertexAttribArray(loc); gl.vertexAttribPointer(loc, 2, gl.FLOAT, false, 0, 0);
    cv.addEventListener('webglcontextlost', e => { e.preventDefault(); gl = null; });
    return true;
  } catch { bad = true; gl = null; return false; }
}

/** May this window use shader transitions at all (no CPU-only window, and WebGL2 must start). */
export const available = () => tier() !== 'none' && ensure();

function texOf(img) {
  const t = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, t);
  gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, img);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
  return t;
}

/** Keeps what is on screen now as a texture. Null when it cannot (the picture is not loaded, or no chip). */
export function grab(img) {
  try {
    if (!available() || !img || !img.complete || !img.naturalWidth) return null;
    return { tex: texOf(img), w: img.naturalWidth, h: img.naturalHeight, gl };
  } catch { return null; }
}

/** The "contain" scale of a picture inside the stage: what to multiply the texture coordinates by. */
function ratio(iw, ih, sw, sh) { const k = Math.min(sw / iw, sh / ih); return [sw / (iw * k), sh / (ih * k)]; }

/** Draws the change from the grabbed picture to `to` inside `stage`. Resolves true when it played (the caller then shows the real picture). */
let cur = 0;
export function run(stage, from, to, kind, ms = 520) {
  const my = ++cur;                                     // a newer transition replaces this one (fast swiping)
  return new Promise(resolve => {
    let tb = null;
    const clean = ok => { try { if (from && from.gl === gl) gl.deleteTexture(from.tex); if (tb) gl.deleteTexture(tb); } catch { } if (my === cur) cv.remove(); resolve(ok); };
    try {
      if (!from || from.gl !== gl || !gl || gl.isContextLost() || !to || !to.naturalWidth) { if (from && from.gl === gl && gl) try { gl.deleteTexture(from.tex); } catch { } return resolve(false); }
      const r = stage.getBoundingClientRect(), dpr = Math.min(2, window.devicePixelRatio || 1);
      cv.width = Math.max(2, Math.round(r.width * dpr)); cv.height = Math.max(2, Math.round(r.height * dpr));
      Object.assign(cv.style, { position: 'absolute', inset: '0', width: '100%', height: '100%', zIndex: 3, pointerEvents: 'none' });
      tb = texOf(to);
      gl.viewport(0, 0, cv.width, cv.height);
      const U = n => gl.getUniformLocation(prog, n);
      const ra = ratio(from.w, from.h, r.width, r.height), rb = ratio(to.naturalWidth, to.naturalHeight, r.width, r.height);
      gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, from.tex); gl.uniform1i(U('a'), 0);
      gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, tb); gl.uniform1i(U('b'), 1);
      gl.uniform2f(U('ra'), ra[0], ra[1]); gl.uniform2f(U('rb'), rb[0], rb[1]); gl.uniform1f(U('kind'), kind);
      stage.append(cv);
      const t0 = performance.now();
      const frame = now => {
        if (my !== cur || !cv.isConnected || !gl || gl.isContextLost()) return clean(false);
        const t = Math.min(1, (now - t0) / ms);
        gl.uniform1f(U('t'), t); gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
        if (t < 1) requestAnimationFrame(frame); else clean(true);
      };
      requestAnimationFrame(frame);
    } catch { try { clean(false); } catch { resolve(false); } }
  });
}
export const KINDS = [0, 1, 2];                 // dissolve, ripple, wipe
