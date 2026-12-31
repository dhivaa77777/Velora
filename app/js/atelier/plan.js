/* Velora - js/atelier/plan.js (7.2.0, owner): THE ATELIER ENGINE, what the artist will do. It looks at one photo and lays out every
   stroke, in order:
     1 rough lines     the big shapes, light and loose, drawn twice the way a hand searches for them
     2 outline         the real edges, traced as strokes a hand could make (never one endless line)
     3 shading         built up like a real graphite drawing: soft rubbing first, then finer and finer strokes, only where the paper
                       is still lighter than the photo - so the light and shade come out true
     4 first colour    broad washes, background first
     5 detail colour   smaller and smaller brushes, only where the picture still differs
     6 finishing       the finest brushes; the face last
     7 the face        (7.3.0) the features once more with a very fine brush, so the person stays the person in every style
   Pencil only has its own finishing instead of 4-7: the tones smoothed, the darks deepened, the features sharpened.
   Colour is taken from each picture itself: every stroke has the colour of the place it covers, and "broken colour" is mixed from
   that picture's own palette, never from a fixed set.
   The photo itself is never laid on the paper: everything you see is strokes. The paint passes belong to the style (styles.js).
   Worked out on this PC from the photo alone (no model, no internet), kept in memory only.
   Coordinates are in the pixels of the copy given to plan() (long side about 1100); draw.js scales them up. */

import { colourAgent, hex } from './colour.js';
import { readPicture, decide, suit, clearer } from './adapt.js';

export const STAGES = [
  { id: 'rough', label: 'Rough lines', kind: 'pencil', share: .05 },
  { id: 'outline', label: 'Outline', kind: 'pencil', share: .13 },
  { id: 'shade', label: 'Shading', kind: 'pencil', share: .32 },
  { id: 'wash', label: 'First colour', kind: 'paint', share: .12 },
  { id: 'detail', label: 'Detail colour', kind: 'paint', share: .18 },
  { id: 'finish', label: 'Finishing', kind: 'paint', share: .2 },
  { id: 'likeness', label: 'The face', kind: 'paint', share: .09 },
  { id: 'polish', label: 'Finishing', kind: 'pencil', share: .24 }
];
export const STRIDE = 12;                         // x0 y0 x1 y1 · w0 w1 seed caps · r g b a   (pencil: r = how soft the stroke is)

const clamp = (v, a = 0, b = 1) => v < a ? a : v > b ? b : v;
function rng(seed) {                              // mulberry32: the same photo and seed draw the same way
  let a = seed >>> 0;
  return () => { a = (a + 0x6d2b79f5) >>> 0; let t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
}

/* ---------------- looking at the photo ---------------- */

/** Three box passes are as good as a Gaussian here, and fast. */
function blur(src, w, h, sigma) {
  const r = Math.max(1, Math.round(sigma * .9));
  let a = Float32Array.from(src), b = new Float32Array(src.length);
  for (let pass = 0; pass < 3; pass++) {
    for (let y = 0; y < h; y++) {                                      // across
      const row = y * w; let sum = 0;
      for (let x = -r; x <= r; x++) sum += a[row + clamp(x, 0, w - 1)];
      for (let x = 0; x < w; x++) { b[row + x] = sum / (2 * r + 1); sum += a[row + Math.min(w - 1, x + r + 1)] - a[row + Math.max(0, x - r)]; }
    }
    for (let x = 0; x < w; x++) {                                      // down
      let sum = 0;
      for (let y = -r; y <= r; y++) sum += b[clamp(y, 0, h - 1) * w + x];
      for (let y = 0; y < h; y++) { a[y * w + x] = sum / (2 * r + 1); sum += b[Math.min(h - 1, y + r + 1) * w + x] - b[Math.max(0, y - r) * w + x]; }
    }
  }
  return a;
}

function sobel(g, w, h) {
  const gx = new Float32Array(w * h), gy = new Float32Array(w * h);
  for (let y = 1; y < h - 1; y++) for (let x = 1; x < w - 1; x++) {
    const i = y * w + x;
    gx[i] = (g[i - w + 1] + 2 * g[i + 1] + g[i + w + 1] - g[i - w - 1] - 2 * g[i - 1] - g[i + w - 1]) / 4;
    gy[i] = (g[i + w - 1] + 2 * g[i + w] + g[i + w + 1] - g[i - w - 1] - 2 * g[i - w] - g[i - w + 1]) / 4;
  }
  return { gx, gy };
}

/** The value below which the share p of the numbers lie (from a sample). */
function percentile(values, p) {
  const step = Math.max(1, values.length / 20000 | 0), s = [];
  for (let i = 0; i < values.length; i += step) s.push(values[i]);
  s.sort((a, b) => a - b);
  return s.length ? s[Math.min(s.length - 1, p * s.length | 0)] : 0;
}

/** Thin edges (the classic way: gradient, thinning, two thresholds). Returns { map: 0/1, mag }. */
function edges(gray, w, h, sigma, pct, within = null) {
  const { gx, gy } = sobel(blur(gray, w, h, sigma), w, h), mag = new Float32Array(w * h), thin = new Float32Array(w * h);
  for (let i = 0; i < mag.length; i++) mag[i] = Math.hypot(gx[i], gy[i]);
  const found = [];
  for (let y = 1; y < h - 1; y++) for (let x = 1; x < w - 1; x++) {
    const i = y * w + x, m = mag[i];
    if (m < .006) continue;
    const ang = Math.atan2(gy[i], gx[i]) * 180 / Math.PI, a = (ang + 180) % 180;
    const d = a < 22.5 || a >= 157.5 ? 1 : a < 67.5 ? w + 1 : a < 112.5 ? w : w - 1;
    if (m >= mag[i - d] && m >= mag[i + d] && (!within || within(i))) { thin[i] = m; found.push(m); }
  }
  const hi = Math.max(.02, percentile(found, pct)), lo = hi * .42, map = new Uint8Array(w * h), todo = [];
  for (let i = 0; i < thin.length; i++) if (thin[i] >= hi) { map[i] = 1; todo.push(i); }
  while (todo.length) {                                                // weak edges count when they touch strong ones
    const i = todo.pop();
    for (const d of [-w - 1, -w, -w + 1, -1, 1, w - 1, w, w + 1]) { const j = i + d; if (j > 0 && j < thin.length && !map[j] && thin[j] >= lo) { map[j] = 1; todo.push(j); } }
  }
  return { map, mag: thin };
}

/** Walks the edge pixels into lines, going straight on where it can, as a hand would. */
function trace({ map, mag }, w, h, minLen) {
  const seen = new Uint8Array(w * h), starts = [];
  for (let i = 0; i < map.length; i++) if (map[i]) starts.push(i);
  starts.sort((a, b) => mag[b] - mag[a]);
  const around = [[-1, -1], [0, -1], [1, -1], [-1, 0], [1, 0], [-1, 1], [0, 1], [1, 1]];
  const walk = (from, out) => {
    let i = from, dx = 0, dy = 0;
    for (;;) {
      const x = i % w, y = i / w | 0; let best = -1, score = -9, bx = 0, by = 0;
      for (const [ox, oy] of around) {
        const nx = x + ox, ny = y + oy;
        if (nx < 1 || ny < 1 || nx >= w - 1 || ny >= h - 1) continue;
        const j = ny * w + nx;
        if (!map[j] || seen[j]) continue;
        const l = Math.hypot(ox, oy), s = (ox * dx + oy * dy) / l + (ox && oy ? 0 : .08);
        if (s > score) { score = s; best = j; bx = ox / l; by = oy / l; }
      }
      if (best < 0 || (score < -.2 && out.length > 3)) return;
      seen[best] = 1; i = best; dx = dx * .6 + bx * .4; dy = dy * .6 + by * .4; out.push([best % w, best / w | 0]);
    }
  };
  const lines = [];
  for (const s of starts) {
    if (seen[s]) continue;
    seen[s] = 1;
    const a = [], b = [];
    walk(s, a); walk(s, b);
    const line = b.reverse().concat([[s % w, s / w | 0]], a);
    if (line.length >= minLen) lines.push({ pts: line, strength: mag[s] });
  }
  return lines;
}

const smooth = pts => pts.map((p, i) => {
  const a = pts[Math.max(0, i - 2)], b = pts[Math.max(0, i - 1)], c = pts[Math.min(pts.length - 1, i + 1)], d = pts[Math.min(pts.length - 1, i + 2)];
  return [(a[0] + b[0] + p[0] + c[0] + d[0]) / 5, (a[1] + b[1] + p[1] + c[1] + d[1]) / 5];
});
const every = (pts, n) => { const out = []; for (let i = 0; i < pts.length - 1; i += n) out.push(pts[i]); out.push(pts[pts.length - 1]); return out; };

/** Only the corners that matter (Ramer-Douglas-Peucker): what turns a wiggly edge into a confident rough line. */
function simplify(pts, eps) {
  if (pts.length < 3) return pts;
  const [ax, ay] = pts[0], [bx, by] = pts[pts.length - 1], len = Math.hypot(bx - ax, by - ay) || 1;
  let far = 0, at = 0;
  for (let i = 1; i < pts.length - 1; i++) { const d = Math.abs((by - ay) * pts[i][0] - (bx - ax) * pts[i][1] + bx * ay - by * ax) / len; if (d > far) { far = d; at = i; } }
  if (far <= eps) return [pts[0], pts[pts.length - 1]];
  return simplify(pts.slice(0, at + 1), eps).slice(0, -1).concat(simplify(pts.slice(at), eps));
}

/** Which way the form runs at each place (structure tensor), and how sure that is. */
function flowOf(gray, w, h, u) {
  const { gx, gy } = sobel(blur(gray, w, h, 1.2 * u), w, h), n = w * h;
  const xx = new Float32Array(n), yy = new Float32Array(n), xy = new Float32Array(n);
  for (let i = 0; i < n; i++) { xx[i] = gx[i] * gx[i]; yy[i] = gy[i] * gy[i]; xy[i] = gx[i] * gy[i]; }
  const a = blur(xx, w, h, 5 * u), b = blur(yy, w, h, 5 * u), c = blur(xy, w, h, 5 * u), angle = new Float32Array(n), sure = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    angle[i] = .5 * Math.atan2(2 * c[i], a[i] - b[i]) + Math.PI / 2;
    sure[i] = Math.sqrt((a[i] - b[i]) ** 2 + 4 * c[i] * c[i]) / (a[i] + b[i] + 1e-6) * clamp((a[i] + b[i]) * 900);
  }
  return { angle, sure };
}

