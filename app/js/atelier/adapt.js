/* Velora - js/atelier/adapt.js (7.5.0, owner): THE ADAPTING AGENT, the ninth agent. Every picture is different, so before a
   stroke is drawn it reads this one - who is in it, how much fine detail, day or night, warm or cool, hazy, vivid or without
   colour - and sets the brushes, the light and the colour to suit it. Nothing is chosen by you and nothing has to be recognised:
   it measures the picture. What it decided is shown in one line under the drawing. */
import { toLab } from './colour.js';

const clamp = (v, a = 0, b = 1) => v < a ? a : v > b ? b : v;

/** rgb: the photo's three channels (0..1), gray, busy (fine detail, 0..1), faces: [x, y, width, height]. */
export function readPicture(rgb, gray, busy, faces, w, h) {
  const n = w * h, step = Math.max(1, n / 12000 | 0), levels = [], light = [0, 0, 0];
  let L = 0, chroma = 0, a = 0, b = 0, detail = 0, blue = 0, green = 0, count = 0;
  for (let i = 0; i < n; i += step) {
    const lab = toLab([rgb[0][i], rgb[1][i], rgb[2][i]]), c = Math.hypot(lab[1], lab[2]);
    levels.push(gray[i]); L += gray[i]; chroma += c; a += lab[1]; b += lab[2]; detail += busy[i]; count++;
    if (lab[2] < -.045) blue++;
    if (lab[1] < -.035 && lab[2] > .02) green++;
    if (gray[i] > .62) { light[0] += rgb[0][i]; light[1] += rgb[1][i]; light[2] += rgb[2][i]; }
  }
  levels.sort((p, q) => p - q);
  const sum = light[0] + light[1] + light[2];
  return {
    faces: faces.length, biggest: faces.reduce((m, f) => Math.max(m, f[2] / w), 0),
    mean: L / count, lo: levels[count * .03 | 0], hi: levels[count * .97 | 0],
    chroma: chroma / count, a: a / count, b: b / count, detail: detail / count, blue: blue / count, green: green / count,
    light: sum ? light.map(v => v * 3 / sum) : [1, 1, 1]
  };
}

/** -> how to paint it: { words, brush (size), calm (quieter strokes), rich (colour), clear (haze to lift), warm (-1..1), mono } */
export function decide(p) {
  const d = { words: [], brush: 1, calm: 0, rich: 1, clear: 0, warm: 0, mono: false, light: p.light };
  const spread = p.hi - p.lo;
  d.words.push(p.faces >= 8 ? 'a crowd' : p.faces > 1 ? p.faces + ' people' : p.faces ? (p.biggest > .3 ? 'a close-up' : 'a person')
    : p.green > .3 ? 'greenery' : p.blue > .35 ? 'sky or water' : 'a scene');
  if (p.mean < .3) d.words.push('low light');
  if (p.chroma < .012) { d.mono = true; d.words.push('no colour, kept that way'); }
  else {
    if (p.b > .045 && p.mean > .22 && p.blue < .2) { d.warm = 1; d.words.push('warm light'); }
    else if (p.b < -.03 && p.blue < .35) { d.warm = -1; d.words.push('cool light'); }   // (a blue sky is a thing in the picture, not its light)
    if (p.chroma > .12) { d.rich = .55; d.words.push('already vivid'); }
    else if (p.chroma < .04) { d.rich = 1.15; d.words.push('soft colours'); }
  }
  if (spread < .45 && p.mean >= .45 && p.chroma < .06) { d.clear = clamp((.45 - spread) / .3) * .4; d.words.push('hazy, cleared a little'); }   // milky: flat, pale and washed out
  if (p.detail > .42) { d.brush = .8; d.words.push('fine strokes for the detail'); }
  else if (p.detail < .16 && !p.faces) { d.brush = 1.15; d.calm = .7; d.words.push('broad, calm strokes'); }
  return d;
}

/** A paint style's brushes and colour, set for this picture. */
export function suit(style, d) {
  const sized = list => list.map(x => ({ ...x, r: x.r * d.brush }));
  return { ...style, wash: sized(style.wash), detail: sized(style.detail), finish: sized(style.finish),
    saturate: d.mono ? 1 : 1 + (style.saturate - 1) * d.rich, jitter: d.mono ? 0 : style.jitter * (1 - .6 * d.calm),
    swirl: style.swirl * (1 - .6 * d.calm) };
}

/** Haze: the light and dark of a flat, milky picture are drawn a little further apart - gently, and least on faces. */
export function clearer(channels, amount, lo, hi, face) {
  if (!amount) return channels;
  const span = Math.max(.12, hi - lo), to = lo - .06, far = Math.min(1, hi + .06) - to;
  return channels.map(c => c.map((v, i) => clamp(v + (to + (v - lo) / span * far - v) * amount * (1 - .75 * clamp(face[i])))));
}
