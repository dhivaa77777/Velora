/* Velora - js/atelier/styles.js (7.2.0, owner): THE PAINT STYLES of the Atelier engine. Every style starts with the same pencil
   drawing; then each has its own brushes. A brush pass:  r radius · th how wrong the paper must be before a stroke is put there
   (-1 = everywhere) · sp spacing · steps length · a how thick the paint is · sharp: look at the photo's finest detail ·
   person: this brush touches only the person. bare: how much paper is left white around the edges.
   look: what the card does with that paint (bristles, soft wet edges, chalky grain, relief, canvas weave, pencil left showing). */

const brush = (r, th, sp, steps, a, sharp = false, person = false) => ({ r, th, sp, steps, a, sharp, person });

export const STYLES = [
  { id: 'natural', name: 'Natural', note: 'Fine brushwork, very close to the photo.', music: 'piano reverie',
    wash: [brush(17, -1, .9, 6, .88), brush(9, .1, 1, 6, .86)],
    detail: [brush(4.6, .065, 1, 7, .9), brush(2.3, .055, 1.05, 7, .93)],
    finish: [brush(1.25, .042, 1.1, 6, .95, true), brush(.7, .036, 1.15, 4, .96, true), brush(.5, .06, 1.2, 3, .96, true)],
    saturate: 1, lift: 0, jitter: .02, swirl: 0, stop: .1, exact: true,
    look: { bristle: .35, soft: .35, tooth: 0, relief: 0, weave: 0, edge: 0, ink: [.5, .18, 0] } },
  { id: 'oil', name: 'Oil', note: 'Thick paint and visible brush strokes on canvas.', music: 'chamber waltz',
    wash: [brush(22, -1, .85, 6, .95), brush(12, .09, .9, 6, .95)],
    detail: [brush(7, .08, .95, 6, .95), brush(4.6, .075, 1, 6, .96)],
    finish: [brush(3, .07, 1, 5, .97, true), brush(1.8, .1, 1.1, 4, .97, true)],
    saturate: 1.25, lift: 0, jitter: .07, swirl: .12, stop: .14,
    look: { bristle: 1, soft: 0, tooth: 0, relief: 1, weave: 1, edge: 0, ink: [.25, .06, 0] } },
  { id: 'water', name: 'Watercolour', note: 'Thin washes, white paper left around, the pencil showing through.', music: 'water and glass',
    wash: [brush(30, -1, .85, 6, .42), brush(17, .05, .9, 6, .46)],
    detail: [brush(11, .06, .95, 6, .48), brush(7, .07, 1, 6, .52)],
    finish: [brush(4.6, .08, 1.1, 5, .56, true, true), brush(2.2, .11, 1.1, 4, .66, true, true)],
    saturate: 1.35, lift: .06, jitter: .045, swirl: .18, stop: .16, bare: .1, glaze: .45,
    look: { bristle: .1, soft: 1, tooth: .05, relief: 0, weave: 0, edge: 1.4, ink: [.6, .32, .2] } },
  { id: 'pastel', name: 'Pastel', note: 'Chalky strokes that catch the grain of the paper.', music: 'lo-fi afternoon',
    wash: [brush(18, -1, .75, 5, .9), brush(11, .08, .85, 5, .9)],
    detail: [brush(7.5, .08, .9, 5, .92), brush(5, .08, .95, 5, .93)],
    finish: [brush(3.4, .08, 1, 4, .95, true, true), brush(2.3, .13, 1.1, 3, .96, true, true)],
    saturate: 1.25, lift: .03, jitter: .09, swirl: .1, stop: .14, bare: .05, glaze: .25,
    look: { bristle: .15, soft: 0, tooth: .5, relief: 0, weave: 0, edge: 0, ink: [.45, .24, .12] } },
  { id: 'impression', name: 'Impressionist', note: 'Short dabs of broken, lively colour.', music: 'harp and flute',
    wash: [brush(14, -1, .8, 2, .95), brush(8.5, .07, .9, 2, .95)],
    detail: [brush(5.8, .07, .9, 2, .96), brush(4, .07, .95, 2, .96)],
    finish: [brush(2.8, .065, 1, 2, .97, true), brush(2, .12, 1.15, 2, .97, true)],
    saturate: 1.4, lift: .02, jitter: .14, swirl: .9, stop: .2,
    look: { bristle: .8, soft: 0, tooth: 0, relief: .8, weave: .6, edge: 0, ink: [.2, .05, 0] } },
  { id: 'pencil', name: 'Pencil only', note: 'A finished graphite drawing, no colour.', music: 'quiet guitar' },
  // 7.6.3: charcoal and white chalk on toned paper - a classic study in dark and light, no colour (colour.js tunes every
  // stroke's lightness toward black or white and drops all hue; look.paper is the toned paper itself, new this style - draw.js
  // falls back to the old cream for every other style, so they are unchanged)
  { id: 'charcoal', name: 'Charcoal & chalk', note: 'Charcoal and white chalk on toned paper, dark and light, no colour.', music: 'ash and paper',
    wash: [brush(20, -1, .8, 5, .85), brush(12, .09, .88, 5, .85)],
    detail: [brush(8, .09, .92, 5, .88), brush(5.4, .09, .96, 5, .9)],
    finish: [brush(3.6, .1, 1, 4, .94, true, true), brush(2.4, .14, 1.1, 3, .95, true, true)],
    saturate: 1, lift: 0, jitter: .1, swirl: .08, stop: .16, bare: .04, glaze: .2,
    look: { bristle: 0, soft: 0, tooth: .78, relief: 0, weave: 0, edge: 0, ink: [.5, .3, .08], paper: [.42, .4, .37] } },
  // 7.6.3: sumi-e ink wash - black ink only (colour.js), a few confident strokes with soft wet edges (reusing water's own
  // "soft"/"edge" look params) and most of the paper deliberately left bare: far fewer, far broader brush passes than every
  // other painted style, which is what actually makes a result read as sparse (bare only holds the paper white near the edges)
  { id: 'sumi', name: 'Sumi-e ink wash', note: 'Black ink in a few confident strokes, soft wet edges, most of the paper left bare.', music: 'temple bell',
    wash: [brush(26, -1, 1.3, 7, .55)],
    detail: [brush(10, .12, 1.3, 6, .62)],
    finish: [brush(3.5, .14, 1.4, 4, .8, true, true)],
    saturate: 1, lift: .04, jitter: .03, swirl: .04, stop: .3, bare: .45, glaze: .3,
    look: { bristle: 0, soft: 1, tooth: 0, relief: 0, weave: 0, edge: 1.6, ink: [.55, .3, .08] } },
  // 7.6.3: linocut / woodblock - a hand-carved print shows only ink or bare paper, nothing between (colour.js posterizes every
  // stroke to pure black or near the paper's own white - no stroke is ever skipped, but a "white" one all but vanishes against
  // the paper, the same trick sumi-e uses to leave paper bare). look.flat tells draw.js to paint these strokes with its own
  // flat-ink shader (a hard, slightly gouged edge, no soft bristle or wet blending) instead of the usual brush.
  { id: 'lino', name: 'Linocut', note: 'Bold flat ink with carved edges - stark black and white, nothing in between.', music: 'temple bell',
    wash: [brush(24, -1, 1.1, 5, .92)],
    detail: [brush(12, .1, 1.1, 5, .94)],
    finish: [brush(5.5, .1, 1.15, 4, .96, true, true)],
    saturate: 1, lift: 0, jitter: .05, swirl: .05, stop: .22, bare: .08, glaze: .1,
    look: { bristle: 0, soft: 0, tooth: 0, relief: 0, weave: 0, edge: 0, flat: true, ink: [.3, .08, 0] } }
];

export const styleOf = id => STYLES.find(s => s.id === id) || STYLES[0];