/** Where the eye goes first (0..1): THE PERSON. Colours are learned from the middle of the picture (the person) and from its edges
 *  (the background), each place is judged by which it looks like, and the colours are learned once more from that answer. Smooth skin
 *  counts extra; a busy tangle away from the middle (leaves, gravel, a crowd) counts less. The artist draws the person fully and only
 *  suggests the rest. */
function guess(rgb, gray, w, h, u) {
  const n = w * h, bin = new Uint16Array(n), skin = new Float32Array(n), near = new Float32Array(n), border = new Uint8Array(n);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const i = y * w + x, r = rgb[0][i] * 255, g = rgb[1][i] * 255, b = rgb[2][i] * 255;
    bin[i] = (rgb[0][i] * 7.99 | 0) * 64 + (rgb[1][i] * 7.99 | 0) * 8 + (rgb[2][i] * 7.99 | 0);
    const cb = 128 - .169 * r - .331 * g + .5 * b, cr = 128 + .5 * r - .419 * g - .081 * b;
    if (cb > 90 && cb < 127 && cr > 134 && cr < 173 && r > 100 && b > r * .5) skin[i] = 1;      // not the orange of dry leaves
    const dx = (x / w - .5) / .4, dy = (y / h - .55) / .62;
    near[i] = Math.exp(-(dx * dx + dy * dy) * (dx * dx + dy * dy));       // flat in the middle, falling away at the sides
    border[i] = y < h * .09 || x < w * .09 || x > w * .91 ? 1 : 0;
  }
  const g = sobel(blur(gray, w, h, u), w, h), edge = new Float32Array(n);
  for (let i = 0; i < n; i++) edge[i] = Math.hypot(g.gx[i], g.gy[i]);
  const busy = blur(edge, w, h, Math.max(w, h) / 55), calm = percentile(busy, .3), wild = Math.max(calm + .01, percentile(busy, .85));
  const tangle = new Float32Array(n);
  for (let i = 0; i < n; i++) tangle[i] = clamp((busy[i] - calm) / (wild - calm));

  const share = take => {                       // how often each colour is found where take(i) says so
    const c = new Float32Array(512); let all = 0;
    for (let i = 0; i < n; i++) if (take(i)) { c[bin[i]]++; all++; }
    for (let k = 0; k < 512; k++) c[k] /= all || 1;
    return c;
  };
  let person = share(i => { const x = (i % w) / w, y = (i / w | 0) / h; return (x - .5) ** 2 / .035 + (y - .55) ** 2 / .09 < 1; });
  let back = share(i => border[i]);
  let like = null;
  for (let pass = 0; pass < 2; pass++) {
    const p = new Float32Array(n);
    for (let i = 0; i < n; i++) p[i] = (person[bin[i]] + 1e-5) / (person[bin[i]] + 1.3 * back[bin[i]] + 2e-5);
    like = blur(p, w, h, Math.max(w, h) / 70);
    person = share(i => like[i] > .6 && near[i] > .6);
    back = share(i => border[i] || like[i] < .3);
  }
  for (let i = 0; i < n; i++) skin[i] *= clamp((.95 - tangle[i]) * 3);            // skin is smooth; a tangle of the same colour is not skin
  const face = blur(skin, w, h, Math.max(w, h) / 70), imp = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    const sure = clamp((like[i] - .3) / .4), mess = tangle[i] * (1 - sure * sure);
    imp[i] = clamp(near[i] * (.08 + 1.1 * sure) * (1 - .75 * mess) + .7 * face[i] * near[i] * clamp(1.3 - tangle[i]) * clamp(.3 + sure));
  }
  const out = blur(imp, w, h, Math.max(w, h) / 90);
  // a gap inside the person (dark hair across the face) is part of the person: whatever the background cannot reach from outside
  const reached = new Uint8Array(n), todo = [];
  const visit = i => { if (!reached[i] && out[i] < .3) { reached[i] = 1; todo.push(i); } };
  for (let x = 0; x < w; x++) { visit(x); visit((h - 1) * w + x); }
  for (let y = 0; y < h; y++) { visit(y * w); visit(y * w + w - 1); }
  while (todo.length) { const i = todo.pop(), x = i % w; if (x > 0) visit(i - 1); if (x < w - 1) visit(i + 1); if (i >= w) visit(i - w); if (i < n - w) visit(i + w); }
  for (let i = 0; i < n; i++) if (!reached[i] && out[i] < .5) out[i] = .5;
  // a patch of smooth skin colour near the middle that touches the person (face, neck, hands) belongs to the person whole,
  // hair across it or not
  const seen = new Uint8Array(n);
  for (let start = 0; start < n; start++) {
    if (seen[start] || face[start] <= .35) continue;
    const patch = [start]; seen[start] = 1;
    let inside = 0, middle = 0;
    for (let k = 0; k < patch.length; k++) {
      const i = patch[k], x = i % w;
      if (out[i] >= .3) inside++;
      middle += near[i];
      for (const j of [x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, i >= w ? i - w : -1, i < n - w ? i + w : -1]) if (j >= 0 && !seen[j] && face[j] > .35) { seen[j] = 1; patch.push(j); }
    }
    if (inside && middle > patch.length * .6 && patch.length > n * .002) for (const i of patch) out[i] = Math.max(out[i], .8);
    else for (const i of patch) face[i] = 0;
  }
  for (let i = 0; i < n; i++) if (face[i] <= .35) face[i] = 0;
  return { imp: out, face };
}
const MAIN = .3;                                  // this much importance and more belongs to the person

