// Velora - tools/engine-map/lib.mjs: tiny SVG helpers for the engine diagrams (docs/engine-map). Plain text in, SVG out; no network.
export const COL = {
  ui: ['#efe9ff', '#7c5cd6'], pc: ['#e4eeff', '#3b73d9'], phone: ['#e2f6ea', '#2f9e63'], neu: ['#fff0da', '#e8890c'],
  warn: ['#ffe6e6', '#d64545'], disk: ['#eeeeee', '#777777'], sys: ['#dff4f4', '#2a9d9d'], plain: ['#ffffff', '#b9b2cf'], dark: ['#1b1626', '#6e5aa8'],
};
export const esc = s => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/^ +/, m => ' '.repeat(m.length));
export class Svg {
  constructor(w, title, sub) { this.w = w; this.parts = []; this.y = 0; this.header(title, sub); }
  header(title, sub) {
    this.parts.push(`<text x="24" y="42" font-size="28" font-weight="700" fill="#1d1830">${esc(title)}</text>`);
    if (sub) this.parts.push(`<text x="24" y="70" font-size="15" fill="#5a5275">${esc(sub)}</text>`);
  }
  /** a box; returns {x,y,w,h,cx,cy,b(ottom),r(ight)} */
  box(x, y, w, title, lines = [], kind = 'ui', o = {}) {
    const [fill, stroke] = COL[kind] || COL.ui, lh = o.lh || 20, tag = o.tag;
    const h = o.h || (40 + lines.length * lh + 12);
    let s = `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="12" fill="${fill}" stroke="${stroke}" stroke-width="${o.sw || 2}"${o.dash ? ' stroke-dasharray="7 5"' : ''}/>`;
    s += `<text x="${x + 14}" y="${y + 27}" font-size="${o.ts || 17}" font-weight="700" fill="#1d1830">${esc(title)}</text>`;
    if (tag) { const tw = tag.length * 7.4 + 16; s += `<rect x="${x + w - tw - 10}" y="${y + 9}" width="${tw}" height="20" rx="10" fill="${stroke}"/><text x="${x + w - tw / 2 - 10}" y="${y + 23}" font-size="12" font-weight="700" fill="#fff" text-anchor="middle">${esc(tag)}</text>`; }
    lines.forEach((t, i) => {
      const mono = o.mono ? ' font-family="Consolas, monospace"' : '';
      s += `<text x="${x + 14}" y="${y + 52 + i * lh}" font-size="${o.fs || 14.5}" fill="#2c2545"${mono}>${esc(t)}</text>`;
    });
    this.parts.push(s);
    return { x, y, w, h, cx: x + w / 2, cy: y + h / 2, b: y + h, r: x + w };
  }
  /** a labelled zone (no fill, dashed) */
  zone(x, y, w, h, label, kind = 'plain') {
    const [, stroke] = COL[kind] || COL.plain;
    this.parts.push(`<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="16" fill="none" stroke="${stroke}" stroke-width="2.2" stroke-dasharray="10 6"/><text x="${x + 16}" y="${y + 24}" font-size="14" font-weight="700" fill="${stroke}" letter-spacing="1">${esc(label)}</text>`);
  }
  note(x, y, w, lines, kind = 'warn', o = {}) {
    const [fill, stroke] = COL[kind], lh = 19, h = 20 + lines.length * lh;
    let s = `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="10" fill="${fill}" stroke="${stroke}" stroke-width="1.6"/>`;
    lines.forEach((t, i) => { s += `<text x="${x + 12}" y="${y + 24 + i * lh}" font-size="${o.fs || 14}" fill="#2c2545"${i === 0 && o.boldFirst ? ' font-weight="700"' : ''}>${esc(t)}</text>`; });
    this.parts.push(s); return { x, y, w, h, b: y + h, r: x + w, cx: x + w / 2, cy: y + h / 2 };
  }
  text(x, y, t, o = {}) { this.parts.push(`<text x="${x}" y="${y}" font-size="${o.size || 15}" font-weight="${o.bold ? 700 : 400}" fill="${o.fill || '#2c2545'}"${o.anchor ? ` text-anchor="${o.anchor}"` : ''}${o.mono ? ' font-family="Consolas, monospace"' : ''}>${esc(t)}</text>`); }
  /** arrow along points [[x,y],...]; label near the middle */
  arrow(pts, label, o = {}) {
    const c = o.color || '#4a3f78', d = pts.map((p, i) => (i ? 'L' : 'M') + p[0] + ' ' + p[1]).join(' ');
    this.parts.push(`<path d="${d}" fill="none" stroke="${c}" stroke-width="${o.sw || 2.4}"${o.dash ? ' stroke-dasharray="6 5"' : ''} ${o.nohead ? '' : ' marker-end="url(#ah)"'}${o.both ? ' marker-start="url(#ahs)"' : ''}/>`);
    if (label) {
      const m = pts[Math.floor((pts.length - 1) / 2)], n = pts[Math.floor((pts.length - 1) / 2) + 1], mx = o.lx ?? (m[0] + n[0]) / 2, my = o.ly ?? (m[1] + n[1]) / 2;
      const w = label.length * 7 + 14;
      this.parts.push(`<rect x="${mx - w / 2}" y="${my - 11}" width="${w}" height="20" rx="6" fill="#fff" stroke="${c}" stroke-width="1"/><text x="${mx}" y="${my + 4}" font-size="12.5" fill="#1d1830" text-anchor="middle">${esc(label)}</text>`);
    }
  }
  raw(s) { this.parts.push(s); }
  done(H) {
    return `<svg xmlns="http://www.w3.org/2000/svg" width="${this.w}" height="${H}" viewBox="0 0 ${this.w} ${H}" font-family="'Segoe UI', system-ui, sans-serif">
<defs><marker id="ah" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M0 0L10 5L0 10z" fill="#4a3f78"/></marker>
<marker id="ahs" viewBox="0 0 10 10" refX="2" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M10 0L0 5L10 10z" fill="#4a3f78"/></marker>
<filter id="glow" x="-30%" y="-30%" width="160%" height="160%"><feGaussianBlur stdDeviation="5"/></filter></defs>
<rect width="100%" height="100%" fill="#faf8fd"/>
${this.parts.join('\n')}
</svg>`;
  }
}
