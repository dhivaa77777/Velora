/* Velora - js/atelier/draw.js (7.2.0, owner): THE ATELIER ENGINE, the hand. It puts the planned strokes (plan.js) on the paper with
   the graphics card (WebGL2), a few more each frame:
     two layers kept on the card   graphite (pencil) and paint
     the picture on screen         paper grain, then paint (with the style's relief, weave or wet edges), then graphite, then the
                                   pencil or brush that is at work
   The photo never reaches the card: everything you see is strokes. One canvas holds it all, so a saved video is what you watched. */
import { STRIDE } from './plan.js';

const VS = `#version 300 es
layout(location=0) in vec4 a_line; layout(location=1) in vec4 a_how; layout(location=2) in vec4 a_col;
uniform float u_scale; uniform vec2 u_size; uniform float u_soft;
out vec2 v_at; out float v_len; out vec2 v_wide; out float v_seed; flat out int v_caps; out vec4 v_col;
void main(){
  vec2 p0 = a_line.xy * u_scale, p1 = a_line.zw * u_scale, d = p1 - p0; float len = length(d);
  vec2 u = len > 0.0001 ? d / len : vec2(1.0, 0.0), n = vec2(-u.y, u.x);
  vec2 wide = a_how.xy * u_scale; int caps = int(a_how.w + 0.5);
  float reach = max(wide.x, wide.y) + u_soft;
  int id = gl_VertexID;
  float along = (id & 1) == 0 ? -((caps & 1) != 0 ? reach : 0.0) : len + ((caps & 2) != 0 ? reach : 0.0);
  float side = (id & 2) == 0 ? -reach : reach;
  vec2 p = p0 + u * along + n * side;
  v_at = vec2(along, side); v_len = len; v_wide = wide; v_seed = a_how.z; v_caps = caps; v_col = a_col;
  gl_Position = vec4(p.x / u_size.x * 2.0 - 1.0, 1.0 - p.y / u_size.y * 2.0, 0.0, 1.0);
}`;

const COMMON = `#version 300 es
precision highp float;
in vec2 v_at; in float v_len; in vec2 v_wide; in float v_seed; flat in int v_caps; in vec4 v_col;
uniform sampler2D u_grain; out vec4 o;
float hash(float n){ return fract(sin(n * 91.3458) * 47453.5453); }
/* distance from the middle of the stroke; a joint inside a stroke is not drawn twice */
float away(out float half_){
  float t = v_len > 0.0001 ? clamp(v_at.x / v_len, 0.0, 1.0) : 0.0;
  half_ = mix(v_wide.x, v_wide.y, t);
  float over = v_at.x < 0.0 ? -v_at.x : v_at.x > v_len ? v_at.x - v_len : 0.0;
  if (over > 0.0 && ((v_at.x < 0.0 && (v_caps & 1) == 0) || (v_at.x > v_len && (v_caps & 2) == 0))) discard;
  return length(vec2(over, v_at.y));
}`;

const PENCIL = COMMON + `
void main(){
  float half_; float d = away(half_);
  float soft = v_col.r;                                                     /* 0 a sharp point, 1 the side of the lead, rubbed */
  float core = mix(1.0 - smoothstep(max(half_ - 0.8, 0.0), half_ + 0.8, d), clamp((1.0 - d / (half_ + 1.0)) * 1.6, 0.0, 1.0), soft);
  vec2 g = texture(u_grain, gl_FragCoord.xy / 512.0).rg;
  float tooth = smoothstep(0.22, 0.78, g.r + (v_col.a - 0.35) * 0.55);      /* graphite catches on the high points of the paper */
  tooth = mix(tooth, 0.45, soft * 0.85);
  float a = core * v_col.a * mix(0.3, 1.25, tooth) * mix(0.93, 1.07, g.g);
  o = vec4(clamp(a, 0.0, 1.0));
}`;