/** Where the photo is full of small things, 0..1: hands, a glass and its straw, leaves, windows, a face far away. Nothing has to be
 *  recognised: whatever has fine detail is painted and pencilled with finer tools, so it can still be told apart. */
function busyOf(gray, w, h, u) {
  const near = blur(gray, w, h, 2.2 * u), d = new Float32Array(w * h);
  for (let i = 0; i < d.length; i++) d[i] = Math.abs(gray[i] - near[i]);
  const b = blur(d, w, h, 5 * u);
  for (let i = 0; i < b.length; i++) b[i] = clamp((b[i] - .012) / .045);
  return b;
}

/** What matters in THIS picture - scenery, one person, or many anywhere in it. faces: where the picture reader found them
 *  ([x, y, width, height]); with none, the guess above stands in. Nothing is ever treated as throw-away background: all of a picture
 *  is drawn properly, people first in line. size: how wide the face at a place is, so its brush can be fine enough. */
function importance(rgb, gray, w, h, u, faces) {
  const n = w * h, old = guess(rgb, gray, w, h, u), imp = old.imp, size = new Float32Array(n);
  // own: what the pencil gives its full weight - the people found, or with nobody found the guess. The rest it draws lighter.
  const own = faces.length ? new Float32Array(n) : Float32Array.from(imp, v => clamp((v - .16) / .26));
  for (let i = 0; i < n; i++) imp[i] = Math.max(.46, imp[i]);
  if (!faces.length) return { imp, face: old.face, size, own };
  const face = new Float32Array(n);
  const oval = (cx, cy, rx, ry, put) => {                            // 1 inside, fading out to nothing a little further
    for (let y = Math.max(0, Math.floor(cy - ry * 1.3)); y < Math.min(h, cy + ry * 1.3); y++)
      for (let x = Math.max(0, Math.floor(cx - rx * 1.3)); x < Math.min(w, cx + rx * 1.3); x++) {
        const d = Math.hypot((x - cx) / rx, (y - cy) / ry);
        if (d < 1.3) put(y * w + x, clamp((1.3 - d) / .3));
      }
  };
  for (const [x, y, fw, fh] of faces) {
    const cx = x + fw / 2, cy = y + fh / 2;
    oval(cx, cy + fh * 1.9, fw * 1.8, fh * 1.9, (i, v) => { imp[i] = Math.max(imp[i], .46 + .34 * v); own[i] = Math.max(own[i], v); });        // shoulders and body
    oval(cx, cy, fw * 1.05, fh * 1.15, (i, v) => { imp[i] = Math.max(imp[i], .46 + .44 * v); own[i] = Math.max(own[i], v); });                 // head and hair
    oval(cx, cy + fh * .03, fw * .6, fh * .68, (i, v) => { if (v > face[i]) face[i] = v; if (v > .2) { imp[i] = 1; size[i] = fw; } });
  }
  return { imp, face, size, own };
}

/* ---------------- what kind of picture this is ---------------- */

/** How dark this picture is (0 a normal or bright one, 1 a night scene), measured, never set by hand. */
function duskOf(gray) {
  let sum = 0;
  for (let i = 0; i < gray.length; i++) sum += gray[i];
  return clamp((.46 - sum / gray.length) / .24);
}
/** The style as this picture needs it: a dark one gets thicker paint and no white paper left around, or it would come out washed out. */
function fitted(style, dusk) {
  if (!dusk) return style;
  const thick = list => list.map(b => ({ ...b, a: b.a + (.95 - b.a) * dusk * .85 }));
  return { ...style, wash: thick(style.wash), detail: thick(style.detail), finish: thick(style.finish), bare: (style.bare || 0) * (1 - dusk), lift: style.lift * (1 - dusk) };
}

/* ---------------- putting strokes down ---------------- */

/** Collects segments; a stroke is a chain of points with its own width, colour and pressure. */
function pad() {
  const data = [], ends = [];
  return {
    data, ends,
    stroke(pts, width, rgba, seed, taper = .5) {
      if (pts.length < 2) return;
      let total = 0; const at = [0];
      for (let i = 1; i < pts.length; i++) { total += Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]); at.push(total); }
      if (total <= 0) return;
      const wide = d => width * (1 - taper + taper * Math.sin(Math.PI * clamp(d / total * .9 + .05)));   // a hand presses harder in the middle
      for (let i = 1; i < pts.length; i++) {
        const caps = (i === 1 ? 1 : 0) + (i === pts.length - 1 ? 2 : 0);
        data.push(pts[i - 1][0], pts[i - 1][1], pts[i][0], pts[i][1], wide(at[i - 1]), wide(at[i]), seed, caps, rgba[0], rgba[1], rgba[2], rgba[3]);
        ends.push(at[i] - at[i - 1]);
      }
    }
  };
}

/** Strokes near each other are made one after another: cells of the page, the order of the cells given by rank(). */
function byPatch(items, size, rank) {
  const cells = new Map();
  for (const it of items) {
    const k = (it.x / size | 0) + ':' + (it.y / size | 0);
    (cells.get(k) || cells.set(k, []).get(k)).push(it);
  }
  return [...cells.values()].map(list => ({ list, key: rank(list) })).sort((a, b) => a.key - b.key).flatMap(c => c.list);
}

/** The next stroke starts near where the last one ended (within its band), so the hand travels instead of jumping about. */
function nearest(items) {
  const left = items.slice(), out = [];
  let x = 0, y = 0;
  if (left.length) { left.sort((a, b) => a.y - b.y); x = left[0].x; y = left[0].y; }
  while (left.length) {
    let best = 0, d = Infinity;
    for (let i = 0; i < left.length; i++) { const q = (left[i].x - x) ** 2 + (left[i].y - y) ** 2; if (q < d) { d = q; best = i; } }
    const it = left[best]; left[best] = left[left.length - 1]; left.pop();
    out.push(it); x = it.ex; y = it.ey;
  }
  return out;
}

const mid = pts => pts[pts.length >> 1];
const item = (pts, more) => ({ pts, x: pts[0][0], y: pts[0][1], ex: pts[pts.length - 1][0], ey: pts[pts.length - 1][1], ...more });

/* ---------------- the pencil ---------------- */

/** The lightest-safe value around each place: the smallest within r (across, then down). A broad stroke that looks at this
 *  stays inside the shape it shades. */
function least(src, w, h, r) {
  const a = new Float32Array(src.length), b = new Float32Array(src.length);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { let m = 1; for (let k = Math.max(0, x - r), end = Math.min(w - 1, x + r); k <= end; k++) { const v = src[y * w + k]; if (v < m) m = v; } a[y * w + x] = m; }
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { let m = 1; for (let k = Math.max(0, y - r), end = Math.min(h - 1, y + r); k <= end; k++) { const v = a[k * w + x]; if (v < m) m = v; } b[y * w + x] = m; }
  return b;
}

