/* Velora - views/settings/people.js (7.0.0): the Settings topic PEOPLE INFO. Laptop only (a phone only reads what is written here).
   A little spreadsheet about the people of the open folder: one row for every person the gallery shows, and columns you make - Birthday, Born place, Debut date,
   Group ... - each with a type (text, long text, date, number, choice, tags, yes / no, rating, link, colour). Type into a cell, or copy cells in Excel and paste
   them here (Ctrl+V on a cell fills the block from that cell on), or press "Paste a whole sheet" to bring in a sheet with its heading row: Velora matches the
   names, makes the columns it needs and looks at the values to guess each column's type. What you write shows on that person's own page.
   The table lives inside the folder (.velora\people.txt): nothing is sent anywhere. A person you left out of the gallery (Settings > Gallery folders) has no row
   here while she is left out - what you wrote for her is kept and comes back when she is ticked again. A row's "On" box switches off her details card. */
import { h, icon } from '../../core/dom.js';
import { toast } from '../../core/ui.js';
import { show, confirm } from '../../core/dialogs.js';
import { row, brief } from './shared.js';
import * as P from '../../gallery/people.js';
import { TYPES, typeName, parseTSV, normalise, showDash, planBlock, planSheet, finishSheet, toTSV } from '../../lib/peoplemath.js';

// 5/4/2001: is that the 5th of April or the 4th of May? Follow this computer's own way of writing dates.
// the owner writes dates dd-mm-yyyy (3 April 2001 = 03-04-2001): so a date typed or pasted here is read day first, on any PC
const DAY_FIRST = true;
const plural = (n, w) => n + ' ' + w + (n === 1 ? '' : 's');
const nPeople = n => n === 1 ? '1 person' : n + ' people';
const optionsOf = c => (c.options || []).slice();

/* ---------------- the editor of one cell, by type ---------------- */
function cellEditor(col, who, value, commit) {
  const T = col.type, keep = v => commit(v);
  const field = (kind, attrs = {}, text = value) => {
    const el = h(kind, { 'aria-label': col.name + ' of ' + who, 'data-pi-cell': '', ...attrs });
    el.value = text;
    let was = text;
    const done = () => { if (el.value !== was) { was = el.value; keep(el.value); } };
    el.addEventListener('change', done); el.addEventListener('blur', done);
    el.addEventListener('keydown', e => { if (e.key === 'Enter' && kind === 'input') { e.preventDefault(); el.blur(); const tr = el.closest('tr'), td = el.closest('td'), next = tr && tr.nextElementSibling && tr.nextElementSibling.children[[...tr.children].indexOf(td)]; const f = next && next.querySelector('input, textarea, select, button'); if (f) f.focus(); } });
    return el;
  };
  switch (T) {
    case 'longtext': { const el = field('textarea', { rows: '1' }); const fit = () => { el.style.height = 'auto'; el.style.height = Math.min(160, el.scrollHeight) + 'px'; }; el.addEventListener('input', fit); requestAnimationFrame(fit); return el; }
    case 'date': return field('input', { type: 'text', placeholder: 'dd-mm-yyyy', inputmode: 'text', title: 'Write it dd-mm-yyyy, for example 03-02-2001. Other ways work too (3 Feb 2001, 3/2/2001); just a year (2001) or a month (02-2001) also works' }, showDash(value));
    case 'number': return field('input', { type: 'text', inputmode: 'decimal' });
    case 'link': return field('input', { type: 'text', placeholder: 'https://', title: 'Shown as text on her page. Velora never opens it.' });
    case 'yesno': {
      const b = h('button.pi-yn', { type: 'button', 'data-pi-cell': '', 'aria-label': col.name + ' of ' + who, 'data-v': value }, value === '1' ? '✓ Yes' : value === '0' ? '✗ No' : '–');
      b.onclick = () => keep(value === '' ? '1' : value === '1' ? '0' : '');
      return b;
    }
    case 'rating': {
      const n = +value || 0;
      return h('span.pi-stars', { role: 'group', 'aria-label': col.name + ' of ' + who }, [1, 2, 3, 4, 5].map(i => h('button', { type: 'button', 'data-pi-cell': '', 'aria-label': i + (i === 1 ? ' star' : ' stars'), 'aria-pressed': String(i <= n), onclick: () => keep(i === n ? '' : String(i)) }, i <= n ? '★' : '☆')));
    }
    case 'colour': {
      const el = h('input', { type: 'color', 'data-pi-cell': '', 'aria-label': col.name + ' of ' + who }); el.value = /^#[0-9a-f]{6}$/i.test(value) ? value : '#888888'; if (!value) el.classList.add('empty');
      el.addEventListener('change', () => keep(el.value));
      return h('span.pi-colour', el, value ? h('button.pi-x', { type: 'button', 'aria-label': 'Clear', onclick: () => keep('') }, '×') : null);
    }
    case 'choice': {
      const sel = h('select', { 'data-pi-cell': '', 'aria-label': col.name + ' of ' + who }, h('option', { value: '' }, '–'), ...optionsOf(col).map(o => h('option', { value: o }, o)), h('option', { value: '\u0001new' }, '+ New choice…'));
      if (value && !optionsOf(col).includes(value)) sel.insertBefore(h('option', { value }, value), sel.children[1]);
      sel.value = value;
      sel.addEventListener('change', async () => {
        if (sel.value !== '\u0001new') { keep(sel.value); return; }
        const v = await ask('New choice for ' + col.name, ''); sel.value = value; if (v) keep(v);
      });
      return sel;
    }
    case 'tags': {
      const have = value ? value.split('|') : [];
      const add = h('select.pi-add', { 'data-pi-cell': '', 'aria-label': 'Add a tag to ' + col.name + ' of ' + who }, h('option', { value: '' }, '+'), ...optionsOf(col).filter(o => !have.includes(o)).map(o => h('option', { value: o }, o)), h('option', { value: '\u0001new' }, 'New…'));
      add.addEventListener('change', async () => {
        let v = add.value; add.value = '';
        if (v === '\u0001new') v = await ask('New tag for ' + col.name, '');
        if (v) keep([...have, v].join('|'));
      });
      return h('span.pi-tags', have.map(t => h('span.pi-tag', t, h('button', { type: 'button', 'aria-label': 'Remove ' + t, onclick: () => keep(have.filter(x => x !== t).join('|')) }, '×'))), add);
    }
    default: return field('input', { type: 'text' });
  }
}