const PAINT = COMMON + `
uniform float u_bristle, u_wet, u_tooth;
void main(){
  float half_; float d = away(half_);
  float wide = smoothstep(2.0, 7.0, half_);                                 /* bristles show on a broad brush, not on a fine one */
  float across = (v_at.y / max(half_, 0.5)) * 6.0 + v_seed * 97.0;
  float hair = mix(hash(floor(across)), hash(floor(across) + 1.0), smoothstep(0.0, 1.0, fract(across)));
  hair = mix(0.6, hair, u_bristle * wide);
  float g = texture(u_grain, gl_FragCoord.xy / 512.0).r;
  float edge = 1.0 - smoothstep(half_ * mix(0.7, 0.25, u_wet), half_ * 1.04 + 0.6, d + (hair - 0.6) * half_ * 0.6 * u_bristle);
  float a = edge * v_col.a * mix(0.8, 1.08, hair) * mix(0.95, 1.05, g);
  a *= mix(1.0, 0.05 + 1.3 * smoothstep(0.36, 0.64, g), u_tooth);            /* chalk stays on the high points of the paper */
  vec3 c = v_col.rgb * (1.0 + (hair - 0.6) * 0.2 * u_bristle);
  a = clamp(a, 0.0, 1.0);
  o = vec4(clamp(c, 0.0, 1.0) * a, a);
}`;

// 7.6.3: Linocut/Woodblock - a hand-carved block prints flat ink with a hard, slightly gouged edge, never a soft brush fringe
// or bristle/wet/tooth texture (the PAINT shader's whole point); its colour already arrives posterized (colour.js), so this
// shader's only job is the shape of the edge. A real carving tool never cuts a perfectly smooth line, so the edge is nudged in
// and out along the stroke (the same hash() noise PAINT uses for bristles, here perturbing the edge instead of the fill).
const LINO = COMMON + `
void main(){
  float half_; float d = away(half_);
  float notch = (hash(floor(v_at.x * .3) + v_seed * 53.0) - .5) * half_ * .3;
  float edge = max(half_ * .35, half_ + notch);
  float a = 1.0 - smoothstep(edge - .7, edge + .7, d);
  vec2 g = texture(u_grain, gl_FragCoord.xy / 512.0).rg;
  a *= 0.9 + 0.1 * g.r;                                                    /* a hair of paper tooth, never a soft wet edge */
  a = clamp(a * v_col.a, 0.0, 1.0);
  o = vec4(v_col.rgb * a, a);
}`;

const FULL_VS = `#version 300 es
void main(){ vec2 p = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2); gl_Position = vec4(p * 2.0 - 1.0, 0.0, 1.0); }`;