function rough(P, gray, w, h, u, imp, rand) {
  const lines = trace(edges(gray, w, h, 4 * u, .72), w, h, 24 * u);
  const items = [];
  for (const l of lines) {
    const pts = simplify(l.pts, 4 * u);
    // long lines are made in pieces, each a little past its end - a hand overshoots
    for (let i = 1; i < pts.length; i++) {
      const [ax, ay] = pts[i - 1], [bx, by] = pts[i], len = Math.hypot(bx - ax, by - ay);
      if (len < 7 * u) continue;
      const ux = (bx - ax) / len, uy = (by - ay) / len, over = (2 + rand() * 6) * u;
      items.push(item([[ax - ux * over, ay - uy * over], [bx + ux * over, by + uy * over]]));
    }
  }
  const order = nearest(items);
  for (const pass of [0, 1]) for (const it of order) {
    if (pass && rand() < .35) continue;
    const [[ax, ay], [bx, by]] = it.pts, j = () => (rand() - .5) * (pass ? 4 : 2.4) * u, bend = (rand() - .5) * 3 * u;
    const len = Math.hypot(bx - ax, by - ay) || 1, nx = -(by - ay) / len, ny = (bx - ax) / len, pts = [];
    for (let k = 0; k <= 4; k++) { const t = k / 4, c = Math.sin(Math.PI * t) * bend; pts.push([ax + (bx - ax) * t + nx * c + j() * (1 - t), ay + (by - ay) * t + ny * c + j() * t]); }
    const q = mid(pts), k = imp[clamp(q[1] | 0, 0, h - 1) * w + clamp(q[0] | 0, 0, w - 1)];
    if (k < MAIN && rand() < .6) continue;                             // the background is only hinted at
    P.stroke(pts, .55 * u, [0, 0, 0, k < MAIN ? .07 : .11 + .09 * k], rand(), .55);
  }
}

/** The edges, lightly: in a realistic drawing the form comes from the shading, the lines only hold it. */
function outline(P, gray, w, h, u, fine_, imp, face, rand) {
  const near = q => imp[clamp(q[1] | 0, 0, h - 1) * w + clamp(q[0] | 0, 0, w - 1)];
  const cut = (lines, keep, minPts) => {
    const strong = percentile(lines.map(l => l.strength), .9) || 1, items = [], piece = Math.round(14 * u);
    for (const l of lines) {
      const pts = every(smooth(l.pts), 2);
      for (let i = 0; i < pts.length - 1; i += piece) {
        const part = pts.slice(i, i + piece + 2);
        if (part.length < minPts) continue;
        const k = near(mid(part));
        if (keep(k)) items.push(item(part, { k, s: clamp(l.strength / strong) }));
      }
    }
    return items;
  };
  const person = cut(trace(edges(gray, w, h, .9 * u, .7), w, h, 7 * u), k => k >= MAIN, 3 * u);
  const behind = cut(trace(edges(gray, w, h, 2.6 * u, .82), w, h, 18 * u), k => k < MAIN, 7 * u);
  for (const it of nearest(person)) {
    const on = face[(it.y | 0) * w + (it.x | 0)] > .2;
    P.stroke(it.pts, (on ? .36 + .18 * it.s : .38 + .26 * it.s) * u, [0, 0, 0, .08 + (on ? .2 : .24) * it.s], rand(), .7);
  }
  for (const it of nearest(behind)) P.stroke(it.pts, .5 * u, [0, 0, 0, .07 + .13 * it.s], rand(), .7);
  // the face again with a sharp point: eyes, brows, nose, lips, looked for in the face's own contrast
  const soft = blur(gray, w, h, 7 * fine_), local = new Float32Array(w * h);
  for (let i = 0; i < local.length; i++) local[i] = clamp(.5 + (gray[i] - soft[i]) * 2.6);
  const fine = cut(trace(edges(local, w, h, .9 * fine_, .68, i => face[i] > .2), w, h, 6 * fine_), () => true, 3 * u);
  for (const it of nearest(fine)) P.stroke(it.pts, (.34 + .2 * it.s) * fine_, [0, 0, 0, .16 + .3 * it.s], rand(), .7);
}

/* how much of a pencil stroke's weight stays on the grain of the paper (the card's own rule, in the average) */
const bite = a => { const t = clamp((.5 + (a - .35) * .55 - .22) / .56); return .3 + .95 * t * t * (3 - 2 * t); };

/** The shading, the way a graphite drawing is really built: a copy of the paper is kept here, and a stroke goes only where the
 *  paper is still lighter than the photo is at that place. */
function shade(P, gray, w, h, u, fine, imp, face, own, busy, flow, rand, dusk) {
  const n = w * h, at = (x, y) => clamp(y | 0, 0, h - 1) * w + clamp(x | 0, 0, w - 1);
  const soft = blur(gray, w, h, .45 * u), near = blur(gray, w, h, 2.2 * u), around = blur(gray, w, h, 9 * u), loose = blur(gray, w, h, 3.5 * u), lum = new Float32Array(n);
  const person = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    person[i] = Math.max(own[i], .8 * busy[i]);
    const seen = soft[i] + (soft[i] - near[i]) * .45 * person[i] + (soft[i] - around[i]) * (.12 + .2 * person[i]);       // form and features a little clearer than the camera saw them
    lum[i] = loose[i] + (seen - loose[i]) * (.25 + .75 * person[i]);                                                  // the background is seen loosely
  }
  // white paper is white: the lightest large thing (often the skin) is not treated as paper, it keeps a light tone
  const lo = percentile(lum, .015), hi = Math.max(.86, percentile(lum, .985)), span = Math.max(.25, hi - lo), want = new Float32Array(n), margin = Math.max(w, h) * .12;
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const i = y * w + x, d = clamp((hi - lum[i]) / span), edge = clamp(Math.min(x, y, w - 1 - x) / margin);
    // the background stays light and fades into the paper at the sides, as an artist leaves it
    want[i] = Math.pow(d, 1.22) * .98 * (person[i] + (1 - person[i]) * (.55 * (.25 + .75 * edge) * (1 - dusk) + .85 * dusk));  // a night stays a night
  }
  // a face: a light tone at least, and what is darker than the skin around it (eyes, brows, lips, the nose's side) is drawn so
  const skin = blur(gray, w, h, 6 * fine);
  for (let i = 0; i < n; i++) if (face[i] > .3 && gray[i] < .97) want[i] = Math.max(want[i], face[i] * (.07 + clamp((skin[i] - gray[i]) * 2.2, 0, .75)));
  const lead = new Float32Array(n), seen = new Int32Array(n);
  let mark = 0;
  const lay = (pts, r, a, softness) => {                              // the same stroke on the copy
    mark++;
    const eff = a * bite(a), reach = r + .6;
    for (let k = 1; k < pts.length; k++) {
      const [ax, ay] = pts[k - 1], [bx, by] = pts[k], steps = Math.max(1, Math.ceil(Math.hypot(bx - ax, by - ay) / Math.max(1, r * .6)));
      for (let s = 0; s <= steps; s++) {
        const px = ax + (bx - ax) * s / steps, py = ay + (by - ay) * s / steps;
        for (let y = Math.max(0, Math.ceil(py - reach)); y <= Math.min(h - 1, py + reach); y++) for (let x = Math.max(0, Math.ceil(px - reach)); x <= Math.min(w - 1, px + reach); x++) {
          const i = y * w + x, d = Math.hypot(x - px, y - py);
          if (d > reach || seen[i] === mark) continue;
          const cover = softness ? Math.min(1, (1 - d / reach) * 1.6) : d <= r ? 1 : (reach - d) / .6;
          if (softness && cover < .7 && s > 0 && s < steps) continue;   // the middle of the stroke will reach it better
          seen[i] = mark; lead[i] += eff * cover * (1 - lead[i]);
        }
      }
    }
  };
  const layers = [
    { r: 5, len: 22, gap: 4.6, th: .03, max: .14, gain: .5, blur: 1.5, soft: 1, turn: 0 },             // the side of the pencil, rubbed
    { r: 2.4, len: 13, gap: 2.8, th: .045, max: .18, gain: .5, blur: .8, soft: 1, turn: .35 },
    { r: .75, len: 12, gap: 2.4, th: .05, max: .45, gain: .8, blur: .9, soft: 0, turn: 0 },
    { r: .62, len: 8, gap: 1.9, th: .055, max: .5, gain: .85, blur: .5, soft: 0, turn: 1.05 },
    { r: .5, len: 4.5, gap: 1.35, th: .055, max: .55, gain: .9, blur: 0, soft: 0, turn: -.6, only: i => person[i] > .35 },
    { r: .42, len: 2.4, gap: .9, th: .04, max: .45, gain: .85, blur: 0, soft: 0, turn: .5, only: i => face[i] > .2 }
  ];
  for (const L of layers) {
    const base = L.soft ? least(want, w, h, Math.round(L.r * u * .75)) : want, ref = L.blur ? blur(base, w, h, L.blur * u) : base, items = [], gap = L.gap * u;
    for (let gy = gap / 2; gy < h; gy += gap) for (let gx = gap / 2; gx < w; gx += gap) {
      const x = gx + (rand() - .5) * gap, y = gy + (rand() - .5) * gap, i = at(x, y);
      if (L.only && !L.only(i)) continue;
      if (ref[i] - lead[i] < L.th) continue;
      // along the form where the form is clear; elsewhere the hand's own slant
      let a = (flow.sure[i] > .34 ? flow.angle[i] : -.85 + (rand() - .5) * .12) + L.turn + (rand() - .5) * .14;
      if (Math.cos(a) < 0) a += Math.PI;                              // one hand, one direction
      const tool = face[i] > .3 ? fine : u * (1 - .4 * busy[i]);        // the pencil is as small as the face, or the detail, asks
      const half = L.len * tool * (.3 + rand() * .28), dx = Math.cos(a), dy = Math.sin(a), bend = (rand() - .5) * 1.4 * tool;
      const pts = [[x - dx * half, y - dy * half], [x - dy * bend, y + dx * bend], [x + dx * half, y + dy * half]];
      const need = (ref[i] - lead[i] + Math.max(0, ref[at(pts[0][0], pts[0][1])] - lead[at(pts[0][0], pts[0][1])]) + Math.max(0, ref[at(pts[2][0], pts[2][1])] - lead[at(pts[2][0], pts[2][1])])) / 3;
      if (need < L.th * .7) continue;
      const press = clamp(need * L.gain / Math.max(.35, 1 - lead[i]), .04, L.max);
      lay(pts, L.r * tool, press, L.soft);
      items.push(item(pts, { a: press, k: imp[i], w: L.r * tool, across: -x * dy + y * dx }));
    }
    const cell = 46 * u;
    const done = byPatch(items, cell, list => {
      const k = list.reduce((s, it) => s + it.k, 0) / list.length;
      list.sort((a, b) => a.across - b.across);                        // side by side, as hatching is laid
      return -Math.round(k * 4) * 1e6 + (list[0].y / cell | 0) * 1e3 + list[0].x / 10;
    });
    for (const it of done) P.stroke(it.pts, it.w, [L.soft, 0, 0, it.a], rand(), L.soft ? .25 : .65);
  }
}

