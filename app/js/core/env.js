/* Velora - js/core/env.js (7.2.0): where is this page running? A phone reaches the laptop over https; the Velora Android app shows the same pages
   through its own small local door (http://127.0.0.1) and says so in its user agent ("VeloraApp/x"). Both are "a phone". */
import { inApp } from './platforms/app.js';
export { inApp };
export const onPhone = () => typeof location !== 'undefined' && (location.protocol === 'https:' || inApp());

// The app's WebView has no screen wake lock of its own: the app holds the screen on instead (the same calls the pages already make).
if (inApp() && typeof window !== 'undefined' && window.VeloraApp && !navigator.wakeLock) {
  Object.defineProperty(navigator, 'wakeLock', { configurable: true, value: { request: async () => {
    window.VeloraApp.keepOn(true);
    const lock = { addEventListener: () => { }, release: async () => window.VeloraApp.keepOn(false) };
    return lock;
  } } });
}