const SHOW = `#version 300 es
precision highp float;
uniform sampler2D u_pencil, u_paint, u_grain;
uniform vec2 u_size, u_tip, u_light; uniform float u_ink, u_tool, u_unit, u_relief, u_weave, u_edge; uniform vec3 u_loaded, u_paper;
out vec4 o;
float box(vec2 p, vec2 a, vec2 b){ vec2 c = (a + b) * 0.5, d = abs(p - c) - (b - a) * 0.5; return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0); }
/* the pencil or the brush, its point at (0,0), its handle running up to the right. rgb + how much of the pixel it covers */
vec4 tool(vec2 q, float kind){
  float s = q.x, t = q.y; vec3 c = vec3(0.0); float a = 0.0;
  if (s < 0.0 || s > 300.0) return vec4(0.0);
  if (kind < 1.5) {
    float w = s < 34.0 ? s * 11.0 / 34.0 : 11.0;
    a = 1.0 - smoothstep(w - 0.7, w + 0.7, abs(t));
    if (s < 11.0) c = vec3(0.16, 0.16, 0.18);
    else if (s < 34.0) c = vec3(0.86, 0.68, 0.47) * (1.0 - 0.14 * step(3.5, abs(t)));
    else if (s < 252.0) c = vec3(0.93, 0.70, 0.12) * (abs(t) < 3.7 ? 1.08 : t < 0.0 ? 0.92 : 0.76);
    else if (s < 274.0) c = vec3(0.70, 0.72, 0.75) * (0.8 + 0.3 * step(0.5, fract(s / 7.0)));
    else c = vec3(0.90, 0.47, 0.50);
  } else {
    if (s < 48.0) { float w = 12.0 * sin(3.14159 * clamp(s / 62.0, 0.04, 1.0)); a = 1.0 - smoothstep(w - 1.0, w + 1.0, abs(t));
      c = mix(u_loaded, vec3(0.24, 0.17, 0.12), smoothstep(20.0, 40.0, s)) * (0.9 + 0.2 * fract(t * 0.45)); }
    else if (s < 88.0) { a = 1.0 - smoothstep(8.0, 9.4, abs(t)); c = vec3(0.74, 0.76, 0.80) * (abs(t + 3.0) < 2.5 ? 1.15 : 0.88); }
    else { float w = 9.0 - 3.5 * smoothstep(190.0, 300.0, s); a = 1.0 - smoothstep(w - 0.8, w + 0.8, abs(t)); c = vec3(0.47, 0.16, 0.12) * (abs(t + 2.0) < 2.2 ? 1.45 : 1.0); }
  }
  return vec4(c, a);
}
float high(vec2 uv){ vec4 p = texture(u_paint, uv); return dot(p.rgb, vec3(0.3, 0.5, 0.2)) + p.a * 0.15; }
void main(){
  vec2 px = vec2(gl_FragCoord.x, u_size.y - gl_FragCoord.y), uv = gl_FragCoord.xy / u_size, one = 1.0 / u_size;
  vec2 grain = texture(u_grain, gl_FragCoord.xy / 512.0).rg;
  vec3 paper = u_paper * (0.968 + 0.055 * grain.r);
  vec4 paint = texture(u_paint, uv);
  vec3 c = paper * (1.0 - paint.a) + paint.rgb * (0.975 + 0.04 * grain.r);
  if (u_relief > 0.0) c += (high(uv) - high(uv + one * u_light)) * 0.55 * u_relief * paint.a;       /* u_light: the direction thick paint's own shadow is cast (7.6.3: a user-facing angle; (1.6,-1.6) "from the top left" was the fixed default) */
  if (u_weave > 0.0) c *= 1.0 + u_weave * 0.05 * paint.a * (sin(gl_FragCoord.x * 1.45) * sin(gl_FragCoord.y * 1.45) + (grain.r - 0.5));
  if (u_edge > 0.0) {                                                        /* a wash dries darker at its edge, and grainy */
    float dx = texture(u_paint, uv + one * vec2(3.0, 0.0)).a - texture(u_paint, uv - one * vec2(3.0, 0.0)).a;
    float dy = texture(u_paint, uv + one * vec2(0.0, 3.0)).a - texture(u_paint, uv - one * vec2(0.0, 3.0)).a;
    c *= 1.0 - u_edge * (clamp(abs(dx) + abs(dy), 0.0, 0.5) * 0.32 + (grain.r - 0.5) * 0.045 * paint.a);
  }
  float lead = texture(u_pencil, uv).r * u_ink;
  c = mix(c, vec3(0.11, 0.115, 0.135), clamp(lead * 0.95, 0.0, 1.0));
  if (u_tool > 0.5) {
    vec2 r = (px - u_tip) / u_unit, axis = vec2(0.574, -0.819), side = vec2(0.819, 0.574);
    vec2 sh = r - vec2(16.0, 22.0) * 1.0;
    float shadow = tool(vec2(dot(sh, axis), dot(sh, side)), u_tool).a;
    c *= 1.0 - 0.16 * shadow;
    vec4 held = tool(vec2(dot(r, axis), dot(r, side)), u_tool);
    c = mix(c, held.rgb, held.a);
  }
  o = vec4(c, 1.0);
}`;

function program(gl, vs, fs) {
  const make = (type, src) => { const s = gl.createShader(type); gl.shaderSource(s, src); gl.compileShader(s); if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error('The graphics card refused the drawing program: ' + gl.getShaderInfoLog(s)); return s; };
  const p = gl.createProgram(); gl.attachShader(p, make(gl.VERTEX_SHADER, vs)); gl.attachShader(p, make(gl.FRAGMENT_SHADER, fs)); gl.linkProgram(p);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error('The drawing program did not start: ' + gl.getProgramInfoLog(p));
  return p;
}

