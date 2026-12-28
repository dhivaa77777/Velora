/* Velora - js/core/appupdate.js (7.2.0): inside the Android app only. The laptop carries the app it can hand over (app/apk/velora.apk with its
   number in velora.json); when that number is newer than this app's own, a small bar offers it. The app downloads it over the same secure
   connection, and Android checks it is signed like the installed app and asks before installing. */
import { h, icon } from './dom.js';
import { appCode, appVersion } from './platforms/app.js';

/** Which app the laptop carries ({ versionCode, versionName }), or null when the laptop did not answer. */
async function onLaptop() {
  try { const r = await fetch('/velora-app.json', { cache: 'no-store', credentials: 'same-origin' }); return r.ok ? await r.json() : null; } catch { return null; }
}
const named = v => String(v.versionName).slice(0, 20);
const getIt = () => h('a.btn.sm.primary', { href: '/velora.apk', download: 'Velora.apk' }, icon('download'), 'Update');

/** Settings > This phone > App updates: the person asks, and is told either way (the bar below only speaks when there is something newer). */
export function checkUpdate() {
  const say = h('span.small.muted', { role: 'status', 'aria-live': 'polite', 'data-update-say': '' });
  const act = h('span');
  const button = h('button.btn.sm', { type: 'button', 'data-update-check': '', onclick: async () => {
    button.disabled = true; say.textContent = 'Checking…'; act.replaceChildren();
    const v = await onLaptop();
    button.disabled = false;
    if (!v) { say.textContent = 'The laptop did not answer. Try again.'; return; }
    if (v.versionCode > appCode()) { say.textContent = 'Version ' + named(v) + ' is ready.'; act.replaceChildren(getIt()); }
    else say.textContent = 'You have the newest version.';
  } }, 'Check for updates');
  return h('div', { 'data-app-check': '', style: { display: 'grid', justifyItems: 'end', gap: '8px' } }, button, say, act);
}
export const aboutApp = () => 'This app is version ' + appVersion() + '. A newer one comes from your laptop, and Android asks before installing it.';

export async function offerUpdate(into) {
  const mine = appCode();
  if (mine == null) return;
  const v = await onLaptop();
  if (!v || !(v.versionCode > mine)) return;
  into.prepend(h('div.card.app-update', { 'data-app-update': '', role: 'status', style: { margin: '12px', display: 'flex', gap: '12px', alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap' } },
    h('span', 'A newer Velora app (' + named(v) + ') is on your laptop.'),
    getIt()));
}
