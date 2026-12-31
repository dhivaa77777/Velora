/* Velora - js/atelier/choices.js (7.5.0): what you chose for Atelier, on this PC: the paint, how long a drawing
   takes and the music. Settings → Atelier and the drawing page read and write the same three. (Colour is not a choice: it adapts.) */
import { STYLES } from './styles.js';

export const LENGTHS = [['Quick', 30], ['Normal', 75], ['Slow', 180]];
const read = k => { try { return localStorage.getItem('velora.atelier.' + k); } catch { return null; } };
const write = (k, v) => { try { localStorage.setItem('velora.atelier.' + k, v); } catch { /* not remembered */ } };
const known = (list, v, other) => list.includes(v) ? v : other;

export const paint = () => known(STYLES.map(s => s.id), read('style'), 'natural');
export const length = () => known(LENGTHS.map(l => l[1]), Number(read('length')), 75);
export const quiet = () => read('quiet') === '1';
export const setPaint = v => write('style', v);
export const setLength = v => write('length', String(v));
export const setQuiet = v => write('quiet', v ? '1' : '0');

/** 7.6.3: where the light on thick paint (oil, impressionist) seems to fall from, 0-359deg; 315 is how it always looked before this was a choice. */
export const DEFAULT_LIGHT = 315;
export const lightAngle = () => { const raw = read('light'); if (raw === null) return DEFAULT_LIGHT; const n = Number(raw); return Number.isFinite(n) && n >= 0 && n < 360 ? n : DEFAULT_LIGHT; };
export const setLightAngle = v => write('light', String(((v % 360) + 360) % 360));

/** 7.6.3: Save a picture's own shape and quality (separate from the video's own pace/style). */
export const picAspect = () => known(['normal', 'vertical'], read('picAspect'), 'normal');
export const picQuality = () => known(['normal', '4k'], read('picQuality'), 'normal');
export const setPicAspect = v => write('picAspect', v);
export const setPicQuality = v => write('picQuality', v);

/** 7.6.3: Paper stock - the sheet's own tone, any style. "Natural" (the default) leaves it to the paint style itself, the
 *  same as it always was (Charcoal & white chalk's own toned paper, every other style's cream); anything else overrides it. */
export const PAPERS = [
  ['natural', 'Natural', null],
  ['white', 'Bright white', [.98, .98, .97]],
  ['ivory', 'Warm ivory', [.95, .9, .78]],
  ['toned', 'Toned grey', [.55, .53, .49]]
];
export const paper = () => known(PAPERS.map(p => p[0]), read('paper'), 'natural');
export const setPaper = v => write('paper', v);
export const paperOf = id => (PAPERS.find(p => p[0] === id) || PAPERS[0])[2];