/** Paper: fine tooth in red, a slow unevenness in green. Made once, repeats without a seam. */
function grainData(size) {
  let a = 1234567;
  const rand = () => { a = (Math.imul(a, 1664525) + 1013904223) >>> 0; return a / 4294967296; };
  const lattice = n => { const g = new Float32Array(n * n); for (let i = 0; i < g.length; i++) g[i] = rand(); return { g, n }; };
  const read = ({ g, n }, x, y) => {
    const fx = x / size * n, fy = y / size * n, x0 = fx | 0, y0 = fy | 0, tx = fx - x0, ty = fy - y0, at = (i, j) => g[(j % n) * n + (i % n)];
    return (at(x0, y0) * (1 - tx) + at(x0 + 1, y0) * tx) * (1 - ty) + (at(x0, y0 + 1) * (1 - tx) + at(x0 + 1, y0 + 1) * tx) * ty;
  };
  const fine = lattice(256), mid = lattice(128), slow = lattice(16), out = new Uint8Array(size * size * 4);
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
    const i = (y * size + x) * 4;
    out[i] = 255 * (.55 * read(fine, x, y) + .25 * read(mid, x, y) + .2 * rand());
    out[i + 1] = 255 * read(slow, x, y);
    out[i + 3] = 255;
  }
  return out;
}

/** The finished painting as this card really makes it, without the pencil, at the plan's own size: for the self-check (plan.js mend). */
export function painted(plan) {
  const c = document.createElement('canvas'); c.width = plan.w; c.height = plan.h;
  const hand = studio(c, { ...plan, look: { ...plan.look, ink: [0, 0, 0] } }, { seconds: 1 });
  const copy = document.createElement('canvas'); copy.width = plan.w; copy.height = plan.h;
  const x = copy.getContext('2d', { willReadFrequently: true });
  try { hand.skip(); x.drawImage(c, 0, 0); } finally { hand.destroy(); }
  return x.getImageData(0, 0, plan.w, plan.h);
}

/**
 * A drawing on `canvas` (already sized to the picture). plan: from plan(). seconds: how long the whole drawing takes. onFrame(fraction, stage label), onDone().
 */
