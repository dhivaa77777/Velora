/* Velora - js/core/scanner.js (6.8.12): the phone's "Scan a Velora code" box (plan section 6b). It uses the camera for ONE thing: reading a code.
   - It is a live view and nothing else: there is NO capture button; frames are looked at in memory (a small canvas) and dropped at once;
     nothing is saved, nothing is sent, no picture is ever made into a file, a link or a recording (policy H10; core/ScannerTests checks this file).
   - The camera light is on only while the box is open. It is switched off at once when a code is read (any code), when the box is closed,
     when this page leaves the screen, and after 60 seconds at the most.
   - It accepts ONLY a Velora pairing link (lib/veloralink.js: https + a private address + Velora's own path + a code of the right shape). Any other
     code says "This is not a Velora code" and is never opened. A Velora link shows its address first ("Connect to 192.168.1.8?") and opens only
     after the owner of the phone presses Connect. The laptop still has the last word: it asks Yes on its own screen and the numbers must match.
   - The browser's own reader is used when there is one; otherwise lib/qrread.js (Velora's own, no outside library) reads the frames. */
import { h, icon } from './dom.js';
import { parseVeloraLink } from '../lib/veloralink.js';
import { decodeImage } from '../lib/qrread.js';

export const LIFE_MS = 60000;                                        // the camera is never on longer than this
const EVERY_MS = 250;                                                // four looks a second (a phone stays cool)
const SIDE = 640;                                                    // a frame is looked at at this size at most

/** What a scanned text means for the person holding the phone (pure; tools.mjs checks it). */
export function verdictFor(text) {
  const l = parseVeloraLink(text);
  return l.ok ? { velora: true, link: l } : { velora: false, say: 'This is not a Velora code.' };
}

