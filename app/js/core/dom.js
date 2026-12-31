/* Velora - js/core/dom.js: building elements (no innerHTML for data - text is always set as text) and the icon set. */

/** h('div.card#id', {attrs}, ...children) - children may be strings, nodes, arrays, null. */
export function h(spec, attrs, ...kids) {
  const m = /^([a-z0-9-]+)?((?:[.#][\w-]+)*)$/i.exec(spec) || [];
  const el = document.createElement(m[1] || 'div');
  (m[2] || '').replace(/([.#])([\w-]+)/g, (_, k, v) => { if (k === '.') el.classList.add(v); else el.id = v; });
  if (attrs && (typeof attrs !== 'object' || attrs instanceof Node || Array.isArray(attrs))) { kids.unshift(attrs); attrs = null; }
  for (const [k, v] of Object.entries(attrs || {})) {
    if (v == null || v === false) continue;
    if (k.startsWith('on') && typeof v === 'function') el.addEventListener(k.slice(2).toLowerCase(), v);
    else if (k === 'class') el.className += ' ' + v;
    // CSS variables ("--ar", "--d", "--glow") must go through setProperty: assigning style["--x"] only makes a JS
    // property and the browser ignores it (gap 47: every photo-shape / depth / glow variable set from code was lost)
    else if (k === 'style' && typeof v === 'object') { for (const [sk, sv] of Object.entries(v)) { if (sk.startsWith('--')) el.style.setProperty(sk, String(sv)); else el.style[sk] = sv; } }
    else if (k in el && k !== 'list' && k !== 'form' && typeof v !== 'string') el[k] = v;
    else el.setAttribute(k, v === true ? '' : v);
  }
  add(el, kids);
  return el;
}

function add(el, kids) {
  for (const k of kids) {
    if (k == null || k === false) continue;
    if (Array.isArray(k)) add(el, k);
    else el.append(k instanceof Node ? k : document.createTextNode(String(k)));
  }
}

export function clear(el) { while (el.firstChild) el.firstChild.remove(); return el; }

/* ---------- icons: 24 px, 1.8 stroke, currentColor (static markup - never built from data) ---------- */
const P = {
  home: '<path d="M3 11.5 12 4l9 7.5"/><path d="M5.5 10v9.5h13V10"/><path d="M10 19.5v-5h4v5"/>',
  gallery: '<rect x="3" y="4" width="18" height="16" rx="3"/><circle cx="9" cy="9.5" r="1.8"/><path d="m4 18 5.5-5.5 4 4L16 14l4.5 4.5"/>',
  vault: '<rect x="3.5" y="4" width="17" height="16" rx="3"/><circle cx="12" cy="12" r="3.2"/><path d="M12 8.8V7M12 17v-1.8M15.2 12H17M7 12h1.8"/>',
  activity: '<path d="M3 12h4l2.5-6 5 12 2.5-6h4"/>',
  devices: '<rect x="2.5" y="4.5" width="13" height="10" rx="2"/><path d="M6 18h6"/><rect x="17" y="8" width="4.5" height="11" rx="1.4"/>',
  settings: '<circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z"/>',
  lock: '<rect x="5" y="10.5" width="14" height="10" rx="2.5"/><path d="M8 10.5V8a4 4 0 0 1 8 0v2.5"/>',
  unlock: '<rect x="5" y="10.5" width="14" height="10" rx="2.5"/><path d="M8 10.5V8a4 4 0 0 1 7.6-1.8"/>',
  shield: '<path d="M12 3 4.5 6v5.5c0 4.6 3.2 8.2 7.5 9.5 4.3-1.3 7.5-4.9 7.5-9.5V6z"/><path d="m9 12 2.2 2.2L15.5 10"/>',
  folder: '<path d="M3.5 7.5a2 2 0 0 1 2-2h4l2 2.2h7a2 2 0 0 1 2 2V17a2 2 0 0 1-2 2h-13a2 2 0 0 1-2-2z"/>',
  search: '<circle cx="11" cy="11" r="6.5"/><path d="m20 20-4.2-4.2"/>',
  key: '<circle cx="8" cy="15" r="4"/><path d="m11 12 8.5-8.5M16 7l2.5 2.5M14 9l2 2"/>',
  phone: '<rect x="7" y="2.5" width="10" height="19" rx="2.5"/><path d="M11 18.5h2"/>',
  laptop: '<rect x="4" y="5" width="16" height="10.5" rx="1.8"/><path d="M2.5 19h19"/>',
  plus: '<path d="M12 5v14M5 12h14"/>',
  export: '<path d="M12 3v12M7.5 7.5 12 3l4.5 4.5"/><path d="M5 14v5.5h14V14"/>',
  external: '<path d="M14 4h6v6M20 4l-9 9"/><path d="M18 14v5a1.5 1.5 0 0 1-1.5 1.5h-11A1.5 1.5 0 0 1 4 19V7.5A1.5 1.5 0 0 1 5.5 6H10"/>',
  check: '<path d="m5 12.5 4.5 4.5L19 7.5"/>',
  alert: '<path d="M12 3.5 2.8 19.5h18.4z"/><path d="M12 10v4.2M12 17.2v.1"/>',
  trash: '<path d="M4.5 7h15M9.5 7V4.5h5V7M6.5 7l1 13h9l1-13"/>',
  back: '<path d="M15 5l-7 7 7 7"/>',
  atelier: '<path d="M19.5 3.5c-3.6 2-6.8 5.2-8.8 8.6l1.9 1.9c3.4-2 6.4-5.1 7.6-9.4z"/><path d="M9.6 13.6c-2.2 0-3.3 1.4-3.6 3.1-.2 1.2-1 1.9-2.3 2.2 1.2 1.3 2.9 1.8 4.6 1.5 2.4-.5 3.6-2.3 3.3-4.6z"/>',
  chevron: '<path d="m9 5 7 7-7 7"/>',
  sun: '<circle cx="12" cy="12" r="4"/><path d="M12 2.5v2M12 19.5v2M2.5 12h2M19.5 12h2M5.3 5.3l1.4 1.4M17.3 17.3l1.4 1.4M5.3 18.7l1.4-1.4M17.3 6.7l1.4-1.4"/>',
  qr: '<rect x="3.5" y="3.5" width="6" height="6" rx="1"/><rect x="14.5" y="3.5" width="6" height="6" rx="1"/><rect x="3.5" y="14.5" width="6" height="6" rx="1"/><path d="M14.5 14.5h3v3M20.5 14.5v0M14.5 20.5h6M20.5 17.5v3"/>',
  wifi: '<path d="M2.5 9a14 14 0 0 1 19 0M5.5 12.5a9.5 9.5 0 0 1 13 0M8.6 16a5 5 0 0 1 6.8 0"/><circle cx="12" cy="19.3" r=".8"/>',
  sidebar: '<rect x="3" y="4" width="18" height="16" rx="3"/><path d="M9 4v16"/>',
  fullscreen: '<path d="M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5"/>',
  dice: '<rect x="4" y="4" width="16" height="16" rx="4"/><circle cx="9" cy="9" r="1.1"/><circle cx="15" cy="15" r="1.1"/><circle cx="15" cy="9" r="1.1"/><circle cx="9" cy="15" r="1.1"/>',
  signout: '<path d="M14 4h4.5A1.5 1.5 0 0 1 20 5.5v13a1.5 1.5 0 0 1-1.5 1.5H14"/><path d="M10 16.5 5.5 12 10 7.5M5.5 12H15"/>',
  // gallery controls (4.3): one drawn set instead of text symbols (♥ ⤓ ⤢ ✕ ↶ ✦ ▶), so every button looks the same
  heart: '<path d="M12 20.4s-7.6-4.4-9.4-9.4C1.5 7.8 3.4 4.6 6.8 4.6c2 0 3.7 1.1 5.2 3.1 1.5-2 3.2-3.1 5.2-3.1 3.4 0 5.3 3.2 4.2 6.4-1.8 5-9.4 9.4-9.4 9.4z"/>',
  download: '<path d="M12 4v11M7.5 10.8 12 15.3l4.5-4.5"/><path d="M5 19.5h14"/>',
  expand: '<path d="M14.5 4H20v5.5M9.5 20H4v-5.5M20 4l-6.5 6.5M4 20l6.5-6.5"/>',
  undo: '<path d="M9 14 4 9l5-5"/><path d="M4 9h10.2a5.3 5.3 0 0 1 0 10.6H10"/>',
  close: '<path d="M6 6l12 12M18 6 6 18"/>',
  next: '<path d="M5 12h14M13.5 6.5 19 12l-5.5 5.5"/>',
  play: '<path d="M8 5.2v13.6a.6.6 0 0 0 .9.5l10.8-6.8a.6.6 0 0 0 0-1L8.9 4.7a.6.6 0 0 0-.9.5z"/>',
  pause: '<path d="M8.5 5.5v13M15.5 5.5v13"/>',
  sparkle: '<path d="M11 3.5l1.7 4.8 4.8 1.7-4.8 1.7L11 16.5l-1.7-4.8L4.5 10l4.8-1.7z"/><path d="M18.5 15v4.5M16.25 17.25h4.5"/>',
  music: '<path d="M9 17.5V6.2l10-1.9v11.3"/><circle cx="6.5" cy="17.5" r="2.5"/><circle cx="16.5" cy="15.6" r="2.5"/>',
  musicOff: '<path d="M9 17.5V6.2l10-1.9v11.3"/><circle cx="6.5" cy="17.5" r="2.5"/><circle cx="16.5" cy="15.6" r="2.5"/><path d="M3.5 3.5l17 17"/>',
  info: '<circle cx="12" cy="12" r="8.5"/><path d="M12 11v5.2M12 7.9v.1"/>',
  layers: '<rect x="3.5" y="6.5" width="11" height="14" rx="2.5" transform="rotate(-9 9 13.5)"/><rect x="9.5" y="3.5" width="11" height="14" rx="2.5" transform="rotate(8 15 10.5)"/>',
  film: '<rect x="3.5" y="5" width="17" height="14" rx="2.5"/><path d="M8 5v14M16 5v14M3.5 9.5H8M3.5 14.5H8M16 9.5h4.5M16 14.5h4.5"/>',
  spectrum: '<path d="M3.5 17a8.5 8.5 0 0 1 17 0"/><path d="M7 17a5 5 0 0 1 10 0"/><circle cx="12" cy="17" r="1.4"/>',
  canvas: '<rect x="3.5" y="4.5" width="8" height="7" rx="1.6"/><rect x="13.5" y="3.5" width="7" height="10" rx="1.6"/><rect x="3.5" y="13.5" width="6" height="6" rx="1.6"/><rect x="11.5" y="15.5" width="9" height="4" rx="1.6"/>',
  people: '<circle cx="9" cy="8" r="3.2"/><path d="M3.5 19c.6-3.2 2.8-5 5.5-5s4.9 1.8 5.5 5"/><circle cx="17" cy="9" r="2.4"/><path d="M15.6 14.2c2.4-.3 4.3 1.2 4.9 4.1"/>',
  globe: '<circle cx="12" cy="12" r="9"/><ellipse cx="12" cy="12" rx="4" ry="9"/><path d="M3.2 9h17.6M3.2 15h17.6"/>',
  orbit: '<circle cx="12" cy="12" r="3" fill="currentColor"/><ellipse cx="12" cy="12" rx="9.6" ry="4" transform="rotate(-28 12 12)"/><circle cx="19.2" cy="8" r="1.4" fill="currentColor"/>',
  moments: '<circle cx="12" cy="12" r="3.6"/><path d="M12 3.5v2.4M12 18.1v2.4M3.5 12h2.4M18.1 12h2.4M6 6l1.7 1.7M16.3 16.3L18 18M18 6l-1.7 1.7M7.7 16.3L6 18"/>',
  pulse: '<path d="M2.5 12h3.2l2-6 3.6 12 2.8-9 1.6 3h5.8"/>',
  tunnel: '<rect x="3.5" y="3.5" width="17" height="17" rx="3"/><rect x="7" y="7" width="10" height="10" rx="2"/><rect x="10.2" y="10.2" width="3.6" height="3.6" rx="1"/>',
  bubbles: '<circle cx="9" cy="14.5" r="5"/><circle cx="17.2" cy="8" r="3"/><circle cx="7" cy="6" r="1.6"/>',
  sky: '<path d="M12 3.2l1.5 3.6 3.8.3-2.9 2.5.9 3.7L12 11.2 8.7 13.3l.9-3.7L6.7 7.1l3.8-.3z"/><circle cx="5" cy="18" r="1.1" fill="currentColor"/><circle cx="19" cy="17" r="1.1" fill="currentColor"/><circle cx="12" cy="20" r=".8" fill="currentColor"/>',
  compare: '<rect x="3.5" y="4.5" width="17" height="15" rx="2.5"/><path d="M12 4.5v15"/><path d="M9.5 10.5L7.5 12l2 1.5M14.5 10.5l2 1.5-2 1.5"/>',
  book: '<path d="M12 6.6C10.4 5.1 7.9 4.5 3.5 4.5v13.2c4.4 0 6.9.6 8.5 2.1 1.6-1.5 4.1-2.1 8.5-2.1V4.5c-4.4 0-6.9.6-8.5 2.1z"/><path d="M12 6.6v13.2"/>',
  /* 6.0 */
  star: '<path d="M12 3.6l2.6 5.3 5.8.8-4.2 4.1 1 5.8L12 16.9l-5.2 2.7 1-5.8L3.6 9.7l5.8-.8z"/>',
  tag: '<path d="M3.5 12.2V4.5h7.7l9.3 9.3-7.7 7.7z"/><circle cx="8" cy="9" r="1.3" fill="currentColor"/>',
  filter: '<path d="M3.5 5.5h17l-6.6 7.6v5.4l-3.8 1.8v-7.2z"/>',
  flag: '<path d="M5.5 21V4.5"/><path d="M5.5 5.5c3-1.8 5 1.6 8 0s4 .2 5-.4v8c-1 .6-2 .2-5 .8s-5-1.8-8 0"/>',
  eyeOff: '<path d="M3.5 12s3-6 8.5-6c1.4 0 2.6.4 3.7 1M20.5 12s-3 6-8.5 6c-1.4 0-2.6-.4-3.7-1"/><path d="M4 4l16 16"/><circle cx="12" cy="12" r="2.6"/>',
  calendar: '<rect x="3.5" y="5.5" width="17" height="15" rx="2.5"/><path d="M3.5 10h17M8 3.5v4M16 3.5v4"/>',
  pin: '<path d="M12 21s6.5-5.6 6.5-11a6.5 6.5 0 0 0-13 0c0 5.4 6.5 11 6.5 11z"/><circle cx="12" cy="10" r="2.3"/>',
  map: '<path d="M3.5 6.5l5.5-2 6 2 5.5-2v13l-5.5 2-6-2-5.5 2z"/><path d="M9 4.5v13M15 6.5v13"/>',
  grid: '<rect x="4" y="4" width="6.5" height="6.5" rx="1.4"/><rect x="13.5" y="4" width="6.5" height="6.5" rx="1.4"/><rect x="4" y="13.5" width="6.5" height="6.5" rx="1.4"/><rect x="13.5" y="13.5" width="6.5" height="6.5" rx="1.4"/>',
  basket: '<path d="M3.5 9.5h17l-1.8 9.5a1.6 1.6 0 0 1-1.6 1.3H6.9a1.6 1.6 0 0 1-1.6-1.3z"/><path d="M8 9.5l3-5M16 9.5l-3-5"/>',
  crop: '<path d="M7 3.5v13.5h13.5M3.5 7H17v13.5"/>',
  target: '<circle cx="12" cy="12" r="8.5"/><circle cx="12" cy="12" r="4.2"/><path d="M12 1.5v4M12 18.5v4M1.5 12h4M18.5 12h4"/>',
  moon: '<path d="M20 14.5A8.5 8.5 0 0 1 9.5 4a8.5 8.5 0 1 0 10.5 10.5Z"/>',
  cake: '<path d="M4 20.5h16v-7a2 2 0 0 0-2-2H6a2 2 0 0 0-2 2Z"/><path d="M4 16c2 1.5 3.5 1.5 4 0 .5 1.5 3.5 1.5 4 0 .5 1.5 3.5 1.5 4 0 .5 1.5 1.5 1.5 4 0"/><path d="M12 11.5V8M12 3.5c1 1 1 2.5 0 3.5-1-1-1-2.5 0-3.5Z"/>',
  cast: '<path d="M3 8V6.5A2.5 2.5 0 0 1 5.5 4h13A2.5 2.5 0 0 1 21 6.5v11a2.5 2.5 0 0 1-2.5 2.5H13"/><path d="M3 12a8 8 0 0 1 8 8M3 16a4 4 0 0 1 4 4M3 20h.01"/>',
  beam: '<path d="M4 8h13M13.5 4.5 17 8l-3.5 3.5"/><path d="M20 16H7M10.5 12.5 7 16l3.5 3.5"/>',
  sorter: '<path d="M12 3.5v11M8 7.5l4-4 4 4"/><path d="M12 20.5v-4M8 17.5l4 4 4-4" opacity=".55"/>',
  /* 7.6.3 */
  note: '<rect x="5" y="3.5" width="14" height="17" rx="2"/><path d="M8.5 8.5h7M8.5 12h7M8.5 15.5h4"/>'
};

/** A "Fill" name (heartFill, playFill, sparkleFill) draws the same shape solid. */
export function icon(name, cls) {
  const filled = /Fill$/.test(name), key = filled ? name.slice(0, -4) : name;
  const s = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  s.setAttribute('viewBox', '0 0 24 24'); s.setAttribute('fill', filled ? 'currentColor' : 'none'); s.setAttribute('stroke', 'currentColor');
  s.setAttribute('stroke-width', '1.8'); s.setAttribute('stroke-linecap', 'round'); s.setAttribute('stroke-linejoin', 'round');
  s.setAttribute('aria-hidden', 'true'); s.setAttribute('class', 'ico' + (cls ? ' ' + cls : ''));
  s.innerHTML = P[key] || '';
  return s;
}

/** The Veil mark as an <img>: open, locked or light (follows the theme for "open"). */
export function mark(kind, cls) {
  const light = document.documentElement.dataset.themeResolved === 'light';
  const file = kind === 'locked' ? 'mark-locked' : light ? 'mark-light' : 'mark-open';
  return h('img' + (cls ? '.' + cls : ''), { src: '/app/icons/' + file + '.svg', alt: '', draggable: 'false' });
}
