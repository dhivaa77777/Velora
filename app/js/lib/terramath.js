/* Velora - js/lib/terramath.js (7.0.0): the plain maths of TERRA, the photo globe. No page, no drawing, no network: numbers in, numbers out,
   so it can be tested on its own (tests/ui/tools.mjs).
     SIZES      the two globes: Compact (up to 200 photos, small and close) and Grand (up to 120, bigger and easier to see)
     share      how many photos each person may put on the globe (fair shares; a person with few photos gives the rest away)
     fibonacci  n points spread evenly over a ball
     assign     gives every person a patch of the ball (a "country"): her points are the ones nearest her own centre
     tileSize   a photo's box on the ball - the photo keeps its own shape (never cropped, never stretched)
     axes       a tile's own right / up directions on the ball
     rotation / turn / rotateTo   turning the ball (up-down tilt x, left-right turn y)
     rayHit / hitTile             which tile is under a pointer
   The ball has radius 1. A tile is { c: centre direction, e: right, n: up, w, h } in "tan units" (about the same as radians for small tiles). */

export const SIZES = {
  compact: { id: 'compact', label: 'Compact', max: 200, note: 'up to 200 photos, packed close' },
  grand: { id: 'grand', label: 'Grand', max: 120, note: 'up to 120 photos, bigger and easier to see' }
};
export const SIZE_IDS = ['grand', 'compact'];                        // the first is the default
/** The globe's look (what shows between the photos): the colours of the ball. 'acc' = take the theme's own colour. w1 = the water at the edge, w2 = in the middle,
    rim = the glow round the edge, line = the thin grid lines, land = draw land (Earth only): l1 low ground, l2 high ground. Plain numbers 0..1. */
export const LOOKS = {
  theme: { id: 'theme', label: 'Theme colour', note: 'follows your accent colour (Veil, Jade ...)', acc: true, w1: [.025, .025, .055], w2: [.08, .07, .15], rim: [1, 1, 1], line: [1, 1, 1], lineAmt: .09, land: false },
  ocean: { id: 'ocean', label: 'Ocean', note: 'deep blue water', w1: [.01, .06, .18], w2: [.04, .26, .52], rim: [.38, .78, 1], line: [.6, .85, 1], lineAmt: .12, land: false },
  earth: { id: 'earth', label: 'Earth', note: 'blue seas with green and sandy land', w1: [.01, .07, .2], w2: [.04, .28, .55], rim: [.42, .78, 1], line: [.6, .85, 1], lineAmt: .05, land: true, l1: [.13, .42, .2], l2: [.7, .62, .4] },
  night: { id: 'night', label: 'Night', note: 'almost black, only the photos shine', w1: [.004, .004, .01], w2: [.025, .025, .05], rim: [.9, .92, 1], line: [1, 1, 1], lineAmt: .05, land: false },
  sunset: { id: 'sunset', label: 'Sunset', note: 'warm amber and rose', w1: [.2, .05, .12], w2: [.78, .32, .26], rim: [1, .68, .42], line: [1, .82, .62], lineAmt: .1, land: false }
};
export const LOOK_IDS = ['theme', 'ocean', 'earth', 'night', 'sunset'];   // the first is the default
export const MIN_FULL = 40;                                          // tiles are sized as if the globe carried at least this many photos
export const CAM = 3.2;                                              // how far the eye is from the middle of the ball (in radii)

/** Fair shares of `cap` between people. counts[i] = photos person i has. Never more than she has, never more than cap in all;
    with room to spare every photo is taken. Everyone who has photos gets at least one while there is room. */
export function share(counts, cap) {
  const n = counts.length, out = new Array(n).fill(0);
  const have = counts.map(c => Math.max(0, Math.floor(c) || 0));
  const total = have.reduce((a, b) => a + b, 0);
  if (total <= cap) return have;
  let left = Math.max(0, Math.floor(cap)), active = [];
  for (let i = 0; i < n; i++) if (have[i] > 0) active.push(i);
  while (left > 0 && active.length) {
    const per = Math.floor(left / active.length);
    if (per === 0) { for (const i of active) { if (left <= 0) break; out[i]++; left--; } break; }
    const next = [];
    for (const i of active) {
      const give = Math.min(per, have[i] - out[i]);
      out[i] += give; left -= give;
      if (out[i] < have[i]) next.push(i);
    }
    active = next;
  }
  return out;
}

