/* Velora - js/core/theme.js (5.0 Theme Engine): turns this device's preferences into the look of the whole app.
     theme     System / Dark / Light ONLY (owner rule)        -> data-theme (dark|light, absent = System), data-theme-resolved
     add-ons   Glacier (frosted glass) and Neon (glowing edges), each optional, each mixing with Dark and Light and with
               each other (css/theme/mix.css: Glacier owns the surfaces, Neon owns edges, glow and accents)
                                                              -> data-glacier + data-glacier-engine, data-neon + data-neon-engine
               engine: "full" on the PC, "lite" on a phone (https phone door) - lighter on battery and smoothness
     effects   the Resource Manager's level (full / lite / calm: a slow device, low battery, Motion Off) -> data-fx
     motion, text size                                        -> data-motion, --text-scale (as in 4.x)
     accent    5.1: Veil (default) / Jade / Red / Blue / Amber / Pink -> data-accent (absent = Veil), css/theme/accent.css
   Photos are never tinted, filtered or covered by any of this. Pages that draw on a canvas read colours from palette(). */
import { onPhone } from './env.js';
import * as Prefs from './prefs.js';
import { budget, onChange as onBudget } from './resources.js';
import { applyAnim } from './features.js';                                     // 6.0: data-anim (Animation level)

const root = () => document.documentElement;
const phone = () => onPhone();
const listeners = new Set();
let lastSig = '';

/** Light or dark right now (System follows Windows / the phone). */
export function resolved(p = Prefs.all()) {
  return p.theme === 'light' || (p.theme === 'system' && matchMedia('(prefers-color-scheme: light)').matches) ? 'light' : 'dark';
}

/** fn({ theme, glacier, neon, fx }) when the look changes. Returns a function that stops listening. */
export function onChange(fn) { listeners.add(fn); return () => listeners.delete(fn); }

/** Puts the look on the page (same attributes as 4.x plus data-neon / data-neon-engine / data-fx). */
export function apply(p = Prefs.all()) {
  const r = root(), engine = phone() ? 'lite' : 'full';
  if (p.theme === 'system') delete r.dataset.theme; else r.dataset.theme = p.theme;
  if (p.motion === 'system') delete r.dataset.motion; else r.dataset.motion = p.motion;
  if (p.glacier === 'on') { r.dataset.glacier = 'on'; r.dataset.glacierEngine = engine; } else { delete r.dataset.glacier; delete r.dataset.glacierEngine; }
  if (p.neon === 'on') { r.dataset.neon = 'on'; r.dataset.neonEngine = engine; } else { delete r.dataset.neon; delete r.dataset.neonEngine; }
  // 5.1 accent colour: absent = Veil (Velora's own), so the default look is exactly as before (css/theme/accent.css)
  const accent = p.accent && p.accent !== 'veil' ? p.accent : null;
  if (accent) r.dataset.accent = accent; else delete r.dataset.accent;
  r.style.setProperty('--text-scale', p.text);
  applyAnim();                                                                   // 6.0 data-anim = full | gentle | off
  const look = resolved(p);
  r.dataset.themeResolved = look;
  const fx = budget().deviceLevel;                   // Motion Off is handled by data-motion as in 4.x, not here
  if (fx === 'full') delete r.dataset.fx; else r.dataset.fx = fx;
  const meta = document.querySelector('meta[name="theme-color"]');
  if (meta) meta.content = look === 'light' ? '#f6f2fa' : '#0b0910';
  const state = { theme: look, glacier: p.glacier === 'on', neon: p.neon === 'on', fx, accent: accent || 'veil' };   // canvas pages redraw their colours on any change
  const sig = JSON.stringify(state);
  if (sig !== lastSig) { lastSig = sig; for (const fn of [...listeners]) { try { fn(state); } catch (e) { console.error(e); } } }
  return state;
}

/** The colours of the look right now, for canvas pages (Sky, Tunnel, Pulse, Canvas, Spectrum): plain CSS colour strings. */
export function palette() {
  const cs = getComputedStyle(root()), v = n => cs.getPropertyValue(n).trim();
  const neon = root().dataset.neon === 'on';
  return {
    theme: root().dataset.themeResolved || 'dark', neon, glacier: root().dataset.glacier === 'on',
    bg: v('--bg'), surface: v('--surface-1'), text: v('--text'), text2: v('--text-2'), accent: v('--acc'), line: v('--line'),
    glow: neon ? [v('--ne-a'), v('--ne-b'), v('--ne-c')] : [v('--lilac'), v('--sky'), v('--blush')]
  };
}

/** A short description of the current look ("Dark + Glacier + Neon") for Settings and tests. */
export function describe(p = Prefs.all()) {
  const parts = [resolved(p) === 'light' ? 'Light' : 'Dark'];
  if (p.glacier === 'on') parts.push('Glacier');
  if (p.neon === 'on') parts.push('Neon');
  const a = Prefs.ACCENTS.find(x => x[0] === p.accent);
  if (a && a[0] !== 'veil') parts.push(a[1]);
  return parts.join(' + ');
}

matchMedia('(prefers-color-scheme: light)').addEventListener('change', () => apply());
onBudget(() => apply());
