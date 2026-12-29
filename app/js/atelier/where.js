/* Velora - atelier/where.js (7.5.0, owner): where an Atelier video is saved - asked every time, never decided for you.
     In a protected folder   it goes to "Atelier videos" there and locks with it. With more than one protected folder you say which.
     In another folder       one you paste or pick with Browse. A video there is NOT protected: anyone using this PC can open it.
     On a phone (7.6.0)      the phone's own Downloads, or a protected folder on the laptop that is shared with phones. Downloads goes
                             by the same rule as saving a photo there (the laptop asks for the Copy-out password when its guards are on).
   The answer is kept in memory only, to be the next time's starting point. */
import { h, clear } from '../core/dom.js';
import { state, folders, isPhone } from '../core/store.js';
import * as Dialogs from '../core/dialogs.js';
import { nativeAsk } from '../core/ui.js';

let last = { kind: 'protected', folder: '', path: '' };
const current = () => (state.status && state.status.gallery) || '';
const query = o => Object.entries(o).map(([k, v]) => k + '=' + encodeURIComponent(v)).join('&');

async function post(q, body, path = '') {
  const r = await fetch('/api/atelier' + path + '?' + query(q), { method: 'POST', credentials: 'same-origin', headers: { 'X-Velora': '1' }, body });
  const d = await r.json().catch(() => ({}));
  if (!r.ok || !d.ok) throw new Error(d.error || 'It could not be saved.');
  return d;
}

/* 7.6.1: inside the Android app (1.5) the app itself says how its save ended. Listened for BEFORE the download starts. */
function appSaved(path) {
  if (!(window.VeloraApp && window.VeloraApp.tellsSaves)) return null;       // a browser: nothing can be known
  return new Promise(done => {
    const end = v => { clearTimeout(timer); window.removeEventListener('velora-saved', heard); done(v); };
    const heard = e => { if (e.detail && e.detail.path === path) end(e.detail); };
    const timer = setTimeout(() => end(null), Number(window.atelierSaveWait) || 300000);
    window.addEventListener('velora-saved', heard);
  });
}

/** Keeps one made video where you said. -> { name, said, sure } (said: words for "Saved as … <said>"; sure false: handed to the
 *  phone's browser, which does not say whether it kept it). Throws when it was not saved. */
export async function store(who, style, blob, where) {
  const ext = /mp4/.test(blob.type) ? 'mp4' : 'webm';
  if (where.phone) {                                                 // the laptop holds it for a moment and the phone fetches it, once
    const d = await post({ muse: who, style, ext, permit: where.permit }, blob, '/send');
    const told = appSaved(d.file);
    const a = h('a', { href: d.file, download: d.name });
    document.body.append(a); a.click(); a.remove();
    const said = 'to this phone\u2019s Downloads (not protected)';
    const end = told ? await told : await new Promise(r => setTimeout(r, 900, null));      // one download at a time
    if (end && !end.ok) throw new Error('This phone could not save it' + (end.error ? ' (' + end.error + ')' : '') + '. Press Save to try again.');
    return { name: (end && end.name) || d.name, said, sure: !!end };
  }
  const d = await post({ muse: who, style, ext, ...(where.to ? { to: where.to } : { folder: where.folder }) }, blob);
  return { name: d.name, sure: true, said: where.to ? 'in ' + d.folder + ' (not protected)' : 'in “Atelier videos”, inside ' + (where.name || 'your protected folder') };
}

