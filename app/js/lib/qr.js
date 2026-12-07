/* Velora - js/lib/qr.js: a small QR code maker (byte mode, error correction level M, versions 1-10 = up to 213 characters),
   so the laptop can show the pairing link as a QR code with no outside library. Follows ISO/IEC 18004.
   qr(text) -> { size, get(x, y) }    qrSvg(text, px) -> an <svg> element  (ES module) */
  var ECC = [10, 16, 26, 18, 24, 16, 18, 22, 22, 26];          // error-correction codewords per block (level M), v1-10
  var BLOCKS = [1, 1, 1, 2, 2, 4, 4, 4, 5, 5];                  // blocks (level M)
  var TOTAL = [26, 44, 70, 100, 134, 172, 196, 242, 292, 346];  // all codewords
  var ALIGN = [[], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]];

  function gfMul(x, y) { var z = 0; for (var i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >>> 7) * 0x11D); z ^= ((y >>> i) & 1) * x; } return z & 0xFF; }
  function rsDivisor(deg) {
    var r = []; for (var i = 0; i < deg - 1; i++) r.push(0); r.push(1);
    var root = 1;
    for (var k = 0; k < deg; k++) {
      for (var j = 0; j < r.length; j++) { r[j] = gfMul(r[j], root); if (j + 1 < r.length) r[j] ^= r[j + 1]; }
      root = gfMul(root, 2);
    }
    return r;
  }
  function rsRemainder(data, div) {
    var r = div.map(function () { return 0; });
    data.forEach(function (b) { var f = b ^ r.shift(); r.push(0); div.forEach(function (c, i) { r[i] ^= gfMul(c, f); }); });
    return r;
  }
  function utf8(s) { return Array.prototype.slice.call(new TextEncoder().encode(s)); }

