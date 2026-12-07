# Velora - tools/brand.py: builds every logo file from ONE source (the Veil V symbols below).
#   python tools/brand.py
# Writes assets/brand/*.svg, renders every PNG size separately with headless Edge (offline, throwaway profile,
# transparent background) so small sizes stay crisp, then packs the .ico files with Pillow.
# Uses: lock screen + vault = "locked" mark, web app / gallery = "open" mark, Windows + Android app = the same "icon" tile.
import os, subprocess, tempfile, shutil, io
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'assets', 'brand')
EDGE = r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'

DEFS = '''
  <linearGradient id="gl" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#ffb3dc"/><stop offset=".5" stop-color="#b89cff"/><stop offset="1" stop-color="#7cc0ff"/></linearGradient>
  <linearGradient id="gr" x1="1" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#9fd0ff"/><stop offset=".5" stop-color="#b89cff"/><stop offset="1" stop-color="#ff9fd2"/></linearGradient>
  <linearGradient id="bg" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#241938"/><stop offset="1" stop-color="#07060c"/></linearGradient>
  <linearGradient id="gd" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#d9479b"/><stop offset=".5" stop-color="#7a54f2"/><stop offset="1" stop-color="#2d86e6"/></linearGradient>
  <radialGradient id="core" cx=".45" cy=".35" r=".8"><stop offset="0" stop-color="#ffffff"/><stop offset=".45" stop-color="#ffd9ef"/><stop offset="1" stop-color="#c7a6ff"/></radialGradient>
  <radialGradient id="halo" cx=".5" cy=".5" r=".5"><stop offset=".3" stop-color="#ffc4e6" stop-opacity=".8"/><stop offset="1" stop-color="#9fb8ff" stop-opacity="0"/></radialGradient>
  <filter id="blur" x="-60%" y="-60%" width="220%" height="220%"><feGaussianBlur stdDeviation="18"/></filter>
  <mask id="cut"><rect width="512" height="512" fill="#fff"/><circle cx="256" cy="200" r="27" fill="#000"/><path d="M243 218 L269 218 L277 292 L235 292 Z" fill="#000"/></mask>'''

VEIL_L = 'M62 112 Q 128 88 198 102 C 238 198 238 330 256 430 C 196 362 104 248 62 112 Z'
VEIL_R = 'M450 112 Q 384 88 314 102 C 274 198 274 330 256 430 C 316 362 408 248 450 112 Z'
SHUT_L = 'M78 112 Q 162 90 262 100 C 258 200 258 330 256 430 C 200 362 118 248 78 112 Z'
SHUT_R = 'M434 112 Q 350 90 250 100 C 254 200 254 330 256 430 C 312 362 394 248 434 112 Z'

OPEN = f'''<circle cx="256" cy="228" r="96" fill="url(#halo)" filter="url(#blur)"/>
  <path d="{VEIL_L}" fill="url(#gl)"/><path d="{VEIL_R}" fill="url(#gr)"/>
  <path d="M84 124 C 120 230 180 320 236 380" fill="none" stroke="#fff" stroke-opacity=".28" stroke-width="4" stroke-linecap="round"/>
  <circle cx="256" cy="206" r="34" fill="url(#core)"/><path d="M240 228 L272 228 L282 316 L230 316 Z" fill="url(#core)"/>'''
LOCKED = f'''<g mask="url(#cut)"><path d="{SHUT_L}" fill="url(#gl)"/><path d="{SHUT_R}" fill="url(#gr)" opacity=".92"/></g>'''
LIGHT = f'''<path d="{VEIL_L}" fill="url(#gd)"/><path d="{VEIL_R}" fill="url(#gd)" opacity=".85"/>
  <circle cx="256" cy="206" r="34" fill="#f2a5d3"/><path d="M240 228 L272 228 L282 316 L230 316 Z" fill="#f2a5d3"/>'''
def mono_open(c): return f'''<path d="{VEIL_L} {VEIL_R}" fill="{c}"/><circle cx="256" cy="206" r="38" fill="{c}"/><path d="M238 228 L274 228 L285 320 L227 320 Z" fill="{c}"/>'''
def mono_locked(c): return f'''<g mask="url(#cut)"><path d="{SHUT_L} {SHUT_R}" fill="{c}"/></g>'''
def tile(inner, rx, x, y, s): return f'<rect width="512" height="512" rx="{rx}" fill="url(#bg)"/><g transform="translate({x} {y}) scale({s / 512})">{inner}</g>'

def svg(body, full=False):
    size = 'width="100%" height="100%"' if full else 'width="512" height="512"'
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" {size}><defs>{DEFS}</defs>{body}</svg>\n'

ART = {   # name -> (body, what it is for)
    'mark-open':        (OPEN, 'web app / gallery / phone header (dark backgrounds)'),
    'mark-locked':      (LOCKED, 'lock screen, vault, "folder is locked" states'),
    'mark-light':       (LIGHT, 'the open mark on light backgrounds (light theme)'),
    'mono-open':        (mono_open('currentColor'), 'one-colour open mark for inline UI (takes the text colour)'),
    'mono-locked':      (mono_locked('currentColor'), 'one-colour locked mark for inline UI'),
    'icon':             (tile(OPEN, 116, 36, 40, 440), 'THE app icon: Windows app, Android/PWA, taskbar, shortcuts (identical everywhere)'),
    'icon-maskable':    (tile(OPEN, 0, 96, 92, 320), 'Android adaptive / maskable icon (mark inside the safe circle)'),
    'icon-locked':      (tile(LOCKED, 116, 36, 40, 440), 'app icon variant while nothing is open (taskbar overlay / notifications)'),
}
PNG = {   # name -> sizes rendered one by one
    'icon': [16, 20, 24, 32, 40, 48, 64, 96, 128, 180, 192, 256, 512, 1024],
    'icon-maskable': [192, 512],
    'icon-locked': [16, 20, 24, 32, 48, 256],
    'mark-open': [64, 128, 256, 512],
    'mark-locked': [64, 128, 256, 512],
    'mark-light': [128, 512],
    'tray-open': [16, 20, 24, 32, 40, 48],
    'tray-locked': [16, 20, 24, 32, 40, 48],
    'tray-open-ink': [16, 20, 24, 32, 40, 48],
    'tray-locked-ink': [16, 20, 24, 32, 40, 48],
}
# white marks for the dark taskbar, ink marks for the light taskbar (the app picks by the Windows theme)
TRAY = {'tray-open': mono_open('#ffffff'), 'tray-locked': mono_locked('#ffffff'),
        'tray-open-ink': mono_open('#120e18'), 'tray-locked-ink': mono_locked('#120e18')}