/* ---------------- the brush ---------------- */

/** This picture's own colours (k-means on a sample): broken colour is mixed from these. */
function paletteOf(rgb, n, rand, count = 22) {
  const sample = [], step = Math.max(1, n / 6000 | 0);
  for (let i = 0; i < n; i += step) sample.push([rgb[0][i], rgb[1][i], rgb[2][i]]);
  const dist = (a, b) => (a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2 + (a[2] - b[2]) ** 2;
  let centres = Array.from({ length: count }, () => sample[rand() * sample.length | 0]);
  for (let pass = 0; pass < 8; pass++) {
    const sum = centres.map(() => [0, 0, 0, 0]);
    for (const p of sample) { let best = 0, d = Infinity; for (let k = 0; k < count; k++) { const q = dist(p, centres[k]); if (q < d) { d = q; best = k; } } const t = sum[best]; t[0] += p[0]; t[1] += p[1]; t[2] += p[2]; t[3]++; }
    centres = sum.map((t, k) => t[3] ? [t[0] / t[3], t[1] / t[3], t[2] / t[3]] : centres[k]);
  }
  return centres;
}
/** The eight main paints a painting is made with: each stroke of colour counts by its length. */
function paintsOf(stages, rand) {
  const list = stages.filter(s => s.kind === 'paint'), all = list.reduce((a, s) => a + s.data.length / STRIDE, 0), step = Math.max(1, all / 6000 | 0);
  const got = [[], [], []];
  for (const s of list) for (let i = 0; i < s.data.length; i += STRIDE * step) for (let c = 0; c < 3; c++) got[c].push(s.data[i + 8 + c]);
  return got[0].length ? paletteOf(got, got[0].length, rand, 8) : [];
}
/** A neighbouring colour of the same picture: the closest palette colour that is visibly different, or none when all are far off. */
function neighbour(palette, col) {
  let best = null, d = .09;                                        // further than this is another thing's colour, not a shade of this one
  for (const c of palette) { const q = (c[0] - col[0]) ** 2 + (c[1] - col[1]) ** 2 + (c[2] - col[2]) ** 2; if (q > .003 && q < d) { d = q; best = c; } }
  return best;
}
/** The style's way with one colour. It adapts to the colour: a muted one is enriched, an already vivid one is left alone, so nothing turns neon. */
function toned(col, saturate, lift) {
  const grey = .299 * col[0] + .587 * col[1] + .114 * col[2], chroma = Math.max(...col) - Math.min(...col);
  const rich = 1 + (saturate - 1) * clamp((.6 - chroma) / .45);
  return col.map(c => { const v = clamp(grey + (c - grey) * rich); return v + (1 - v) * lift * grey; });
}

/** Painterly colour, after Hertzmann: a broad brush first, then smaller ones only where the picture still differs. */
function colour(P, rgb, w, h, u, imp, face, size, busy, flow, canvas, palette, layers, style, rand) {
  const at = (x, y) => clamp(y | 0, 0, h - 1) * w + clamp(x | 0, 0, w - 1);
  for (const L of layers) {
    const R = Math.max(.8, L.r * u), ref = L.sharp ? rgb : rgb.map(c => blur(c, w, h, Math.max(.8, R * .4))), items = [];
    const off = i => Math.hypot(ref[0][i] - canvas[0][i], ref[1][i] - canvas[1][i], ref[2][i] - canvas[2][i]);
    const step = Math.max(2, Math.round(R * L.sp));
    for (let y0 = 0; y0 < h; y0 += step) for (let x0 = 0; x0 < w; x0 += step) {
      let sum = 0, n = 0, worst = -1, wx = x0, wy = y0;
      const s = Math.max(1, step / 5 | 0);
      for (let y = y0; y < Math.min(h, y0 + step); y += s) for (let x = x0; x < Math.min(w, x0 + step); x += s) {
        const e = off(y * w + x); sum += e; n++;
        if (e > worst) { worst = e; wx = x; wy = y; }
      }
      if (!n || sum / n <= L.th) continue;
      if (L.th < 0) { wx = clamp(x0 + rand() * step, 0, w - 1); wy = clamp(y0 + rand() * step, 0, h - 1); }
      const there = imp[at(wx, wy)];
      if (L.person && there < MAIN) continue;
      // a loose style leaves the paper white towards the edges, unevenly, as a painter does
      // 7.6.2: the first wash goes nearly to the edge, so the background is painted and not left as white patches
      if (style.bare && there < .5 && Math.min(wx, wy, w - 1 - wx) < Math.max(w, h) * style.bare * (L.th < 0 ? .3 : 1) * (.55 + .45 * Math.sin((wx + wy) / (41 * u)) + .35 * (rand() - .5))) continue;
      const i0 = at(wx, wy), col = [ref[0][i0], ref[1][i0], ref[2][i0]], pts = [[wx, wy]];
      let x = wx, y = wy, px = 0, py = 0;
      // on a face the brush calms down and gets finer: the style shows in the paint, not in the shape of the features
      const calm = 1 - clamp(face[i0] * 1.6); let r = R > 2 * u && L.th >= 0 ? R * (.78 + .22 * calm) : R;
      if (R > 2 * u && L.th >= 0) r *= 1 - .42 * busy[i0];                   // finer where the photo is
      if (size[i0] && L.th >= 0) r = Math.min(r, Math.max(1.1 * u, size[i0] / 26));       // never a brush too big for this face
      const twist = style.swirl * calm * (Math.sin(wx / (38 * u)) + Math.cos(wy / (31 * u)) + (rand() - .5));
      const stop = Math.min(style.stop, .07 + R / u * .012);                     // a fine brush does not run over an edge
      for (let k = 0; k < L.steps; k++) {
        const i = at(x, y);
        let a = (flow.sure[i] > .2 ? flow.angle[i] : -.75) + twist, dx = Math.cos(a), dy = Math.sin(a);
        if (k ? dx * px + dy * py < 0 : dx < 0) { dx = -dx; dy = -dy; }
        if (k) { dx = dx * .65 + px * .35; dy = dy * .65 + py * .35; const l = Math.hypot(dx, dy) || 1; dx /= l; dy /= l; }
        x += dx * r * .9; y += dy * r * .9; px = dx; py = dy;
        if (x < -r || y < -r || x > w + r || y > h + r) break;
        const j = at(x, y);
        if ((k >= 1 || L.sharp) && Math.hypot(ref[0][j] - col[0], ref[1][j] - col[1], ref[2][j] - col[2]) > stop) break;
        pts.push([x, y]);
      }
      if (pts.length < 2) pts.push([wx + r * .35, wy - r * .25]);
      // the stroke's colour is that of everything it covers, not only of where it started
      for (let c = 0; c < 3; c++) col[c] = pts.reduce((s, q) => s + ref[c][at(q[0], q[1])], ref[c][i0]) / (pts.length + 1);
      // thin paint lets what is under it through: mix the colour so that paper and paint together come out right
      const under = [canvas[0][i0], canvas[1][i0], canvas[2][i0]];
      // remember what is on the paper now, for the next smaller brush
      const rr = Math.max(.9, r * .9);
      for (const [qx, qy] of pts) for (let yy = Math.max(0, Math.ceil(qy - rr)); yy <= Math.min(h - 1, qy + rr); yy++) for (let xx = Math.max(0, Math.ceil(qx - rr)); xx <= Math.min(w - 1, qx + rr); xx++) {
        if ((xx - qx) ** 2 + (yy - qy) ** 2 > rr * rr) continue;
        const j = yy * w + xx; for (let c = 0; c < 3; c++) canvas[c][j] += (col[c] - canvas[c][j]) * L.a * .8;
      }
      // the style's own colour, and broken colour mixed from this picture's palette (hardly at all on a face)
      const agent = style.agent;                                             // 7.5.0: the Colour agent, when it is on
      let mixed = toned(col, style.saturate, style.lift);
      if (agent) mixed = agent.paint(mixed, face[i0]);
      const other = neighbour(palette, col), much = Math.min(.85, style.jitter * 5) * (.12 + .88 * calm) * rand(), shift = (rand() - .5) * style.jitter * .5 * calm;
      if (agent && other && much > .02) mixed = agent.blend(mixed, agent.paint(toned(other, style.saturate, style.lift), face[i0]), much);     // mixed as paint mixes
      // (7.6.2: that push overshoots at a thin stroke's rim - pale scratches on faces - so on a face it is mostly held back)
      mixed = mixed.map((c, k) => clamp(c + (!agent && other ? (other[k] - col[k]) * much : 0) + shift + (col[k] - under[k]) * (style.glaze || 0) * (.2 + .8 * calm)));
      items.push(item(pts, { col: mixed, k: imp[i0], r }));
    }
    const cell = Math.max(48 * u, R * 7);
    const done = byPatch(items, cell, list => {
      const k = list.reduce((s, it) => s + it.k, 0) / list.length;
      return Math.round(k * 3) * 1e6 + (list[0].y / cell | 0) * 1e3 + list[0].x / 10;       // background first, the face last
    });
    for (const it of done) P.stroke(it.pts, it.r, [it.col[0], it.col[1], it.col[2], L.a], rand(), .35);
  }
}

/** Where the small things are (0..1): eyes, lashes, brows, lips, the hairline; and which way each of them runs. */
function detailOf(gray, w, h, u) {
  const fine = blur(gray, w, h, .6 * u), around = blur(gray, w, h, 3.2 * u), { gx, gy } = sobel(fine, w, h), n = w * h;
  const much = new Float32Array(n), along = new Float32Array(n), dark = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    much[i] = Math.max(Math.abs(fine[i] - around[i]), Math.hypot(gx[i], gy[i]) * .8);
    along[i] = Math.atan2(gy[i], gx[i]) + Math.PI / 2;
    dark[i] = around[i] - fine[i];
  }
  return { much, along, dark };
}
/** Short strokes laid along the features: a grid of places, kept where `keep` says there is something to show. */
function features(w, h, u, detail, R, gap, keep, rand, make) {
  const items = [], step = gap * u;
  for (let gy = step / 2; gy < h; gy += step) for (let gx = step / 2; gx < w; gx += step) {
    const x = clamp(gx + (rand() - .5) * step, 0, w - 1), y = clamp(gy + (rand() - .5) * step, 0, h - 1), i = (y | 0) * w + (x | 0);
    if (!keep(i)) continue;
    const a = detail.along[i], dx = Math.cos(a) * R * u * 1.1, dy = Math.sin(a) * R * u * 1.1;
    items.push(item([[x - dx, y - dy], [x, y], [x + dx, y + dy]], make(i, x, y)));
  }
  return byPatch(items, 40 * u, list => (list[0].y / (40 * u) | 0) * 1e3 + list[0].x / 10);
}