/** n points spread evenly over a ball of radius 1 (the golden-angle spiral), top to bottom. */
export function fibonacci(n) {
  const pts = [], ga = Math.PI * (3 - Math.sqrt(5));
  for (let i = 0; i < n; i++) {
    const y = 1 - (i + .5) / n * 2, r = Math.sqrt(Math.max(0, 1 - y * y)), t = i * ga;
    pts.push({ x: Math.cos(t) * r, y, z: Math.sin(t) * r });
  }
  return pts;
}

const dot = (a, b) => a.x * b.x + a.y * b.y + a.z * b.z;
const cross = (a, b) => ({ x: a.y * b.z - a.z * b.y, y: a.z * b.x - a.x * b.z, z: a.x * b.y - a.y * b.x });
const norm = a => { const l = Math.hypot(a.x, a.y, a.z) || 1; return { x: a.x / l, y: a.y / l, z: a.z / l }; };
export const vdot = dot;

/** Splits `points` between people: sizes[i] points for person i, each person's points being the ones nearest her centre. Returns an array
    (one per person) of point indexes. sizes must add up to points.length. */
export function assign(points, centers, sizes) {
  const P = centers.length, groups = Array.from({ length: P }, () => []);
  if (P === 1) { for (let i = 0; i < points.length; i++) groups[0].push(i); return groups; }
  const pairs = [];
  for (let i = 0; i < points.length; i++) for (let k = 0; k < P; k++) if (sizes[k] > 0) pairs.push([1 - dot(points[i], centers[k]), i, k]);
  pairs.sort((a, b) => a[0] - b[0]);
  const taken = new Uint8Array(points.length);
  let placed = 0;
  for (const [, i, k] of pairs) {
    if (taken[i] || groups[k].length >= sizes[k]) continue;
    groups[k].push(i); taken[i] = 1; placed++;
    if (placed === points.length) break;
  }
  return groups;
}

/** A tile's box for a photo of shape `aspect` (width / height) on a ball carrying n tiles. The area is fixed; the shape is the photo's own.
    A very long or tall photo is made smaller as a whole, never squeezed. With very few photos the tiles stop growing (as if there were
    MIN_FULL), so a globe of 14 photos is a ball with 14 photos pinned to it, not 14 giant cards. */
export function tileSize(n, aspect) {
  const s0 = Math.sqrt(4 * Math.PI / Math.max(MIN_FULL, n)), a = aspect > 0 && isFinite(aspect) ? aspect : .75;
  let w = s0 * .9 * Math.sqrt(a), h = s0 * .9 / Math.sqrt(a);
  const big = Math.max(w, h) / (s0 * 1.5);
  if (big > 1) { w /= big; h /= big; }
  return { w, h };
}

/** A tile's right (e) and up (n) directions at centre c: e x n = c. */
export function axes(c) {
  const up = Math.abs(c.y) > .98 ? { x: 1, y: 0, z: 0 } : { x: 0, y: 1, z: 0 };
  const e = norm(cross(up, c)), n = cross(c, e);
  return { e, n };
}