/** A small box asking for one line of text; resolves the text, or '' when cancelled. */
function ask(title, cur) {
  return new Promise(resolve => {
    let box; const done = v => { box.close(); resolve(v); };
    const f = h('input', { type: 'text', value: cur, maxlength: '60', 'aria-label': title });
    box = show(h('form', { onsubmit: e => { e.preventDefault(); done(f.value.trim()); } }, h('h2', title), h('div.field', { style: { marginTop: '12px' } }, f),
      h('div.actions', h('button.btn.ghost', { type: 'button', onclick: () => done('') }, 'Cancel'), h('button.btn.primary', { type: 'submit' }, 'Add'))), { onDismiss: () => done(''), focus: f });
  });
}

/* ---------------- the column box (add / rename / type / choices / remove) ---------------- */
function columnBox(T, col, apply) {
  const isNew = !col, locked = col && col.id === 'birthday';
  let box; const close = () => box.close();
  const name = h('input', { type: 'text', value: col ? col.name : '', maxlength: '40', 'aria-label': 'Column name', placeholder: 'e.g. Debut date, Born place, Group' });
  const type = h('select', { 'aria-label': 'Column type', disabled: !!locked }, TYPES.map(([id, t, d]) => h('option', { value: id }, t + ' - ' + d)));
  type.value = col ? col.type : 'text';
  const opts = h('textarea', { rows: '4', 'aria-label': 'Choices', placeholder: 'One choice on each line' }); opts.value = col ? optionsOf(col).join('\n') : '';
  const optBox = h('div.field', h('label', 'Choices (one on each line)'), opts, h('p.small.muted', 'New choices are also added by themselves when you type or paste a new word into a cell.'));
  const sync = () => { optBox.hidden = !(type.value === 'choice' || type.value === 'tags'); };
  type.addEventListener('change', sync); sync();
  const save = async () => {
    const nm = name.value.trim(); if (!nm) { name.focus(); return; }
    const o = opts.value.split('\n').map(x => x.trim()).filter(Boolean);
    close(); await apply({ id: col ? col.id : '', type: locked ? 'date' : type.value, name: nm, options: o });
  };
  const form = h('form', { onsubmit: e => { e.preventDefault(); save(); } },
    h('h2', isNew ? 'Add a column' : 'Column: ' + col.name),
    locked ? h('p.muted', 'This is the birthday. It shows on her page, and a special card opens her page on that day. You can rename it (for a group: “Debut date”) but not remove it.') : null,
    h('div.field', { style: { marginTop: '12px' } }, h('label', 'Name'), name),
    h('div.field', { style: { marginTop: '10px' } }, h('label', 'Type'), type),
    optBox,
    !isNew && !locked ? h('p.small.muted', 'Changing the type keeps the cells that still fit it and clears the rest.') : null,
    h('div.actions', !isNew && !locked ? h('button.btn.ghost.danger', { type: 'button', onclick: async () => {
      if (!await confirm({ title: 'Remove “' + col.name + '”?', text: 'The column and everything written in it are removed from this folder’s people info. This cannot be undone.', ok: 'Remove it', danger: true })) return;
      close(); await apply(null);
    } }, 'Remove') : null, h('button.btn.ghost', { type: 'button', onclick: close }, 'Cancel'), h('button.btn.primary', { type: 'submit' }, isNew ? 'Add' : 'Save')));
  box = show(h('div.pi-colbox', form), { onDismiss: () => { }, focus: name });
}