def render_all(svg_text, sizes, name, work):
    """Draws the artwork once per size (the browser rasterises each size from the vector - no downscaling), all on one
    big transparent page at known spots, takes one screenshot and cuts the pieces out."""
    pad, x, places = 8, 8, []
    for s in sizes: places.append((x, pad, s)); x += s + pad
    W, H = x + pad, max(sizes) + 2 * pad + 40
    src = os.path.join(work, 'sheet.html'); shot = os.path.join(work, 'sheet.png')
    with open(os.path.join(work, 'a.svg'), 'w', encoding='utf-8') as f: f.write(svg_text)
    imgs = ''.join(f'<img src="a.svg" style="position:absolute;left:{px}px;top:{py}px;width:{s}px;height:{s}px">' for px, py, s in places)
    with open(src, 'w', encoding='utf-8') as f:
        f.write(f'<!doctype html><html><body style="margin:0;background:transparent;width:{W}px;height:{H}px;overflow:hidden">{imgs}</body></html>')
    subprocess.run([EDGE, '--headless=new', '--disable-gpu', '--no-first-run', '--disable-extensions', '--hide-scrollbars',
                    '--user-data-dir=' + os.path.join(work, 'profile'), '--default-background-color=00000000',
                    '--force-device-scale-factor=1', f'--window-size={W},{H}', '--screenshot=' + shot,
                    'file:///' + src.replace('\\', '/')], check=True, capture_output=True, timeout=120)
    sheet = Image.open(shot).convert('RGBA')
    if sheet.size[0] < W or sheet.size[1] < H - 40: raise SystemExit(f'{name}: screenshot {sheet.size}, wanted {W}x{H}')
    out = []
    for px, py, s in places:
        p = os.path.join(OUT, 'png', f'{name}-{s}.png')
        sheet.crop((px, py, px + s, py + s)).save(p, optimize=True)
        out.append(p)
    return out

def ico(path, pngs):
    # every size is its own rendering (PNG-compressed entries, as Windows 10/11 accept)
    imgs = [Image.open(p).convert('RGBA') for p in pngs]
    imgs.sort(key=lambda i: i.size[0])
    imgs[-1].save(path, format='ICO', sizes=[i.size for i in imgs], append_images=imgs[:-1])

def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(os.path.join(OUT, 'png'), exist_ok=True)
    work = tempfile.mkdtemp(prefix='velora-brand-')
    try:
        for name, (body, _) in ART.items():
            with open(os.path.join(OUT, name + '.svg'), 'w', encoding='utf-8') as f: f.write(svg(body))
        made = {}
        for name, sizes in PNG.items():
            body = TRAY[name] if name in TRAY else ART[name][0]
            made[name] = render_all(svg(body, full=True), sizes, name, work)
        ico(os.path.join(OUT, 'velora.ico'), [p for p in made['icon'] if int(p.rsplit('-', 1)[1][:-4]) in (16, 20, 24, 32, 40, 48, 64, 256)])
        ico(os.path.join(OUT, 'velora-locked.ico'), [p for p in made['icon-locked']])
        ico(os.path.join(OUT, 'favicon.ico'), [p for p in made['icon'] if int(p.rsplit('-', 1)[1][:-4]) in (16, 32, 48)])
        ico(os.path.join(OUT, 'tray-open.ico'), made['tray-open'])
        ico(os.path.join(OUT, 'tray-locked.ico'), made['tray-locked'])
        ico(os.path.join(OUT, 'tray-open-ink.ico'), made['tray-open-ink'])
        ico(os.path.join(OUT, 'tray-locked-ink.ico'), made['tray-locked-ink'])
        with open(os.path.join(OUT, 'README.md'), 'w', encoding='utf-8') as f:
            f.write('# Velora brand files\n\nGenerated by `tools/brand.py` from one source - edit the script, never these files.\n\n')
            f.write('| File | Use |\n|---|---|\n')
            for name, (_, use) in ART.items(): f.write(f'| `{name}.svg` | {use} |\n')
            f.write('| `velora.ico` | Windows app, shortcuts, taskbar (16-256 px, each size drawn separately) |\n')
            f.write('| `velora-locked.ico` | Windows icon while nothing is open |\n')
            f.write('| `favicon.ico` | browser tab (16/32/48) |\n')
            f.write('| `tray-open.ico`, `tray-locked.ico` | white tray marks (16-48 px) |\n')
            f.write('| `png/icon-192.png`, `png/icon-512.png`, `png/icon-maskable-*.png`, `png/icon-180.png` | phone app (PWA manifest, Apple touch) |\n')
        print('ok:', sum(len(v) for v in made.values()), 'PNGs, 7 ICOs,', len(ART), 'SVGs ->', OUT)
    finally:
        shutil.rmtree(work, ignore_errors=True)

if __name__ == '__main__':
    main()
