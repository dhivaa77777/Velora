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