/** The face once more, in THE SAME PAINT as the rest (7.6.2, owner: the face looked like the photo, standing apart from the
 *  painting). Only what makes the person that person is drawn again, finer: eyes, brows, nose, lips, teeth, the hairline. The
 *  skin keeps the brushwork it already has; a thin touch in the style's own colours keeps the form of the face. */
function likeness(P, rgb, w, h, u, fine, imp, face, size, flow, detail, style, rand) {
  const near = blur(face, w, h, 4 * u), form = rgb.map(c => blur(c, w, h, 1.1 * fine)), soft = rgb.map(c => blur(c, w, h, .5 * fine)), dabs = [];
  // the same colour rule as every other stroke of this painting (the style's colour, then the Colour agent)
  const paint = (from, i, spread) => {
    let c = toned([from[0][i], from[1][i], from[2][i]], style.saturate, style.lift);
    if (style.agent) c = style.agent.paint(c, face[i]);
    return c.map(v => clamp(v + spread));
  };
  for (let y0 = 0; y0 < h; y0 += 2) for (let x0 = 0; x0 < w; x0 += 2) {
    const i = y0 * w + x0;
    if (face[i] <= .3 || !size[i]) continue;
    const R = Math.max(1.3, size[i] / 36), step = Math.max(2, Math.round(R * 1.5));
    if (x0 % (step + step % 2) || y0 % (step + step % 2)) continue;
    const x = clamp(x0 + rand() * step | 0, 0, w - 1), y = clamp(y0 + rand() * step | 0, 0, h - 1), j = y * w + x;
    let a = flow.sure[j] > .2 ? flow.angle[j] : -.75;
    if (Math.cos(a) < 0) a += Math.PI;
    const dx = Math.cos(a) * R * 1.3, dy = Math.sin(a) * R * 1.3;
    dabs.push(item([[x - dx, y - dy], [x, y], [x + dx, y + dy]], { col: paint(form, j, (rand() - .5) * style.jitter * .5), r: R, a: .34 * face[j] }));
  }
  for (const it of byPatch(dabs, 40 * u, list => (list[0].y / (40 * u) | 0) * 1e3 + list[0].x / 10)) P.stroke(it.pts, it.r, [it.col[0], it.col[1], it.col[2], it.a], rand(), .4);
  // the features, on faces only (the background is left as the style painted it)
  for (const [R, gap, least_, a] of [[.9, 1.5, .045, .7], [.55, .95, .085, .86]]) {
    for (const it of features(w, h, fine, detail, R, gap, i => near[i] > .18 && detail.much[i] > least_, rand, i => ({ col: paint(soft, i, 0) }))) P.stroke(it.pts, R * fine, [it.col[0], it.col[1], it.col[2], a], rand(), .5);
  }
}