export function studio(canvas, plan, { seconds = 75, lightAngle = 315, paper: paperChoice = null, onFrame = () => {}, onDone = () => {}, onLost = () => {} } = {}) {
  const gl = canvas.getContext('webgl2', { alpha: false, antialias: false, powerPreference: 'high-performance' });
  if (!gl) throw new Error('This window has no graphics card drawing (WebGL2).');
  const W = canvas.width, H = canvas.height, scale = W / plan.w;
  const pencilP = program(gl, VS, PENCIL), paintP = program(gl, VS, PAINT), linoP = program(gl, VS, LINO), showP = program(gl, FULL_VS, SHOW);
  const where = (p, names) => Object.fromEntries(names.map(n => [n, gl.getUniformLocation(p, n)]));
  const strokeU = [pencilP, paintP, linoP].map(p => where(p, ['u_scale', 'u_size', 'u_soft', 'u_grain', 'u_bristle', 'u_wet', 'u_tooth']));
  const look = plan.look || { bristle: 0, soft: 0, tooth: 0, relief: 0, weave: 0, edge: 0, ink: [1, 1, 1] };
  // 7.6.3: a style's own paper tone (Charcoal & white chalk: toned paper, so chalk shows), or Paper stock's explicit choice
  // when there is one - every style before this had the same cream, and still does unless something here says otherwise
  const paper = paperChoice || look.paper || [.973, .962, .938];
  const showU = where(showP, ['u_pencil', 'u_paint', 'u_grain', 'u_size', 'u_tip', 'u_ink', 'u_tool', 'u_unit', 'u_loaded', 'u_relief', 'u_weave', 'u_edge', 'u_light', 'u_paper']);

  const texture = (wrap, fill) => {
    const t = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, t); fill();
    for (const [k, v] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_WRAP_S, wrap], [gl.TEXTURE_WRAP_T, wrap]]) gl.texParameteri(gl.TEXTURE_2D, k, v);
    return t;
  };
  const grain = texture(gl.REPEAT, () => gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, 512, 512, 0, gl.RGBA, gl.UNSIGNED_BYTE, grainData(512)));
  const layer = () => {
    const tex = texture(gl.CLAMP_TO_EDGE, () => gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, W, H, 0, gl.RGBA, gl.UNSIGNED_BYTE, null)), fbo = gl.createFramebuffer();
    gl.bindFramebuffer(gl.FRAMEBUFFER, fbo); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, tex, 0);
    return { tex, fbo };
  };
  const layers = { pencil: layer(), paint: layer() };

  // 7.6.3 ("Finish It Yourself"): one small, reused buffer for a hand-drawn stroke segment (handPaint, below) - the
  // same STRIDE-shaped instance data a planned stage uses (plan.js), just never part of the plan itself.
  const handVao = gl.createVertexArray(), handBuf = gl.createBuffer();
  gl.bindVertexArray(handVao); gl.bindBuffer(gl.ARRAY_BUFFER, handBuf); gl.bufferData(gl.ARRAY_BUFFER, STRIDE * 4, gl.DYNAMIC_DRAW);
  for (let i = 0; i < 3; i++) { gl.enableVertexAttribArray(i); gl.vertexAttribDivisor(i, 1); gl.vertexAttribPointer(i, 4, gl.FLOAT, false, STRIDE * 4, i * 16); }
  gl.bindVertexArray(null);

  const stages = plan.stages.map(s => {
    const vao = gl.createVertexArray(), buf = gl.createBuffer();
    gl.bindVertexArray(vao); gl.bindBuffer(gl.ARRAY_BUFFER, buf); gl.bufferData(gl.ARRAY_BUFFER, s.data, gl.STATIC_DRAW);
    for (let i = 0; i < 3; i++) { gl.enableVertexAttribArray(i); gl.vertexAttribDivisor(i, 1); }
    return { ...s, vao, buf, drawn: 0 };
  });
  gl.bindVertexArray(null);
  const starts = []; stages.reduce((at, s, i) => { starts[i] = at; return at + s.share; }, 0);

  let t = 0, last = 0, raf = 0, running = false, dead = false, tip = [W * .5, H * .4], aim = tip, loaded = [.4, .4, .45], done = false;
  const LIGHT_LEN = Math.SQRT2 * 1.6;                              // the length of the original fixed (1.6, -1.6) offset, kept so the effect's strength never changes - only its direction
  let light = [LIGHT_LEN * Math.cos(lightAngle * Math.PI / 180), LIGHT_LEN * Math.sin(lightAngle * Math.PI / 180)];

  function clear() {
    for (const l of Object.values(layers)) { gl.bindFramebuffer(gl.FRAMEBUFFER, l.fbo); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT); }
    for (const s of stages) s.drawn = 0;
  }

  /** Draws stage i up to the segment `to` (not including it). */
  function put(i, to) {
    const s = stages[i];
    if (to <= s.drawn) return;
    const paint = s.kind !== 'pencil', flat = paint && !!look.flat;        // 7.6.3: Linocut/Woodblock - flat ink, not a brush
    const p = flat ? linoP : paint ? paintP : pencilP, u = strokeU[flat ? 2 : paint ? 1 : 0];
    gl.bindFramebuffer(gl.FRAMEBUFFER, layers[s.kind].fbo); gl.viewport(0, 0, W, H); gl.useProgram(p);
    gl.uniform1f(u.u_scale, scale); gl.uniform2f(u.u_size, W, H); gl.uniform1f(u.u_soft, flat ? Math.max(16, 10 * scale) : 1.2);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, grain); gl.uniform1i(u.u_grain, 0);
    if (paint && !flat) { const brush = s.look || look; gl.uniform1f(u.u_bristle, brush.bristle); gl.uniform1f(u.u_wet, brush.soft); gl.uniform1f(u.u_tooth, brush.tooth); }
    gl.enable(gl.BLEND);
    if (paint) gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); else gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_COLOR);
    gl.bindVertexArray(s.vao); gl.bindBuffer(gl.ARRAY_BUFFER, s.buf);
    const bytes = STRIDE * 4, from = s.drawn * bytes;
    for (let a = 0; a < 3; a++) gl.vertexAttribPointer(a, 4, gl.FLOAT, false, bytes, from + a * 16);
    gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, to - s.drawn);
    gl.bindVertexArray(null);
    const k = (to - 1) * STRIDE, d = s.data;
    aim = [d[k + 2] * scale, d[k + 3] * scale];
    if (paint) loaded = [d[k + 8], d[k + 9], d[k + 10]];
    s.drawn = to;
  }

  function advance() {
    const f = Math.min(1, t / seconds);
    let now = 0;
    for (let i = 0; i < stages.length; i++) {
      const s = stages[i], g = Math.min(1, Math.max(0, (f - starts[i]) / s.share));
      if (f < starts[i]) break;
      now = i;
      // the drawing part of a stage ends a little before the stage does: a breath between stages
      const want = Math.min(1, g / (i === stages.length - 1 ? .86 : .96)) * s.total;
      let to = s.drawn;
      while (to < s.count && s.done[to] <= want) to++;
      if (g >= 1) to = s.count;
      put(i, to);
    }
    return { f, now, g: Math.min(1, Math.max(0, (f - starts[now]) / stages[now].share)) };
  }

  function show(at) {
    const id = stages[at.now].id, mix = (a, b, k) => a + (b - a) * Math.min(1, Math.max(0, k)), [first, second, last_] = look.ink;
    // the pencil stays dark until the colour comes, then sinks under it (how far, the style says)
    const ink = id === 'wash' ? mix(1, first, at.g * 1.6) : id === 'detail' ? mix(first, second, at.g) : id === 'finish' ? mix(second, last_, at.g * 1.2) : id === 'likeness' ? last_ : 1;
    const tool = at.f >= .985 ? 0 : stages[at.now].kind === 'pencil' ? 1 : 2;
    tip = [tip[0] + (aim[0] - tip[0]) * .3, tip[1] + (aim[1] - tip[1]) * .3];
    gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.viewport(0, 0, W, H); gl.disable(gl.BLEND); gl.useProgram(showP);
    [layers.pencil.tex, layers.paint.tex, grain].forEach((tex, i) => { gl.activeTexture(gl.TEXTURE0 + i); gl.bindTexture(gl.TEXTURE_2D, tex); });
    gl.uniform1i(showU.u_pencil, 0); gl.uniform1i(showU.u_paint, 1); gl.uniform1i(showU.u_grain, 2);
    gl.uniform2f(showU.u_size, W, H); gl.uniform2f(showU.u_tip, tip[0], tip[1]); gl.uniform1f(showU.u_ink, ink);
    gl.uniform1f(showU.u_relief, look.relief); gl.uniform1f(showU.u_weave, look.weave); gl.uniform1f(showU.u_edge, look.edge);
    gl.uniform2f(showU.u_light, light[0], light[1]);
    gl.uniform1f(showU.u_tool, tool); gl.uniform1f(showU.u_unit, Math.max(W, H) / 1500); gl.uniform3f(showU.u_loaded, loaded[0], loaded[1], loaded[2]);
    gl.uniform3f(showU.u_paper, paper[0], paper[1], paper[2]);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    gl.activeTexture(gl.TEXTURE0);
  }

  function frame(now) {
    if (dead) return;
    // a window that was out of sight carries on where it was, it does not jump ahead
    t = Math.min(seconds, t + Math.min(.5, last ? (now - last) / 1000 : 0));      // a slow chip draws in bigger steps but keeps time with the music
    last = now;
    const at = advance();
    show(at);
    onFrame(at.f, stages[at.now].label);
    if (t >= seconds) { running = false; raf = 0; if (!done) { done = true; onDone(); } return; }
    if (running) raf = requestAnimationFrame(frame);
  }

  const lost = e => { e.preventDefault(); api.destroy(); onLost(); };
  canvas.addEventListener('webglcontextlost', lost);

  const info = gl.getExtension('WEBGL_debug_renderer_info');
  const api = {
    /** The chip that is drawing, as the card names itself. */
    chip: info ? String(gl.getParameter(info.UNMASKED_RENDERER_WEBGL)) : '',
    get running() { return running; },
    get finished() { return done; },
    get fraction() { return Math.min(1, t / seconds); },
    /** Where the pencil ends and the brush begins (0..1). */
    pencilEnd: stages.reduce((a, s) => a + (s.kind === 'pencil' ? s.share : 0), 0),
    play() { if (dead || running) return; if (done) return api.restart(); running = true; last = 0; raf = requestAnimationFrame(frame); },
    pause() { running = false; cancelAnimationFrame(raf); raf = 0; },
    restart() { if (dead) return; api.pause(); clear(); t = 0; done = false; tip = aim = [W * .5, H * .4]; api.play(); },
    /** Puts the same picture up again, so a recording gets a frame. */
    again() { if (!dead) show(advance()); },
    /** Jumps to the finished picture. */
    skip() { if (dead) return; api.pause(); t = seconds; const at = advance(); show(at); onFrame(1, stages[at.now].label); if (!done) { done = true; onDone(); } },
    /** A new length for the whole drawing; what is on the paper stays. */
    speed(s) { const f = api.fraction; seconds = s; t = f * s; },
    /** 7.6.3: where the light seems to fall from, in degrees; takes hold on the very next frame, nothing already painted changes. */
    lightAngle(deg) { light = [LIGHT_LEN * Math.cos(deg * Math.PI / 180), LIGHT_LEN * Math.sin(deg * Math.PI / 180)]; if (!running) api.again(); },
    /** Jumps straight to one moment and draws up to it (no animation): tests, and the Time-Lapse Scrubber (views/atelier.js). */
    seek(f) { if (dead) return; api.pause(); clear(); done = false; t = Math.max(0, Math.min(1, f)) * seconds; const at = advance(); tip = aim; show(at); onFrame(at.f, stages[at.now].label); },
    /** 7.6.3 ("Finish It Yourself"): one brush stroke segment the OWNER drew by hand, from (x0,y0) to (x1,y1) in the
     * canvas' own pixels (0,0 at the top left, same space as canvas.width/height - views/atelier.js converts a pointer
     * event's position with getBoundingClientRect, nothing here knows about the plan's own, smaller coordinates) - the
     * paint layer only, with the very same brush shader (and this style's own bristle/wet/tooth) the automatic drawing
     * itself paints with. erase fades what is already painted there instead of adding more, so the pencil and the paper
     * underneath show back through with the same soft, bristled edge a real eraser dragged over wet paint would leave -
     * nothing here ever touches the pencil layer, and nothing here is part of the plan a saved video would replay. */
    handPaint(x0, y0, x1, y1, { erase = false, color = [.12, .12, .14], width = 16 } = {}) {
      if (dead) return;
      const data = new Float32Array([x0, y0, x1, y1, width, width, Math.random() * 97, 3, color[0], color[1], color[2], erase ? .95 : .88]);
      gl.bindFramebuffer(gl.FRAMEBUFFER, layers.paint.fbo); gl.viewport(0, 0, W, H); gl.useProgram(paintP);
      const u = strokeU[1];
      gl.uniform1f(u.u_scale, 1); gl.uniform2f(u.u_size, W, H); gl.uniform1f(u.u_soft, 1.2);
      gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, grain); gl.uniform1i(u.u_grain, 0);
      gl.uniform1f(u.u_bristle, look.bristle); gl.uniform1f(u.u_wet, look.soft); gl.uniform1f(u.u_tooth, look.tooth);
      gl.enable(gl.BLEND);
      gl.blendFuncSeparate(erase ? gl.ZERO : gl.ONE, gl.ONE_MINUS_SRC_ALPHA, erase ? gl.ZERO : gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
      gl.bindVertexArray(handVao); gl.bindBuffer(gl.ARRAY_BUFFER, handBuf);
      gl.bufferData(gl.ARRAY_BUFFER, data, gl.DYNAMIC_DRAW);
      gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, 1);
      gl.bindVertexArray(null);
      if (!erase) loaded = color;
      if (!running) api.again();
    },
    /** 7.6.3 ("Finish It Yourself"): undoes every hand-drawn stroke, back to the picture the automatic drawing itself
     * finished with - the plan's own strokes are redrawn from nothing (clear), never replayed as an animation. */
    handReset() {
      if (dead) return;
      api.pause(); clear(); done = false; t = seconds; tip = aim = [W * .5, H * .4];
      const at = advance(); show(at); onFrame(at.f, stages[at.now].label);
      if (!done) { done = true; onDone(); }
    },
    destroy() {
      if (dead) return;
      api.pause(); dead = true; canvas.removeEventListener('webglcontextlost', lost);
      const x = gl.getExtension('WEBGL_lose_context'); if (x) x.loseContext();          // the card's memory goes back at once
    }
  };
  clear(); show({ f: 0, now: 0, g: 0 });
  return api;
}
