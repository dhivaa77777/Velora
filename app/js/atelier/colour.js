/* Velora - js/atelier/colour.js (7.5.0, owner): THE COLOUR AGENT, the eighth agent. It works only while Atelier draws, and
   there is nothing to choose: it uses each colour system for what it is good at, by itself.
     OKLab                  judges a colour as the eye does, and keeps the photo's light and dark (what a face is made of)
     pigment mixing         (Kubelka-Munk) broken colour mixes like paint: blue and yellow make green, not grey
     the painter's wheel    (red, yellow, blue) finds the shadow colour that answers this picture's light
     four portrait paints   (white, ochre, red, black) a guide that keeps skin from taking a strange colour
     light to dark          the grey steps of Pencil only
   The paints a painting is made with show as dots under the drawing. */

const clamp = (v, a = 0, b = 1) => v < a ? a : v > b ? b : v;
const lin = v => v <= .04045 ? v / 12.92 : Math.pow((v + .055) / 1.055, 2.4);
const gam = v => v <= .0031308 ? v * 12.92 : 1.055 * Math.pow(v, 1 / 2.4) - .055;

export function toLab([r, g, b]) {
  r = lin(clamp(r)); g = lin(clamp(g)); b = lin(clamp(b));
  const l = Math.cbrt(.4122214708 * r + .5363325363 * g + .0514459929 * b), m = Math.cbrt(.2119034982 * r + .6806995451 * g + .1073969566 * b),
    s = Math.cbrt(.0883024619 * r + .2817188376 * g + .6299787005 * b);
  return [.2104542553 * l + .793617785 * m - .0040720468 * s, 1.9779984951 * l - 2.428592205 * m + .4505937099 * s, .0259040371 * l + .7827717662 * m - .808675766 * s];
}
export function fromLab([L, a, b]) {
  const l = (L + .3963377774 * a + .2158037573 * b) ** 3, m = (L - .1055613458 * a - .0638541728 * b) ** 3, s = (L - .0894841775 * a - 1.291485548 * b) ** 3;
  return [4.0767416621 * l - 3.3077115913 * m + .2309699292 * s, -1.2684380046 * l + 2.6097574011 * m - .3413193965 * s, -.0041960863 * l - .7034186147 * m + 1.707614701 * s]
    .map(v => clamp(gam(clamp(v))));
}

/** Paints mixed as pigments (Kubelka-Munk, channel by channel): each takes light away, so the mix is what both let through. */
export function mixPaint(colours, weights) {
  const total = weights.reduce((s, w) => s + w, 0) || 1;
  return [0, 1, 2].map(k => {
    let ks = 0;
    colours.forEach((c, i) => { const R = clamp(lin(c[k]), .012, 1); ks += weights[i] / total * (1 - R) * (1 - R) / (2 * R); });
    return clamp(gam(clamp(1 + ks - Math.sqrt(ks * ks + 2 * ks))));
  });
}

/* The painter's four-colour set for skin (white, yellow ochre, a warm red, black). What they can make together lies, seen as
   hue and richness, inside one triangle: the red, the ochre and black (which reads cool beside the other two). */
const corner = c => toLab(c).slice(1);
const CORNERS = [[-.006, -.02], corner([.82, .61, .22]), corner([.78, .2, .13])];
function withinPots(a, b, L) {
  const most = clamp(Math.min((1.04 - L) * 1.7, L * 2.2), 0, 1);             // very light and very dark paint cannot be rich
  const P = CORNERS.map(([x, y], i) => i ? [x * most, y * most] : [x, y]);
  let inside = true, best = null, d = Infinity, sign = 0;
  for (let i = 0; i < 3; i++) {
    const [x1, y1] = P[i], [x2, y2] = P[(i + 1) % 3], dx = x2 - x1, dy = y2 - y1;
    const side = Math.sign(dx * (b - y1) - dy * (a - x1));
    if (side && sign && side !== sign) inside = false;
    sign = sign || side;
    const t = clamp(((a - x1) * dx + (b - y1) * dy) / (dx * dx + dy * dy || 1)), qx = x1 + dx * t, qy = y1 + dy * t, q = (a - qx) ** 2 + (b - qy) ** 2;
    if (q < d) { d = q; best = [qx, qy]; }
  }
  return inside ? [a, b] : best;
}

// the painter's wheel: where a screen hue (degrees) sits among red, yellow and blue, and back
const WHEEL = [[0, 0], [30, 60], [60, 120], [120, 180], [240, 240], [300, 300], [360, 360]];
const turn = (h, from, to) => { for (let i = 1; i < WHEEL.length; i++) if (h <= WHEEL[i][from]) { const a = WHEEL[i - 1], b = WHEEL[i]; return a[to] + (h - a[from]) / (b[from] - a[from]) * (b[to] - a[to]); } return h; };
const hueOf = ([r, g, b]) => { const top = Math.max(r, g, b), d = top - Math.min(r, g, b); if (d < 1e-4) return 45; const h = top === r ? (g - b) / d : top === g ? 2 + (b - r) / d : 4 + (r - g) / d; return (h * 60 + 360) % 360; };
const ofHue = h => [5, 3, 1].map(n => { const k = (n + h / 60) % 6; return 1 - Math.max(0, Math.min(k, 4 - k, 1)); });
/** The shadow direction (OKLab a, b) across the wheel from the picture's light: warm sun gives violet-blue shade. */
export function shadeOf(light) {
  const h = turn((turn(hueOf(light), 0, 1) + 180) % 360, 1, 0), [, a, b] = toLab(ofHue(h)), size = Math.hypot(a, b) || 1;
  return [a / size, b / size];
}