/** Opens the box at the top of <into>. Returns { close() }. */
export function openScanner(into, { onClose, onLink } = {}) {          // 7.2.0: onLink(link, text) - the Android app takes the code itself
  let stream = null, timer = null, life = null, closed = false, busy = false, canvas = null, ctx = null, detector = null;
  const video = h('video.scan-video', { 'aria-label': 'Live camera view. Nothing is recorded or saved.' });
  video.setAttribute('playsinline', ''); video.setAttribute('muted', ''); video.muted = true;
  const say = h('p.scan-say', { role: 'status', 'aria-live': 'polite' }, 'Starting the camera…');
  const actions = h('div.scan-actions');
  const box = h('section.scan-box', { 'data-scanner': '' },
    h('div.scan-head', h('b', 'Scan a Velora code'), h('button.btn.ghost.sm', { type: 'button', 'data-scan-close': '', onclick: () => close() }, 'Close')),
    h('div.scan-view', video),
    say,
    h('p.small.muted.scan-note', 'On the laptop open Velora → Devices → Add a phone, and point the camera at that code. The camera is only used to read it: nothing is saved or sent, and it switches off by itself.'),
    actions);
  into.prepend(box);
  // if the page replaces this box (the laptop answered and Velora opened), the camera must not stay on: look once a second
  const watch = setInterval(() => { if (!box.isConnected) close(); }, 1000);

  const stopCamera = () => {
    clearTimeout(timer); clearTimeout(life); timer = null; life = null;
    try { if (stream) stream.getTracks().forEach(t => t.stop()); } catch { /* it is off anyway */ }
    stream = null;
    try { video.pause(); video.srcObject = null; } catch { /* */ }
    if (canvas) { canvas.width = 0; canvas.height = 0; }              // drop the last frame
    canvas = null; ctx = null;
  };
  const leave = () => { if (document.hidden) close(); };
  document.addEventListener('visibilitychange', leave);
  addEventListener('pagehide', stopCamera);

  function close() {
    if (closed) return;
    closed = true;
    clearInterval(watch);
    stopCamera();
    document.removeEventListener('visibilitychange', leave);
    removeEventListener('pagehide', stopCamera);
    box.remove();
    if (onClose) onClose();
  }

  function again() {
    actions.replaceChildren();
    start();
  }

  /** A code was read: the camera goes off now, then the box says what it is. */
  function found(text) {
    stopCamera();
    const v = verdictFor(text);
    box.dataset.scanState = v.velora ? 'velora' : 'other';
    if (v.velora && onLink) { say.textContent = 'Code read.'; onLink(v.link, text); return; }
    if (v.velora) {
      say.replaceChildren('Connect to ', h('b.scan-host', { 'data-scan-host': '' }, v.link.host), '?');
      actions.replaceChildren(
        h('button.btn.primary', { type: 'button', 'data-scan-go': '', onclick: () => { location.assign(v.link.url); } }, icon('wifi'), 'Connect'),
        h('button.btn.ghost', { type: 'button', 'data-scan-again': '', onclick: again }, 'Scan again'));
    } else {
      say.textContent = v.say;
      actions.replaceChildren(h('button.btn', { type: 'button', 'data-scan-again': '', onclick: again }, 'Scan again'));
    }
  }

  function fail(text) {
    stopCamera();
    box.dataset.scanState = 'error';
    say.textContent = text;
    actions.replaceChildren(h('button.btn', { type: 'button', 'data-scan-again': '', onclick: again }, 'Try the camera again'));
  }

  async function look() {
    if (closed || !stream) return;
    timer = setTimeout(look, EVERY_MS);
    if (busy || video.readyState < 2 || !video.videoWidth) return;
    busy = true;
    try {
      const k = Math.min(1, SIDE / Math.max(video.videoWidth, video.videoHeight));
      const w = Math.max(1, Math.round(video.videoWidth * k)), hh = Math.max(1, Math.round(video.videoHeight * k));
      if (!canvas) { canvas = document.createElement('canvas'); ctx = canvas.getContext('2d', { willReadFrequently: true }); }
      if (canvas.width !== w) { canvas.width = w; canvas.height = hh; }
      ctx.drawImage(video, 0, 0, w, hh);
      let text = null, big = false;
      if (detector) {
        try { const r = await detector.detect(canvas); if (r && r.length) text = r[0].rawValue || ''; } catch { detector = null; }
      }
      if (text === null && !detector) {
        const r = decodeImage(ctx.getImageData(0, 0, w, hh));
        if (r && r.big) big = true; else if (r) text = r.text;
      }
      if (closed || !stream) return;
      if (text !== null) found(text);
      else if (big) found('');                                        // far too big to be a Velora code
    } catch { /* one bad frame is not a reason to stop */ }
    finally { busy = false; }
  }

  async function start() {
    box.dataset.scanState = 'starting';
    say.textContent = 'Starting the camera…';
    if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) return fail('This phone’s browser cannot use the camera here. Open the phone’s own camera app instead and point it at the laptop’s code.');
    try {
      if (!detector && 'BarcodeDetector' in window) {
        const formats = await window.BarcodeDetector.getSupportedFormats().catch(() => []);
        if (formats.includes('qr_code')) detector = new window.BarcodeDetector({ formats: ['qr_code'] });
      }
    } catch { detector = null; }
    try { stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' } }, audio: false }); }
    catch (e) {
      return fail(e && (e.name === 'NotAllowedError' || e.name === 'SecurityError') ? 'The camera is not allowed for Velora. Allow it in the phone’s settings for this page, or open the phone’s own camera app and point it at the laptop’s code.' : 'No camera could be started. You can open the phone’s own camera app and point it at the laptop’s code instead.');
    }
    if (closed) { stopCamera(); return; }
    video.srcObject = stream;
    try { await video.play(); } catch { /* the first look waits for frames */ }
    box.dataset.scanState = 'looking';
    say.textContent = 'Point the camera at the code on the laptop.';
    life = setTimeout(() => { if (!closed && stream) fail('The camera was switched off after a minute. Press the button to look again.'); }, LIFE_MS);
    timer = setTimeout(look, EVERY_MS);
  }

  start();
  return { close, box };
}
