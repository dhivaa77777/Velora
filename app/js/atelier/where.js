/* Velora - atelier/where.js (7.5.0, owner): where an Atelier video is saved - asked every time, never decided for you.
     In a protected folder   it goes to "Atelier videos" there and locks with it. With more than one protected folder you say which.
     In another folder       one you paste or pick with Browse. A video there is NOT protected: anyone using this PC can open it.
   The answer is kept in memory only, to be the next time's starting point. */
import { h, clear } from '../core/dom.js';
import { state, folders } from '../core/store.js';
import * as Dialogs from '../core/dialogs.js';
import { nativeAsk } from '../core/ui.js';

let last = { kind: 'protected', folder: '', path: '' };
const current = () => (state.status && state.status.gallery) || '';
const query = o => Object.entries(o).map(([k, v]) => k + '=' + encodeURIComponent(v)).join('&');

async function post(q, body) {
  const r = await fetch('/api/atelier?' + query(q), { method: 'POST', credentials: 'same-origin', headers: { 'X-Velora': '1' }, body });
  const d = await r.json().catch(() => ({}));
  if (!r.ok || !d.ok) throw new Error(d.error || 'It could not be saved.');
  return d;
}

/** Keeps one made video where you said. -> { name, said } (said: words for "Saved as … <said>"). */
export async function store(who, style, blob, where) {
  const d = await post({ muse: who, style, ext: /mp4/.test(blob.type) ? 'mp4' : 'webm', ...(where.to ? { to: where.to } : { folder: where.folder }) }, blob);
  return { name: d.name, said: where.to ? 'in ' + d.folder + ' (not protected)' : 'in “Atelier videos”, inside ' + (where.name || 'your protected folder') };
}

/** -> Promise<{ folder, name } | { to } | null> (null: cancelled, or the folder locked). */
export function whereToSave(count) {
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
