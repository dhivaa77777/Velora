/* Velora - js/core/speed.js (6.0): the SPEED layer on top of the Image Hub, the GPU engine and the Resource Manager.
   Nothing here draws a pixel of its own and nothing is stored or sent: it only measures this window and asks the other
   engines to ease off when the window cannot keep up.

     timedProbe()     WP-61  draws ~45 frames with the chip (or the canvas) and times them -> { ms, fps, verdict }
                              verdict: 'smooth' (<= 18 ms) | 'ok' (<= 28 ms) | 'slow' (more). Shown in Settings > This window.
     watchContext()   WP-62  the recovery ladder: lost graphics context -> wait for it to come back (3 s) -> else the
                              window draws with the CPU (gpu.stepDown) and a note says so. A slow timed probe does the same.
     watchBattery()   WP-63  ONE battery rule: a laptop on battery at 20% or less -> lighter effects, 10% or less -> calm.
                              The Windows helper's own answer (GpuPolicy.cs) wins when it is there; this only fills the gap.
     governor(name)   WP-60  a small per-page frame governor: call tick(now) from the page's own animation loop and read
                              scale() (1 .. 0.4) to size particles / rings; it steps down fast and back up slowly.
     watchTouch()     WP-13  scrolling / touching pauses the "next" and "later" photo downloads for a moment (images.hold).
     report()         WP-35  numbers only (no names, no addresses) for Settings > About and the Doctor.
   SECURITY: reads only what the browser reports about this window; keeps numbers in memory only. */
import { probe, stepDown, tier, status as gpuStatus, graphicsNow } from './gpu.js';
import { limit } from './resources.js';
import { hold } from './images.js';
import { count } from './diagnostics.js';

const state = { probe: null, context: 'ok', lost: 0, fellBack: '', battery: null, pages: {} };

/* ---------------- WP-61: the timed probe ---------------- */
export function timedProbe(frames = 45) {
  if (state.probe && state.probe.at && Date.now() - state.probe.at < 600000) return Promise.resolve(state.probe);
  return new Promise(resolve => {
    const done = r => { state.probe = Object.assign({ at: Date.now() }, r); resolve(state.probe); };
    let c, gl, ctx2d;
    try {
      c = document.createElement('canvas'); c.width = 640; c.height = 360;
      gl = c.getContext('webgl2') || c.getContext('webgl');
      if (!gl) ctx2d = c.getContext('2d');
    } catch { }
    if (!gl && !ctx2d) return done({ ms: 0, fps: 0, verdict: 'none', how: 'nothing could draw' });
    let prog = null, buf = null;
    if (gl) {
      try {
        const sh = (t, s) => { const o = gl.createShader(t); gl.shaderSource(o, s); gl.compileShader(o); return o; };
        prog = gl.createProgram();
        gl.attachShader(prog, sh(gl.VERTEX_SHADER, 'attribute vec2 p;void main(){gl_Position=vec4(p,0.,1.);}'));
        gl.attachShader(prog, sh(gl.FRAGMENT_SHADER, 'precision mediump float;uniform float t;void main(){vec2 u=gl_FragCoord.xy/640.;float v=0.;for(int i=0;i<24;i++){v+=sin(u.x*float(i)+t)*cos(u.y*float(i)-t);}gl_FragColor=vec4(.5+.5*sin(v),.4,.6,1.);}'));
        gl.linkProgram(prog); gl.useProgram(prog);
        buf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, buf);
        gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW);
        const loc = gl.getAttribLocation(prog, 'p'); gl.enableVertexAttribArray(loc); gl.vertexAttribPointer(loc, 2, gl.FLOAT, false, 0, 0);
      } catch { prog = null; }
    }
    const times = []; let last = 0, n = 0;
    const step = t => {
      if (last) times.push(t - last);
      last = t;
      try {
        if (gl && prog) { gl.uniform1f(gl.getUniformLocation(prog, 't'), t / 700); gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4); gl.finish(); }
        else if (ctx2d) { for (let i = 0; i < 40; i++) { ctx2d.fillStyle = 'hsl(' + ((t / 9 + i * 9) % 360) + ',60%,50%)'; ctx2d.fillRect(i * 12, (i * 7 + t / 8) % 300, 90, 40); } }
      } catch { }
      if (++n < frames && !document.hidden) { requestAnimationFrame(step); return; }
      const lose = gl && gl.getExtension('WEBGL_lose_context'); if (lose) try { lose.loseContext(); } catch { }
      if (document.hidden && times.length < 8) return done({ ms: 0, fps: 0, verdict: 'unknown', how: 'the window was hidden' });
      times.sort((a, b) => a - b);
      const mid = times.length ? times[Math.floor(times.length / 2)] : 0;
      done({ ms: Math.round(mid * 10) / 10, fps: mid ? Math.round(1000 / mid) : 0, verdict: mid <= 18 ? 'smooth' : mid <= 28 ? 'ok' : 'slow', how: gl ? 'with the graphics chip' : 'with the CPU' });
    };
    requestAnimationFrame(step);
  });
}

