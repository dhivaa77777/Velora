/* Velora - js/core/format.js: times and words, in the reader's own locale. */
const rtf = new Intl.RelativeTimeFormat(undefined, { numeric: 'auto' });

export function ago(ms) {
  if (!ms) return 'never';
  const s = (ms - Date.now()) / 1000, a = Math.abs(s);
  if (a < 45) return 'just now';
  if (a < 3600) return rtf.format(Math.round(s / 60), 'minute');
  if (a < 86400) return rtf.format(Math.round(s / 3600), 'hour');
  if (a < 86400 * 7) return rtf.format(Math.round(s / 86400), 'day');
  return new Date(ms).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
}

export function time(ms) { return new Date(ms).toLocaleTimeString(undefined, { hour: 'numeric', minute: '2-digit' }); }
export function dateTime(ms) { return new Date(ms).toLocaleString(undefined, { day: 'numeric', month: 'short', year: 'numeric', hour: 'numeric', minute: '2-digit' }); }

export function day(ms) {
  const d = new Date(ms), t = new Date(); t.setHours(0, 0, 0, 0);
  const diff = Math.round((t - new Date(d.getFullYear(), d.getMonth(), d.getDate())) / 86400000);
  if (diff === 0) return 'Today';
  if (diff === 1) return 'Yesterday';
  return d.toLocaleDateString(undefined, { weekday: 'long', day: 'numeric', month: 'long', year: d.getFullYear() === t.getFullYear() ? undefined : 'numeric' });
}

export function plural(n, one, many) { return n + ' ' + (n === 1 ? one : (many || one + 's')); }

export function autoLock(min, def) {
  const m = min < 0 ? def : min;
  const base = m === 0 ? 'Never' : m < 60 ? plural(m, 'minute') : plural(Math.round(m / 60), 'hour');
  return min < 0 ? base + ' (default)' : base;
}

export function protection(f) {
  const p = [f.hardened ? 'Hardened lock' : 'Basic lock'];
  p.push(f.encrypted ? 'Encrypted' : 'Not encrypted');   // 5.0.3: what is NOT on is shown too
  if (f.hidden) p.push('Hidden when locked');
  return p;
}
