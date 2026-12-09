/* Velora - js/core/typepw.js (4.4): type a folder's password ON THIS PHONE instead of on the laptop.
   Only offered when the laptop's owner switched it on for this phone (Devices -> "Type passwords on this phone").
   The password goes in the BODY of one POST to the laptop over the encrypted hotspot door - never in an address, never
   kept (not in storage, not in a variable after sending), and the laptop checks it with the same helper, the same
   3-wrong-tries lockout and the same activity log as a password typed on the laptop. */
import { h, mark } from './dom.js';
import { show as showBox } from './dialogs.js';

const HEAD = { 'X-Velora': '1', 'X-Muse': '1', 'Content-Type': 'application/x-www-form-urlencoded' };

/** Resolves to { state: 'allowed' | 'cancelled' | 'pc' } - 'pc' = the person chose to ask on the laptop instead. */
export function typePassword(f) {
  return new Promise(resolve => {
    let box, busy = false, locked = false, timer = 0, finished = false;
    const input = h('input', { type: 'password', autocomplete: 'off', autocapitalize: 'none', autocorrect: 'off', spellcheck: 'false', enterkeyhint: 'go', 'aria-label': 'Folder password', 'aria-describedby': 'tp-msg', maxlength: '256', placeholder: 'Folder password' });
    const msg = h('p.small', { id: 'tp-msg', role: 'alert', 'aria-live': 'assertive', style: { minHeight: '1.4em', marginTop: '10px' } });
    const go = h('button.btn.primary', { type: 'submit' }, 'Open');
    const cancel = h('button.btn.ghost', { type: 'button', onclick: () => done({ state: 'cancelled' }) }, 'Cancel');
    const pc = h('button.btn.ghost.sm', { type: 'button', onclick: () => done({ state: 'pc' }) }, 'Ask on the laptop instead');
    const show = (t, bad) => { msg.textContent = t; msg.style.color = bad ? 'var(--bad, #ff8a8a)' : ''; };
    const wipe = () => { input.value = ''; };
    const onHide = () => { if (document.hidden) wipe(); };                 // the phone went to the background: nothing stays typed
    document.addEventListener('visibilitychange', onHide);

    function done(r) {
      if (finished) return; finished = true;
      clearTimeout(timer); wipe();
      document.removeEventListener('visibilitychange', onHide);
      if (box) box.close();
      resolve(r);
    }
    function lockUntil(ms, text) {
      locked = true; input.disabled = true; go.disabled = true; show(text, true);
      const wait = Math.max(1000, ms - Date.now());
      timer = setTimeout(() => { locked = false; input.disabled = false; go.disabled = false; show('You can try again now.'); input.focus(); }, Math.min(wait, 2147483000));
    }
    async function submit(e) {
      e.preventDefault();
      if (busy || locked) return;
      const pw = input.value;
      if (!pw) { show('Type the folder’s password.', true); input.focus(); return; }
      busy = true; go.disabled = true; input.disabled = true; cancel.disabled = true;
      show('Checking… a big folder can take a few seconds to open.');
      let r = null, data = null;
      try {
        const body = new URLSearchParams(); body.set('folder', f.id); body.set('password', pw);
        r = await fetch('/api/v1/phone/unlock', { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers: HEAD, body: body.toString() });
        try { data = await r.json(); } catch { data = null; }
      } catch { r = null; }
      wipe();                                                                 // gone from the page as soon as it was sent
      busy = false; cancel.disabled = false; input.disabled = false; go.disabled = false;
      if (!r) { show('The laptop could not be reached. Check that the hotspot is on and Velora is running on the laptop.', true); input.focus(); return; }
      const st = data && data.state;
      if (r.ok && st === 'allowed') { done({ state: 'allowed', alerts: data.alerts || 0 }); return; }
      if (r.ok && st === 'wrong') { show(data.error || 'Wrong password.', true); input.focus(); return; }
      if (r.ok && st === 'lockedout') { lockUntil(data.until || 0, data.error || 'Locked out after 3 wrong attempts.'); return; }
      if (r.status === 429) { lockUntil(Date.now() + 15000, (data && data.error) || 'Too many tries. Wait a moment.'); return; }
      if (r.status === 403 && data && data.off) { show(data.error, true); input.disabled = true; go.disabled = true; return; }
      show((data && data.error) || 'That did not work (' + r.status + ').', true);
      input.focus();
    }

    const form = h('form', { onsubmit: submit, autocomplete: 'off', novalidate: 'novalidate' },
      mark('locked', 'tp-mark'), h('h2#tp-t', 'Open ' + f.name),
      h('p.muted', 'Type the folder’s password here. It travels only to your laptop over your own encrypted hotspot and is never saved on this phone.'),
      h('div.field', { style: { marginTop: '14px' } }, input), msg,
      h('p.small.muted', 'Careful: 3 wrong passwords in a row lock Windows on the laptop and lock this folder for 1 hour.'),
      h('div.actions', cancel, go),
      h('div', { style: { marginTop: '10px', textAlign: 'right' } }, pc));
    // 5.0: the one dialog system - a bottom sheet on the phone; swipe down / Back / Escape cancel (not while it checks);
    // a lock closes it at once and clears the field
    const dlg = h('div', { 'aria-labelledby': 'tp-t' }, form);
    box = showBox(dlg, { focus: input, onDismiss: reason => { if (reason === 'lock' || !busy) done({ state: 'cancelled' }); } });
  });
}