/** Pencil only, the finishing (7.3.0): the tones smoothed as with a paper stump, the darks deepened, the features sharpened. */
function polish(P, gray, w, h, u, fine, imp, face, own, busy, detail, flow, rand, dusk) {
  const n = w * h, smooth_ = blur(gray, w, h, 1.6 * u), lo = percentile(smooth_, .02), hi = Math.max(.9, percentile(smooth_, .99)), span = Math.max(.25, hi - lo);
  const tone = new Float32Array(n), near = blur(face, w, h, 4 * u), margin = Math.max(w, h) * .12;
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const i = y * w + x, person = Math.max(own[i], .8 * busy[i]), edge = clamp(Math.min(x, y, w - 1 - x) / margin);
    tone[i] = clamp((hi - smooth_[i]) / span) * (person + (1 - person) * (.42 * (.2 + .8 * edge) * (1 - dusk) + .9 * dusk));
    if (face[i] > .5 && gray[i] < .97) tone[i] = Math.max(tone[i], .13 * face[i]);              // pale skin on white paper is still skin
  }
  const hatch = (R, gap, len, turn, keep, press, softness) => {
    const items = [], step = gap * u;
    for (let gy = step / 2; gy < h; gy += step) for (let gx = step / 2; gx < w; gx += step) {
      const x = clamp(gx + (rand() - .5) * step, 0, w - 1), y = clamp(gy + (rand() - .5) * step, 0, h - 1), i = (y | 0) * w + (x | 0);
      if (!keep(i)) continue;
      let a = (flow.sure[i] > .34 ? flow.angle[i] : -.85) + turn + (rand() - .5) * .12;
      if (Math.cos(a) < 0) a += Math.PI;
      const half = len * u * (.35 + rand() * .2), dx = Math.cos(a) * half, dy = Math.sin(a) * half;
      items.push(item([[x - dx, y - dy], [x, y], [x + dx, y + dy]], { a: press(i), k: imp[i] }));
    }
    const cell = 46 * u;
    for (const it of byPatch(items, cell, list => (list[0].y / cell | 0) * 1e3 + list[0].x / 10)) P.stroke(it.pts, R * u, [softness, 0, 0, it.a], rand(), .35);
  };
  hatch(2.6, 3.4, 9, 0, i => tone[i] > .1, i => .015 + .1 * tone[i], 1);                                     // the stump: skin and cloth get their half tones
  hatch(1.1, 2.1, 8, .15, i => tone[i] > .5, i => .05 + .28 * (tone[i] - .5), .5);                           // shadows
  hatch(.55, 1.5, 7, .9, i => tone[i] > .68, i => .12 + .6 * (tone[i] - .68), 0);                            // the deepest darks, crossed
  for (const [R, gap, least_, a] of [[.75, 1.5, .05, .26], [.45, .9, .08, .5]]) {
    const where = i => (near[i] > .18 || imp[i] > MAIN) && detail.much[i] > least_ * (near[i] > .18 ? 1 : 1.7) && detail.dark[i] > .012;
    for (const it of features(w, h, fine, detail, R, gap, where, rand, i => ({ a: a * clamp(.45 + detail.dark[i] * 6) }))) P.stroke(it.pts, R * fine, [0, 0, 0, it.a], rand(), .6);
  }
}

/** THE ARTIST STEPS BACK (7.3.0): nothing here is tuned to any picture, so each painting is checked against its own photo. `seen` is
 *  the painting as the graphics card really made it (same size as the photo copy, without pencil); where a colour came out wrong,
 *  touch-up strokes are added at the end of the finishing. made: from plan(). Returns { made, off } - off: how far it was (0..1). */
export function mend(made, image, seen, style, colouring = null) {
  const adapted = made.adapted, agent = colouring ? colourAgent(style.id, adapted) : null;      // the check means to see the same picture and colours
  const w = image.width, h = image.height, n = w * h, u = Math.max(w, h) / 640, { imp, face } = made;
  const read = d => { const c = [new Float32Array(n), new Float32Array(n), new Float32Array(n)]; for (let i = 0; i < n; i++) for (let k = 0; k < 3; k++) c[k][i] = d[i * 4 + k] / 255; return c; };
  const photo = read(image.data), paint = read(seen.data);
  const gray = new Float32Array(n);
  if (adapted) { if (adapted.clear) photo.splice(0, 3, ...clearer(photo, adapted.clear, adapted.lo, adapted.hi, face)); style = suit(style, adapted); }
  for (let i = 0; i < n; i++) {
    gray[i] = .299 * photo[0][i] + .587 * photo[1][i] + .114 * photo[2][i];
    let t = toned([photo[0][i], photo[1][i], photo[2][i]], style.saturate, style.lift);     // the colour this style means to have here
    if (agent) t = agent.paint(t, face[i]);
    for (let k = 0; k < 3; k++) photo[k][i] = t[k];
  }
  style = fitted(style, duskOf(gray));
  const soft = c => blur(c, w, h, 1.6 * u), want = photo.map(soft), got = paint.map(soft), flow = flowOf(gray, w, h, u);
  const rand = rng(n), P = pad(), edge = style.bare ? Math.max(w, h) * style.bare * 1.5 : 0;
  const offAt = i => Math.hypot(want[0][i] - got[0][i], want[1][i] - got[1][i], want[2][i] - got[2][i]);
  const skip = (x, y, i) => edge && imp[i] < .5 && Math.min(x, y, w - 1 - x) < edge;      // paper this style leaves white on purpose
  let sum = 0, count = 0;
  for (const [R, th, a] of [[4.5, .13, .6], [2.2, .11, .72]]) {
    const items = [], step = Math.max(3, Math.round(R * u * 1.1));
    for (let y0 = 0; y0 < h; y0 += step) for (let x0 = 0; x0 < w; x0 += step) {
      const x = clamp(x0 + rand() * step | 0, 0, w - 1), y = clamp(y0 + rand() * step | 0, 0, h - 1), i = y * w + x;
      if (skip(x, y, i)) continue;
      const off = offAt(i);
      if (R > 4) { sum += off; count++; }
      if (off < (face[i] > .2 ? th * .75 : th)) continue;
      const col = [0, 1, 2].map(k => clamp(want[k][i] + (want[k][i] - got[k][i]) * .6));
      let ang = flow.sure[i] > .2 ? flow.angle[i] : -.75;
      if (Math.cos(ang) < 0) ang += Math.PI;
      const dx = Math.cos(ang) * R * u * .9, dy = Math.sin(ang) * R * u * .9;
      items.push(item([[x - dx, y - dy], [x, y], [x + dx, y + dy]], { col }));
    }
    const cell = 60 * u;
    for (const it of byPatch(items, cell, list => (list[0].y / cell | 0) * 1e3 + list[0].x / 10)) P.stroke(it.pts, R * u, [it.col[0], it.col[1], it.col[2], a], rand(), .4);
  }
  const added = P.ends.length;
  const stages = made.stages.map(s => {
    if (s.id !== 'finish' || !added) return s;
    const data = new Float32Array(s.data.length + P.data.length), done = new Float32Array(s.count + added);
    data.set(s.data); data.set(P.data, s.data.length); done.set(s.done);
    let total = s.total;
    for (let k = 0; k < added; k++) { total += P.ends[k] + 1.2 * u; done[s.count + k] = total; }
    return { ...s, data, done, total, count: s.count + added };
  });
  return { made: { ...made, stages }, off: count ? sum / count : 0, added };
}