/** The phone's question: its own Downloads, or a protected folder on the laptop. */
function phoneDialog(keys) {
  return new Promise(resolve => {
    const all = folders(), open = all.filter(f => f.state === 'open' || f.id === current()), count = keys.length;
    let box, busy = false, gone = false;
    const done = v => { gone = true; box.close(); resolve(v); };
    const radio = (value, text, checked) => {
      const r = h('input', { type: 'radio', name: 'at-where', value, checked });
      return [r, h('label.at-wherepick', r, h('b', text))];
    };
    const mine = last.kind !== 'laptop';
    const [phoneR, phoneL] = radio('phone', 'On this phone', mine), [lapR, lapL] = radio('laptop', 'In a protected folder on the laptop', !mine);
    const wanted = open.some(f => f.id === last.folder) ? last.folder : current();
    const pick = all.length > 1 ? h('select', { 'aria-label': 'Which protected folder', onchange: () => { lapR.checked = true; } },
      all.map(f => h('option', { value: f.id, disabled: !open.includes(f), selected: f.id === wanted }, open.includes(f) ? f.name : f.name + ' (locked: open it first)'))) : null;
    const wrong = h('p.small.at-wrong', { role: 'alert' }), wait = h('p.small.muted.at-wait', { role: 'status' });
    const save = async () => {
      if (busy) return;
      clear(wrong);
      if (lapR.checked) {
        const id = pick ? pick.value : current(), f = all.find(x => x.id === id);
        last = { kind: 'laptop', folder: id, path: last.path };
        return done({ folder: id, name: f && f.name });
      }
      busy = true; wait.textContent = 'Asking the laptop. If it asks for the Copy-out password, type it there.';
      try {
        const d = await post({ keys: keys.join(',') }, '', '/ask');
        if (gone) return;
        last = { kind: 'phone', folder: last.folder, path: last.path };
        return done({ phone: true, permit: d.permit });
      } catch (e) { if (!gone) { clear(wait); wrong.append(e.message === 'It could not be saved.' ? 'The laptop said no. Nothing was saved.' : e.message); } }
      busy = false;
    };
    const dlg = h('div.at-where', { 'aria-labelledby': 'at-where-t' },
      h('h2#at-where-t', count > 1 ? 'Where to save the ' + count + ' videos?' : 'Where to save the video?'),
      phoneL, h('p.small.muted', 'In Downloads. A video there is not protected: anyone using this phone can open it.'),
      lapL, pick ? h('div.field', pick) : h('p.small.muted', (open[0] && open[0].name ? '\u201c' + open[0].name + '\u201d: ' : '') + 'in \u201cAtelier videos\u201d. It locks with the folder.'),
      wait, wrong,
      h('div.actions', h('button.btn.ghost', { type: 'button', onclick: () => done(null) }, 'Cancel'),
        h('button.btn.primary', { type: 'button', 'data-at': 'here', onclick: save }, 'Save')));
    box = Dialogs.show(dlg, { onDismiss: () => { gone = true; resolve(null); }, focus: dlg.querySelector('[data-at="here"]') });
  });
}

/** keys: the photo behind each video to be saved.
 *  -> Promise<{ folder, name } | { to } | { phone, permit } | null> (null: cancelled, or the folder locked). */
export function whereToSave(keys) {
  if (isPhone()) return phoneDialog(keys);
  const count = keys.length;
  return new Promise(resolve => {
    const all = folders(), open = all.filter(f => f.state === 'open' || f.id === current());
    let box;
    const done = v => { box.close(); resolve(v); };
    const radio = (value, text) => {
      const r = h('input', { type: 'radio', name: 'at-where', value, checked: last.kind === value });
      return [r, h('label.at-wherepick', r, h('b', text))];
    };
    const [inR, inL] = radio('protected', 'In a protected folder'), [outR, outL] = radio('other', 'In another folder on this PC');
    const wanted = open.some(f => f.id === last.folder) ? last.folder : current();
    const pick = all.length > 1 ? h('select', { 'aria-label': 'Which protected folder', onchange: () => { inR.checked = true; } },
      all.map(f => h('option', { value: f.id, disabled: !open.includes(f), selected: f.id === wanted }, open.includes(f) ? f.name : f.name + ' (locked: open it first)'))) : null;
    const path = h('input', { type: 'text', value: last.path, placeholder: 'Paste a folder path, or Browse', 'aria-label': 'Folder path', spellcheck: 'false', autocomplete: 'off', oninput: () => { outR.checked = true; } });
    const wrong = h('p.small.at-wrong', { role: 'alert' });
    const browse = h('button.btn.sm', { type: 'button', 'data-at': 'browse', onclick: async () => {
      const a = await nativeAsk('atelier-folder', null, 'Choose where to save');
      if (a.state === 'allowed' && a.data && a.data.path) { path.value = a.data.path; outR.checked = true; clear(wrong); }
    } }, 'Browse…');
    const save = async () => {
      clear(wrong);
      if (outR.checked) {
        const to = path.value.trim();
        if (!to) { wrong.append('Paste a folder path, or press Browse.'); return; }
        try { await post({ check: '1', to }, ''); } catch (e) { wrong.append(e.message); return; }        // told now, not after the drawing
        last = { kind: 'other', folder: last.folder, path: to };
        return done({ to });
      }
      const id = pick ? pick.value : current(), f = all.find(x => x.id === id);
      last = { kind: 'protected', folder: id, path: path.value.trim() };
      done({ folder: id, name: f && f.name });
    };
    const dlg = h('div.at-where', { 'aria-labelledby': 'at-where-t' },
      h('h2#at-where-t', count > 1 ? 'Where to save the ' + count + ' videos?' : 'Where to save the video?'),
      inL, pick ? h('div.field', pick) : h('p.small.muted', (open[0] && open[0].name ? '“' + open[0].name + '”: ' : '') + 'in “Atelier videos”. It locks with the folder.'),
      outL, h('div.at-wherepath', h('div.field', path), browse),
      h('p.small.muted', 'A video saved outside a protected folder is not protected: anyone using this PC can open it.'), wrong,
      h('div.actions', h('button.btn.ghost', { type: 'button', onclick: () => done(null) }, 'Cancel'),
        h('button.btn.primary', { type: 'button', 'data-at': 'here', onclick: save }, 'Save')));
    box = Dialogs.show(dlg, { onDismiss: () => done(null), focus: dlg.querySelector('[data-at="here"]') });
  });
}