/* ---------------- WP-62: the recovery ladder ---------------- */
let lostTimer = 0;
export function watchContext() {
  if (typeof document === 'undefined') return;
  document.addEventListener('webglcontextlost', e => {
    state.lost++; state.context = 'lost'; count('speed', 'context-lost');
    try { e.preventDefault(); } catch { }                       // lets the browser restore it
    clearTimeout(lostTimer);
    lostTimer = setTimeout(() => { if (state.context === 'lost') { state.fellBack = 'graphics context lost'; stepDown('lost'); count('speed', 'fell-back'); } }, 3000);
  }, true);
  document.addEventListener('webglcontextrestored', () => { state.context = 'ok'; clearTimeout(lostTimer); count('speed', 'context-back'); }, true);
}
/** After start(): a slow timed probe on a window that thinks it has a chip steps down once. */
export async function checkOnce() {
  const p = probe();
  if (!p.ok || tier() === 'none') return null;
  const r = await timedProbe();
  if (r.verdict === 'slow' && tier() !== 'none') { state.fellBack = 'a timed test was slow (' + r.ms + ' ms a frame)'; stepDown('slow'); count('speed', 'fell-back'); }
  return r;
}

/* ---------------- WP-63: one battery rule ---------------- */
export async function watchBattery() {
  try {
    if (!navigator.getBattery) return;
    const b = await navigator.getBattery();
    const apply = () => {
      const g = graphicsNow();
      if (g && g.power && g.power.effects !== undefined) return;            // the helper's own answer wins
      const low = !b.charging && b.level <= .2, vlow = !b.charging && b.level <= .1;
      state.battery = { level: Math.round(b.level * 100), charging: !!b.charging };
      limit('pc-battery', vlow ? 'calm' : low ? 'lite' : null);
    };
    b.addEventListener('levelchange', apply); b.addEventListener('chargingchange', apply); apply();
  } catch { }
}

/* ---------------- WP-60: a frame governor for one page ---------------- */
export function governor(name = 'page') {
  const g = { name, k: 1, bad: 0, good: 0, last: 0 };
  state.pages[name] = g;
  return {
    tick(now) {
      if (g.last) {
        const d = now - g.last;
        if (d > 34) { g.bad++; g.good = 0; } else if (d < 20) { g.good++; g.bad = 0; } else { g.bad = 0; g.good = 0; }
        if (g.bad >= 6 && g.k > .4) { g.k = Math.max(.4, g.k * .8); g.bad = 0; count('speed', 'page-down'); }
        else if (g.good >= 240 && g.k < 1) { g.k = Math.min(1, g.k + .1); g.good = 0; }
      }
      g.last = now;
    },
    scale: () => g.k,
    stop() { delete state.pages[name]; },
  };
}

/* ---------------- WP-13: touch / scroll pauses the background downloads ---------------- */
export function watchTouch() {
  if (typeof window === 'undefined') return;
  const h = () => hold(220);
  for (const ev of ['touchstart', 'touchmove', 'wheel']) window.addEventListener(ev, h, { passive: true, capture: true });
}

/* ---------------- numbers only ---------------- */
export function report() {
  const g = gpuStatus();
  return { probe: state.probe ? { ms: state.probe.ms, fps: state.probe.fps, verdict: state.probe.verdict, how: state.probe.how } : null,
    context: state.context, lost: state.lost, fellBack: state.fellBack, battery: state.battery, tier: tier(),
    pages: Object.keys(state.pages).map(k => ({ page: k, scale: Math.round(state.pages[k].k * 100) / 100 })), gpuUsed: g ? !!g.use : null };
}

/** main.js calls this once the window is up. */
export function start() { watchContext(); watchTouch(); watchBattery(); setTimeout(() => { checkOnce(); }, 2500); }