export function qr(text) {
    var bytes = utf8(text), ver = 0;
    for (var v = 1; v <= 10; v++) { var cap = TOTAL[v - 1] - ECC[v - 1] * BLOCKS[v - 1]; if (4 + (v < 10 ? 8 : 16) + bytes.length * 8 <= cap * 8) { ver = v; break; } }
    if (!ver) throw new Error('Text too long for a QR code');
    var size = ver * 4 + 17, eccLen = ECC[ver - 1], nBlocks = BLOCKS[ver - 1], total = TOTAL[ver - 1], dataCap = total - eccLen * nBlocks;

    // ---- data bits ----
    var bits = [];
    function put(val, len) { for (var i = len - 1; i >= 0; i--) bits.push((val >>> i) & 1); }
    put(4, 4); put(bytes.length, ver < 10 ? 8 : 16); bytes.forEach(function (b) { put(b, 8); });
    put(0, Math.min(4, dataCap * 8 - bits.length));
    put(0, (8 - bits.length % 8) % 8);
    for (var pad = 0xEC; bits.length < dataCap * 8; pad ^= 0xEC ^ 0x11) put(pad, 8);
    var data = []; for (var i = 0; i < bits.length; i += 8) { var b = 0; for (var j = 0; j < 8; j++) b = (b << 1) | bits[i + j]; data.push(b); }

    // ---- error correction + interleaving ----
    var shortBlocks = nBlocks - total % nBlocks, shortLen = Math.floor(total / nBlocks), div = rsDivisor(eccLen), blocks = [], k = 0;
    for (var bi = 0; bi < nBlocks; bi++) {
      var dat = data.slice(k, k + shortLen - eccLen + (bi < shortBlocks ? 0 : 1)); k += dat.length;
      var ecc = rsRemainder(dat, div); if (bi < shortBlocks) dat.push(0);
      blocks.push(dat.concat(ecc));
    }
    var code = [];
    for (var ci = 0; ci < blocks[0].length; ci++) blocks.forEach(function (bl, bj) { if (ci !== shortLen - eccLen || bj >= shortBlocks) code.push(bl[ci]); });

    // ---- function patterns ----
    var mod = [], fn = [];
    for (var y = 0; y < size; y++) { mod.push(new Array(size).fill(false)); fn.push(new Array(size).fill(false)); }
    function set(x, y, dark) { mod[y][x] = dark; fn[y][x] = true; }
    for (var t = 0; t < size; t++) { set(6, t, t % 2 === 0); set(t, 6, t % 2 === 0); }
    function finder(cx, cy) {
      for (var dy = -4; dy <= 4; dy++) for (var dx = -4; dx <= 4; dx++) {
        var d = Math.max(Math.abs(dx), Math.abs(dy)), x = cx + dx, yy = cy + dy;
        if (x >= 0 && x < size && yy >= 0 && yy < size) set(x, yy, d !== 2 && d !== 4);
      }
    }
    finder(3, 3); finder(size - 4, 3); finder(3, size - 4);
    var al = ALIGN[ver - 1], n = al.length;
    for (var ai = 0; ai < n; ai++) for (var aj = 0; aj < n; aj++) {
      if ((ai === 0 && aj === 0) || (ai === 0 && aj === n - 1) || (ai === n - 1 && aj === 0)) continue;
      for (var ady = -2; ady <= 2; ady++) for (var adx = -2; adx <= 2; adx++) set(al[ai] + adx, al[aj] + ady, Math.max(Math.abs(adx), Math.abs(ady)) !== 1);
    }
    function format(mask) {
      var d = (0 << 3) | mask, rem = d;                          // level M = 00
      for (var i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >>> 9) * 0x537);
      var fb = ((d << 10) | rem) ^ 0x5412;
      function bit(i) { return ((fb >>> i) & 1) === 1; }
      for (var a = 0; a <= 5; a++) set(8, a, bit(a));
      set(8, 7, bit(6)); set(8, 8, bit(7)); set(7, 8, bit(8));
      for (var c = 9; c < 15; c++) set(14 - c, 8, bit(c));
      for (var e = 0; e < 8; e++) set(size - 1 - e, 8, bit(e));
      for (var f = 8; f < 15; f++) set(8, size - 15 + f, bit(f));
      set(8, size - 8, true);
    }
    format(0);
    if (ver >= 7) {
      var vr = ver; for (var vi = 0; vi < 12; vi++) vr = (vr << 1) ^ ((vr >>> 11) * 0x1F25);
      var vb = (ver << 12) | vr;
      for (var q = 0; q < 18; q++) { var on = ((vb >>> q) & 1) === 1, A = size - 11 + q % 3, B = Math.floor(q / 3); set(A, B, on); set(B, A, on); }
    }

    // ---- data in the zig-zag ----
    var bit = 0;
    for (var right = size - 1; right >= 1; right -= 2) {
      if (right === 6) right = 5;
      for (var vert = 0; vert < size; vert++) for (var w = 0; w < 2; w++) {
        var x = right - w, up = ((right + 1) & 2) === 0, yy2 = up ? size - 1 - vert : vert;
        if (!fn[yy2][x] && bit < code.length * 8) { mod[yy2][x] = ((code[bit >>> 3] >>> (7 - (bit & 7))) & 1) === 1; bit++; }
      }
    }

    // ---- mask: try all 8, keep the one with the lowest penalty ----
    function maskOn(m, x, y) {
      switch (m) {
        case 0: return (x + y) % 2 === 0; case 1: return y % 2 === 0; case 2: return x % 3 === 0; case 3: return (x + y) % 3 === 0;
        case 4: return (Math.floor(x / 3) + Math.floor(y / 2)) % 2 === 0; case 5: return x * y % 2 + x * y % 3 === 0;
        case 6: return (x * y % 2 + x * y % 3) % 2 === 0; default: return ((x + y) % 2 + x * y % 3) % 2 === 0;
      }
    }
    function applyMask(m) { for (var y = 0; y < size; y++) for (var x = 0; x < size; x++) if (!fn[y][x] && maskOn(m, x, y)) mod[y][x] = !mod[y][x]; }
    function penalty() {
      var p = 0, dark = 0, y, x;
      for (y = 0; y < size; y++) {
        for (var dir = 0; dir < 2; dir++) {
          var run = 1;
          for (x = 1; x < size; x++) {
            var a = dir ? mod[x][y] : mod[y][x], prev = dir ? mod[x - 1][y] : mod[y][x - 1];
            if (a === prev) { run++; if (run === 5) p += 3; else if (run > 5) p++; } else run = 1;
          }
        }
      }
      for (y = 0; y < size - 1; y++) for (x = 0; x < size - 1; x++) { var c = mod[y][x]; if (c === mod[y][x + 1] && c === mod[y + 1][x] && c === mod[y + 1][x + 1]) p += 3; }
      for (y = 0; y < size; y++) for (x = 0; x < size; x++) if (mod[y][x]) dark++;
      return p + Math.floor(Math.abs(dark * 20 - size * size * 10) / (size * size)) * 10;
    }
    var best = 0, bestP = Infinity;
    for (var mk = 0; mk < 8; mk++) { applyMask(mk); format(mk); var pp = penalty(); if (pp < bestP) { bestP = pp; best = mk; } applyMask(mk); }
    applyMask(best); format(best);
    return { size: size, version: ver, mask: best, get: function (x, y) { return mod[y][x]; } };
  };

  /* an <svg> picture of the QR code (with the 4-module quiet zone around it) */
export function qrSvg(text, px) {
    var q = qr(text), n = q.size + 8, path = '';
    for (var y = 0; y < q.size; y++) for (var x = 0; x < q.size; x++) if (q.get(x, y)) path += 'M' + (x + 4) + ',' + (y + 4) + 'h1v1h-1z';
    var NS = 'http://www.w3.org/2000/svg', svg = document.createElementNS(NS, 'svg');
    svg.setAttribute('viewBox', '0 0 ' + n + ' ' + n); svg.setAttribute('width', px); svg.setAttribute('height', px); svg.setAttribute('shape-rendering', 'crispEdges');
    var bg = document.createElementNS(NS, 'rect'); bg.setAttribute('width', n); bg.setAttribute('height', n); bg.setAttribute('fill', '#fff');
    var fg = document.createElementNS(NS, 'path'); fg.setAttribute('d', path); fg.setAttribute('fill', '#000');
    svg.appendChild(bg); svg.appendChild(fg);
    return svg;
  };

