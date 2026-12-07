// Velora - tests/sound/audio.mjs: renders songs of every genre OFFLINE inside real Edge and measures the sound (no ears needed for the
// basics: is it silent, clipping, broken, the same every time, loud enough, not too bright?).
//   node --experimental-websocket tests/sound/audio.mjs [seconds] [genre,genre]
import http from 'node:http';
import { readFileSync, existsSync, writeFileSync } from 'node:fs';
import { join, extname, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { launch } from '../ui/cdp.mjs';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..', 'app');
const MIME = { '.js': 'text/javascript', '.html': 'text/html' };
const srv = http.createServer((q, s) => {
  const p = new URL(q.url, 'http://x').pathname;
  if (p === '/t.html') { s.writeHead(200, { 'content-type': 'text/html' }); s.end('<!doctype html><title>t</title>'); return; }
  const f = join(root, p);
  if (existsSync(f) && f.startsWith(root)) { s.writeHead(200, { 'content-type': MIME[extname(f)] || 'application/octet-stream', 'cache-control': 'no-store' }); s.end(readFileSync(f)); } else { s.writeHead(404); s.end(); }
}).listen(8795, '127.0.0.1');

const SEED = +(process.env.SEED || 4242);
const seconds = +process.argv[2] || 40, only = process.argv[3] ? process.argv[3].split(',') : null;
let fail = 0;
const b = await launch({ args: ['--autoplay-policy=no-user-gesture-required'] });
await b.go('http://127.0.0.1:8795/t.html', 500);
const ids = JSON.parse(await b.eval(`import('/js/sound/genres.js').then(m => JSON.stringify(m.GENRE_IDS))`));
const rows = [];
for (const g of ids) {
  if (only && !only.includes(g)) continue;
  rows.push(JSON.parse(await b.eval(`(async () => {
    const E = await import('/js/sound/engine.js'), C = await import('/js/sound/compose.js');
    const g = ${JSON.stringify(g)}, tr = C.composeTrack(g, ${SEED}), t0 = performance.now();
    const r = await E.renderOffline(tr, ${seconds}, OfflineAudioContext), L = r.l, R = r.r;
    let s = 0, pk = 0, nan = 0, diff = 0, prev = 0, side = 0;
    for (let i = 0; i < L.length; i++) { const v = L[i]; if (!isFinite(v) || !isFinite(R[i])) nan++; s += v * v; if (Math.abs(v) > pk) pk = Math.abs(v); diff += (v - prev) * (v - prev); prev = v; side += (L[i] - R[i]) * (L[i] - R[i]); }
    const win = 4410; let silent = 0, wins = 0, quiet = 0;
    for (let w = 0; w + win <= L.length; w += win) { let e = 0; for (let i = w; i < w + win; i++) e += L[i] * L[i]; wins++; const rr = Math.sqrt(e / win); if (rr < .003) silent++; if (rr < .02) quiet++; }
    const rms = Math.sqrt(s / L.length);
    return JSON.stringify({ g, title: tr.title, bpm: tr.bpm, key: tr.key, rms: +rms.toFixed(4), db: +(20 * Math.log10(rms + 1e-9)).toFixed(1), pk: +pk.toFixed(3), nan, silent, quiet, wins, bright: +Math.sqrt(diff / (s + 1e-9)).toFixed(3), width: +Math.sqrt(side / (s + 1e-9)).toFixed(3), ms: Math.round(performance.now() - t0) });
  })()`)));
}

for (const r of rows) {
  const bad = [];
  if (r.nan) bad.push('NaN samples');
  if (r.pk > 1.0001) bad.push('clips (peak ' + r.pk + ')');
  if (r.rms < .03) bad.push('too quiet (' + r.db + ' dB)');
  if (r.rms > .35) bad.push('too loud (' + r.db + ' dB)');
  if (r.silent > r.wins * .12) bad.push('gaps of silence (' + r.silent + '/' + r.wins + ')');
  if (r.bright > 1.6) bad.push('harsh (' + r.bright + ')');
  if (bad.length) fail++;
  console.log((bad.length ? '  FAIL  ' : '  PASS  ') + r.g.padEnd(10) + (r.title + ' ' + r.bpm + 'bpm ' + r.key).padEnd(34) + (r.db + ' dB pk ' + r.pk + ' bright ' + r.bright + ' width ' + r.width + ' quiet ' + r.quiet + '/' + r.wins + ' ' + r.ms + 'ms') + (bad.length ? '   <- ' + bad.join(', ') : ''));
}
const again = JSON.parse(await b.eval(`(async () => { const E = await import('/js/sound/engine.js'), C = await import('/js/sound/compose.js'); const tr = C.composeTrack('lofi', 4242); const r = await E.renderOffline(tr, 12, OfflineAudioContext), r2 = await E.renderOffline(tr, 12, OfflineAudioContext); let md = 0, mx = 0; for (let i = 0; i < r.l.length; i += 7) { md = Math.max(md, Math.abs(r.l[i] - r2.l[i])); mx = Math.max(mx, Math.abs(r.l[i])); } return JSON.stringify(md < mx * .03 ? true : 'differs by ' + md); })()`));
console.log((again === true ? '  PASS  ' : '  FAIL  ') + 'the same song renders to the same sound ' + (again === true ? '' : again)); if (again !== true) fail++;
b.close && await b.close(); srv.close();
console.log(fail ? fail + ' failed' : 'all passed'); process.exit(fail ? 1 : 0);