/* ---------------- "Paste a whole sheet" ---------------- */
function sheetBox(T, done) {
  let box, plan = null, header, dayFirst;
  const area = h('textarea.pi-paste', { rows: '7', 'aria-label': 'Paste your sheet here', placeholder: 'In Excel, select the cells (with the heading row and the names) and copy them. Then press Ctrl+V here.' });
  const out = h('div.pi-plan'), go = h('button.btn.primary', { type: 'button', disabled: true }, 'Bring it in');
  const hdr = h('select', { 'aria-label': 'First row' }, h('option', { value: 'auto' }, 'First row: found by Velora'), h('option', { value: 'yes' }, 'First row is the headings'), h('option', { value: 'no' }, 'There is no heading row'));
  const run = () => {
    const grid = parseTSV(area.value);
    plan = null; go.disabled = true;
    if (!grid.length) { out.replaceChildren(h('p.muted', 'Nothing pasted yet.')); return; }
    plan = planSheet(grid, T, T.people, { header: hdr.value === 'auto' ? undefined : hdr.value === 'yes', dayFirst });
    draw();
  };
  const redo = () => { plan = Object.assign(plan, finishSheet(plan.body, plan.nameCol, plan.columns, plan.want, {})); draw(); };
  const draw = () => {
    if (plan.error) { out.replaceChildren(h('p.pi-bad', plan.error)); go.disabled = true; return; }
    const amb = plan.columns.filter(c => c.type === 'date' && c.ambiguous);
    out.replaceChildren(
      h('p', h('b', nPeople(plan.matched) + ' matched'), plan.unmatched.length ? ', ' + plural(plan.unmatched.length, 'name') + ' not in this folder (skipped)' : '', plan.rejected ? ' · ' + plural(plan.rejected, 'cell') + ' did not fit their column' : ''),
      plan.unmatched.length ? h('p.small.muted', 'Not found: ' + plan.unmatched.slice(0, 12).join(', ') + (plan.unmatched.length > 12 ? ' …' : '')) : null,
      h('div.pi-map', plan.columns.map((c, i) => h('div.pi-maprow', { 'data-skip': String(!!c.skip) },
        h('label.row', { style: { gap: '8px', alignItems: 'center' } }, h('input', { type: 'checkbox', checked: !c.skip, 'aria-label': 'Bring in ' + c.header, onchange: e => { c.skip = !e.target.checked; redo(); } }), h('b', c.header)),
        c.existing ? h('span.muted', '→ the existing column (' + typeName(c.type) + ')') : h('span', '→ a new column ', (() => {
          const s = h('select', { 'aria-label': 'Type of ' + c.header }, TYPES.map(([id, t]) => h('option', { value: id }, t))); s.value = c.type;
          s.onchange = () => { c.type = s.value; if ((c.type === 'choice' || c.type === 'tags') && !c.options.length) c.options = [...new Set(plan.body.map(r => String(r[c.src] == null ? '' : r[c.src]).trim()).filter(Boolean))].slice(0, 60); redo(); };
          return s;
        })())))),
      amb.length ? h('label.row', { style: { gap: '8px', marginTop: '8px', alignItems: 'center' } }, h('input', { type: 'checkbox', checked: dayFirst, onchange: e => { dayFirst = e.target.checked; plan.columns.forEach(c => { if (c.type === 'date') c.dayFirst = dayFirst; }); redo(); } }), h('span', 'Dates like 3/4/2001 are day first (3 April). Untick if your sheet writes the month first.')) : null);
    go.disabled = !plan.cells.length && !plan.columns.some(c => !c.existing && !c.skip);
  };
  dayFirst = DAY_FIRST;
  area.addEventListener('input', run); hdr.addEventListener('change', run);
  go.onclick = async () => {
    go.disabled = true;
    try {
      const fresh = plan.columns.map((c, i) => [c, i]).filter(([c]) => !c.existing && !c.skip);
      let idOf = new Map();
      if (fresh.length) {
        const before = new Set(P.table().columns.map(c => c.id));
        const list = P.table().columns.map(c => ({ id: c.id, type: c.type, name: c.name, options: c.options }));
        for (const [c] of fresh) list.push({ id: '', type: c.type, name: c.header, options: c.options || [] });
        await P.setColumns(list);
        const added = P.table().columns.filter(c => !before.has(c.id));
        fresh.forEach(([, i], k) => idOf.set('new:' + i, added[k] && added[k].id));
      }
      const cells = plan.cells.map(c => ({ who: c.who, col: String(c.col).startsWith('new:') ? idOf.get(c.col) : c.col, value: c.value })).filter(c => c.col && !plan.columns.some(x => (x.existing === c.col) && x.skip));
      const r = await P.setCells(cells);
      const msg = 'Brought in ' + plural(r.set, 'cell') + (fresh.length ? ' and ' + plural(fresh.length, 'new column') : '') + ' from the sheet' + (r.rejected ? '. ' + r.rejected + ' did not fit their column.' : '.');
      box.close(); done(msg);
    } catch (e) { out.append(h('p.pi-bad', 'That did not work: ' + ((e && e.message) || e))); go.disabled = false; }
  };
  box = show(h('div.pi-sheetbox', h('h2', 'Paste a whole sheet'), h('p.muted', 'Names are matched with the people of this folder (any case, with or without accents). Known headings join your existing columns; new headings become new columns, and Velora looks at the values to guess each column’s type. You see the plan before anything is written.'),
    h('ol.small.pi-steps', h('li', 'In Excel, select the cells - the names and the heading row - and copy them (Ctrl+C).'), h('li', 'Here, press the button below (or click in the box and press Ctrl+V).'), h('li', 'Check the plan, then press Bring it in.')),
    h('div.row', { style: { gap: '10px', margin: '8px 0' } }, h('button.btn.sm', { type: 'button', 'data-pi-clip': '', onclick: async () => {
      try { const txt = await navigator.clipboard.readText(); if (!txt) { out.replaceChildren(h('p.pi-bad', 'The clipboard is empty. Copy the cells in Excel first.')); return; } area.value = txt; run(); }
      catch { out.replaceChildren(h('p.pi-bad', 'This window does not let Velora read the clipboard by itself. Click in the box above and press Ctrl+V instead.')); area.focus(); }
    } }, icon('layers'), 'Paste from clipboard'), hdr),
    area, out, h('div.actions', h('button.btn.ghost', { type: 'button', onclick: () => box.close() }, 'Cancel'), go)), { onDismiss: () => { }, focus: area });
  run();
}