/** The colour as this paint style would have it, in this picture's light. */
function tune(col, style, mood, shadow) {
  if (mood.mono) return col;                                                            // a picture without colour gets none added
  let [L, a, b] = toLab(col);
  // 7.6.3: charcoal and white chalk are monochrome by their own nature - lightness pushed toward its two ends, every trace of
  // hue dropped (not just reduced: the de-muddying guard further down exists to keep OTHER styles rich, and would undo this)
  if (style === 'charcoal') return fromLab([L < .5 ? L * .4 : .58 + (L - .5) * .9, 0, 0]);
  // 7.6.3: sumi-e ink is black ink at some dilution - never a trace of hue, and never as light as the paper itself (the paper's
  // own white is the lightest the picture ever gets; ink can only darken it, the same way real ink can)
  if (style === 'sumi') return fromLab([clamp(L * .5), 0, 0]);
  // 7.6.3: linocut/woodblock - a carved block only ever prints its ink or leaves the paper bare, never a gradient between: every
  // stroke is posterized to one of two flat tones, no hue. The "paper" tone (.97) sits close enough to the real paper that a
  // stroke posterized to it all but disappears there - the same trick sumi-e's own clamp uses to leave paper looking bare.
  if (style === 'lino') return fromLab([L < .55 ? 0 : .97, 0, 0]);
  const before = Math.hypot(a, b), room = clamp((.97 - L) * 7) * clamp(L * 5);          // white stays white, black black
  a += .005 * mood.warm * room; b += .013 * mood.warm * room;                           // the photo's own light, a touch more of it
  if (style === 'oil') { a *= 1.07; b *= 1.07; b += .03 * clamp((L - .55) * 2, -.5, .5) * room; }        // warm lights, cool shadows
  else if (style === 'water') { a *= 1.05; b *= 1.05; if (L > .86) { const t = (L - .86) / .14; L += (1 - L) * .4 * t; a *= 1 - .5 * t; b *= 1 - .5 * t; } }   // white paper for white
  else if (style === 'pastel') { L += (1 - L) * .075 * room; a *= .93; b *= .93; }                        // chalk is lighter and softer
  else if (style === 'impression') { a *= 1.09; b *= 1.09; if (L < .45) { const s = (.45 - L) / .45; L += .045 * s; a += .04 * shadow[0] * s; b += .04 * shadow[1] * s; } }   // coloured shadows, no dead black
  const after = Math.hypot(a, b);                                                       // never muddier than the photo
  if (before > .04 && after < before * .75) { const k = before * .75 / Math.max(after, .001); a *= k; b *= k; }
  return fromLab([L, a, b]);
}

/** -> the agent for one painting. mood: what the Adapting agent read ({ warm, mono, light }), or nothing. face: 0..1, how much
 *  of a face the spot is - there it holds back. */
export function colourAgent(style, mood = null) {
  const seen = new Map(), m = { warm: 0, mono: false, light: [1.1, 1, .9], ...mood }, shadow = shadeOf(m.light);
  const paint = (col, face = 0) => {
    const key = (col[0] * 63 | 0) << 12 | (col[1] * 63 | 0) << 6 | (col[2] * 63 | 0);
    let d = seen.get(key);
    if (!d) { const c = col.map(v => (Math.floor(v * 63) + .5) / 63), t = tune(c, style, m, shadow); d = [t[0] - c[0], t[1] - c[1], t[2] - c[2]]; seen.set(key, d); }
    const much = 1 - .25 * clamp(face);                                     // 7.6.2: nearly as the rest, or the face stood apart from the neck
    const out = [clamp(col[0] + d[0] * much), clamp(col[1] + d[1] * much), clamp(col[2] + d[2] * much)];
    if (face <= .5 || m.mono) return out;
    const [L, a, b] = toLab(out), [a2, b2] = withinPots(a, b, L);          // on a face: only what skin paints can make
    return a2 === a && b2 === b ? out : fromLab([L, a2, b2]);
  };
  return {
    paint,
    /** Broken colour: a touch of a neighbouring colour mixed in like paint, at the light the photo had there. */
    blend(base, other, much) {
      const light = toLab(base.map((v, k) => v + (other[k] - v) * much))[0], wet = toLab(mixPaint([base, other], [1 - much, much]));
      return fromLab([light, wet[1], wet[2]]);
    },
    /** Pencil: the grey steps for this photo, spread so that its parts separate. Faces are left exactly as they are. */
    greys(gray, face) {
      const bins = new Float64Array(256);
      for (let i = 0; i < gray.length; i++) bins[clamp(gray[i]) * 255 | 0]++;
      for (let i = 1; i < 256; i++) bins[i] += bins[i - 1];
      const lo = bins.findIndex(v => v > gray.length * .01) / 255, hi = bins.findIndex(v => v >= gray.length * .99) / 255, out = new Float32Array(gray.length);
      for (let i = 0; i < gray.length; i++) {
        const v = gray[i], even = lo + (bins[clamp(v) * 255 | 0] / gray.length) * (hi - lo);
        out[i] = v > hi ? v : v + (even - v) * .28 * (1 - clamp(face[i] * 2));
      }
      return out;
    }
  };
}

export const hex = c => '#' + c.map(v => Math.round(clamp(v) * 255).toString(16).padStart(2, '0')).join('');