/** Rotation matrix (row-major, 9 numbers) = Rx(rx) * Ry(ry): turn around the up axis first, then tilt. */
export function rotation(rx, ry) {
  const cy = Math.cos(ry), sy = Math.sin(ry), cx = Math.cos(rx), sx = Math.sin(rx);
  // Ry = [cy 0 sy; 0 1 0; -sy 0 cy]   Rx = [1 0 0; 0 cx -sx; 0 sx cx]
  return [cy, 0, sy,
    sx * sy, cx, -sx * cy,
    -cx * sy, sx, cx * cy];
}
export function turn(R, v) { return { x: R[0] * v.x + R[1] * v.y + R[2] * v.z, y: R[3] * v.x + R[4] * v.y + R[5] * v.z, z: R[6] * v.x + R[7] * v.y + R[8] * v.z }; }
export function turnBack(R, v) { return { x: R[0] * v.x + R[3] * v.y + R[6] * v.z, y: R[1] * v.x + R[4] * v.y + R[7] * v.z, z: R[2] * v.x + R[5] * v.y + R[8] * v.z }; }

/** The (rx, ry) that bring direction c to the front (0, 0, 1). */
export function rotateTo(c) {
  const ry = Math.atan2(-c.x, c.z), z1 = Math.sqrt(c.x * c.x + c.z * c.z), rx = Math.atan2(c.y, z1);
  return { rx, ry };
}

/** The shortest way round between two angles (so a turn never goes the long way). */
export function near(from, to) { let d = (to - from) % (Math.PI * 2); if (d > Math.PI) d -= Math.PI * 2; else if (d < -Math.PI) d += Math.PI * 2; return from + d; }

/** The point of the ball (view space) under the pixel (px, py) of a W x H picture, f = the eye's focal length in pixels, or null. */
export function rayHit(px, py, W, H, f) {
  const d = norm({ x: (px - W / 2) / f, y: -(py - H / 2) / f, z: -1 });
  const o = { x: 0, y: 0, z: CAM };
  const b = dot(o, d), c = dot(o, o) - 1, disc = b * b - c;
  if (disc < 0) return null;
  const t = -b - Math.sqrt(disc);
  if (t <= 0) return null;
  return { x: o.x + d.x * t, y: o.y + d.y * t, z: o.z + d.z * t };
}

/** Which tile covers the model-space direction p (a unit vector)? The one whose centre is nearest the front wins. Returns an index or -1. */
export function hitTile(tiles, p) {
  let best = -1, bd = .15;
  for (let i = 0; i < tiles.length; i++) {
    const t = tiles[i], d = dot(p, t.c);
    if (d <= bd) continue;
    const u = dot(p, t.e) / d, v = dot(p, t.n) / d;
    if (Math.abs(u) <= t.w / 2 && Math.abs(v) <= t.h / 2) { best = i; bd = d; }
  }
  return best;
}

/** Everything for one globe: from the people (each { name, photos: [{ w, h, ... }] }) and the cap, the tiles on the ball.
    person patches are given in people order; `one` = a single person (no patches). Returns { tiles, patches } where
    tiles[i] = { c, e, n, w, h, photo, who } and patches[k] = { who, c (her centre), n (how many) }. */
export function build(people, cap) {
  const counts = people.map(p => p.photos.length), take = share(counts, cap);
  const total = take.reduce((a, b) => a + b, 0), tiles = [], patches = [];
  if (!total) return { tiles, patches };
  const pts = fibonacci(total);
  const alive = [];
  for (let k = 0; k < people.length; k++) if (take[k] > 0) alive.push(k);
  const centers = fibonacci(alive.length);
  // a spiral of patch centres is turned a little so a single person's patch is not always at the top
  const groups = assign(pts, centers, alive.map(k => take[k]));
  alive.forEach((k, gi) => {
    const idx = groups[gi], list = people[k].photos.slice(0, take[k]);
    let cx = 0, cy = 0, cz = 0;
    idx.forEach((pi, j) => {
      const c = pts[pi], p = list[j], ax = axes(c), sz = tileSize(total, p.w > 0 && p.h > 0 ? p.w / p.h : .75);
      tiles.push({ c, e: ax.e, n: ax.n, w: sz.w, h: sz.h, photo: p, who: k });
      cx += c.x; cy += c.y; cz += c.z;
    });
    const mid = norm({ x: cx, y: cy, z: cz });
    patches.push({ who: k, c: idx.length ? mid : centers[gi], n: idx.length });
  });
  return { tiles, patches };
}
