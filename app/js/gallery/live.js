/* Velora - js/gallery/live.js (4.5.5): small helpers shared by the new gallery pages (Moments, Pulse, Tunnel, Bubbles, Sky, Compare):
   the photo pool (never the Contact Sheet photos), colour moods read from the colour Velora already measured for each photo,
   a seeded random (same day = same set), and one place that decides how the stage is sized. */
import { S, noSheets } from './lib.js';

/** Every photo of every muse EXCEPT the Contact Sheet ones (those live in the Muses section only). */
export const pool = () => noSheets(S.muses.flatMap(m => m.photos));

/** A seeded random: the same number always gives the same run (so "today's set" is the same all day). */
export function seeded(a) { return () => { a |= 0; a = a + 0x6D2B79F5 | 0; let t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
export const dayNumber = (d = new Date()) => d.getFullYear() * 10000 + (d.getMonth() + 1) * 100 + d.getDate();
export function shuffled(arr, rnd = Math.random) { const a = arr.slice(); for (let i = a.length - 1; i > 0; i--) { const j = Math.floor(rnd() * (i + 1)); [a[i], a[j]] = [a[j], a[i]]; } return a; }

/** The measured colour of a photo as { h: 0..360, s: 0..1, l: 0..1 }, or null when Velora has none. */
export function colourOf(p) {
  const c = String((p && p.c) || '').replace('#', '');
  if (!/^[0-9a-f]{6}$/i.test(c)) return null;
  const r = parseInt(c.slice(0, 2), 16) / 255, g = parseInt(c.slice(2, 4), 16) / 255, b = parseInt(c.slice(4, 6), 16) / 255;
  const mx = Math.max(r, g, b), mn = Math.min(r, g, b), l = (mx + mn) / 2, d = mx - mn;
  let h = 0, s = 0;
  if (d > 0) {
    s = d / (1 - Math.abs(2 * l - 1));
    h = mx === r ? ((g - b) / d) % 6 : mx === g ? (b - r) / d + 2 : (r - g) / d + 4;
    h = (h * 60 + 360) % 360;
  }
  return { h, s, l };
}

/** The moods: [id, label, test(colour)] */
export const MOODS = [
  ['warm', 'Warm', c => c.s >= .25 && c.l > .2 && c.l < .85 && (c.h <= 55 || c.h >= 330)],
  ['cool', 'Cool', c => c.s >= .2 && c.l > .15 && c.h >= 165 && c.h <= 270],
  ['soft', 'Soft', c => c.s < .4 && c.l >= .6],
  ['night', 'Night', c => c.l <= .3],
];
export const inMood = (p, id) => { const m = MOODS.find(x => x[0] === id), c = colourOf(p); return !!(m && c && m[2](c)); };

/** The photo's date as words ("March 2026") or '' when it has none. */
export const monthOf = p => p && p.t ? new Date(p.t).toLocaleDateString(undefined, { month: 'long', year: 'numeric' }) : '';


/** 5.0.1: where the page's usable area ends: the top of the phone's tab bar when it is SHOWN, else the window's bottom. (The tab bar
 *  exists on the PC too, hidden - measuring it there gave 0 and left the Sky at its smallest size with an empty band below.) */
export function screenBottom() {
  const tb = document.querySelector('.tabbar'), r = tb && tb.getBoundingClientRect();
  return r && r.height > 0 && r.top > 0 ? r.top : innerHeight;
}

/* 5.0.1: the phone pages' stage reaches down to the music bar (or the tab bar) - no empty band, nothing hidden under the bar -
   measured from the page (not the screen) and again when the window changes. Returns a function that measures again. */
export function fitStage(stage, { min = 320, gap = 12, after } = {}) {
  return () => {
    const top = stage.getBoundingClientRect().top + (document.scrollingElement ? document.scrollingElement.scrollTop : scrollY);
    const dock = document.querySelector('.music-dock:not(.tuck)');
    let bottom = screenBottom();
    if (dock) { const d = dock.getBoundingClientRect(); if (d.top < bottom && d.top > top + 200) bottom = d.top; }
    stage.style.height = Math.max(min, Math.floor(bottom - top - gap)) + 'px';
    if (after) after();
  };
}
/** One short tip inside a stage that fades after a few seconds (instead of a line of instructions under it). */
export function stageTip(stage, text, ms = 5000) {
  const tip = document.createElement('div'); tip.className = 'pu-tip'; tip.textContent = text;
  stage.append(tip); setTimeout(() => tip.classList.add('gone'), ms);
  return tip;
}