/** The whole plan for one photo. image: ImageData (long side about 1100). style: one of styles.js. step(0..1): how far along. */
export async function plan(image, { seed = 7, style, faces = null, colouring = null, adapting = false, alive = () => true, step = () => {} } = {}) {
  const w = image.width, h = image.height, d = image.data, n = w * h, u = Math.max(w, h) / 640;
  const rgb = [new Float32Array(n), new Float32Array(n), new Float32Array(n)], gray = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    for (let c = 0; c < 3; c++) rgb[c][i] = d[i * 4 + c] / 255;
    gray[i] = .299 * rgb[0][i] + .587 * rgb[1][i] + .114 * rgb[2][i];
  }
  const found = faces || [], rand = rng(seed), { imp, face, size, own } = importance(rgb, gray, w, h, u, found), busy = busyOf(gray, w, h, u);
  // 7.6.2: when the picture reader LOOKED and found no face, nothing is painted as skin - brown soil, sand or wood of skin colour
  // came out as a pale blotch. (The pencil may still give such a patch a tone; when nobody could look, the guess stands.)
  const flesh = faces && !faces.length ? new Float32Array(n) : face;
  // 7.5.0: the Adapting agent reads this picture and sets everything below to suit it
  const reading = adapting ? readPicture(rgb, gray, busy, found, w, h) : null, adapted = reading ? { ...decide(reading), lo: reading.lo, hi: reading.hi } : null;
  if (adapted && adapted.clear) {
    clearer(rgb, adapted.clear, adapted.lo, adapted.hi, face).forEach((c, k) => rgb[k].set(c));
    for (let i = 0; i < n; i++) gray[i] = .299 * rgb[0][i] + .587 * rgb[1][i] + .114 * rgb[2][i];
  }
  // a small face (one of many, or far off) is drawn with smaller tools than the picture as a whole
  const fine = found.length ? clamp(Math.min(...found.map(f => f[2])) / 110, .8, u) : u, flow = flowOf(gray, w, h, u), dusk = duskOf(gray);
  const painted = !!(style && style.wash), look = style && style.look || null;
  const agent = colouring ? colourAgent(painted ? style.id : 'pencil', adapted) : null;
  if (painted) style = { ...(adapted ? suit(fitted(style, dusk), adapted) : fitted(style, dusk)), agent };
  const grays = agent && !painted ? agent.greys(gray, face) : gray;        // pencil: the agent picks this photo's grey steps
  const canvas = [new Float32Array(n).fill(.97), new Float32Array(n).fill(.96), new Float32Array(n).fill(.94)];
  const palette = painted ? paletteOf(rgb, n, rand) : null, detail = detailOf(gray, w, h, fine);
  const work = {
    likeness: P => likeness(P, rgb, w, h, u, fine, imp, flesh, size, flow, detail, style, rand),
    polish: P => polish(P, grays, w, h, u, fine, imp, face, own, busy, detail, flow, rand, dusk),
    rough: P => rough(P, gray, w, h, u, imp, rand),
    outline: P => outline(P, gray, w, h, u, fine, imp, face, rand),
    shade: P => shade(P, grays, w, h, u, fine, imp, face, own, busy, flow, rand, dusk),
    wash: P => colour(P, rgb, w, h, u, imp, flesh, size, busy, flow, canvas, palette, style.wash, style, rand),
    detail: P => colour(P, rgb, w, h, u, imp, flesh, size, busy, flow, canvas, palette, style.detail, style, rand),
    finish: P => colour(P, rgb, w, h, u, imp, flesh, size, busy, flow, canvas, palette, style.finish, style, rand)
  };
  // paint: the pencil drawing, the colour, the face (Natural is already that fine). Pencil only: the drawing and its own finishing.
  const list = STAGES.filter(s => painted ? s.id !== 'polish' && (s.id !== 'likeness' || !style.exact) : s.kind === 'pencil'), whole = list.reduce((a, s) => a + s.share, 0);
  const stages = [];
  for (const [i, s] of list.entries()) {
    if (!alive()) return null;
    step(i / list.length);
    const P = pad();
    work[s.id](P);
    const count = P.ends.length, done = new Float32Array(count);
    let sum = 0;
    for (let k = 0; k < count; k++) { sum += P.ends[k] + 1.2 * u; done[k] = sum; }       // time goes with the length drawn; a dot takes a moment too
    stages.push({ ...s, share: s.share / whole, data: Float32Array.from(P.data), done, total: sum, count });
  }
  // the dots under the drawing: the paints really on this canvas, taken from the strokes themselves, dark to light
  let swatches = null;
  if (agent && painted) swatches = paintsOf(stages, rng(seed + 1)).sort((a, b) => a[0] + a[1] + a[2] - b[0] - b[1] - b[2]).map(hex);
  else if (agent) { const sorted = Float32Array.from(grays).sort(); swatches = [.03, .25, .5, .75, .97].map(q => sorted[q * (n - 1) | 0]).map(v => hex([v, v, v])); }
  return { w, h, stages, style: style ? style.id : 'pencil', look, swatches, adapted, imp: Float32Array.from(imp), face: Float32Array.from(painted ? flesh : face) };
}

/** 7.6.3 (Style Comparison Preview Strip): a cheap, flat rendering of a finished plan() onto a plain 2D context - every stroke as
 *  one line, no paper texture, no shader "look" (bristle/weave/relief/canvas - draw.js's own job for the real painting). Enough to
 *  tell styles apart at a glance before spending real time on one. A pencil-kind stage is always drawn as plain graphite grey: its
 *  colour fields do not always hold a real colour (see pad().stroke's pencil-shading callers, which put a softness flag in red). */
export function quickPaint(ctx, result, scale = 1) {
  ctx.save();
  ctx.lineCap = 'round'; ctx.lineJoin = 'round';
  for (const s of result.stages) {
    const grey = s.kind === 'pencil', d = s.data;
    for (let i = 0; i + STRIDE <= d.length; i += STRIDE) {
      const a = Math.round(clamp(d[i + 11]) * 1000) / 1000;      // a Float32 round-trips with noise past a few decimals - round it off for a clean rgba() string
      if (a <= 0.004) continue;
      ctx.strokeStyle = grey ? 'rgba(35,32,30,' + a + ')'
        : 'rgba(' + Math.round(clamp(d[i + 8]) * 255) + ',' + Math.round(clamp(d[i + 9]) * 255) + ',' + Math.round(clamp(d[i + 10]) * 255) + ',' + a + ')';
      ctx.lineWidth = Math.max(.4, (d[i + 4] + d[i + 5]) / 2 * scale);
      ctx.beginPath();
      ctx.moveTo(d[i] * scale, d[i + 1] * scale);
      ctx.lineTo(d[i + 2] * scale, d[i + 3] * scale);
      ctx.stroke();
    }
  }
  ctx.restore();
}
