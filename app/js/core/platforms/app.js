/* Velora - js/core/platforms/app.js (7.2.0): is this page running inside the Velora Android app, and which version of it? (The app says so in the
   browser name: "VeloraApp/1.0 (code 1)".) */
export const inApp = () => typeof navigator !== 'undefined' && / VeloraApp\//.test(navigator.userAgent);
export const appVersion = (ua = typeof navigator !== 'undefined' ? navigator.userAgent : '') => { const m = /VeloraApp\/([\d.]+)/.exec(ua || ''); return m ? m[1] : ''; };
export const appCode = (ua = typeof navigator !== 'undefined' ? navigator.userAgent : '') => { const m = /VeloraApp\/[\d.]+ \(code (\d+)\)/.exec(ua || ''); return m ? +m[1] : null; };