/* ---------------- the card ---------------- */
function card() {
  const box = h('section.card.pi-set');
  let busy = false, note = null, flash = null;
  // what the last button did, written under the buttons (a toast alone is easy to miss), kept while the table is drawn again
  const say = (msg, bad) => { note = { msg, bad: !!bad, at: new Date() }; const el = box.querySelector('.pi-status'); if (el) paintNote(el); if (bad) toast(msg, true); else toast(msg); };
  const paintNote = el => { el.className = 'pi-status' + (note ? (note.bad ? ' bad' : ' ok') : ''); el.textContent = note ? (note.bad ? '✗ ' : '✓ ') + note.msg + '  (' + note.at.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) + ')' : 'Press a button above - what it did is written here.'; };
  const redraw = () => { draw(P.table()); };
  const save = async (fn, okText) => {
    if (busy) return; busy = true;
    try { await fn(); if (okText) say(okText); } catch (e) { say(e.message || 'That could not be saved.', true); }
    busy = false; redraw();
  };
  // a button never fails silently: whatever goes wrong is said
  const press = (what, fn) => async () => { try { await fn(); } catch (e) { say(what + ' did not work: ' + ((e && e.message) || e), true); } };
  const copyText = async text => {
    try { if (navigator.clipboard && navigator.clipboard.writeText) { await navigator.clipboard.writeText(text); return true; } } catch { /* this window may not allow it: the fallbacks follow */ }
    try { const ta = h('textarea', { style: { position: 'fixed', left: '-9999px', top: '0' }, 'aria-hidden': 'true' }); ta.value = text; document.body.append(ta); ta.select(); const ok = document.execCommand('copy'); ta.remove(); return !!ok; } catch { return false; }
  };
  const showText = text => new Promise(resolve => {
    let dlg; const area = h('textarea.pi-paste', { rows: '12', readonly: '', 'aria-label': 'The table as text' }); area.value = text;
    dlg = show(h('div.pi-sheetbox', h('h2', 'Copy the table'), h('p.muted', 'This window did not let Velora use the clipboard by itself. The whole table is selected below: press Ctrl+C, then paste it into Excel with Ctrl+V.'), area,
      h('div.actions', h('button.btn.primary', { type: 'button', onclick: () => { dlg.close(); resolve(); } }, 'Done'))), { onDismiss: () => resolve(), focus: area });
    area.focus(); area.select();
  });

  const draw = T => {
    if (!T) {
      box.replaceChildren(row('People info', 'People info belongs to a folder, so a folder has to be open in the Gallery first. Open one there and its people appear here.', h('a.btn.sm', { href: '#/gallery' }, icon('gallery'), 'Open the Gallery'), 'people'));
      return;
    }
    const cols = T.columns, people = T.people;
    const cellTd = (who, col) => {
      const v = (T.rows[who] || {})[col.id] || '';
      const td = h('td', { 'data-who': who, 'data-col': col.id, 'data-type': col.type });
      td.append(cellEditor(col, who, v, val => save(async () => {
        let out = normalise(col.type, val, { dayFirst: DAY_FIRST });
        if (out === null) { toast('That does not fit a ' + typeName(col.type) + ' column.', true); return; }
        const r = await P.setCells([{ who, col: col.id, value: out }]);
        if (r.rejected) toast('That does not fit a ' + typeName(col.type) + ' column.', true);
      })));
      return td;
    };
    const head = h('tr', h('th.pi-n', '#'), h('th.pi-on', { title: 'Untick to give a row no details card (nothing is deleted)' }, 'On'), h('th.pi-name', 'Name'),
      ...cols.map(c => h('th', { 'data-col': c.id }, h('button.pi-h', { type: 'button', title: 'Change this column', onclick: () => columnBox(T, c, async d => {
        if (d === null) { await save(() => P.setColumns(cols.filter(x => x.id !== c.id).map(x => ({ id: x.id, type: x.type, name: x.name, options: x.options }))), 'Removed.'); return; }
        await save(() => P.setColumns(cols.map(x => x.id === c.id ? d : { id: x.id, type: x.type, name: x.name, options: x.options })), 'Saved.');
      }) }, h('span', c.name), h('small', typeName(c.type))))));
    const body = people.map((who, i) => {
      const on = !(T.rows[who] && T.rows[who]._on === '0');
      return h('tr', { 'data-person': who, class: on ? '' : 'off' },
        h('td.pi-n', String(i + 1)),
        h('td.pi-on', h('input', { type: 'checkbox', checked: on, 'aria-label': 'Show details for ' + who, 'data-pi-on': '', onchange: e => save(() => P.setCells([{ who, col: '_on', value: e.target.checked ? '1' : '0' }])) })),
        h('th.pi-name', { scope: 'row' }, who),
        ...cols.map(c => cellTd(who, c)));
    });
    const grid = h('table.pi-grid', h('thead', head), h('tbody', body));
    if (flash) { grid.querySelectorAll('[data-col="' + flash + '"]').forEach(el => el.classList.add('pi-new')); const f = flash; flash = null; requestAnimationFrame(() => { const th = grid.querySelector('th[data-col="' + f + '"]'); if (th && th.scrollIntoView) th.scrollIntoView({ block: 'nearest', inline: 'nearest' }); }); }
    grid.addEventListener('paste', e => {
      const t = e.clipboardData && e.clipboardData.getData('text/plain');
      const td = e.target.closest && e.target.closest('td[data-who]');
      if (!t || !td || !/[\t\n]/.test(t.replace(/\n$/, ''))) return;                // one value: the cell takes it as usual
      e.preventDefault();
      const r0 = people.indexOf(td.dataset.who), c0 = cols.findIndex(c => c.id === td.dataset.col);
      const plan = planBlock(parseTSV(t), people.slice(r0), cols.slice(c0), { dayFirst: DAY_FIRST });
      if (!plan.cells.length && !plan.rejected) { toast('Nothing to paste.'); return; }
      save(async () => {
        const r = await P.setCells(plan.cells.map(c => ({ who: c.who, col: c.col, value: c.value })));
        toast('Pasted ' + plural(r.set, 'cell') + (plan.rejected + r.rejected ? '. ' + plural(plan.rejected + r.rejected, 'cell') + ' did not fit their column.' : '.') + (plan.ignored ? ' ' + plural(plan.ignored, 'cell') + ' were outside the table (use “Paste a whole sheet” to add columns).' : ''));
      });
    });

    const addColumn = () => columnBox(T, null, d => save(async () => {
      await P.setColumns([...cols.map(x => ({ id: x.id, type: x.type, name: x.name, options: x.options })), d]);
      const made = P.table().columns[P.table().columns.length - 1]; flash = made && made.id;
      say('Column “' + d.name + '” added at the end (' + typeName(d.type) + '). It is highlighted - scroll right if you cannot see it.');
    }));
    const tools = h('div.row.pi-tools', { style: { gap: '8px', flexWrap: 'wrap' } },
      h('button.btn.sm', { type: 'button', 'data-pi-add': '', title: 'Add a column of your own: a name and a type', onclick: press('Add a column', addColumn) }, icon('plus'), 'Add a column'),
      h('button.btn.sm', { type: 'button', 'data-pi-sheet': '', title: 'Bring a whole sheet in from Excel, with its heading row', onclick: press('Paste a whole sheet', () => sheetBox(T, msg => { say(msg); redraw(); })) }, icon('layers'), 'Paste a whole sheet'),
      h('button.btn.sm', { type: 'button', 'data-pi-copy': '', title: 'Copy the whole table as text, to paste into Excel', onclick: press('Copy as text', async () => {
        const text = toTSV(T, people);
        if (await copyText(text)) say('Copied ' + nPeople(people.length) + ' and ' + plural(cols.length, 'column') + ' to the clipboard. Open Excel and press Ctrl+V.');
        else { say('This window would not copy by itself - the table is shown so you can copy it.', true); await showText(text); }
      }) }, icon('download'), 'Copy as text'));
    const statusLine = h('p.pi-status'); paintNote(statusLine);

    box.replaceChildren(
      h('div.pi-top', { 'data-find': 'people' }, h('div.what', h('b', 'People info'), h('span', 'A small table about the people of “' + T.folder + '”. Type in a cell, or copy cells in Excel and press Ctrl+V on a cell here: the block fills from that cell on. What you write shows on that person’s own page. Kept inside the folder, on this laptop only.')), tools),
      statusLine,
      people.length ? h('div.pi-wrap', { tabindex: '0', 'aria-label': 'People info table' }, grid)
        : h('p.muted', { style: { padding: '14px' } }, 'The gallery shows nobody from this folder yet.'),
      h('p.small.muted.pi-note', brief(nPeople(people.length) + ' listed - the people the gallery shows from this folder. Left out a folder or subfolder in Settings → Gallery folders? Its rows disappear here and on the pages while it is left out; what you wrote is kept and comes back when you tick it again. Untick a row’s On box to give it no details card.')));
  };

  box.replaceChildren(row('People info', 'Reading the people of the open folder…', h('span.muted', '…'), 'people'));
  P.ensure(true).then(draw);
  return box;
}

export const people = {
  id: 'people', title: 'People info', icon: 'people', where: 'pc',
  summary: () => 'Birthday, debut date, born place … for each person',
  cards: () => [h('h2.section-title', 'People info'), card()]
};
