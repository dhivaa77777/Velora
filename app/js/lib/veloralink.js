/* Velora - js/lib/veloralink.js (6.8.12): is this scanned text a Velora pairing link? Pure (tools.mjs checks it with made-up codes).
   The scanner accepts ONLY a link that looks exactly like what the laptop's QR code holds:
       https://<private IPv4 address>:<port>/pair?c=<32 lowercase hex letters>[&n=<the phone's name, URL-encoded>][&f=<mark of the laptop's certificate, 43 characters; 7.2.0, for the Android app>]
   A website, plain text, a payment code, a link with another path, extra parts (user name, fragment, more parameters), a name instead of a
   number, a public address or a port below 1024 is refused ("This is not a Velora code"). The address that is opened is built again from the
   checked parts, never taken from the scanned text as it is.
   parseVeloraLink(text) -> { ok: true, host, port, code, name, url } | { ok: false, why } */

const RE = /^https:\/\/(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3}):(\d{4,5})\/pair\?c=([0-9a-f]{32})(?:&n=([\w%.~!*'()-]{0,240}))?(?:&f=([A-Za-z0-9_-]{43}))?$/;

export function privateV4(o) {
  return o.length === 4 && o.every(x => Number.isInteger(x) && x >= 0 && x <= 255) &&
    (o[0] === 10 || (o[0] === 172 && o[1] >= 16 && o[1] <= 31) || (o[0] === 192 && o[1] === 168));
}

export function parseVeloraLink(text) {
  if (typeof text !== 'string' || text.length === 0) return { ok: false, why: 'empty' };
  if (text.length > 400) return { ok: false, why: 'long' };
  const m = RE.exec(text);
  if (!m) return { ok: false, why: 'shape' };
  const parts = [m[1], m[2], m[3], m[4]];
  if (parts.some(p => String(+p) !== p)) return { ok: false, why: 'address' };            // no leading zeros (192.168.001.008 is not an address Velora made)
  const octets = parts.map(Number);
  if (!privateV4(octets)) return { ok: false, why: 'public' };
  const port = +m[5];
  if (port < 1024 || port > 65535) return { ok: false, why: 'port' };
  let name = '';
  if (m[7] !== undefined) {
    try { name = decodeURIComponent(m[7]); } catch { return { ok: false, why: 'name' }; }
    if (name.length > 60 || /[\u0000-\u001f\u007f]/.test(name)) return { ok: false, why: 'name' };
  }
  const host = octets.join('.');
  return { ok: true, host, port, code: m[6], name, mark: m[8] || '', url: 'https://' + host + ':' + port + '/pair?c=' + m[6] + (m[7] !== undefined && m[7] !== '' ? '&n=' + m[7] : '') };
}
