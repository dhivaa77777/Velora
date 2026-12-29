// The app's own screen: the logo, "looking for your laptop", and reading the laptop's code the first time.
import { openScanner } from './web/core/scanner.js';

const $ = id => document.getElementById(id);
const post = async (path, query = '') => (await fetch('/_velora/api/' + path + query, { method: 'POST' })).json();
let timer = 0, scanner = null, asked = false, started = Date.now();
let again = 0, tries = 0;                       // 7.6.1: while this screen is up it looks again by itself
// the laptop hung up on us (?refused), or a page asked for the camera (?scan): say so and wait - going back by itself would loop
let refused = location.search.includes('refused'), rescan = location.search.includes('scan');

const version = /VeloraApp\/([\d.]+)/.exec(navigator.userAgent);
$('ver').textContent = version ? 'Velora app ' + version[1] : '';

const needsLocal = () => !!(window.VeloraApp && window.VeloraApp.localAllowed && !window.VeloraApp.localAllowed());

function show(s) {
  const say = $('say');
  $('localBtn').hidden = !needsLocal();
  if (needsLocal()) { say.textContent = 'Android needs your permission to reach your laptop. Tap “Allow local network”.'; $('busy').hidden = true; return; }
  const missing = s.paired && s.state === 'notfound', still = s.paired && s.state === 'searching' && (s.round > 0 || tries > 0);
  $('busy').hidden = !(s.paired && (s.state === 'searching' || s.state === 'idle'));
  $('scanBtn').hidden = s.paired || !!scanner;
  $('retry').hidden = !(missing || still);
  $('help').hidden = !(missing || still) && !(!s.paired && s.message);
  // the laptop may only just have joined the phone's hotspot or the Wi-Fi: no tap needed
  if (missing && !again && tries < 20 && !document.hidden) again = setTimeout(async () => { again = 0; tries++; await post('search'); }, 5000);
  if (rescan || (s.paired && s.state === 'found' && refused)) {
    clearInterval(timer);
    say.textContent = rescan ? 'On the laptop open Velora → Devices → Add a phone, then scan the code here.'
      : 'Your laptop did not let this phone in. Try again - or, if you removed this phone on the laptop, scan a new code there (Devices → Add a phone).';
    $('busy').hidden = true; $('scanBtn').hidden = !!scanner; $('retry').hidden = false;
    return;
  }
  if (s.paired && s.state === 'found') {
    say.textContent = 'Found your laptop.';
    clearInterval(timer);
    // the logo shows for a moment, then Velora (or the pairing page right after a new code)
    setTimeout(async () => { if (s.next !== '/#/home') await post('go'); location.replace(s.next); }, Math.max(0, 900 - (Date.now() - started)));
    return;
  }
  if (s.message) say.textContent = s.message;
  else if (!s.paired) say.textContent = 'On the laptop open Velora → Devices → Add a phone, then scan the code here. You only do this once.';
  else if (s.state === 'notfound') say.textContent = s.networks ? 'Laptop not found on this network.' : 'This phone is not on Wi-Fi and its hotspot is off.';
  else if (still) say.textContent = 'Still looking for your laptop…';
  else say.textContent = 'Looking for your laptop…';
}

async function look() {
  try {
    const s = await (await fetch('/_velora/api/status')).json();
    if (s.paired && s.state === 'idle' && !asked) { asked = true; await post('search'); return; }
    show(s);
  } catch { $('say').textContent = 'Starting…'; }
}

async function use(link) {
  if (scanner) { scanner.close(); scanner = null; }
  $('say').textContent = 'Reading the code…';
  refused = false; rescan = false;
  const s = await post('pair', '?link=' + encodeURIComponent(link));
  show(s);
  if (!s.message) timer = setInterval(look, 700);
}

function scan() {
  $('scanBtn').hidden = true;
  scanner = openScanner($('scan'), { onLink: (l, text) => use(text), onClose: () => { scanner = null; $('scanBtn').hidden = false; } });
}

$('scanBtn').onclick = scan;
$('localBtn').onclick = () => window.VeloraApp.askLocal();
$('again').onclick = scan;
$('retry').onclick = async () => {
  if (refused || rescan) { location.replace('/_velora/start'); return; }
  $('say').textContent = 'Looking for your laptop…'; await post('search');
};
$('forget').onclick = async () => { if (confirm('Forget this laptop? You will scan its code again.')) { show(await post('forget')); } };
$('use').onclick = () => use($('link').value.trim());
timer = setInterval(look, 700);
look();
