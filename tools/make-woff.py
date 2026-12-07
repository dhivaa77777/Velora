"""Velora - tools/make-woff.py: TTF/OTF -> WOFF 1.0 (the web font format; each table zlib-compressed).
Uses only Python's own zlib (no downloads). The font itself is unchanged: every table decompresses to the exact bytes.
   python tools/make-woff.py <in.ttf> <out.woff>
"""
import struct, sys, zlib

src, dst = sys.argv[1], sys.argv[2]
data = open(src, 'rb').read()
flavor, num = struct.unpack('>IH', data[:6])
entries = []
for i in range(num):
    tag, checksum, off, length = struct.unpack('>4sIII', data[12 + 16 * i: 28 + 16 * i])
    raw = data[off: off + length]
    comp = zlib.compress(raw, 9)
    if len(comp) >= len(raw):
        comp = raw                                    # WOFF stores a table as-is when compressing does not help
    entries.append((tag, checksum, raw, comp))
entries.sort(key=lambda e: e[0])                       # the WOFF table directory is sorted by tag
head_size, dir_size = 44, 20 * num
offset = head_size + dir_size
directory, body = b'', b''
total_sfnt = 12 + 16 * num
for tag, checksum, raw, comp in entries:
    directory += struct.pack('>4sIIII', tag, offset + len(body), len(comp), len(raw), checksum)
    body += comp + b'\0' * ((4 - len(comp) % 4) % 4)
    total_sfnt += len(raw) + ((4 - len(raw) % 4) % 4)
length = head_size + dir_size + len(body)
header = struct.pack('>4sIIHHIHHIIIII', b'wOFF', flavor, length, num, 0, total_sfnt, 1, 0, 0, 0, 0, 0, 0)
out = header + directory + body
assert len(out) == length
# prove it: every table decompresses back to the original bytes
for tag, checksum, raw, comp in entries:
    assert (zlib.decompress(comp) if comp is not raw else comp) == raw
open(dst, 'wb').write(out)
print('%s: %d KB -> %s: %d KB (%d tables, every one checked)' % (src.split('\\')[-1], len(data) // 1024, dst.split('\\')[-1], len(out) // 1024, num))
